using System.Reflection;
using System.Text;
using Chaos.Client.Controls.World;
using Chaos.DarkAges.Definitions;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.Rendering;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

[NotInParallel]
public class ZoneArrowTests
{
    static ZoneArrowTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const int CentreX = 32, CentreY = 32;

    private static float Deg(float degrees) => degrees * MathF.PI / 180f;

    //places the player so the centre lies at the given screen angle (0 = right, clockwise), about `distance` tiles away
    private static (float X, float Y) PlayerForScreenAngle(float degrees, float distance = 10f)
    {
        var a = MathF.Cos(Deg(degrees)) / 28f;
        var b = MathF.Sin(Deg(degrees)) / 14f;
        var dx = (a + b) / 2;
        var dy = (b - a) / 2;
        var scale = distance / MathF.Sqrt((dx * dx) + (dy * dy));
        return (CentreX - (dx * scale), CentreY - (dy * scale));
    }

    private static void UpdateAt(ZoneArrow arrow, float smoothX, float smoothY, float deltaSeconds = 0.016f, int radius = 20, int? nextRadius = 10)
        => arrow.Update(smoothX, smoothY, (int)MathF.Round(smoothX), (int)MathF.Round(smoothY), CentreX, CentreY, radius, nextRadius, deltaSeconds);

    [Test]
    public void ScreenDirectionUsesTheCameraTileMath()
    {
        Camera.HalfTileWidth.Should().Be(28);
        Camera.HalfTileHeight.Should().Be(14);
        ZoneArrow.ScreenDirection(1, 0).Should().Be((28f, 14f), "one tile east is down-right on screen");
        ZoneArrow.ScreenDirection(0, 1).Should().Be((-28f, 14f), "one tile south is down-left on screen");
        ZoneArrow.ScreenDirection(1, 1).Should().Be((0f, 28f), "one tile diagonally down is straight down on screen");
        ZoneArrow.ScreenDirection(1, -1).Should().Be((56f, 0f), "one tile diagonally up-right is straight right on screen");
    }

    //the eight main directions from the player to the centre, with their exact screen angles
    [Test]
    [Arguments(10, 0)]
    [Arguments(0, 10)]
    [Arguments(-10, 0)]
    [Arguments(0, -10)]
    [Arguments(10, 10)]
    [Arguments(10, -10)]
    [Arguments(-10, 10)]
    [Arguments(-10, -10)]
    public void EightMainDirectionsPointExactlyAtTheCentre(int dx, int dy)
    {
        var arrow = new ZoneArrow();
        UpdateAt(arrow, CentreX - dx, CentreY - dy);

        arrow.HasAngle.Should().BeTrue();
        arrow.AtCentre.Should().BeFalse();
        arrow.AngleRadians.Should().BeApproximately(MathF.Atan2((dx + dy) * 14f, (dx - dy) * 28f), 1e-6f,
            $"tile offset ({dx},{dy}) to the centre");
        //and the centre really lies that way on screen: the centre's screen offset points along the arrow
        var (sx, sy) = ZoneArrow.ScreenDirection(dx, dy);
        (MathF.Cos(arrow.AngleRadians) * sx + MathF.Sin(arrow.AngleRadians) * sy)
            .Should().BeApproximately(MathF.Sqrt((sx * sx) + (sy * sy)), 1e-3f, "the arrow is parallel to the centre's screen offset");
    }

    [Test]
    public void DirectionIndexQuantizesToPreDrawnFrames()
    {
        var east = new ZoneArrow();
        UpdateAt(east, CentreX - 10, CentreY);
        east.AngleRadians.Should().BeApproximately(MathF.Atan2(14f, 28f), 1e-6f, "tile offset (10,0)");
        east.DirectionIndex.Should().Be(2, "26.565 degrees is frame 2 of 32");

        var down = new ZoneArrow();
        UpdateAt(down, CentreX - 10, CentreY - 10);
        down.AngleRadians.Should().BeApproximately(MathF.PI / 2, 1e-6f, "tile offset (10,10) is straight down on screen");
        down.DirectionIndex.Should().Be(8, "straight down is frame 8 of 32");

        var west = new ZoneArrow();
        UpdateAt(west, CentreX + 10, CentreY);
        west.DirectionIndex.Should().Be(18, "-153.435 degrees is frame 18 of 32");

        var up = new ZoneArrow();
        UpdateAt(up, CentreX + 10, CentreY + 10);
        up.DirectionIndex.Should().Be(24, "straight up is frame 24 of 32");
    }

