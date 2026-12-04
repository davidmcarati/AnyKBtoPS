using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;

namespace InputBridge.UnitTests;

public class VirtualControllerSessionTests
{
    private static readonly ControllerState Busy = ControllerState.Neutral with
    {
        Buttons = ControllerButtons.Cross | ControllerButtons.R1,
        DPad = DPadDirection.East,
        LeftStick = StickPosition.Create(0.5f, 0.5f),
        RightStick = StickPosition.Create(-1f, 0f),
        LeftTrigger = 0.3f,
        RightTrigger = 1f,
    };

    [Fact]
    public void Connect_immediately_reports_neutral()
    {
        var fake = new FakeVirtualController();
        using var session = new VirtualControllerSession(fake);

        session.Connect();

        Assert.Equal(["connect", "submit"], fake.Calls);
        Assert.True(fake.Reports.Single().IsNeutral);
    }

    [Fact]
    public void Submit_while_disconnected_is_ignored()
    {
        var fake = new FakeVirtualController();
        using var session = new VirtualControllerSession(fake);

        Assert.False(session.Submit(Busy));
        Assert.Empty(fake.Reports);
    }

    [Fact]
    public void Submit_masks_to_capabilities()
    {
        var fake = new FakeVirtualController(ControllerCapabilities.AnalogTriggers);
        using var session = new VirtualControllerSession(fake);
        session.Connect();

        session.Submit(ControllerState.Neutral with { Buttons = ControllerButtons.Cross | ControllerButtons.TouchpadClick });

        Assert.Equal(ControllerButtons.Cross, fake.Reports[^1].Buttons);
        Assert.Equal(ControllerButtons.Cross, session.LastSubmitted.Buttons);
    }

    [Fact]
    public void Neutralize_releases_everything()
    {
        var fake = new FakeVirtualController();
        using var session = new VirtualControllerSession(fake);
        session.Connect();
        session.Submit(Busy);

        Assert.True(session.Neutralize());

        Assert.True(fake.Reports[^1].IsNeutral);
        Assert.True(session.LastSubmitted.IsNeutral);
    }

    [Fact]
    public void Disconnect_sends_neutral_before_unplugging()
    {
        var fake = new FakeVirtualController();
        using var session = new VirtualControllerSession(fake);
        session.Connect();
        session.Submit(Busy);
        fake.Calls.Clear();

        session.Disconnect();

        Assert.Equal(["submit", "disconnect"], fake.Calls);
        Assert.True(fake.Reports[^1].IsNeutral);
    }

    [Fact]
    public void Dispose_sends_neutral_unplugs_and_disposes()
    {
        var fake = new FakeVirtualController();
        var session = new VirtualControllerSession(fake);
        session.Connect();
        session.Submit(Busy);
        fake.Calls.Clear();

        session.Dispose();

        Assert.Equal(["submit", "disconnect", "dispose"], fake.Calls);
        Assert.True(fake.Reports[^1].IsNeutral);
    }

    [Fact]
    public void Dispose_still_unplugs_when_driver_fails()
    {
        var fake = new FakeVirtualController();
        var session = new VirtualControllerSession(fake);
        session.Connect();
        fake.FailOnSubmit = true;

        var exception = Record.Exception(session.Dispose);

        Assert.Null(exception);
        Assert.False(fake.IsConnected);
        Assert.True(fake.Disposed);
    }

    [Fact]
    public void Dispose_is_idempotent()
    {
        var fake = new FakeVirtualController();
        var session = new VirtualControllerSession(fake);
        session.Connect();

        session.Dispose();
        session.Dispose();

        Assert.Single(fake.Calls, c => c == "dispose");
    }

    [Fact]
    public void Use_after_dispose_throws()
    {
        var session = new VirtualControllerSession(new FakeVirtualController());
        session.Dispose();

        Assert.Throws<ObjectDisposedException>(session.Connect);
        Assert.Throws<ObjectDisposedException>(() => session.Submit(Busy));
    }

    [Fact]
    public void Repeated_connect_cycles_always_start_neutral()
    {
        var fake = new FakeVirtualController();
        using var session = new VirtualControllerSession(fake);

        for (var i = 0; i < 100; i++)
        {
            session.Connect();
            Assert.True(fake.Reports[^1].IsNeutral);
            session.Submit(Busy);
            session.Disconnect();
            Assert.True(fake.Reports[^1].IsNeutral);
        }
    }
}
