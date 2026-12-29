namespace InputBridge.Core.Input;

/// <summary>
/// Decides which keys other applications may see while capture is effective. Used by the keyboard
/// and mouse hooks on the input thread only; no locks, no allocations after construction.
/// </summary>
public sealed class KeyBlocker
{
    private static readonly InputKey Tab = new(0x09);

    private readonly bool[] _blockedDown = new bool[InputKey.CodeSpace];
    private bool _leftAlt;
    private bool _rightAlt;

    /// <summary>
    /// Alt+Tab belongs to Windows: the Tab press is neither blocked nor sent to the controller.
    /// </summary>
    public bool IsWindowSwitch(InputKey key) => key == Tab && (_leftAlt || _rightAlt);

    /// <summary>
    /// Call once for every key event. Returns true when the event must be blocked.
    /// A key-up is blocked only if its key-down was blocked, so other applications never see a stuck key.
    /// </summary>
    public bool ShouldBlock(InputKey key, bool isDown, bool isUp, bool blocking)
    {
        if (key == InputKey.LeftAlt)
        {
            _leftAlt = isDown || (_leftAlt && !isUp);
        }
        else if (key == InputKey.RightAlt)
        {
            _rightAlt = isDown || (_rightAlt && !isUp);
        }

        if (isDown)
        {
            var block = blocking && !AlwaysPasses(key) && !IsWindowSwitch(key);
            _blockedDown[key.Code] = block;
            return block;
        }

        if (isUp)
        {
            var block = _blockedDown[key.Code];
            _blockedDown[key.Code] = false;
            return block;
        }

        return false;
    }

    public void Reset()
    {
        Array.Clear(_blockedDown);
        _leftAlt = false;
        _rightAlt = false;
    }

    /// <summary>Windows keys, and Alt because Windows must see it before the Tab of Alt+Tab.</summary>
    private static bool AlwaysPasses(InputKey key) =>
        key.Code is 0x5B or 0x5C || key == InputKey.LeftAlt || key == InputKey.RightAlt;
}
