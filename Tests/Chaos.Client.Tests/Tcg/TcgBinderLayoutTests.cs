using Chaos.Client.Controls.Custom;
using Chaos.Client.Controls.World.Popups.Tcg;
using Chaos.Client.Rendering;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class TcgBinderLayoutTests
{
    private static bool Overlaps(Rectangle left, Rectangle right)
        => (left.Left < right.Right) && (right.Left < left.Right) && (left.Top < right.Bottom) && (right.Top < left.Bottom);

    [Test]
    public void Tab_names_match_the_tabs_in_order()
    {
        Enum.GetValues<TcgBinderTab>().Should().HaveCount(TcgBinderControl.TabNames.Length);
        TcgBinderControl.TabNames.Should()
                        .Equal("All", "Fire", "Water", "Wind", "Earth", "Light", "Dark", "Neutral", "Decks", "Ranked", "Mats");
        Enum.GetValues<TcgBinderTab>()
            .Select(tab => tab.ToString())
            .Should()
            .Equal(TcgBinderControl.TabNames.Select(name => name == "Mats" ? "Playmats" : name));
    }

    [Test]
    public void Tab_row_owned_only_and_dust_do_not_overlap_or_leave_the_panel()
    {
        var contentEdge = TcgBinderControl.CONTENT_EDGE;

        contentEdge.Should().Be(600);

        for (var i = 0; i < TcgBinderControl.TabNames.Length; i++)
        {
            var name = TcgBinderControl.TabNames[i];
            var left = TcgBinderControl.TabLeft(i);
            var right = left + TcgBinderControl.TabWidth(name);

            TextRenderer.MeasureWidth(name).Should().BeLessThanOrEqualTo(TcgBinderControl.TabWidth(name) - TcgBinderControl.TAB_PADDING, name);
            right.Should().BeLessThanOrEqualTo(TcgBinderControl.TabLeft(i + 1), name);

            if (i > 0)
                left.Should().BeGreaterThan(TcgBinderControl.TabLeft(i - 1), name);
        }

        var lastTab = TcgBinderControl.TabNames.Length - 1;
        var lastRight = TcgBinderControl.TabLeft(lastTab) + TcgBinderControl.TabWidth(TcgBinderControl.TabNames[lastTab]);
        var ownedOnly = new Rectangle(TcgBinderControl.OwnedOnlyLeft, TcgBinderControl.TAB_TOP + 2, TcgBinderControl.OWNED_ONLY_WIDTH, CustomCheckBox.CHECKBOX_SIZE);
        var dust = new Rectangle(TcgBinderControl.DUST_LEFT, TcgBinderControl.TITLE_TOP, TcgBinderControl.DUST_WIDTH, TextRenderer.CHAR_HEIGHT);
        var tabRow = new Rectangle(TcgBinderControl.TabLeft(0), TcgBinderControl.TAB_TOP, lastRight - TcgBinderControl.TabLeft(0), CustomButton.HEIGHT);

        lastRight.Should().BeLessThanOrEqualTo(ownedOnly.Left);
        ownedOnly.Right.Should().BeLessThanOrEqualTo(contentEdge);
        ownedOnly.Right.Should().BeLessThanOrEqualTo(TcgBinderControl.PANEL_WIDTH);
        dust.Right.Should().BeLessThanOrEqualTo(contentEdge);
        dust.Right.Should().BeLessThanOrEqualTo(TcgBinderControl.PANEL_WIDTH);
        Overlaps(ownedOnly, tabRow).Should().BeFalse();
        Overlaps(dust, tabRow).Should().BeFalse();
        Overlaps(dust, ownedOnly).Should().BeFalse();

        //the dust stands beside the centred title, clear of its text
        var titleRight = (TcgBinderControl.PANEL_WIDTH + TextRenderer.MeasureWidth("Card Binder")) / 2;
        dust.Left.Should().BeGreaterThanOrEqualTo(titleRight);
    }

    [Test]
    public void Dust_label_fits_the_largest_count_and_stays_clear_of_the_title_tabs_and_owned_only()
    {
        //UILabel pads its text by 1 px on each side, so the text gets DUST_WIDTH - 2
        TextRenderer.MeasureWidth("Dust: 9,999,999").Should().BeLessThanOrEqualTo(TcgBinderControl.DUST_WIDTH - 2);

        TcgBinderControl.DUST_LEFT.Should().Be(506);
        TcgBinderControl.DUST_WIDTH.Should().Be(94);

        var dust = new Rectangle(TcgBinderControl.DUST_LEFT, TcgBinderControl.TITLE_TOP, TcgBinderControl.DUST_WIDTH, TextRenderer.CHAR_HEIGHT);
        var lastTab = TcgBinderControl.TabNames.Length - 1;
        var lastRight = TcgBinderControl.TabLeft(lastTab) + TcgBinderControl.TabWidth(TcgBinderControl.TabNames[lastTab]);
        var ownedOnly = new Rectangle(TcgBinderControl.OwnedOnlyLeft, TcgBinderControl.TAB_TOP + 2, TcgBinderControl.OWNED_ONLY_WIDTH, CustomCheckBox.CHECKBOX_SIZE);
        var tabRow = new Rectangle(TcgBinderControl.TabLeft(0), TcgBinderControl.TAB_TOP, lastRight - TcgBinderControl.TabLeft(0), CustomButton.HEIGHT);

        dust.Right.Should().Be(TcgBinderControl.CONTENT_EDGE);
        Overlaps(dust, tabRow).Should().BeFalse();
        Overlaps(dust, ownedOnly).Should().BeFalse();

        //the dust stands beside the centred title, clear of its text
        var titleRight = (TcgBinderControl.PANEL_WIDTH + TextRenderer.MeasureWidth("Card Binder")) / 2;
        dust.Left.Should().BeGreaterThanOrEqualTo(titleRight);
    }

    [Test]
    public void Colour_filter_cycles_through_all_eight_and_back()
    {
        TcgBinderControl.ColorFilters.Should()
                                      .Equal(null, TcgElement.Fire, TcgElement.Water, TcgElement.Wind, TcgElement.Earth, TcgElement.Light, TcgElement.Dark, TcgElement.Neutral);

        var visited = new List<TcgElement?>();
        var current = (TcgElement?)null;

        for (var i = 0; i < 8; i++)
        {
            current = TcgBinderControl.NextColorFilter(current);
            visited.Add(current);
        }

        visited.Should().Equal(TcgElement.Fire, TcgElement.Water, TcgElement.Wind, TcgElement.Earth, TcgElement.Light, TcgElement.Dark, TcgElement.Neutral, null);
        visited.Count(value => value == TcgElement.Light).Should().Be(1);
        visited.Count(value => value == TcgElement.Dark).Should().Be(1);
    }

    [Test]
    public void Deck_builder_tabs_include_light_and_dark_and_fit_the_panel()
    {
        TcgDeckBuilderControl.TabNames.Should().Equal("All", "Fire", "Water", "Wind", "Earth", "Light", "Dark", "Neutral");

        for (var i = 0; i < TcgDeckBuilderControl.TabNames.Length; i++)
        {
            var name = TcgDeckBuilderControl.TabNames[i];
            var left = TcgDeckBuilderControl.TabLeft(i);
            var right = left + TcgBinderControl.TabWidth(name);

            right.Should().BeLessThanOrEqualTo(TcgDeckBuilderControl.TabLeft(i + 1), name);
        }

        var last = TcgDeckBuilderControl.TabNames.Length - 1;
        var lastRight = TcgDeckBuilderControl.TabLeft(last) + TcgBinderControl.TabWidth(TcgDeckBuilderControl.TabNames[last]);

        lastRight.Should().BeLessThanOrEqualTo(TcgBinderControl.CONTENT_EDGE);
    }
}
