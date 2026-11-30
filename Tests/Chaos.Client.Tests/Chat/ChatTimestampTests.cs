using System.Reflection;
using Chaos.Client.Chat;
using Chaos.Client.Controls.World.Hud.Panel;
using Chaos.Client.Data;
using Chaos.Client.Rendering;
using Chaos.Client.Systems;
using Chaos.Client.ViewModel;
using DALib.Drawing;
using FluentAssertions;
using Microsoft.Xna.Framework;
using SkiaSharp;
using ChatModel = Chaos.Client.ViewModel.Chat;

namespace Chaos.Client.Tests;

[NotInParallel]
public sealed class ChatTimestampTests
{
    [Before(Class)]
    public static void SetUpPalette()
    {
        var palette = new Palette(Enumerable.Repeat(SKColors.White, 256));

        typeof(LegendPalette).GetField("Palette", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, palette);
    }

    private static int Width(int chars) => TextRenderer.MeasureCharWidth('a') * chars;

    [Test]
    public void AddMessage_stamps_the_local_arrival_time()
    {
        var chat = new ChatModel();
        var before = DateTime.Now;
        chat.AddMessage("Bob: hi", Color.White);
        var after = DateTime.Now;

        var stamp = chat.GetMessages().Single().ReceivedAt;
        stamp.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
        stamp.Kind.Should().Be(DateTimeKind.Local);
    }

    [Test]
    public void TryReplaceMessage_keeps_the_original_arrival_time()
    {
        var chat = new ChatModel();
        chat.AddMessage("Haneul: hello", Color.White, lineId: 7);
        var stamp = chat.FindMessage(7)!.Value.ReceivedAt;

        chat.TryReplaceMessage(7, "[Kor] Haneul: hi", [], "Haneul: hello").Should().BeTrue();

        chat.FindMessage(7)!.Value.ReceivedAt.Should().Be(stamp);
    }

    [Test]
    public void Format_is_12_hour_with_am_pm()
    {
        ChatTimestamp.Format(new DateTime(2026, 11, 29, 14, 5, 59)).Should().Be("2:05 PM");
        ChatTimestamp.Format(new DateTime(2026, 11, 29, 0, 7, 0)).Should().Be("12:07 AM");
        ChatTimestamp.Format(new DateTime(2026, 11, 29, 12, 0, 0)).Should().Be("12:00 PM");
        ChatTimestamp.Format(new DateTime(2026, 11, 29, 18, 49, 0)).Should().Be("6:49 PM");
    }

    [Test]
    public void Hover_shows_the_time_and_any_original_text()
    {
        var time = new DateTime(2026, 11, 29, 9, 30, 0);

        ChatTimestamp.HoverFor(time, null).Should().Be("9:30 AM");
        ChatTimestamp.HoverFor(time, string.Empty).Should().Be("9:30 AM");
        ChatTimestamp.HoverFor(time, "안녕하세요").Should().Be("9:30 AM - 안녕하세요");
        ChatTimestamp.HoverFor(default, "original").Should().Be("original");
        ChatTimestamp.HoverFor(default, null).Should().BeNull();
    }

    [Test]
    public void Prefix_rides_the_first_row_and_is_not_part_of_the_text()
    {
        var rows = ChatPanel.WrapRows("aaaa bbbb cccc", Color.Yellow, 1, null, Width(20), "[14:05] ");

        rows.Should().HaveCount(2);
        rows[0].Prefix.Should().Be("[14:05] ");
        rows[0].Text.Should().Be("aaaa bbbb");
        rows[1].Prefix.Should().BeNull();
        rows[1].Text.Should().Be("cccc");
        rows.Should().OnlyContain(r => r.Indent == TextRenderer.MeasureWidth("[14:05] "));
    }

    [Test]
    public void Wrap_width_shrinks_by_the_prefix_width()
    {
        //"aaaa bbbb cccc" fits a 14-char row on its own, but not beside an 8-char prefix
        ChatPanel.WrapRows("aaaa bbbb cccc", Color.Yellow, 1, null, Width(14))
                 .Select(r => r.Text)
                 .Should()
                 .Equal("aaaa bbbb cccc");

        ChatPanel.WrapRows("aaaa bbbb cccc", Color.Yellow, 1, null, Width(14), "[14:05] ")
                 .Select(r => r.Text)
                 .Should()
                 .Equal("aaaa", "bbbb", "cccc");
    }

    [Test]
    public void No_prefix_rows_have_no_indent()
    {
        ChatPanel.WrapRows("aaaa", Color.Yellow, 1, null, Width(14))
                 .Should()
                 .OnlyContain(r => (r.Prefix == null) && (r.Indent == 0));
    }
}
