using InputBridge.Core.Input;

namespace InputBridge.UnitTests;

public class KeyBlockerTests
{
    private static readonly InputKey Tab = KeyNames.Parse("Tab");
    private static readonly InputKey W = KeyNames.Parse("W");

    private readonly KeyBlocker _blocker = new();

    private bool Down(InputKey key, bool blocking = true) => _blocker.ShouldBlock(key, true, false, blocking);

    private bool Up(InputKey key, bool blocking = true) => _blocker.ShouldBlock(key, false, true, blocking);

    [Theory]
    [InlineData("LeftAlt")]
    [InlineData("RightAlt")]
    public void Alt_tab_reaches_windows_while_capture_blocks_keys(string altName)
    {
        var alt = KeyNames.Parse(altName);
        Assert.False(Down(alt));
        Assert.True(_blocker.IsWindowSwitch(Tab));
        Assert.False(Down(Tab));
        Assert.False(Up(Tab));
        Assert.False(Up(alt));
    }

    [Fact]
    public void Tab_alone_stays_a_game_key()
    {
        Assert.False(_blocker.IsWindowSwitch(Tab));
        Assert.True(Down(Tab));
        Assert.True(Up(Tab));

        Down(InputKey.LeftAlt);
        Up(InputKey.LeftAlt);
        Assert.False(_blocker.IsWindowSwitch(Tab));
        Assert.True(Down(Tab));
    }

    [Fact]
    public void Other_keys_stay_blocked_while_alt_is_held()
    {
        Down(InputKey.LeftAlt);
        Assert.True(Down(W));
        Assert.True(Down(KeyNames.Parse("F4")));
    }

    [Fact]
    public void Key_up_follows_the_decision_of_its_key_down()
    {
        Assert.True(Down(W));
        Assert.True(Up(W, blocking: false)); // focus left the game while the key was held

        Assert.False(Down(W, blocking: false));
        Assert.False(Up(W)); // and the other way round
    }

    [Fact]
    public void Reset_forgets_held_alt()
    {
        Down(InputKey.LeftAlt);
        _blocker.Reset();
        Assert.False(_blocker.IsWindowSwitch(Tab));
    }
}