    [Test]
    public void FirstShowTakesTheRightAngleWithoutSpinningIn()
    {
        var arrow = new ZoneArrow();
        var (px, py) = PlayerForScreenAngle(123f);
        UpdateAt(arrow, px, py, deltaSeconds: 0.016f);

        arrow.AngleRadians.Should().BeApproximately(Deg(123f), 1e-4f, "the first frame already points at the centre");

        var still = new ZoneArrow();
        UpdateAt(still, px, py, deltaSeconds: 0);
        still.AngleRadians.Should().BeApproximately(Deg(123f), 1e-4f, "even a zero-length first frame snaps");
    }

    [Test]
    public void TurnsTheShorterWayAcrossTheWrap()
    {
        var arrow = new ZoneArrow();
        var (startX, startY) = PlayerForScreenAngle(170f);
        UpdateAt(arrow, startX, startY);
        arrow.AngleRadians.Should().BeApproximately(Deg(170f), 1e-3f);

        var (targetX, targetY) = PlayerForScreenAngle(-170f);
        for (var i = 0; i < 60; i++)
        {
            UpdateAt(arrow, targetX, targetY);
            MathF.Abs(arrow.AngleRadians).Should().BeGreaterThan(Deg(160f),
                "the turn crosses the 180/-180 wrap and never swings the long way round through 0");
        }

        arrow.AngleRadians.Should().BeApproximately(Deg(-170f), 0.01f);
    }

    [Test]
    public void TurnIsSmoothSettledByAboutPoint15SecondsAndLongFramesDoNotOvershoot()
    {
        var arrow = new ZoneArrow();
        var (eastX, eastY) = PlayerForScreenAngle(0f);
        UpdateAt(arrow, eastX, eastY);
        var (downX, downY) = PlayerForScreenAngle(90f);

        UpdateAt(arrow, downX, downY, deltaSeconds: ZoneArrow.TURN_TIME_CONSTANT_SECONDS);
        arrow.AngleRadians.Should().BeGreaterThan(Deg(20f), "one time constant turns most of the way");
        arrow.AngleRadians.Should().BeLessThan(Deg(80f), "but it is still visibly turning, not snapped");

        for (var i = 0; i < 6; i++)
            UpdateAt(arrow, downX, downY, deltaSeconds: 0.0167f);
        arrow.AngleRadians.Should().BeGreaterThan(Deg(84f), "after about 0.15 s the turn is essentially landed (over 93% of it)");

        for (var i = 0; i < 3; i++)
            UpdateAt(arrow, downX, downY, deltaSeconds: 0.0167f);
        arrow.AngleRadians.Should().BeGreaterThan(Deg(88f), "and it keeps settling without overshoot");

        var longFrame = new ZoneArrow();
        UpdateAt(longFrame, eastX, eastY);
        UpdateAt(longFrame, downX, downY, deltaSeconds: 30f);
        longFrame.AngleRadians.Should().BeApproximately(Deg(90f), 0.001f, "a long frame lands on the target");
        longFrame.AngleRadians.Should().BeLessThanOrEqualTo(Deg(90f) + 0.001f, "and never overshoots it");

        var backwards = new ZoneArrow();
        UpdateAt(backwards, downX, downY);
        UpdateAt(backwards, eastX, eastY, deltaSeconds: 30f);
        backwards.AngleRadians.Should().BeApproximately(0f, 0.001f);
    }

