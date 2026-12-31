#region
using System.Text;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Custom;
using Chaos.Client.Controls.World.Popups.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests.Battleworld;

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
}
