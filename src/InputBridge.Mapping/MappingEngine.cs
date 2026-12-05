using InputBridge.Analog;
using InputBridge.Core.Controllers;
using InputBridge.Core.Input;
using InputBridge.Profiles;

namespace InputBridge.Mapping;

/// <summary>Per-frame side information for diagnostics and arbitration.</summary>
public readonly record struct MappingDiagnostics(
    uint ActiveLayerMask,
    bool MouseSaturated,
    float MouseRequestedMagnitude,
    float MouseSpeed,
    bool DeliberateActivity);

/// <summary>
/// Turns <see cref="InputFrame"/>s into <see cref="ControllerState"/>s for one compiled profile.
/// Deterministic: the same frames in the same order always give the same output.
/// Allocation-free per frame. Not thread-safe: call from the update loop only.
/// </summary>
public sealed class MappingEngine
{
    private const double WheelPulseSeconds = 0.08;
    private const float DeliberateMouseSpeed = 0.3f;

    private readonly CompiledLayer[] _layers;
    private readonly CompiledInput[] _inputs;
    private readonly CompiledBinding[] _bindings;
    private readonly bool[] _active;
    private readonly bool[] _toggled;
    private readonly ulong[] _previousOrder = new ulong[InputKey.CodeSpace];
    private readonly MouseStickProcessor _mouse = new();
    private readonly int _fineLayer;
    private int _selectedLayer;
    private StickPosition _leftRamp;

    // Per-frame accumulators.
    private ControllerButtons _buttons;
    private bool _up, _down, _left, _right;
    private float _l2, _r2;
    private readonly float[] _stickMagnitude = new float[8];
    private readonly ulong[] _stickOrder = new ulong[8];

    public MappingEngine(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var errors = ProfileValidator.Validate(profile);
        if (errors.Count > 0)
        {
            throw new ArgumentException("Profile is invalid: " + string.Join("; ", errors), nameof(profile));
        }

        ProfileName = profile.Name;
        var bindings = new List<CompiledBinding>();
        _layers = new CompiledLayer[profile.Layers.Count];
        for (var li = 0; li < profile.Layers.Count; li++)
        {
            var layer = profile.Layers[li];
            var compiled = new CompiledLayer(layer, li);
            _layers[li] = compiled;
            foreach (var binding in layer.Bindings)
            {
                var cb = new CompiledBinding(binding, li, bindings.Count);
                bindings.Add(cb);
                compiled.Bindings.Add(cb);
            }
        }

        _bindings = [.. bindings];
        _inputs = bindings
            .GroupBy(b => b.Input.Code)
            .Select(g => new CompiledInput(
                new InputKey(g.Key),
                [.. Enumerable.Range(0, _layers.Length).Select(li => g.Where(b => b.Layer == li).ToArray())]))
            .OrderBy(i => i.Key.Code)
            .ToArray();

        _active = new bool[_layers.Length];
        _toggled = new bool[_layers.Length];
        _fineLayer = Array.FindIndex(_layers, l => l.IsFineControl);
    }

    public string ProfileName { get; }

    public int LayerCount => _layers.Length;

    public string LayerName(int index) => _layers[index].Name;

    public bool IsLayerActive(int index) => _active[index];

    public bool FineControlActive => _fineLayer >= 0 && _active[_fineLayer];

    /// <summary>Bit i set = layer i active in the last evaluated frame.</summary>
    public uint ActiveLayerMask
    {
        get
        {
            uint mask = 0;
            for (var li = 0; li < _active.Length && li < 32; li++)
            {
                if (_active[li])
                {
                    mask |= 1u << li;
                }
            }

            return mask;
        }
    }

    /// <summary>Layer chosen with the "next layer" hotkey or the UI (0 = base only).</summary>
    public int SelectedLayer => _selectedLayer;

    /// <summary>Cycles through the selectable (non-base, non-fine) layers and back to base.</summary>
    public void NextLayer()
    {
        for (var step = 1; step <= _layers.Length; step++)
        {
            var candidate = (_selectedLayer + step) % _layers.Length;
            if (candidate == 0 || !_layers[candidate].IsFineControl)
            {
                _selectedLayer = candidate;
                return;
            }
        }
    }