    [Test]
    public void MarkTakesOverNearTheCentreAndLeavesOnlyBeyondTheHysteresisEdge()
    {
        var arrow = new ZoneArrow();
        void At(float distance) => UpdateAt(arrow, CentreX - distance, CentreY);

        At(10f);
        arrow.AtCentre.Should().BeFalse();
        At(2f);
        arrow.AtCentre.Should().BeFalse("2 tiles is outside the enter distance");
        At(1.5f);
        arrow.AtCentre.Should().BeTrue("1.5 tiles is the enter edge");
        At(2f);
        arrow.AtCentre.Should().BeTrue("still the mark inside the hysteresis band: no flicker");
        At(2.5f);
        arrow.AtCentre.Should().BeTrue("2.5 tiles is the leave edge, still the mark");
        At(2.6f);
        arrow.AtCentre.Should().BeFalse("beyond 2.5 tiles the arrow returns");
    }

    [Test]
    public void AngleStaysExactWhileTheMarkHidesIt()
    {
        var arrow = new ZoneArrow();
        UpdateAt(arrow, CentreX - 1f, CentreY);
        arrow.AtCentre.Should().BeTrue();

        UpdateAt(arrow, CentreX + 1f, CentreY);
        arrow.AtCentre.Should().BeTrue();

        UpdateAt(arrow, CentreX + 10f, CentreY);
        arrow.AtCentre.Should().BeFalse();
        arrow.AngleRadians.Should().BeApproximately(ZoneArrow.ScreenAngle(-10f, 0f), 1e-6f,
            "leaving the mark on the other side shows that side's angle at once, with no spin");
    }

    [Test]
    public void ExactCentreIsTheMarkAndSafe()
    {
        var arrow = new ZoneArrow();
        UpdateAt(arrow, CentreX, CentreY);
        arrow.AtCentre.Should().BeTrue("at the centre there is no direction to point");
        arrow.Danger.Should().Be(ZoneArrowDanger.Safe);
    }

    [Test]
    public void DangerColourAtTheExactBorderTilesWithAndWithoutANextBorder()
    {
        //radius 20, next 10, centre (32,32): border tiles are safe (dx*dx + dy*dy <= r*r)
        ZoneArrow.Classify(52, 32, CentreX, CentreY, 20, 10).Should().Be(ZoneArrowDanger.NextBorder,
            "exactly on the current border is inside now, but outside the next border");
        ZoneArrow.Classify(42, 32, CentreX, CentreY, 20, 10).Should().Be(ZoneArrowDanger.Safe,
            "exactly on the next border is still safe for the shrink");
        ZoneArrow.Classify(53, 32, CentreX, CentreY, 20, 10).Should().Be(ZoneArrowDanger.Outside,
            "one tile past the current border is outside");
        ZoneArrow.Classify(52, 32, CentreX, CentreY, 20, null).Should().Be(ZoneArrowDanger.Safe,
            "with no announced next border the current border tile is simply safe");
        ZoneArrow.Classify(53, 32, CentreX, CentreY, 20, null).Should().Be(ZoneArrowDanger.Outside);

        //a diagonal exact border: 7-24-25
        ZoneArrow.Classify(39, 56, CentreX, CentreY, 25, null).Should().Be(ZoneArrowDanger.Safe, "49 + 576 = 625 = 25*25");
        ZoneArrow.Classify(39, 56, CentreX, CentreY, 25, 24).Should().Be(ZoneArrowDanger.NextBorder);
        ZoneArrow.Classify(39, 57, CentreX, CentreY, 25, null).Should().Be(ZoneArrowDanger.Outside, "49 + 625 > 625");

        //the live state reports the same colour for the player's own tile
        var arrow = new ZoneArrow();
        arrow.Update(12f, 32f, 52, 32, CentreX, CentreY, 20, 10, 0.016f);
        arrow.Danger.Should().Be(ZoneArrowDanger.NextBorder);
        arrow.Update(12f, 32f, 53, 32, CentreX, CentreY, 20, 10, 0.016f);
        arrow.Danger.Should().Be(ZoneArrowDanger.Outside);
        arrow.Update(12f, 32f, 42, 32, CentreX, CentreY, 20, 10, 0.016f);
        arrow.Danger.Should().Be(ZoneArrowDanger.Safe);
    }

