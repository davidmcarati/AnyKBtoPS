using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using InputBridge.Core.Input;
using InputBridge.Profiles;
using static InputBridge.Input.Native.Win32;

namespace InputBridge.Input;

/// <summary>Hotkey actions recognized by the capture service.</summary>
public enum HotkeyAction
{
    ToggleCapture,
    EmergencyRelease,
    NextLayer,
    FineControl,
}

/// <summary>System events that must stop capture (spec §11.2).</summary>
public enum SystemNotice
{
    SessionLocked,
    SessionUnlocked,
    Suspending,
    Resumed,
}

/// <summary>Capture configuration derived from a profile.</summary>
public sealed record CaptureOptions(
    CaptureMode Mode,
    IReadOnlyList<string> TargetProcesses,
    bool Suppress,
    bool LockCursor,
    bool AcceptInjectedKeyboard,
    Hotkey ToggleCapture,
    Hotkey EmergencyRelease,
    Hotkey? NextLayer,
    Hotkey? FineControl)
{
    public static CaptureOptions FromProfile(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _ = Hotkey.TryParse(profile.Hotkeys.ToggleCapture, out var toggle);
        _ = Hotkey.TryParse(profile.Hotkeys.EmergencyRelease, out var emergency);
        Hotkey? next = Hotkey.TryParse(profile.Hotkeys.NextLayer, out var n) ? n : null;
        Hotkey? fine = Hotkey.TryParse(profile.Hotkeys.FineControl, out var f) ? f : null;
        return new CaptureOptions(
            profile.Capture.Mode,
            [.. profile.Capture.TargetProcesses.Select(p => p.Trim().ToLowerInvariant()).Where(p => p.Length > 0)],
            profile.Capture.SuppressInput,
            profile.Capture.LockCursor,
            profile.Capture.AcceptInjectedKeyboard,
            toggle,
            emergency,
            next,
            fine);
    }
}