    public void SelectLayer(int index) => _selectedLayer = index >= 0 && index < _layers.Length ? index : 0;

    public void ToggleFineControl()
    {
        if (_fineLayer >= 0)
        {
            _toggled[_fineLayer] = !_toggled[_fineLayer];
        }
    }

    /// <summary>
    /// Clears every persistent or time-based analog state (incremental and toggle values,
    /// progressive ramps, wheel pulses, steering ramps, mouse history). Layer selection is kept.
    /// Called when capture stops or the physical controller takes priority (spec §7.5).
    /// </summary>
    public void ClearPersistent()
    {
        foreach (var layer in _layers)
        {
            layer.AccumL2 = 0;
            layer.AccumR2 = 0;
        }

        foreach (var b in _bindings)
        {
            b.ResetState();
        }

        _leftRamp = StickPosition.Center;
        _mouse.Reset();
    }

    /// <summary>Full reset: persistent states, layer toggles and selection (emergency release).</summary>
    public void Reset()
    {
        ClearPersistent();
        Array.Clear(_toggled);
        Array.Clear(_active);
        _selectedLayer = 0;
        Array.Clear(_previousOrder);
    }

    /// <summary>
    /// Re-arms edge detection so keys that are already held do not count as new presses
    /// (used when capture starts).
    /// </summary>
    public void SyncKeyEdges(InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        foreach (var input in _inputs)
        {
            _previousOrder[input.Key.Code] = frame.PressOrder(input.Key);
        }

        foreach (var layer in _layers)
        {
            if (!layer.ToggleKey.IsNone)
            {
                _previousOrder[layer.ToggleKey.Code] = frame.PressOrder(layer.ToggleKey);
            }

            if (!layer.SelectKey.IsNone)
            {
                _previousOrder[layer.SelectKey.Code] = frame.PressOrder(layer.SelectKey);
            }
        }
    }