    [Test]
    public void ArrowPixelsAndMarkPixelsAreDrawnInGoldStyleWithDarkOutline()
    {
        //angle 0 points right: shaft centre and head centre are filled, the head's edge is outline, corners are empty
        ZoneRenderer.ArrowPixelAt(3, 15, 0).Should().Be(ZoneRenderer.ArrowInk.Fill, "the tail shaft");
        ZoneRenderer.ArrowPixelAt(25, 15, 0).Should().Be(ZoneRenderer.ArrowInk.Fill, "the head");
        ZoneRenderer.ArrowPixelAt(20, 8, 0).Should().Be(ZoneRenderer.ArrowInk.Outline, "just outside the head's edge");
        ZoneRenderer.ArrowPixelAt(0, 0, 0).Should().Be(ZoneRenderer.ArrowInk.Transparent, "no background box");
        ZoneRenderer.ArrowPixelAt(15, 25, MathF.PI / 2).Should().Be(ZoneRenderer.ArrowInk.Fill, "the same head pointing down");

        ZoneRenderer.MarkPixelAt(15, 15).Should().Be(ZoneRenderer.ArrowInk.Outline, "the centre dot");
        ZoneRenderer.MarkPixelAt(15, 9).Should().Be(ZoneRenderer.ArrowInk.Fill, "the filled ring");
        ZoneRenderer.MarkPixelAt(15, 5).Should().Be(ZoneRenderer.ArrowInk.Outline, "the ring's dark rim");
        ZoneRenderer.MarkPixelAt(0, 0).Should().Be(ZoneRenderer.ArrowInk.Transparent, "no background box");

        ZoneRenderer.ARROW_SAFE.Should().NotBe(ZoneRenderer.ARROW_NEXT_BORDER);
        ZoneRenderer.ARROW_NEXT_BORDER.Should().NotBe(ZoneRenderer.ARROW_OUTSIDE);
        ZoneRenderer.ARROW_OUTLINE.R.Should().BeLessThan(ZoneRenderer.ARROW_SAFE.R, "the outline stays dark under every fill");
    }

    [Test]
    public void BoundsSitAtTheTopCentreOfBothHudViewsWithoutTouchingChatOrScoreboard()
    {
        var small = new Rectangle(0, 0, 640, 310);
        var large = new Rectangle(0, 0, 640, 402);
        var roomy = new Rectangle(8, 6, 1024, 624);
        foreach (var viewport in new[] { small, large, roomy })
        {
            var bounds = ZoneArrow.BoundsFor(viewport);
            bounds.Width.Should().Be(ZoneArrow.SIZE_PIXELS);
            bounds.Height.Should().Be(ZoneArrow.SIZE_PIXELS);
            bounds.Y.Should().Be(viewport.Y + ZoneArrow.TOP_MARGIN_PIXELS, "a few pixels below the view's top edge");
            (bounds.X + (bounds.Width / 2) == viewport.X + (viewport.Width / 2))
                .Should().BeTrue("horizontally centred in the world view at every size");

            //the chat and system lines at the top left: 288 px wide from x = viewport + 6
            var chatLines = new Rectangle(viewport.X + 6, viewport.Y, 288, 36);
            bounds.Intersects(chatLines).Should().BeFalse("at 640x480 the arrow touches no chat or system line");

            foreach (var expanded in new[] { false, true })
            {
                var board = Scoreboard(viewport, expanded);
                bounds.Intersects(board.Bounds).Should().BeFalse(
                    expanded ? "the open scoreboard clears the arrow" : "the compact scoreboard clears the arrow");
            }
        }
    }

