#region
using System.Reflection;
using System.Text;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Custom;
using Chaos.Client.Controls.World.Popups.Battleworld;
using Chaos.Client.Definitions;
using Chaos.Client.Systems.TestHook;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests.Battleworld;

//the typing tests focus the shared static text box, so they must not run beside other focus tests
[NotInParallel]
public class BattleworldSettingRowTests
{
    static BattleworldSettingRowTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static BattleworldList<T> List<T>(params T[] items) => new() { Items = items };

    private static (UIPanel Group, BattleworldSettingRow Row) Bind(BattleworldSetting setting)
    {
        var group = new UIPanel();
        var row = new BattleworldSettingRow(group, 16, 0, (_, _) => { });
        row.Bind(setting, true, false);
        return (group, row);
    }

    private static List<UIElement> VisibleControls(UIPanel group)
        => group.Children.Where(c => c.Visible).ToList();

    private static void AssertNoOverlap(IEnumerable<UIElement> controls)
    {
        var rects = controls.Select(c => (Left: c.X, Right: c.X + c.Width, Top: c.Y, Bottom: c.Y + c.Height)).ToList();

        for (var i = 0; i < rects.Count; i++)
        for (var j = i + 1; j < rects.Count; j++)
        {
            var a = rects[i];
            var b = rects[j];
            var overlap = (a.Left < b.Right) && (b.Left < a.Right) && (a.Top < b.Bottom) && (b.Top < a.Bottom);
            overlap.Should().BeFalse($"controls {i} and {j} of the row must not cover each other");
        }
    }

    private static void AssertInsideWindow(IEnumerable<UIElement> controls)
    {
        foreach (var control in controls)
        {
            control.X.Should().BeGreaterThanOrEqualTo(16);
            (control.X + control.Width).Should().BeLessThanOrEqualTo(584, "the row sits inside the 600-wide window's margins");
        }
    }