    public ControllerState Evaluate(InputFrame frame, out MappingDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var dt = (float)Math.Clamp(frame.DeltaSeconds, 0, 0.25);
        var time = frame.Time;

        UpdateLayers(frame);

        _buttons = ControllerButtons.None;
        _up = _down = _left = _right = false;
        _l2 = _r2 = 0;
        Array.Clear(_stickMagnitude);
        Array.Clear(_stickOrder);
        var deliberate = false;

        foreach (var b in _bindings)
        {
            b.Touched = false;
        }

        foreach (var input in _inputs)
        {
            CompiledBinding[]? candidates = null;
            for (var li = _layers.Length - 1; li >= 0; li--)
            {
                if (_active[li] && input.PerLayer[li].Length > 0)
                {
                    candidates = input.PerLayer[li];
                    break;
                }
            }

            var order = frame.PressOrder(input.Key);
            var edges = input.Key.IsWheel
                ? frame.ImpulseCount(input.Key)
                : order != 0 && order != _previousOrder[input.Key.Code] ? 1 : 0;
            if (!input.Key.IsWheel)
            {
                _previousOrder[input.Key.Code] = order;
            }

            if (edges > 0)
            {
                deliberate = true;
            }

            if (candidates is null)
            {
                continue;
            }

            // The most specific matching modifier set wins; every binding with exactly that set fires
            // together, so one key can press several buttons (e.g. E → L3 + R3).
            var down = input.Key.IsWheel ? edges > 0 : order != 0;
            var bestModifiers = -1;
            if (down)
            {
                foreach (var b in candidates)
                {
                    if (b.Modifiers.Length > bestModifiers && AllHeld(frame, b.Modifiers))
                    {
                        bestModifiers = b.Modifiers.Length;
                    }
                }
            }

            foreach (var b in candidates)
            {
                b.Touched = true;
                var chosen = bestModifiers >= 0 && b.Modifiers.Length == bestModifiers && AllHeld(frame, b.Modifiers);
                Run(b, chosen, edges, order, dt, time);
            }
        }

        // Bindings that were not evaluated this frame (inactive or overridden layer) lose transient state.
        foreach (var b in _bindings)
        {
            if (!b.Touched && b.Mode is AnalogMode.Progressive)
            {
                b.Current = 0;
                b.HeldTime = 0;
            }

            if (!b.Touched)
            {
                b.PulseUntil = 0;
            }
        }

        // Persistent contributions of active layers.
        for (var li = 0; li < _layers.Length; li++)
        {
            if (!_active[li])
            {
                continue;
            }

            var layer = _layers[li];
            _l2 = Math.Max(_l2, layer.AccumL2);
            _r2 = Math.Max(_r2, layer.AccumR2);
            foreach (var b in layer.Bindings)
            {
                if (b.Mode == AnalogMode.Toggle && b.ToggleIndex >= 0)
                {
                    Apply(b.Action, b.Current, 0);
                }
            }
        }

        var movement = TopMovement();
        var left = ComposeStick(0, movement?.Opposing ?? OpposingResolution.LastPressed);
        if (movement is { } m && !m.SlowModifier.IsNone && frame.IsDown(m.SlowModifier))
        {
            left = StickPosition.Create(left.X * m.SlowMagnitude, left.Y * m.SlowMagnitude);
        }

        if (movement is { RampSeconds: > 0 } ramp)
        {
            var maxStep = dt / ramp.RampSeconds;
            var dx = left.X - _leftRamp.X;
            var dy = left.Y - _leftRamp.Y;
            var distance = MathF.Sqrt((dx * dx) + (dy * dy));
            _leftRamp = distance <= maxStep || distance == 0
                ? left
                : StickPosition.Create(_leftRamp.X + (dx / distance * maxStep), _leftRamp.Y + (dy / distance * maxStep));
            left = _leftRamp;
        }
        else
        {
            _leftRamp = left;
        }

        var right = ComposeStick(4, movement?.Opposing ?? OpposingResolution.LastPressed);

        var mouseLayer = TopMouse();
        MouseStickResult mouse = default;
        if (mouseLayer is not null)
        {
            mouse = _mouse.Process(frame.MouseDx, frame.MouseDy, time, dt, mouseLayer.MouseParameters, mouseLayer.MouseCurve);
            if (mouseLayer.MouseTarget == MouseTarget.RightStick)
            {
                right = StickPosition.Create(right.X + mouse.Stick.X, right.Y + mouse.Stick.Y);
            }
            else if (mouseLayer.MouseTarget == MouseTarget.LeftStick)
            {
                left = StickPosition.Create(left.X + mouse.Stick.X, left.Y + mouse.Stick.Y);
            }

            deliberate |= mouse.SpeedInchesPerSecond > DeliberateMouseSpeed;
        }

        uint mask = 0;
        for (var li = 0; li < _layers.Length && li < 32; li++)
        {
            if (_active[li])
            {
                mask |= 1u << li;
            }
        }

        diagnostics = new MappingDiagnostics(mask, mouse.Saturated, mouse.RequestedMagnitude, mouse.SpeedInchesPerSecond, deliberate);

        return new ControllerState
        {
            Buttons = _buttons,
            DPad = ComposeDPad(),
            LeftStick = left,
            RightStick = right,
            LeftTrigger = _l2,
            RightTrigger = _r2,
        };
    }