/// <summary>
/// Owns a dedicated input thread with a hidden window and message loop.
/// <list type="bullet">
/// <item>Capture is never armed automatically; only the hotkey or <see cref="SetArmed"/> arms it.</item>
/// <item>Low-level hooks are installed only while armed and do minimal work (update key table, decide pass/block).</item>
/// <item>Mouse motion comes from Raw Input (no pointer acceleration).</item>
/// <item>Input is suppressed only while capture is effective (armed and target focused, or global mode).</item>
/// <item>Session lock, suspend and emergency release disarm immediately and release the cursor.</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class InputCaptureService : IDisposable
{
    private const uint MsgArm = WM_APP + 1;
    private const uint MsgDisarm = WM_APP + 2;
    private const uint MsgReconfigure = WM_APP + 3;
    private const uint MsgMonitorMouse = WM_APP + 4;
    private const uint MsgQuit = WM_APP + 5;
    private const nuint CursorTimerId = 1;
    private const int HotkeyIdBase = 0x4142;

    private static InputCaptureService? s_instance;

    private readonly InputStateBuffer _buffer;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private readonly bool[] _suppressedDown = new bool[InputKey.CodeSpace];
    private readonly bool[] _hotkeyDown = new bool[InputKey.CodeSpace];
    private readonly Lock _optionsGate = new();
    private CaptureOptions _options;
    private nint _hwnd;
    private nint _shield;
    private volatile bool _ownFocused;
    private nint _keyboardHook;
    private nint _mouseHook;
    private nint _foregroundHook;
    private bool _rawRegistered;
    private bool _acceptInjectedKeyboard; // input thread only, so the hook needs no lock
    private volatile bool _armed;
    private volatile bool _targetFocused;
    private volatile bool _monitorMouse;
    private volatile string _foregroundProcess = string.Empty;
    private long _rawCountsX;
    private long _rawCountsY;
    private long _rawEvents;
    private bool _disposed;

    public InputCaptureService(InputStateBuffer buffer, CaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(options);
        if (Interlocked.CompareExchange(ref s_instance, this, null) is not null)
        {
            throw new InvalidOperationException("Only one InputCaptureService can exist per process.");
        }

        _buffer = buffer;
        _options = options;
        _acceptInjectedKeyboard = options.AcceptInjectedKeyboard;
        _thread = new Thread(ThreadMain) { IsBackground = true, Name = "AnyKBtoPS.Input", Priority = ThreadPriority.Highest };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
    }

    /// <summary>Raised on the input thread. Handlers must return quickly.</summary>
    public event Action<HotkeyAction>? HotkeyPressed;

    /// <summary>Raised on the input thread.</summary>
    public event Action<SystemNotice>? SystemNoticeReceived;

    /// <summary>Raised on the input thread when Armed changes.</summary>
    public event Action<bool>? ArmedChanged;

    public bool Armed => _armed;

    /// <summary>Whether one of the target processes owns the foreground window.</summary>
    public bool TargetFocused => _targetFocused;

    public string ForegroundProcess => _foregroundProcess;

    /// <summary>Armed and allowed by the capture mode / focus.</summary>
    public bool Effective
    {
        get
        {
            var options = Options;
            // Never while AnyKBtoPS itself has focus: its own window must always stay usable.
            return _armed && !_ownFocused && options.Mode != CaptureMode.Disabled && (options.Mode == CaptureMode.Global || _targetFocused);
        }
    }

    public CaptureOptions Options
    {
        get
        {
            lock (_optionsGate)
            {
                return _options;
            }
        }
    }

    /// <summary>Total raw mouse counts ever received (for calibration and statistics).</summary>
    public long RawCountsX => Interlocked.Read(ref _rawCountsX);

    public long RawCountsY => Interlocked.Read(ref _rawCountsY);

    public long RawMouseEvents => Interlocked.Read(ref _rawEvents);

    public void Reconfigure(CaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        lock (_optionsGate)
        {
            _options = options;
        }

        Post(MsgReconfigure);
    }

    public void SetArmed(bool armed) => Post(armed ? MsgArm : MsgDisarm);

    /// <summary>Receive raw mouse motion even while capture is off (mouse statistics / DPI calibration).</summary>
    public void SetMouseMonitoring(bool enabled)
    {
        _monitorMouse = enabled;
        Post(MsgMonitorMouse);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Post(MsgQuit);
        _thread.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
        Interlocked.CompareExchange(ref s_instance, null, this);
    }

    private void Post(uint message)
    {
        if (_hwnd != 0)
        {
            PostMessageW(_hwnd, message, 0, 0);
        }
    }

    private void ThreadMain()
    {
        var className = "AnyKBtoPS.InputWindow." + Environment.ProcessId;
        var classNamePtr = Marshal.StringToHGlobalUni(className);
        try
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&WndProc,
                hInstance = GetModuleHandleW(null),
                lpszClassName = classNamePtr,
            };
            RegisterClassExW(wc);

            // A hidden top-level window (not message-only) so it also receives power/session broadcasts.
            _hwnd = CreateWindowExW(0, className, "AnyKBtoPS input", 0, 0, 0, 0, 0, 0, 0, wc.hInstance, 0);
            CreateCursorShield(wc.hInstance);
            WTSRegisterSessionNotification(_hwnd, NOTIFY_FOR_THIS_SESSION);
            _foregroundHook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0,
                &WinEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            RegisterHotkeys();
            UpdateForeground(GetForegroundWindow());
            _ready.Set();

            while (GetMessageW(out var msg, 0, 0, 0) > 0)
            {
                TranslateMessage(msg);
                DispatchMessageW(msg);
            }
        }
        finally
        {
            Disarm(raiseEvent: false);
            UnregisterHotkeys();
            if (_foregroundHook != 0)
            {
                UnhookWinEvent(_foregroundHook);
            }

            if (_shield != 0)
            {
                DestroyWindow(_shield);
            }

            if (_hwnd != 0)
            {
                WTSUnRegisterSessionNotification(_hwnd);
                DestroyWindow(_hwnd);
            }

            Marshal.FreeHGlobal(classNamePtr);
            _ready.Set();
        }
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        var self = s_instance;
        if (self is null)
        {
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        try
        {
            switch (msg)
            {
                case WM_INPUT:
                    self.OnRawInput(lParam);
                    break; // DefWindowProc must still run for WM_INPUT cleanup.
                case WM_HOTKEY:
                    self.OnHotkey((int)wParam - HotkeyIdBase);
                    return 0;
                case WM_TIMER when wParam == CursorTimerId:
                    self.UpdateCursorClip();
                    return 0;
                case WM_WTSSESSION_CHANGE:
                    if ((int)wParam == WTS_SESSION_LOCK)
                    {
                        self.Disarm(raiseEvent: true);
                        self.SystemNoticeReceived?.Invoke(SystemNotice.SessionLocked);
                    }
                    else if ((int)wParam == WTS_SESSION_UNLOCK)
                    {
                        self.SystemNoticeReceived?.Invoke(SystemNotice.SessionUnlocked);
                    }

                    return 0;
                case WM_POWERBROADCAST:
                    if ((int)wParam == PBT_APMSUSPEND)
                    {
                        self.Disarm(raiseEvent: true);
                        self.SystemNoticeReceived?.Invoke(SystemNotice.Suspending);
                    }
                    else if ((int)wParam == PBT_APMRESUMEAUTOMATIC)
                    {
                        self.SystemNoticeReceived?.Invoke(SystemNotice.Resumed);
                    }

                    return 1;
                case MsgArm:
                    self.Arm();
                    return 0;
                case MsgDisarm:
                    self.Disarm(raiseEvent: true);
                    return 0;
                case MsgReconfigure:
                    self.UnregisterHotkeys();
                    self.RegisterHotkeys();
                    self.ApplyInjectedKeyboardOption();
                    self.UpdateForeground(GetForegroundWindow());
                    if (self.Options.Mode == CaptureMode.Disabled)
                    {
                        self.Disarm(raiseEvent: true);
                    }

                    return 0;
                case MsgMonitorMouse:
                    self.UpdateRawRegistration();
                    return 0;
                case MsgQuit:
                    PostQuitMessage(0);
                    return 0;
            }
        }
#pragma warning disable CA1031 // Never let an exception cross the native boundary.
        catch (Exception)
        {
            self.Disarm(raiseEvent: false);
        }
#pragma warning restore CA1031

        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private void Arm()
    {
        if (_armed || Options.Mode == CaptureMode.Disabled)
        {
            return;
        }

        _buffer.ReleaseAll();
        Array.Clear(_suppressedDown);
        Array.Clear(_hotkeyDown);
        var module = GetModuleHandleW(null);
        _keyboardHook = SetWindowsHookExW(WH_KEYBOARD_LL, &KeyboardProc, module, 0);
        _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, &MouseProc, module, 0);
        if (_keyboardHook == 0 || _mouseHook == 0)
        {
            RemoveHooks();
            return;
        }

        _armed = true;
        UpdateRawRegistration();
        UpdateForeground(GetForegroundWindow());
        SetTimer(_hwnd, CursorTimerId, 250, 0);
        UpdateCursorClip();
        ArmedChanged?.Invoke(true);
    }

    private void Disarm(bool raiseEvent)
    {
        var wasArmed = _armed;
        _armed = false;
        RemoveHooks();
        KillTimer(_hwnd, CursorTimerId);
        ReleaseCursor();
        UpdateRawRegistration();
        _buffer.ReleaseAll();
        Array.Clear(_suppressedDown);
        if (wasArmed && raiseEvent)
        {
            ArmedChanged?.Invoke(false);
        }
    }

    private void RemoveHooks()
    {
        if (_keyboardHook != 0)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
        }

        if (_mouseHook != 0)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
    }

    private void UpdateRawRegistration()
    {
        var want = _armed || _monitorMouse;
        if (want == _rawRegistered || _hwnd == 0)
        {
            return;
        }

        var device = new RAWINPUTDEVICE
        {
            usUsagePage = 0x01,
            usUsage = 0x02, // mouse
            dwFlags = want ? RIDEV_INPUTSINK : RIDEV_REMOVE,
            hwndTarget = want ? _hwnd : 0,
        };
        if (RegisterRawInputDevices(&device, 1, (uint)sizeof(RAWINPUTDEVICE)))
        {
            _rawRegistered = want;
        }
    }

    private void OnRawInput(nint handle)
    {
        RAWINPUTMOUSE data;
        var size = (uint)sizeof(RAWINPUTMOUSE);
        if (GetRawInputData(handle, RID_INPUT, &data, ref size, (uint)sizeof(RAWINPUTHEADER)) == unchecked((uint)-1))
        {
            return;
        }

        if (data.header.dwType != RIM_TYPEMOUSE || (data.mouse.usFlags & MOUSE_MOVE_ABSOLUTE) != 0)
        {
            return;
        }

        var dx = data.mouse.lLastX;
        var dy = data.mouse.lLastY;
        if (dx == 0 && dy == 0)
        {
            return;
        }

        Interlocked.Add(ref _rawCountsX, dx);
        Interlocked.Add(ref _rawCountsY, dy);
        Interlocked.Increment(ref _rawEvents);
        if (_armed)
        {
            _buffer.AddMouseMotion(dx, dy);
        }
    }

    private void OnHotkey(int index)
    {
        switch (index)
        {
            case 0:
                ToggleArmedFromHotkey();
                break;
            case 1:
                Disarm(raiseEvent: true);
                HotkeyPressed?.Invoke(HotkeyAction.EmergencyRelease);
                break;
            case 2:
                HotkeyPressed?.Invoke(HotkeyAction.NextLayer);
                break;
            case 3:
                HotkeyPressed?.Invoke(HotkeyAction.FineControl);
                break;
        }
    }

    private void ToggleArmedFromHotkey()
    {
        if (_armed)
        {
            Disarm(raiseEvent: true);
        }
        else
        {
            Arm();
        }

        HotkeyPressed?.Invoke(HotkeyAction.ToggleCapture);
    }

    private void RegisterHotkeys()
    {
        var options = Options;
        Register(0, options.ToggleCapture);
        Register(1, options.EmergencyRelease);
        if (options.NextLayer is { } next)
        {
            Register(2, next);
        }

        if (options.FineControl is { } fine)
        {
            Register(3, fine);
        }

        void Register(int index, Hotkey hotkey)
        {
            if (hotkey.Key.IsNone)
            {
                return;
            }

            var modifiers = MOD_NOREPEAT
                | (hotkey.Ctrl ? MOD_CONTROL : 0)
                | (hotkey.Alt ? MOD_ALT : 0)
                | (hotkey.Shift ? MOD_SHIFT : 0)
                | (hotkey.Win ? MOD_WIN : 0);
            RegisterHotKey(_hwnd, HotkeyIdBase + index, modifiers, hotkey.Key.Code);
        }
    }

    private void ApplyInjectedKeyboardOption()
    {
        var accept = Options.AcceptInjectedKeyboard;
        if (_acceptInjectedKeyboard && !accept)
        {
            // The key-up of an injected key would be ignored from now on: never leave it stuck.
            _buffer.ReleaseAll();
        }

        _acceptInjectedKeyboard = accept;
    }

    private void UnregisterHotkeys()
    {
        for (var i = 0; i < 4; i++)
        {
            UnregisterHotKey(_hwnd, HotkeyIdBase + i);
        }
    }

    /// <summary>While hooks are installed they see hotkeys first, so they detect them themselves.</summary>
    private int MatchHotkey(InputKey key)
    {
        var o = Options;
        if (Matches(o.EmergencyRelease))
        {
            return 1;
        }

        if (Matches(o.ToggleCapture))
        {
            return 0;
        }

        if (o.NextLayer is { } n && Matches(n))
        {
            return 2;
        }

        if (o.FineControl is { } f && Matches(f))
        {
            return 3;
        }

        return -1;

        bool Matches(Hotkey h) =>
            h.Key == key
            && (!h.Ctrl || _buffer.IsDown(InputKey.LeftCtrl) || _buffer.IsDown(InputKey.RightCtrl))
            && (!h.Alt || _buffer.IsDown(InputKey.LeftAlt) || _buffer.IsDown(InputKey.RightAlt))
            && (!h.Shift || _buffer.IsDown(InputKey.LeftShift) || _buffer.IsDown(InputKey.RightShift));
    }

    [UnmanagedCallersOnly]
    private static nint KeyboardProc(int code, nuint wParam, nint lParam)
    {
        var self = s_instance;
        if (code < 0 || self is null || !self._armed)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        var data = (KBDLLHOOKSTRUCT*)lParam;
        var ignoreInjected = (data->flags & LLKHF_INJECTED) != 0 && !self._acceptInjectedKeyboard;
        if (ignoreInjected || data->vkCode is 0 or >= 0xFF)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        var key = new InputKey((ushort)data->vkCode);
        var message = (uint)wParam;
        var isDown = message is WM_KEYDOWN or WM_SYSKEYDOWN;
        var isUp = message is WM_KEYUP or WM_SYSKEYUP;

        if (self._hotkeyDown[key.Code])
        {
            // Auto-repeat or release of a hotkey that was handled here: swallow, fire nothing.
            if (isUp)
            {
                self._hotkeyDown[key.Code] = false;
            }

            return 1;
        }

        if (isDown && !self._buffer.IsDown(key))
        {
            var hotkey = self.MatchHotkey(key);
            if (hotkey >= 0)
            {
                // Hotkeys are handled here (asynchronously) and never reach other applications.
                self._hotkeyDown[key.Code] = true;
                PostMessageW(self._hwnd, WM_HOTKEY, (nuint)(HotkeyIdBase + hotkey), 0);
                return 1;
            }
        }

        if (isDown)
        {
            self._buffer.KeyDown(key);
        }
        else if (isUp)
        {
            self._buffer.KeyUp(key);
        }

        return self.ShouldBlock(key, isDown, isUp) ? 1 : CallNextHookEx(0, code, wParam, lParam);
    }

    [UnmanagedCallersOnly]
    private static nint MouseProc(int code, nuint wParam, nint lParam)
    {
        var self = s_instance;
        if (code < 0 || self is null || !self._armed)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        var data = (MSLLHOOKSTRUCT*)lParam;
        var message = (uint)wParam;
        if ((data->flags & LLMHF_INJECTED) != 0 || message == WM_MOUSEMOVE)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        var key = InputKey.None;
        bool isDown = false, isUp = false;
        switch (message)
        {
            case WM_LBUTTONDOWN: key = InputKey.MouseLeft; isDown = true; break;
            case WM_LBUTTONUP: key = InputKey.MouseLeft; isUp = true; break;
            case WM_RBUTTONDOWN: key = InputKey.MouseRight; isDown = true; break;
            case WM_RBUTTONUP: key = InputKey.MouseRight; isUp = true; break;
            case WM_MBUTTONDOWN: key = InputKey.MouseMiddle; isDown = true; break;
            case WM_MBUTTONUP: key = InputKey.MouseMiddle; isUp = true; break;
            case WM_XBUTTONDOWN or WM_XBUTTONUP:
                key = (data->mouseData >> 16) == 1 ? InputKey.MouseX1 : InputKey.MouseX2;
                isDown = message == WM_XBUTTONDOWN;
                isUp = !isDown;
                break;
            case WM_MOUSEWHEEL:
                self._buffer.AddWheel((short)(data->mouseData >> 16));
                return self.Effective && self.Options.Suppress ? 1 : CallNextHookEx(0, code, wParam, lParam);
            case WM_MOUSEHWHEEL:
                return self.Effective && self.Options.Suppress ? 1 : CallNextHookEx(0, code, wParam, lParam);
        }

        if (key.IsNone)
        {
            return CallNextHookEx(0, code, wParam, lParam);
        }

        if (isDown)
        {
            self._buffer.KeyDown(key);
        }
        else if (isUp)
        {
            self._buffer.KeyUp(key);
        }

        return self.ShouldBlock(key, isDown, isUp) ? 1 : CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary>
    /// Blocks a key only while capture is effective and suppression is on. A key-up is blocked only
    /// if its key-down was blocked, so other applications never see a stuck key.
    /// </summary>
    private bool ShouldBlock(InputKey key, bool isDown, bool isUp)
    {
        if (key.Code is 0x5B or 0x5C)
        {
            return false; // never swallow the Windows key
        }

        if (isDown)
        {
            var block = Effective && Options.Suppress;
            _suppressedDown[key.Code] = block;
            return block;
        }

        if (isUp)
        {
            var block = _suppressedDown[key.Code];
            _suppressedDown[key.Code] = false;
            return block;
        }

        return false;
    }

    [UnmanagedCallersOnly]
    private static void WinEventProc(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        var self = s_instance;
        if (self is null)
        {
            return;
        }

        try
        {
            self.UpdateForeground(hwnd);
            self.UpdateCursorClip();
        }
#pragma warning disable CA1031
        catch (Exception)
        {
        }
#pragma warning restore CA1031
    }

    private void UpdateForeground(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        _ownFocused = hwnd != 0 && pid == (uint)Environment.ProcessId;
        var name = ProcessNameOf(hwnd);
        _foregroundProcess = name;
        var targets = Options.TargetProcesses;
        var focused = false;
        foreach (var target in targets)
        {
            if (string.Equals(target, name, StringComparison.OrdinalIgnoreCase))
            {
                focused = true;
                break;
            }
        }

        _targetFocused = focused;
    }

    private static string ProcessNameOf(nint hwnd)
    {
        if (hwnd == 0)
        {
            return string.Empty;
        }

        GetWindowThreadProcessId(hwnd, out var pid);
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == 0)
        {
            return string.Empty;
        }

        try
        {
            var buffer = stackalloc char[1024];
            uint length = 1024;
            if (!QueryFullProcessImageNameW(process, 0, buffer, ref length))
            {
                return string.Empty;
            }

            var path = new string(buffer, 0, (int)length);
            return Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>
    /// While capture is effective: pins the cursor to one pixel in the middle of the focused game
    /// window and hides it under a tiny invisible, non-activating window. Mouse motion still arrives
    /// through Raw Input. Everything is undone on disarm, focus loss, lock and suspend.
    /// </summary>
    private void UpdateCursorClip()
    {
        if (!_armed || !Effective || !Options.LockCursor)
        {
            ReleaseCursor();
            return;
        }

        var hwnd = GetForegroundWindow();
        if (hwnd == 0 || !GetClientRect(hwnd, out var client))
        {
            ReleaseCursor();
            return;
        }

        var center = new POINT { X = (client.Right - client.Left) / 2, Y = (client.Bottom - client.Top) / 2 };
        ClientToScreen(hwnd, ref center);
        var rect = new RECT { Left = center.X, Top = center.Y, Right = center.X + 1, Bottom = center.Y + 1 };
        ClipCursor(&rect);
        if (_shield != 0)
        {
            SetWindowPos(_shield, HWND_TOPMOST, center.X - 24, center.Y - 24, 48, 48, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
    }

    private void ReleaseCursor()
    {
        ClipCursor(null);
        if (_shield != 0)
        {
            ShowWindow(_shield, SW_HIDE);
        }
    }

    private void CreateCursorShield(nint instance)
    {
        var className = "AnyKBtoPS.CursorShield." + Environment.ProcessId;
        var classNamePtr = Marshal.StringToHGlobalUni(className);
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&ShieldProc,
            hInstance = instance,
            lpszClassName = classNamePtr,
        };
        RegisterClassExW(wc);
        _shield = CreateWindowExW(
            WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED,
            className, string.Empty, WS_POPUP, 0, 0, 48, 48, 0, 0, instance, 0);
        if (_shield != 0)
        {
            // Alpha 1/255: invisible, but still under the pointer so the cursor can be hidden.
            SetLayeredWindowAttributes(_shield, 0, 1, LWA_ALPHA);
        }

        // The class name must stay valid while the class is registered (process lifetime).
        _ = classNamePtr;
    }

    [UnmanagedCallersOnly]
    private static nint ShieldProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_SETCURSOR:
                SetCursor(0);
                return 1;
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }
}