    private static BattleworldScoreboardControl Scoreboard(Rectangle viewport, bool expanded)
    {
        var rows = new BattleworldScoreRow[64];
        for (var i = 0; i < rows.Length; i++)
            rows[i] = new BattleworldScoreRow { Name = $"P{i:00}", State = BattleworldScoreState.Alive, NumberLabel = "Kills", Number = 1 };
        var board = new BattleworldScoreboard
        {
            GameName = "Battle Royale",
            Headline = "Zone shrinking",
            SecondsLeft = 125,
            PlayersLeft = 9,
            Rows = new BattleworldList<BattleworldScoreRow> { Items = rows }
        };
        var control = new BattleworldScoreboardControl(viewport);
        control.Show(board, "P06");
        if (expanded) control.ToggleExpanded();
        return control;
    }

    [Test]
    public void ArrowIsDisplayOnlyWithNoHitTestSurface()
    {
        //it is drawn by the zone renderer, not a control: the input dispatcher only hit-tests controls,
        //so a click at the arrow still reaches the world and walks
        typeof(Chaos.Client.Controls.Components.UIElement).IsAssignableFrom(typeof(ZoneArrow)).Should().BeFalse();
        typeof(Chaos.Client.Controls.Components.UIElement).IsAssignableFrom(typeof(ZoneRenderer)).Should().BeFalse();

        foreach (var type in new[] { typeof(ZoneArrow), typeof(ZoneRenderer) })
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            method.Name.Should().NotContainAny(["HitTest", "OnMouse", "OnClick", "ContainsPoint"],
                $"{type.Name} must not offer a hit test for the arrow");
    }

    [Test]
    public void ResetForgetsTheAngleSoTheNextZoneSnaps()
    {
        var arrow = new ZoneArrow();
        var (px, py) = PlayerForScreenAngle(170f);
        UpdateAt(arrow, px, py);
        arrow.HasAngle.Should().BeTrue();

        arrow.Reset();
        arrow.HasAngle.Should().BeFalse();
        arrow.AtCentre.Should().BeFalse();
        arrow.Danger.Should().Be(ZoneArrowDanger.Safe);

        var (qx, qy) = PlayerForScreenAngle(-170f);
        UpdateAt(arrow, qx, qy);
        arrow.AngleRadians.Should().BeApproximately(Deg(-170f), 1e-3f, "no spin across the wrap after a reset");
    }

    [Test]
    public void RendererShowsTheArrowWithReducedEffectsAndTheWalkingSlideAimsIt()
    {
        using var renderer = new ZoneRenderer();
        var frame = new GameTime(TimeSpan.Zero, TimeSpan.FromMilliseconds(16));
        renderer.State.SetMap(64, 64);
        renderer.State.Set(CentreX, CentreY, 20, 10, 60000);
        renderer.ReducedEffects = true;

        //standing at (20,20) sliding one screen-tile east: the smooth position is (20.5, 19.5) in tiles
        renderer.SetPlayerPosition(20, 20, new Vector2(28, 0));
        renderer.Update(frame);

        renderer.DrawCurtain.Should().BeFalse("reduced effects still hide the curtain");
        renderer.IsActive.Should().BeTrue("but the zone itself is still on");
        renderer.Arrow.HasAngle.Should().BeTrue("and the arrow still shows: it is game information, not atmosphere");
        renderer.Arrow.AngleRadians.Should().BeApproximately(ZoneArrow.ScreenAngle(11.5f, 12.5f), 1e-6f,
            "the walk slide aims the arrow between tiles, through the camera's tile math");
        renderer.Arrow.Danger.Should().Be(ZoneArrowDanger.NextBorder, "(20,20) is outside the next border's disk");

        renderer.Clear();
        renderer.IsActive.Should().BeFalse();
        renderer.Arrow.HasAngle.Should().BeFalse("clearing the zone clears the arrow");
        renderer.Arrow.AtCentre.Should().BeFalse();

        //a fresh zone after the clear starts at the right angle again
        renderer.State.Set(CentreX, CentreY, 20, null, 0);
        renderer.SetPlayerPosition(22, CentreY, Vector2.Zero);
        renderer.Update(frame);
        renderer.Arrow.HasAngle.Should().BeTrue();
        renderer.Arrow.AngleRadians.Should().BeApproximately(ZoneArrow.ScreenAngle(10f, 0f), 1e-6f);
        renderer.Arrow.Danger.Should().Be(ZoneArrowDanger.Safe, "(22,32) is 10 tiles from the centre, well inside radius 20 with no next border announced");

        //a map change clears the state under the arrow; the next update forgets the angle
        renderer.State.SetMap(32, 32);
        renderer.Update(frame);
        renderer.Arrow.HasAngle.Should().BeFalse();
    }

