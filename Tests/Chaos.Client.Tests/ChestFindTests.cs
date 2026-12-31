using Chaos.Client.Controls.World;
using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.Client.Definitions;
using Chaos.DarkAges.Definitions;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

/// <summary>The flight of a chest's skills and spells into their bars: pure timing and path, then the overlay that hides and shows the slots.</summary>
public sealed class ChestFindTests
{
    private const float Frame = 1f / 60f;
    private static readonly ChestFlyPoint Chest = new(300, 120);
    private static readonly ChestFlyPoint SlotPoint = new(120, 360);
    private static readonly ChestFlyPoint TabPoint = new(585, 350);

    private static ChestFindFlight Flight(int index = 0)
    {
        var flight = new ChestFindFlight();
        flight.Reset(BattleworldFoundKind.Skill, 2, Chest, index);
        return flight;
    }

    private static float RunUntilLanded(ChestFindFlight flight, ChestFlyPoint target, float step = Frame)
    {
        for (var time = step; time < 5; time += step)
            if (flight.Advance(step, target, true))
                return time;

        throw new InvalidOperationException("the icon never landed");
    }

    #region Flight
    [Test]
    public void Flight_StartsAtTheChest_LandsOnTheSlotAtNormalSize_ThenFlashesAndEnds()
    {
        var flight = Flight();
        flight.Position.Should().Be(Chest);

        var landed = RunUntilLanded(flight, SlotPoint);

        landed.Should().BeInRange(1.04f, 1.1f, "pop, hang and slide take about a second");
        flight.Position.Should().Be(SlotPoint);
        flight.Scale.Should().Be(1f);
        flight.Finished.Should().BeFalse("the flash ring follows the landing");

        for (var i = 0; i < 20; i++)
            flight.Advance(Frame, SlotPoint, true).Should().BeFalse("an icon lands once");
        flight.Finished.Should().BeTrue();
    }

    [Test]
    public void Flight_PopsUpAndGrows_ThenHangsAboveTheChest()
    {
        var flight = Flight();
        var peak = 0f;

        for (var time = 0f; time < ChestFindFlight.PopSeconds; time += Frame)
        {
            flight.Advance(Frame, SlotPoint, true);
            peak = Math.Max(peak, flight.Scale);
        }

        peak.Should().BeGreaterThan(ChestFindFlight.PeakScale, "the pop overshoots a little");
        flight.Advance(0.1f, SlotPoint, true);
        flight.Phase.Should().Be(ChestFlyPhase.Hanging);
        flight.Scale.Should().Be(ChestFindFlight.PeakScale);
        flight.Position.Y.Should().BeLessThan(Chest.Y);
        flight.GlowAlpha.Should().BeGreaterThan(0);
    }

