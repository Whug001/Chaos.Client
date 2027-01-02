using System.Reflection;
using Chaos.Client.Controls.Components;
using Chaos.Client.Data;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using DALib.Drawing;
using FluentAssertions;
using SkiaSharp;

namespace Chaos.Client.Tests;

public class RichUILabelKeywordTests
{
    //what the server sends for an ability: its description, then the requirements it adds (AbilityDescriptionComposer)
    private const string SEVER =
        "{=aCleaves the enemy before you. Guardian stays up while you swing.\n\n"
        + "{=vGold Required:{=u 250,000\n\n"
        + "{=bItem Requirements:{=u Veltain Guardian's Talon (3)\n\n"
        + "{=qLearning Location:{=u Guardian Hall";

    //a colour code is only recognised once the palette is loaded
    [Before(Class)]
    public static void SetUpPalette()
        => typeof(LegendPalette).GetField("Palette", BindingFlags.NonPublic | BindingFlags.Static)!
                                .SetValue(null, new Palette(Enumerable.Repeat(SKColors.White, 256)));

    private sealed class TestLabel : RichUILabel
    {
        //normally refreshed by drawing, which a test cannot do
        public void Place() => UpdateClipRect();
    }

    private static List<int> LinesWithKeyword(string? keywordsEndAt)
    {
        var label = new TestLabel
        {
            Width = 400,
            Height = 200,
            VerticalAlignment = VerticalAlignment.Top,
            KeywordsEndAt = keywordsEndAt,
            Keywords = ["Guardian"],
            Text = SEVER
        };

        label.Place();

        return Enumerable.Range(0, label.ContentHeight / TextRenderer.CHAR_HEIGHT)
                         .Where(
                             line => Enumerable.Range(0, label.Width)
                                               .Any(x => label.KeywordAt(x, line * TextRenderer.CHAR_HEIGHT + 6) is not null))
                         .ToList();
    }

    //Salgruen's report, 2027-01-02: the page for Sever 4 explained "Guardian", the Warlord's ability, inside the name of an
    //item it costs, "Veltain Guardian's Talon"
    [Test]
    public void Keywords_are_not_looked_for_from_the_end_marker_on()
        => LinesWithKeyword("{=vGold Required:").Should().Equal(0);

    [Test]
    public void Without_an_end_marker_the_whole_text_is_searched()
        => LinesWithKeyword(null).Should().Equal(0, 4, 6);
}