    [Test]
    public void ArrowClearsOnEveryZoneEndAndTheTestHookZoneShowsIt()
    {
        using var effects = new AmbientEffects();
        var screen = new Chaos.Client.Screens.WorldScreen();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Chaos.Client.Screens.WorldScreen).GetField("AmbientEffects", flags)!.SetValue(screen, effects);
        typeof(Chaos.Client.Screens.WorldScreen).GetField("CurrentMapId", flags)!.SetValue(screen, (short)7);
        effects.Zone.State.SetMap(64, 64);
        var frame = new GameTime(TimeSpan.Zero, TimeSpan.FromMilliseconds(16));

        void ShowArrow()
        {
            //the test hook's `zone` command lands here (ChaosGameTestHost.ApplyZone calls SetZone)
            screen.SetZone(CentreX, CentreY, 20, 10, 60000);
            effects.Zone.SetPlayerPosition(22, CentreY, Vector2.Zero);
            effects.Zone.Update(frame);
            effects.Zone.Arrow.HasAngle.Should().BeTrue("the hook's zone shows the arrow, ready to photograph");
        }

        void AssertCleared(string because)
        {
            effects.Zone.IsActive.Should().BeFalse(because);
            effects.Zone.Arrow.HasAngle.Should().BeFalse(because);
            effects.Zone.Arrow.AtCentre.Should().BeFalse(because);
        }

        //match end: the inactive ZoneDisplay packet
        ShowArrow();
        var onZoneDisplay = typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleZoneDisplay", flags)!;
        onZoneDisplay.Invoke(screen, [new ZoneDisplayArgs { MapId = 7 }]);
        AssertCleared("an inactive zone packet clears the arrow");

        //explicit clear (the test hook's `zone off`, and screen disposal paths)
        ShowArrow();
        screen.ClearZone();
        AssertCleared("ClearZone clears the arrow");

        //map change: the new map's size discards the old zone
        ShowArrow();
        effects.Zone.State.SetMap(64, 64);
        effects.Zone.Update(frame);
        AssertCleared("a map change clears the arrow");

        //disconnect and login arrival, through the real state-change handler
        typeof(Chaos.Client.Screens.WorldScreen).GetField("RedirectInProgress", flags)!.SetValue(screen, true);
        var onStateChanged = typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleStateChanged", flags)!;
        foreach (var destination in new[] { ConnectionState.Disconnected, ConnectionState.Login })
        {
            ShowArrow();
            onStateChanged.Invoke(screen, [ConnectionState.World, destination]);
            AssertCleared($"{destination} clears the arrow");
        }
    }

    [Test]
    public void IdleAndTurningUpdatesAllocateNothing()
    {
        var frame = new GameTime(TimeSpan.Zero, TimeSpan.FromMilliseconds(16));

        using var idle = new ZoneRenderer();
        idle.Update(frame);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) idle.Update(frame);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "no zone, no player: nothing is updated or allocated");

        var arrow = new ZoneArrow();
        UpdateAt(arrow, 10f, 32f);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            arrow.Update(8f + (i % 17), 8f + (i % 13), 8 + (i % 17), 8 + (i % 13), CentreX, CentreY, 20, 10, 0.016f);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "turning updates allocate nothing");

        using var active = new ZoneRenderer();
        active.State.SetMap(64, 64);
        active.State.Set(CentreX, CentreY, 20, 10, 60000);
        active.SetPlayerPosition(22, CentreY, Vector2.Zero);
        active.Update(frame);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            active.SetPlayerPosition(8 + (i % 17), 8 + (i % 13), Vector2.Zero);
            active.Update(frame);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "the renderer's per-frame arrow feed allocates nothing");
    }
}