    private void UpdateLayers(InputFrame frame)
    {
        // Mode select keys first (e.g. 1 = on foot, 2 = driving): a press selects that layer.
        for (var li = 0; li < _layers.Length; li++)
        {
            var key = _layers[li].SelectKey;
            if (key.IsNone)
            {
                continue;
            }

            var order = frame.PressOrder(key);
            if (order != 0 && order != _previousOrder[key.Code])
            {
                _selectedLayer = li;
            }

            _previousOrder[key.Code] = order;
        }

        for (var li = 0; li < _layers.Length; li++)
        {
            var layer = _layers[li];
            if (li > 0 && !layer.ToggleKey.IsNone)
            {
                var order = frame.PressOrder(layer.ToggleKey);
                if (order != 0 && order != _previousOrder[layer.ToggleKey.Code])
                {
                    _toggled[li] = !_toggled[li];
                }

                _previousOrder[layer.ToggleKey.Code] = order;
            }

            var active = li == 0
                || _toggled[li]
                || li == _selectedLayer
                || (!layer.HoldKey.IsNone && frame.IsDown(layer.HoldKey));

            if (_active[li] && !active)
            {
                OnLayerDeactivated(layer);
            }

            _active[li] = active;
        }
    }

    private static void OnLayerDeactivated(CompiledLayer layer)
    {
        foreach (var b in layer.Bindings)
        {
            if (b.Mode == AnalogMode.Incremental && !b.Persistent)
            {
                if (b.Action == ControllerAction.L2)
                {
                    layer.AccumL2 = 0;
                }
                else
                {
                    layer.AccumR2 = 0;
                }
            }
        }
    }

    private void Run(CompiledBinding b, bool chosen, int edges, ulong order, float dt, double time)
    {
        switch (b.Mode)
        {
            case AnalogMode.Fixed:
                if (chosen && b.Input.IsWheel && b.IsDigitalAction)
                {
                    b.PulseUntil = time + WheelPulseSeconds;
                }

                if (chosen || time < b.PulseUntil)
                {
                    Apply(b.Action, b.Value, order);
                }

                break;

            case AnalogMode.Progressive:
                if (chosen)
                {
                    b.HeldTime += dt;
                    var t = b.RiseSeconds <= 0 ? 1f : Math.Min(b.HeldTime / b.RiseSeconds, 1f);
                    b.Current = b.InitialValue + ((b.Max - b.InitialValue) * b.Curve.Evaluate(t));
                }
                else
                {
                    b.HeldTime = 0;
                    b.Current = b.ReleaseSeconds <= 0 ? 0 : Math.Max(0, b.Current - (dt / b.ReleaseSeconds * Math.Max(b.Max, 0.01f)));
                }

                if (b.Current > 0)
                {
                    Apply(b.Action, b.Current, order);
                }

                break;

            case AnalogMode.Incremental:
                if (chosen && edges > 0)
                {
                    var layer = _layers[b.Layer];
                    if (b.Action == ControllerAction.L2)
                    {
                        layer.AccumL2 = Math.Clamp(layer.AccumL2 + (b.Step * edges), b.Min, b.Max);
                    }
                    else
                    {
                        layer.AccumR2 = Math.Clamp(layer.AccumR2 + (b.Step * edges), b.Min, b.Max);
                    }
                }

                break;

            case AnalogMode.Toggle:
                if (chosen && edges > 0)
                {
                    b.ToggleIndex = (b.ToggleIndex + edges) % b.ToggleValues.Length;
                    b.Current = b.ToggleValues[b.ToggleIndex];
                }

                break;

            case AnalogMode.Reset:
                if (chosen && edges > 0)
                {
                    var layer = _layers[b.Layer];
                    if (b.Action == ControllerAction.L2)
                    {
                        layer.AccumL2 = 0;
                    }
                    else
                    {
                        layer.AccumR2 = 0;
                    }

                    foreach (var other in layer.Bindings)
                    {
                        if (other.Mode == AnalogMode.Toggle && other.Action == b.Action)
                        {
                            other.ToggleIndex = -1;
                            other.Current = 0;
                        }
                    }
                }

                break;
        }
    }