    [Test]
    public async Task Choice_with_a_truncated_allowed_list_shows_the_box_without_covering_the_steppers()
    {
        var setting = new BattleworldSetting
        {
            Key = "mode",
            Label = "Mode",
            Kind = BattleworldSettingKind.Choice,
            CurrentValue = "Teams",
            AllowedValues = new BattleworldList<string> { Items = ["Free for all", "Teams"], Omitted = 3 }
        };

        var (group, row) = Bind(setting);
        var controls = VisibleControls(group);

        //typing the allowed value is the only way to choose one the list cut off
        controls.OfType<CustomTextBox>().Should().ContainSingle();
        controls.OfType<CustomButton>().Where(b => b.Caption is "Apply").Should().ContainSingle();
        controls.OfType<CustomButton>().Where(b => b.Caption is "<" or ">").Should().BeEmpty("the steppers give way to the box");
        AssertNoOverlap(controls);
        AssertInsideWindow(controls);
        row.BoundSetting.Should().BeSameAs(setting);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Choice_with_a_complete_allowed_list_shows_the_steppers()
    {
        var setting = new BattleworldSetting
        {
            Key = "mode",
            Label = "Mode",
            Kind = BattleworldSettingKind.Choice,
            CurrentValue = "Teams",
            AllowedValues = List("Free for all", "Teams", "Last team standing")
        };

        var (group, _) = Bind(setting);
        var controls = VisibleControls(group);

        controls.OfType<CustomTextBox>().Should().BeEmpty();
        controls.OfType<CustomButton>().Where(b => b.Caption is "<" or ">").Should().HaveCount(2);
        AssertNoOverlap(controls);
        AssertInsideWindow(controls);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Boolean_setting_reads_on_and_off()
    {
        var onSetting = new BattleworldSetting { Key = "ff", Label = "Friendly fire", Kind = BattleworldSettingKind.Boolean, CurrentValue = "true", AllowedValues = List<string>() };
        var (onGroup, _) = Bind(onSetting);
        onGroup.Children.OfType<CustomButton>().Where(b => b.Visible).Select(b => b.Caption).Should().Contain("On");
        AssertInsideWindow(VisibleControls(onGroup));

        var offSetting = new BattleworldSetting { Key = "ff", Label = "Friendly fire", Kind = BattleworldSettingKind.Boolean, CurrentValue = "false", AllowedValues = List<string>() };
        var (offGroup, _) = Bind(offSetting);
        offGroup.Children.OfType<CustomButton>().Where(b => b.Visible).Select(b => b.Caption).Should().Contain("Off");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Text_setting_shows_its_box_and_apply_inside_the_window()
    {
        var setting = new BattleworldSetting { Key = "motto", Label = "Room motto", Kind = BattleworldSettingKind.Text, CurrentValue = "Have fun", AllowedValues = List<string>() };

        var (group, row) = Bind(setting);
        var controls = VisibleControls(group);

        controls.OfType<CustomTextBox>().Should().ContainSingle();
        controls.OfType<CustomButton>().Where(b => b.Caption is "Apply").Should().ContainSingle();
        AssertNoOverlap(controls);
        AssertInsideWindow(controls);
        row.IsVisible.Should().BeTrue();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Typing_in_a_setting_box_survives_refreshes_and_apply_sends_it()
    {
        var sent = new List<(string Key, string Value)>();
        var group = new UIPanel();
        var row = new BattleworldSettingRow(group, 16, 0, (key, value) => sent.Add((key, value)));
        var setting = new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3", AllowedValues = List<string>() };
        var state = new BattleworldLobbyState();

        row.Bind(setting, true, false);
        row.ShowDraft(state, setting);

        var box = group.Children.OfType<CustomTextBox>().Single();
        var hides = 0;
        box.VisibilityChanged += visible =>
        {
            if (!visible)
                hides++;
        };

        //click the box and type
        row.ClearBox();
        box.IsFocused = true;
        box.OnTextInput(new TextInputEvent { Character = '7' });
        box.Text.Should().Be("7");

        //snapshots keep arriving while the viewer types
        for (var i = 0; i < 3; i++)
        {
            row.Bind(setting, true, false);
            row.ShowDraft(state, setting);
        }

        box.IsFocused.Should().BeTrue("a refresh must not hide and reshow the focused box");
        hides.Should().Be(0, "the box was never hidden during the refreshes");
        box.Text.Should().Be("7");

        //clicking Apply takes focus from the box before the click lands; the typed text must survive that too
        box.IsFocused = false;
        row.Bind(setting, true, false);
        row.ShowDraft(state, setting);
        box.Text.Should().Be("7", "the draft typed before the blur is still in the box");

        var apply = group.Children.OfType<CustomButton>().Single(b => (b.Caption == "Apply") && b.Visible);
        apply.OnClick(new ClickEvent { Button = MouseButton.Left });

        sent.Should().ContainSingle().Which.Should().Be(("rounds", "7"));

        //sent and refused, or changed again by someone else: the box follows the server, not the old text
        state.SetSettingDraft(setting, setting.CurrentValue);
        row.Bind(setting, true, false);
        row.ShowDraft(state, setting);
        box.Text.Should().Be("3");

        await Task.CompletedTask;
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_refused_setting_shows_the_servers_value_again(bool enter)
    {
        //the window's own wiring: sending goes through the state and refreshes the row before it returns
        var state = new BattleworldLobbyState();
        var setting = new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3", AllowedValues = List<string>() };
        state.ApplySnapshot(new BattleworldSnapshot
        {
            Sequence = 1,
            Activity = new BattleworldActivity { Type = BattleworldActivityType.Room },
            MyRoom = new BattleworldRoom { Id = Guid.NewGuid(), Code = "ABC123", IsHost = true, Settings = List(setting) }
        }, "You", 1000);
        var group = new UIPanel();
        BattleworldSettingRow row = null!;
        BattleworldActionArgs? sent = null;

        void Refresh()
        {
            if (row.BoxIsFocused)
                state.SetSettingDraft(setting, row.BoxText);
            row.Bind(setting, state.CanChangeSettings, state.IsPending(BattleworldActionType.ChangeSetting));
            row.ShowDraft(state, setting);
        }

        row = new BattleworldSettingRow(group, 16, 0, (key, value) =>
        {
            state.TryChangeSetting(key, value, 1000, out var args).Should().BeTrue();
            sent = args;
            Refresh();
        });
        Refresh();
        var box = group.Children.OfType<CustomTextBox>().Single();
        row.ClearBox();
        box.IsFocused = true;
        box.OnTextInput(new TextInputEvent { Character = '7' });
        Refresh();

        var dispatcher = new InputDispatcher();

        if (enter)
            dispatcher.SetExplicitFocus(box);
        else
            box.IsFocused = false;

        row.TryApplyBox().Should().BeTrue();
        dispatcher.ExplicitFocus.Should().BeNull("a box that was let go must not keep taking the keys");
        sent!.Text.Should().Be("7");
        state.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = sent.Sequence, Text = "Refused." });
        Refresh();
        box.Text.Should().Be("3");
        box.IsFocused.Should().BeFalse();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Enter_in_a_setting_box_applies_it()
    {
        var sent = new List<(string Key, string Value)>();
        var group = new UIPanel();
        var row = new BattleworldSettingRow(group, 16, 0, (key, value) => sent.Add((key, value)));
        var setting = new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3", AllowedValues = List<string>() };

        row.Bind(setting, true, false);
        var box = group.Children.OfType<CustomTextBox>().Single();
        row.ClearBox();
        box.IsFocused = true;
        box.OnTextInput(new TextInputEvent { Character = '9' });

        row.TryApplyBox().Should().BeTrue();
        sent.Should().ContainSingle().Which.Should().Be(("rounds", "9"));

        //a guest (or a pending change) has no editable box to apply with Enter
        sent.Clear();
        row.Bind(setting, false, false);
        row.TryApplyBox().Should().BeFalse();
        row.Bind(setting, true, true);
        row.TryApplyBox().Should().BeFalse();
        sent.Should().BeEmpty();

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_page_sized_group_over_the_settings_lets_clicks_reach_them()
    {
        //the room page's real stacking: settings in one page-sized group, the bottom buttons in another on top of it
        var page = new UIPanel { Width = 600, Height = 440 };
        var under = new CustomButton("Copy code", 96) { X = 452, Y = 0 };
        page.AddChild(under);
        var lower = BattleworldLobbyControl.OverlayGroup();
        page.AddChild(lower);
        var row = new BattleworldSettingRow(lower, 16, 200, (_, _) => { });
        row.Bind(new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3", AllowedValues = List<string>() }, true, false);
        var actions = BattleworldLobbyControl.OverlayGroup();
        lower.AddChild(actions);
        var leave = new CustomButton("Leave", 84) { X = 460, Y = 300 };
        actions.AddChild(leave);

        //click areas are worked out while drawing; nothing is drawn here
        var clip = typeof(UIElement).GetMethod("UpdateClipRect", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Clip(UIElement element)
        {
            clip.Invoke(element, null);
            if (element is UIPanel panel)
                foreach (var child in panel.Children)
                    Clip(child);
        }
        Clip(page);

        var box = lower.Children.OfType<CustomTextBox>().Single();
        var apply = lower.Children.OfType<CustomButton>().Single(b => b.Visible);

        foreach (var control in new UIElement[] { under, box, apply, leave })
            InputDispatcher.HitTest(page, control.ScreenBounds.Center.X, control.ScreenBounds.Center.Y).Should().Be(control);

        UiNode.From(page).Children.SelectMany(c => c.Children.Prepend(c)).Should().NotContain(n => n.ClickBlocked);

        //an ordinary panel in the same place is what blocked them, and the test driver reports it
        actions.IsPassThrough = false;
        UiNode.From(page).Children.Single(c => c.Type == nameof(UIPanel)).Children
              .Single(c => c.Kind == UiNodeKind.TextBox).ClickBlocked.Should().BeTrue();

        //list rows are clickable too
        var listRow = new BattleworldRow(300, 2) { X = 16, Y = 40 };
        lower.AddChild(listRow);
        Clip(page);
        bool RowBlocked() => UiNode.From(page).Children.Single(c => c.Type == nameof(UIPanel)).Children
                                   .Single(c => c.Type == nameof(BattleworldRow)).ClickBlocked;
        lower.EnsureChildOrder();
        actions.ZIndex = 1;
        lower.ChildOrderDirty = true;
        RowBlocked().Should().BeTrue();
        actions.IsPassThrough = true;
        RowBlocked().Should().BeFalse();

        await Task.CompletedTask;
    }
}
