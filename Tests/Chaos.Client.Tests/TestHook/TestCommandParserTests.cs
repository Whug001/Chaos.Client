#if DEBUG
using Chaos.Client.Rendering;
using Chaos.Client.Systems.TestHook;
using FluentAssertions;

namespace Chaos.Client.Tests.TestHook;

public class TestCommandParserTests
{
    [Test]
    public void Zone_ParsesTilesOptionalPreviewAndSeconds()
    {
        TestCommandParser.TryParse("zone 32 31 20", out var command, out _).Should().BeTrue();
        command.Should().Be(new ZoneCommand(32, 31, 20, null, 60000));
        TestCommandParser.TryParse("zone -2 31 20 10", out command, out _).Should().BeTrue();
        command.Should().Be(new ZoneCommand(-2, 31, 20, 10, 60000));
        TestCommandParser.TryParse("zone 32 31 20 0 5.5", out command, out _).Should().BeTrue();
        command.Should().Be(new ZoneCommand(32, 31, 20, 0, 5500));
        TestCommandParser.TryParse(" ZONE OFF ", out command, out _).Should().BeTrue();
        command.Should().Be(new ZoneOffCommand());
    }

    [Test]
    public void Zone_WithoutTime_DoesNotBlinkAtTheUrgentRate()
    {
        TestCommandParser.TryParse("zone 32 31 20 10", out var parsed, out _).Should().BeTrue();
        var zone = (ZoneCommand)parsed!;
        zone.MillisecondsUntilShrink.Should().BeGreaterThan(ZoneRenderer.PREVIEW_URGENT_MILLISECONDS);

        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(zone.CenterX, zone.CenterY, zone.Radius, zone.NextRadius, zone.MillisecondsUntilShrink);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_BLINK_HZ);

        //an explicit zero still means expiring now, and blinks urgent
        TestCommandParser.TryParse("zone 32 31 20 10 0", out parsed, out _).Should().BeTrue();
        ((ZoneCommand)parsed!).MillisecondsUntilShrink.Should().Be(0);
    }

    [Test]
    [Arguments("zone")]
    [Arguments("zone 1 2")]
    [Arguments("zone 1 2 -1")]
    [Arguments("zone 1 2 10 10")]
    [Arguments("zone 1 2 10 12")]
    [Arguments("zone 1 2 10 -1")]
    [Arguments("zone 1 2 10 5 -1")]
    [Arguments("zone 1 2 10 5 NaN")]
    [Arguments("zone 1 2 10 5 Infinity")]
    [Arguments("zone 1 2 10 5 1e100")]
    [Arguments("zone off extra")]
    [Arguments("zone 1 2 10 5 10 extra")]
    public void Zone_RejectsInvalidArguments(string line)
    {
        TestCommandParser.TryParse(line, out var command, out var error).Should().BeFalse();
        command.Should().BeNull();
        error.Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public void Scoreboard_ParsesShowAndOff()
    {
        TestCommandParser.TryParse("scoreboard", out var command, out _).Should().BeTrue();
        command.Should().Be(new ScoreboardCommand());
        TestCommandParser.TryParse(" SCOREBOARD OFF ", out command, out _).Should().BeTrue();
        command.Should().Be(new ScoreboardOffCommand());
        TestCommandParser.TryParse("scoreboard on", out command, out var error).Should().BeFalse();
        command.Should().BeNull();
        error.Should().Contain("usage: scoreboard");
    }

    [Test]
    public void Found_ParsesKindAndSlotAndRefusesTheRest()
    {
        TestCommandParser.TryParse("found skill 2", out var command, out _).Should().BeTrue();
        command.Should().Be(new FoundCommand(Chaos.DarkAges.Definitions.BattleworldFoundKind.Skill, 2));
        TestCommandParser.TryParse("found spell 1", out command, out _).Should().BeTrue();
        command.Should().Be(new FoundCommand(Chaos.DarkAges.Definitions.BattleworldFoundKind.Spell, 1));
        TestCommandParser.TryParse("found item 3", out command, out _).Should().BeTrue();
        command.Should().Be(new FoundCommand(Chaos.DarkAges.Definitions.BattleworldFoundKind.Item, 3));

        foreach (var bad in new[] { "found", "found skill", "found gold 1", "found skill 0", "found skill 256", "found skill x" })
            TestCommandParser.TryParse(bad, out _, out _).Should().BeFalse(bad);
    }

    [Test]
    public void Key_DefaultsToTapForOneFrame()
    {
        TestCommandParser.TryParse("key Up", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new KeyCommand("Up", KeyAction.Tap, 1));
    }

    [Test]
    public void Key_ParsesActionAndFrames()
    {
        TestCommandParser.TryParse("key Space down 30", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new KeyCommand("Space", KeyAction.Down, 30));
    }

    [Test]
    public void Click_ParsesRightButton()
    {
        TestCommandParser.TryParse("click 10 20 right", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new ClickCommand(10, 20, true));
    }

    [Test]
    [Arguments("click 640 10")]
    [Arguments("click -1 10")]
    [Arguments("move 10 480")]
    [Arguments("drag 0 0 700 0")]
    public void Coordinates_OutsideGameSpace_AreRejected(string line)
    {
        TestCommandParser.TryParse(line, out var cmd, out var error).Should().BeFalse();
        cmd.Should().BeNull();
        error.Should().Contain("outside 640x480");
    }

    [Test]
    public void Drag_ParsesFourCoordinates()
    {
        TestCommandParser.TryParse("drag 1 2 3 4", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new DragCommand(1, 2, 3, 4));
    }

    [Test]
    public void Type_KeepsSpacesInText()
    {
        TestCommandParser.TryParse("type hello there", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new TypeCommand("hello there"));
    }

    [Test]
    public void Screenshot_RequiresAbsolutePath()
    {
        TestCommandParser.TryParse("screenshot shot.png", out _, out var error).Should().BeFalse();
        error.Should().Contain("absolute");
        TestCommandParser.TryParse(@"screenshot C:\run\shot.png", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new ScreenshotCommand(@"C:\run\shot.png"));
    }

    [Test]
    [Arguments("panels")]
    [Arguments("state")]
    [Arguments("state kart.")]
    [Arguments("state kart.track")]
    [Arguments("ping")]
    [Arguments("  PING  ")]
    public void NoArgCommands_Parse(string line)
        => TestCommandParser.TryParse(line, out _, out _).Should().BeTrue();

    [Test]
    public void WaitFrames_RequiresPositiveCount()
    {
        TestCommandParser.TryParse("wait-frames 0", out _, out _).Should().BeFalse();
        TestCommandParser.TryParse("wait-frames 5", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new WaitFramesCommand(5));
    }

    [Test]
    [Arguments("")]
    [Arguments("fly 1 2")]
    [Arguments("click 1")]
    [Arguments("key")]
    [Arguments("key Up sideways")]
    [Arguments("state a b")]
    public void BadLines_ReturnError(string line)
    {
        TestCommandParser.TryParse(line, out var cmd, out var error).Should().BeFalse();
        cmd.Should().BeNull();
        error.Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public void State_WithoutFilter_HasNullFilter()
    {
        TestCommandParser.TryParse("state", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new StateCommand(null));
    }

    [Test]
    public void State_WithFilter_KeepsPrefix()
    {
        TestCommandParser.TryParse("state kart.", out var cmd, out _).Should().BeTrue();
        cmd.Should().Be(new StateCommand("kart."));
        TestCommandParser.TryParse("state kart.track", out cmd, out _).Should().BeTrue();
        cmd.Should().Be(new StateCommand("kart.track"));
    }
}
#endif