    [Test]
    public void Flight_AcceleratesTowardsTheSlot_WithoutTurningBackOrJumping()
    {
        var flight = Flight();
        var previous = flight.Position;
        var steps = new List<float>();

        while (!flight.Advance(Frame, SlotPoint, true))
        {
            if (flight.Phase == ChestFlyPhase.Flying)
                steps.Add(flight.Position.DistanceTo(previous));

            flight.Position.DistanceTo(previous).Should().BeLessThan(40, "no frame may jump");
            previous = flight.Position;
        }

        steps[^1].Should().BeGreaterThan(steps[1] * 3, "it speeds up on the way");
    }

    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(6)]
    public void Flight_FindsOfOneChest_StartInOrderAndHangApart(int count)
    {
        var landings = new List<float>();
        var hangs = new List<float>();

        for (var i = 0; i < count; i++)
        {
            var flight = Flight(i);
            flight.FanOffsetX = ChestFindFlight.FanOffsetFor(i, count);
            hangs.Add(flight.HangEnd().X);
            landings.Add(RunUntilLanded(flight, SlotPoint));
        }

        landings.Should().BeInAscendingOrder();
        hangs.Average().Should().BeApproximately(Chest.X, 0.01f, "the fan is centred over the chest");

        for (var i = 1; i < count; i++)
        {
            (landings[i] - landings[i - 1]).Should().BeApproximately(ChestFindFlight.StaggerSeconds, 0.03f);
            (hangs[i] - hangs[i - 1]).Should().BeGreaterThan(32, "icons 32 pixels wide must not hide each other");
        }

        landings[^1].Should().BeLessThan(ChestFindFlight.HardCapSeconds - ChestFindFlight.FlashSeconds, "even six finds land before the time limit");
    }

    [Test]
    [Arguments(0.1f)]
    [Arguments(0.55f)]
    [Arguments(0.8f)]
    [Arguments(1f)]
    public void Flight_WhenTheTargetMoves_ItTurnsFromWhereItIs_AndArrivesOnTime(float changeAt)
    {
        var flight = Flight();
        var time = 0f;

        for (; time < changeAt; time += Frame)
            flight.Advance(Frame, SlotPoint, true);

        var before = flight.Position;
        flight.Advance(0.001f, TabPoint, true);
        flight.Position.DistanceTo(before).Should().BeLessThan(12, "a tab change must not make the icon jump");

        time += RunUntilLanded(flight, TabPoint);
        flight.Position.Should().Be(TabPoint);
        time.Should().BeLessThan(1.2f);
    }

    [Test]
    [Arguments(1f)]
    [Arguments(0.4f)]
    [Arguments(2f)]
    public void Flight_LongFrames_StillLandExactlyOnce(float step)
    {
        var flight = Flight();
        var landings = 0;

        for (var i = 0; (i < 10) && !flight.Finished; i++)
            if (flight.Advance(step, SlotPoint, true))
            {
                landings++;
                flight.Position.Should().Be(SlotPoint);
            }

        landings.Should().Be(1);
        flight.Finished.Should().BeTrue();
    }

    [Test]
    public void Flight_WithoutAnyTarget_EndsAtTheTimeLimit()
    {
        var flight = Flight();
        var time = 0f;

        while (!flight.Finished && (time < 10))
        {
            flight.Advance(Frame, default, false).Should().BeFalse();
            time += Frame;
        }

        time.Should().BeInRange(2.9f, 3.1f);
    }

    [Test]
    [Arguments(BattleworldFoundKind.Skill, (byte)1, HudTab.Skills)]
    [Arguments(BattleworldFoundKind.Skill, (byte)36, HudTab.Skills)]
    [Arguments(BattleworldFoundKind.Skill, (byte)37, HudTab.SkillsAlt)]
    [Arguments(BattleworldFoundKind.Spell, (byte)1, HudTab.Spells)]
    [Arguments(BattleworldFoundKind.Spell, (byte)72, HudTab.SpellsAlt)]
    [Arguments(BattleworldFoundKind.Spell, (byte)73, HudTab.Tools)]
    [Arguments(BattleworldFoundKind.Item, (byte)1, HudTab.Inventory)]
    [Arguments(BattleworldFoundKind.Item, (byte)59, HudTab.Inventory)]
    public void Targeting_KnowsThePageOfASlot(BattleworldFoundKind kind, byte slot, HudTab tab)
    {
        ChestFlyTargeting.PageTabFor(kind, slot).Should().Be(tab);
        ChestFlyTargeting.IsExactSlotVisible(kind, slot, tab).Should().BeTrue();
        ChestFlyTargeting.IsExactSlotVisible(kind, slot, HudTab.Chat).Should().BeFalse();
    }

    [Test]
    public void Targeting_KnowsTheTabButtonOfEveryKind()
        => Enum.GetValues<BattleworldFoundKind>().Select(ChestFlyTargeting.TabButtonIndex).Should().Equal(1, 2, 0);
    #endregion

    #region Overlay
    private sealed class Stage
    {
        public readonly ChestFindOverlayControl Overlay = new();
        public readonly Dictionary<(BattleworldFoundKind, byte), SkillSlot> Slots = [];
        public bool TabOpen = true, Occupied = true, Dead;
        public int Sounds;

        public Stage()
        {
            Overlay.TargetResolver = (kind, slot) => TabOpen
                ? new ChestFlyTarget(SlotPoint, 32, 32, Slot(slot, kind))
                : new ChestFlyTarget(TabPoint, 20, 20, null);
            Overlay.OccupiedProvider = (_, _) => Occupied;
            Overlay.CancelAllProvider = () => Dead;
            Overlay.LandedSound = () => Sounds++;
        }

        public SkillSlot Slot(byte slot, BattleworldFoundKind kind = BattleworldFoundKind.Skill)
            => Slots.TryGetValue((kind, slot), out var found) ? found : Slots[(kind, slot)] = new SkillSlot { Slot = slot, Width = 32, Height = 32 };

        public void Run(float seconds, float step = Frame)
        {
            for (var time = 0f; time < seconds; time += step)
                Overlay.Update(new GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(step)));
        }

        public void AssertNothingHidden(string because)
        {
            Slots.Values.Should().OnlyContain(slot => !slot.IconHidden, because);
            Overlay.ActiveCount.Should().Be(0, because);
            Overlay.Visible.Should().BeFalse(because);
        }
    }

    [Test]
    public void Overlay_HidesTheSlotUntilItsIconLands()
    {
        var stage = new Stage();
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        stage.Slot(2).IconHidden.Should().BeTrue("the icon must not already sit in the slot it is flying to");

        stage.Run(0.9f);
        stage.Slot(2).IconHidden.Should().BeTrue();
        stage.Sounds.Should().Be(0);

        stage.Run(0.25f);
        stage.Slot(2).IconHidden.Should().BeFalse();
        stage.Sounds.Should().Be(1);

        stage.Run(0.5f);
        stage.AssertNothingHidden("the flight is over");
    }

    [Test]
    public void Overlay_TabChangesDuringTheFlight_MoveTheHidingWithThem()
    {
        var stage = new Stage { TabOpen = false };
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        stage.Slots.Should().BeEmpty("a closed page has no slot to hide: the tab button is the target");

        stage.TabOpen = true;
        stage.Run(0.3f);
        stage.Slot(2).IconHidden.Should().BeTrue();

        stage.TabOpen = false;
        stage.Run(0.1f);
        stage.Slot(2).IconHidden.Should().BeFalse("a page that closed keeps nothing hidden");

        stage.Run(1.5f);
        stage.Sounds.Should().Be(1);
        stage.AssertNothingHidden("it landed on the tab button");
    }

    [Test]
    public void Overlay_EveryEarlyEnd_ShowsTheSlotsAtOnceWithoutASound()
    {
        var ends = new (string Name, Action<Stage> End)[]
        {
            ("the slot changed", s => { s.Overlay.CancelIf(BattleworldFoundKind.Skill, 2); s.Overlay.CancelIf(BattleworldFoundKind.Spell, 1); }),
            ("the books were cleared", s => { s.Overlay.CancelKind(BattleworldFoundKind.Skill); s.Overlay.CancelKind(BattleworldFoundKind.Spell); }),
            ("match end, map change, disconnect or redirect", s => s.Overlay.ClearAll()),
            ("the slots are empty", s => { s.Occupied = false; s.Run(Frame); }),
            ("the player died", s => { s.Dead = true; s.Run(Frame); }),
            ("the screen closed", s => s.Overlay.Dispose())
        };

        foreach (var when in new[] { 0f, 0.2f, 0.4f, 0.8f })
            foreach (var (name, end) in ends)
            {
                var stage = new Stage();
                stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
                stage.Overlay.Spawn(BattleworldFoundKind.Spell, 1, Chest);
                stage.Run(when);
                end(stage);
                stage.AssertNothingHidden($"{name} after {when} s");
                stage.Sounds.Should().Be(0, name);
            }
    }

    [Test]
    public void Overlay_CancellingOneFind_LeavesTheOtherFlying()
    {
        var stage = new Stage();
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        stage.Overlay.Spawn(BattleworldFoundKind.Spell, 2, Chest);
        stage.Run(0.2f);

        stage.Overlay.CancelIf(BattleworldFoundKind.Skill, 2);

        stage.Overlay.HasFlight(BattleworldFoundKind.Skill, 2).Should().BeFalse();
        stage.Overlay.HasFlight(BattleworldFoundKind.Spell, 2).Should().BeTrue();
        stage.Overlay.Visible.Should().BeTrue();
        stage.Slot(2, BattleworldFoundKind.Spell).IconHidden.Should().BeTrue();
    }

    [Test]
    public void Overlay_AGrowingStack_StaysVisibleWhileAnotherOneFliesIn()
    {
        var stage = new Stage();
        stage.Overlay.KeepsIconProvider = (_, _) => true;
        stage.Overlay.Spawn(BattleworldFoundKind.Item, 4, Chest);

        for (var i = 0; i < 60; i++)
        {
            stage.Run(Frame);
            stage.Slot(4, BattleworldFoundKind.Item).IconHidden.Should().BeFalse("the player already had this stack");
        }

        stage.Run(1);
        stage.Sounds.Should().Be(1);
        stage.AssertNothingHidden("it landed");
    }

    [Test]
    public void Overlay_ABagSlotThatOnlyGrows_KeepsBothFlights_AndAnEmptiedOneEndsThem()
    {
        var stage = new Stage();
        stage.Overlay.Spawn(BattleworldFoundKind.Item, 4, Chest);
        stage.Overlay.KeepsIconProvider = (_, _) => true;
        stage.Overlay.CancelIfReplaced(BattleworldFoundKind.Item, 4);
        stage.Overlay.Spawn(BattleworldFoundKind.Item, 4, Chest);
        stage.Overlay.ActiveCount.Should().Be(2, "two flasks of one chest both fly");

        stage.Occupied = false;
        stage.Overlay.CancelIfReplaced(BattleworldFoundKind.Item, 5);
        stage.Overlay.ActiveCount.Should().Be(2, "another slot changed");
        stage.Overlay.CancelIfReplaced(BattleworldFoundKind.Item, 4);
        stage.AssertNothingHidden("the slot is empty");
    }

    [Test]
    [Arguments(0)]
    [Arguments(2)]
    public void Overlay_FindsOfOneChest_AreOneGroup_EvenWhenAFrameFallsBetweenThem(int framesBetween)
    {
        var stage = new Stage();
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        stage.Run(framesBetween * Frame);
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 3, new ChestFlyPoint(Chest.X + 3, Chest.Y));

        stage.Run(1.12f - (framesBetween * Frame));
        stage.Slot(2).IconHidden.Should().BeFalse("the first find has landed");
        stage.Slot(3).IconHidden.Should().BeTrue("the second one follows it");
        stage.Run(0.4f);
        stage.Sounds.Should().Be(2);
    }

    [Test]
    public void Overlay_ASecondChest_DoesNotWaitForTheFirst()
    {
        var stage = new Stage();
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        stage.Run(0.5f);
        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 3, new ChestFlyPoint(100, 100));
        stage.Run(1.1f);

        stage.Sounds.Should().Be(2);
    }

    [Test]
    public void Overlay_MoreFindsThanItHolds_NeverLeaveASlotHidden()
    {
        var stage = new Stage();

        for (byte slot = 1; slot <= 30; slot++)
            stage.Overlay.Spawn(BattleworldFoundKind.Skill, slot, Chest);

        stage.Run(3.1f);
        stage.AssertNothingHidden("nothing outlasts the three second limit");
    }

    [Test]
    public void Overlay_TakesNoInput_AndAHiddenSlotStillWorks()
    {
        var stage = new Stage();
        stage.Overlay.IsHitTestVisible.Should().BeFalse();
        stage.Overlay.IsPassThrough.Should().BeTrue();

        stage.Overlay.Spawn(BattleworldFoundKind.Skill, 2, Chest);
        var slot = stage.Slot(2);
        slot.IconHidden.Should().BeTrue();
        slot.Visible.Should().BeTrue("only the drawing waits");
        slot.IsHitTestVisible.Should().BeTrue();
        slot.Enabled.Should().BeTrue();
    }

    [Test]
    public void Overlay_IdleAndFlyingUpdates_AllocateNothing()
    {
        var overlay = new ChestFindOverlayControl
        {
            TargetResolver = static (_, _) => new ChestFlyTarget(SlotPoint, 32, 32, null),
            OccupiedProvider = static (_, _) => true
        };
        var frame = new GameTime(TimeSpan.Zero, TimeSpan.FromMilliseconds(1));
        overlay.Update(frame);
        overlay.Spawn(BattleworldFoundKind.Skill, 1, Chest);
        overlay.Spawn(BattleworldFoundKind.Spell, 1, Chest);
        overlay.Update(frame);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            overlay.Update(frame);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "flying");

        overlay.ClearAll();
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            overlay.Update(frame);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0, "idle");
    }
    #endregion
}