    private void Apply(ControllerAction action, float value, ulong order)
    {
        if (value <= 0)
        {
            return;
        }

        switch (action)
        {
            case ControllerAction.Cross: _buttons |= ControllerButtons.Cross; break;
            case ControllerAction.Circle: _buttons |= ControllerButtons.Circle; break;
            case ControllerAction.Square: _buttons |= ControllerButtons.Square; break;
            case ControllerAction.Triangle: _buttons |= ControllerButtons.Triangle; break;
            case ControllerAction.L1: _buttons |= ControllerButtons.L1; break;
            case ControllerAction.R1: _buttons |= ControllerButtons.R1; break;
            case ControllerAction.L3: _buttons |= ControllerButtons.L3; break;
            case ControllerAction.R3: _buttons |= ControllerButtons.R3; break;
            case ControllerAction.Options: _buttons |= ControllerButtons.Options; break;
            case ControllerAction.Share: _buttons |= ControllerButtons.Share; break;
            case ControllerAction.Ps: _buttons |= ControllerButtons.Ps; break;
            case ControllerAction.TouchpadClick: _buttons |= ControllerButtons.TouchpadClick; break;
            case ControllerAction.L2: _l2 = Math.Max(_l2, value); break;
            case ControllerAction.R2: _r2 = Math.Max(_r2, value); break;
            case ControllerAction.DPadUp: _up = true; break;
            case ControllerAction.DPadDown: _down = true; break;
            case ControllerAction.DPadLeft: _left = true; break;
            case ControllerAction.DPadRight: _right = true; break;
            case >= ControllerAction.LeftStickUp and <= ControllerAction.RightStickRight:
                var slot = action - ControllerAction.LeftStickUp;
                _stickMagnitude[slot] = Math.Max(_stickMagnitude[slot], Math.Min(value, 1f));
                _stickOrder[slot] = Math.Max(_stickOrder[slot], order == 0 ? 1 : order);
                break;
        }
    }

    /// <summary>Slots: base+0 up, +1 down, +2 left, +3 right.</summary>
    private StickPosition ComposeStick(int baseSlot, OpposingResolution opposing)
    {
        var y = Resolve(baseSlot, baseSlot + 1, opposing);
        var x = Resolve(baseSlot + 3, baseSlot + 2, opposing);
        if (x == 0 && y == 0)
        {
            return StickPosition.Center;
        }

        var magnitude = Math.Max(MathF.Abs(x), MathF.Abs(y));
        var length = MathF.Sqrt((x * x) + (y * y));
        return StickPosition.Create(x / length * magnitude, y / length * magnitude);
    }

    private float Resolve(int positive, int negative, OpposingResolution opposing)
    {
        var p = _stickMagnitude[positive];
        var n = _stickMagnitude[negative];
        if (p > 0 && n > 0)
        {
            if (opposing == OpposingResolution.Neutral)
            {
                return 0;
            }

            return _stickOrder[positive] >= _stickOrder[negative] ? p : -n;
        }

        return p > 0 ? p : -n;
    }

    private DPadDirection ComposeDPad()
    {
        var up = _up && !_down;
        var down = _down && !_up;
        var left = _left && !_right;
        var right = _right && !_left;
        return (up, down, left, right) switch
        {
            (true, _, true, _) => DPadDirection.NorthWest,
            (true, _, _, true) => DPadDirection.NorthEast,
            (_, true, true, _) => DPadDirection.SouthWest,
            (_, true, _, true) => DPadDirection.SouthEast,
            (true, _, _, _) => DPadDirection.North,
            (_, true, _, _) => DPadDirection.South,
            (_, _, true, _) => DPadDirection.West,
            (_, _, _, true) => DPadDirection.East,
            _ => DPadDirection.None,
        };
    }

    private CompiledMovement? TopMovement()
    {
        for (var li = _layers.Length - 1; li >= 0; li--)
        {
            if (_active[li] && _layers[li].Movement is { } movement)
            {
                return movement;
            }
        }

        return null;
    }

    private CompiledLayer? TopMouse()
    {
        for (var li = _layers.Length - 1; li >= 0; li--)
        {
            if (_active[li] && _layers[li].HasMouse)
            {
                return _layers[li];
            }
        }

        return null;
    }

    private static bool AllHeld(InputFrame frame, InputKey[] modifiers)
    {
        foreach (var modifier in modifiers)
        {
            if (!frame.IsDown(modifier))
            {
                return false;
            }
        }

        return true;
    }

    private sealed class CompiledInput(InputKey key, CompiledBinding[][] perLayer)
    {
        public InputKey Key { get; } = key;

        public CompiledBinding[][] PerLayer { get; } = perLayer;
    }

    private sealed class CompiledMovement(MovementSettings settings)
    {
        public InputKey SlowModifier { get; } = KeyNames.TryParse(settings.SlowModifier, out var k) ? k : InputKey.None;

        public float SlowMagnitude { get; } = settings.SlowMagnitude;

        public OpposingResolution Opposing { get; } = settings.Opposing;

        public float RampSeconds { get; } = settings.RampMs / 1000f;
    }

    private sealed class CompiledLayer
    {
        public CompiledLayer(MappingLayer layer, int index)
        {
            Name = layer.Name;
            Index = index;
            HoldKey = KeyNames.TryParse(layer.HoldKey, out var hold) ? hold : InputKey.None;
            ToggleKey = KeyNames.TryParse(layer.ToggleKey, out var toggle) ? toggle : InputKey.None;
            SelectKey = KeyNames.TryParse(layer.SelectKey, out var select) ? select : InputKey.None;
            IsFineControl = layer.IsFineControl;
            Movement = layer.Movement is null ? null : new CompiledMovement(layer.Movement);
            if (layer.Mouse is { } mouse)
            {
                HasMouse = true;
                MouseParameters = mouse.ToParameters();
                MouseCurve = ResponseCurve.FromSpec(mouse.Curve);
                MouseTarget = mouse.Target;
            }
        }

        public string Name { get; }

        public int Index { get; }

        public InputKey HoldKey { get; }

        public InputKey ToggleKey { get; }

        public InputKey SelectKey { get; }

        public bool IsFineControl { get; }

        public CompiledMovement? Movement { get; }

        public bool HasMouse { get; }

        public MouseParameters MouseParameters { get; }

        public ResponseCurve MouseCurve { get; } = ResponseCurve.Linear;

        public MouseTarget MouseTarget { get; }

        public List<CompiledBinding> Bindings { get; } = [];

        public float AccumL2 { get; set; }

        public float AccumR2 { get; set; }
    }

    private sealed class CompiledBinding
    {
        public CompiledBinding(Binding b, int layer, int index)
        {
            Input = KeyNames.Parse(b.Input);
            Modifiers = [.. b.Modifiers.Select(KeyNames.Parse)];
            Action = b.Action;
            Mode = b.Mode;
            Value = b.Value;
            InitialValue = b.InitialValue;
            RiseSeconds = b.RiseMs / 1000f;
            ReleaseSeconds = b.ReleaseMs / 1000f;
            Step = b.Step;
            Min = b.Min;
            Max = b.Max;
            Persistent = b.Persistent;
            ToggleValues = [.. b.ToggleValues];
            Curve = ResponseCurve.FromSpec(b.Curve);
            Layer = layer;
            Index = index;
            IsDigitalAction = Action is not (ControllerAction.L2 or ControllerAction.R2)
                && Action is < ControllerAction.LeftStickUp;
        }

        public InputKey Input { get; }

        public InputKey[] Modifiers { get; }

        public ControllerAction Action { get; }

        public AnalogMode Mode { get; }

        public float Value { get; }

        public float InitialValue { get; }

        public float RiseSeconds { get; }

        public float ReleaseSeconds { get; }

        public float Step { get; }

        public float Min { get; }

        public float Max { get; }

        public bool Persistent { get; }

        public float[] ToggleValues { get; }

        public ResponseCurve Curve { get; }

        public int Layer { get; }

        public int Index { get; }

        public bool IsDigitalAction { get; }

        public bool Touched { get; set; }

        public float Current { get; set; }

        public float HeldTime { get; set; }

        public int ToggleIndex { get; set; } = -1;

        public double PulseUntil { get; set; }

        public void ResetState()
        {
            Current = 0;
            HeldTime = 0;
            ToggleIndex = -1;
            PulseUntil = 0;
        }
    }
}
