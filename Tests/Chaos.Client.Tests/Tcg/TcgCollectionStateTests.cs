using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;

namespace Chaos.Client.Tests;

public sealed class TcgCollectionStateTests
{
    private static TcgCatalogCardView Card(string key, TcgElement element, int generic, string? name = null, TcgRarity rarity = TcgRarity.Common)
        => new(
            key,
            name ?? key,
            element,
            rarity,
            TcgCardType.Creature,
            (byte)generic,
            0,
            0,
            0,
            0,
            0,
            0,
            1,
            1,
            TcgKeyword.None,
            string.Empty,
            TcgArtKind.None,
            0,
            TcgTargetKind.None);

    private static TcgCollectionDisplayArgs Snapshot(
        IEnumerable<TcgCatalogCardView> cards,
        IEnumerable<TcgOwnedView>? owned = null,
        int dust = 0,
        IEnumerable<TcgDeckView>? decks = null)
        => new()
        {
            Kind = TcgCollectionDisplayKind.Snapshot,
            Cards = [..cards],
            Owned = [..owned ?? []],
            Dust = dust,
            Decks = [..decks ?? []]
        };

    private static TcgCollectionState State(params TcgCatalogCardView[] cards)
    {
        var state = new TcgCollectionState();
        state.Apply(Snapshot(cards));

        return state;
    }

    [Test]
    public void Cards_sort_by_element_then_cost_then_name()
    {
        var state = State(
            Card("n1", TcgElement.Neutral, 1),
            Card("e1", TcgElement.Earth, 1),
            Card("f3", TcgElement.Fire, 3),
            Card("fb", TcgElement.Fire, 1, "Bravo"),
            Card("fa", TcgElement.Fire, 1, "alpha"),
            Card("w1", TcgElement.Water, 1),
            Card("i1", TcgElement.Wind, 1));

        state.Cards.Select(card => card.Key).Should().Equal("fa", "fb", "f3", "w1", "i1", "e1", "n1");
    }

    [Test]
    public void Tabs_filter_by_element_and_the_decks_tab_shows_no_cards()
    {
        var state = State(Card("f1", TcgElement.Fire, 1), Card("w1", TcgElement.Water, 1), Card("n1", TcgElement.Neutral, 1));

        state.SetTab(TcgBinderTab.Water);
        state.Filtered.Select(card => card.Key).Should().Equal("w1");

        state.SetTab(TcgBinderTab.Neutral);
        state.Filtered.Select(card => card.Key).Should().Equal("n1");

        state.SetTab(TcgBinderTab.Decks);
        state.Filtered.Should().BeEmpty();

        state.SetTab(TcgBinderTab.All);
        state.Filtered.Should().HaveCount(3);
    }

    [Test]
    public void Light_and_dark_tabs_list_only_their_own_cards_and_neutral_lists_none_of_them()
    {
        var state = State(
            Card("f1", TcgElement.Fire, 1),
            Card("l1", TcgElement.Light, 1),
            Card("d1", TcgElement.Dark, 1),
            Card("n1", TcgElement.Neutral, 1));

        state.SetTab(TcgBinderTab.Light);
        state.Filtered.Select(card => card.Key).Should().Equal("l1");

        state.SetTab(TcgBinderTab.Dark);
        state.Filtered.Select(card => card.Key).Should().Equal("d1");

        state.SetTab(TcgBinderTab.Neutral);
        state.Filtered.Select(card => card.Key).Should().Equal("n1");

        state.SetColorFilter(TcgElement.Light);
        state.Filtered.Should().BeEmpty();

        state.SetTab(TcgBinderTab.All);
        state.Filtered.Select(card => card.Key).Should().Equal("l1");

        state.SetColorFilter(TcgElement.Dark);
        state.Filtered.Select(card => card.Key).Should().Equal("d1");
    }

    [Test]
    public void Light_and_dark_sort_after_earth_and_before_neutral()
    {
        var state = State(
            Card("n1", TcgElement.Neutral, 1),
            Card("d1", TcgElement.Dark, 1),
            Card("l1", TcgElement.Light, 1),
            Card("e1", TcgElement.Earth, 1),
            Card("f1", TcgElement.Fire, 1));

        state.Cards.Select(card => card.Key).Should().Equal("f1", "e1", "l1", "d1", "n1");
    }

    [Test]
    public void Owned_only_hides_unowned_cards_and_goes_back_to_the_first_page()
    {
        var cards = Enumerable.Range(0, 30).Select(i => Card($"c{i:D2}", TcgElement.Fire, 1)).ToList();
        var state = new TcgCollectionState();
        state.Apply(Snapshot(cards, [new TcgOwnedView("c05", 1, 0), new TcgOwnedView("c06", 0, 1)]));
        state.NextPage();

        state.SetOwnedOnly(true);

        state.Page.Should().Be(0);
        state.Filtered.Select(card => card.Key).Should().Equal("c05", "c06");
        state.PageText.Should().Be("Page 1 of 1 - Owned 2 of 2");
    }

    [Test]
    public void Light_tab_with_owned_only_and_no_light_owned_is_an_empty_first_page()
    {
        var state = new TcgCollectionState();
        state.Apply(Snapshot([Card("l1", TcgElement.Light, 1), Card("f1", TcgElement.Fire, 1)], [new TcgOwnedView("f1", 1, 0)]));
        state.SetTab(TcgBinderTab.Light);
        state.SetOwnedOnly(true);

        //the binder pages Filtered, which is Filter(Tab, OwnedOnly) plus the search and filters (none set here)
        state.Filtered.Should().BeEmpty();
        state.PageCount.Should().Be(1);
        state.PageCards.Should().BeEmpty();
        state.PageText.Should().Be("Page 1 of 1 - Owned 0 of 0");

        //the deck builder pages the same Filter result for its tab with PageCountOf and PageOf
        var deckCards = state.Filter(TcgBinderTab.Light, ownedOnly: true);

        deckCards.Should().BeEmpty();
        TcgCollectionState.PageCountOf(deckCards.Count).Should().Be(1);
        TcgCollectionState.PageOf(deckCards, 0).Should().BeEmpty();
        state.PageTextOf(deckCards, 0).Should().Be("Page 1 of 1 - Owned 0 of 0");
    }

    [Test]
    public void Search_and_filters_apply_before_paging()
    {
        var cards = Enumerable.Range(0, 14)
            .Select(i => Card($"c{i:D2}", TcgElement.Fire, 2, i == 13 ? "Bright Wing" : $"Other {i}"))
            .Append(Card("water", TcgElement.Water, 2, "Bright Wave"))
            .ToArray();
        var state = State(cards);

        state.SetSearch("BRIGHT");
        state.Filtered.Select(card => card.Key).Should().Contain("c13", "water");
        state.SetColorFilter(TcgElement.Fire);
        state.Filtered.Select(card => card.Key).Should().Equal("c13");
        state.SetSearch(string.Empty);
        state.SetColorFilter(null);
        state.SetCostFilter(1);
        state.Filtered.Should().HaveCount(15);
        state.NextPage();
        state.PageCards.Should().HaveCount(3);
    }

    [Test]
    public void Pages_hold_twelve_cards_and_stop_at_the_ends()
    {
        var cards = Enumerable.Range(0, 30).Select(i => Card($"c{i:D2}", TcgElement.Fire, 1)).ToList();
        var state = new TcgCollectionState();
        state.Apply(Snapshot(cards, [new TcgOwnedView("c00", 2, 0)]));

        state.PageCount.Should().Be(3);
        state.PageCards.Should().HaveCount(12);
        state.PreviousPage();
        state.Page.Should().Be(0);

        for (var i = 0; i < 5; i++)
            state.NextPage();

        state.Page.Should().Be(2);
        state.PageCards.Select(card => card.Key).Should().Equal("c24", "c25", "c26", "c27", "c28", "c29");
        state.PageText.Should().Be("Page 3 of 3 - Owned 1 of 30");
        TcgCollectionState.PageCountOf(0).Should().Be(1);
    }

    [Test]
    public void A_new_snapshot_keeps_the_selection_only_while_the_card_exists()
    {
        var cards = Enumerable.Range(0, 30).Select(i => Card($"c{i:D2}", TcgElement.Fire, 1)).ToList();
        var state = new TcgCollectionState();
        state.Apply(Snapshot(cards));
        state.NextPage();
        state.NextPage();
        state.Select("c29");

        state.Apply(Snapshot(cards));
        state.SelectedKey.Should().Be("c29");

        state.Apply(Snapshot(cards.Take(5)));
        state.SelectedKey.Should().BeNull();
        state.Page.Should().Be(0);

        state.Select("nosuchcard");
        state.SelectedKey.Should().BeNull();
    }

    [Test]
    public void Counts_add_normal_and_foil()
    {
        var state = new TcgCollectionState();
        state.Apply(Snapshot([Card("imp", TcgElement.Fire, 1)], [new TcgOwnedView("IMP", 2, 1)], 75));

        state.Count("imp", TcgPrinting.Normal).Should().Be(2);
        state.Count("imp", TcgPrinting.NormalFoil).Should().Be(1);
        state.Copies("imp").Should().Be(3);
        state.Copies("other").Should().Be(0);
        state.Dust.Should().Be(75);
        state.HasSnapshot.Should().BeTrue();
    }

    [Test]
    public void Break_needs_more_than_three_copies_and_one_of_that_kind()
    {
        var state = new TcgCollectionState();
        state.Apply(Snapshot([Card("imp", TcgElement.Fire, 1)], [new TcgOwnedView("imp", 4, 0)]));

        state.CanBreak("imp", TcgPrinting.Normal).Should().BeTrue();
        state.CanBreak("imp", TcgPrinting.NormalFoil).Should().BeFalse();

        state.Apply(Snapshot([Card("imp", TcgElement.Fire, 1)], [new TcgOwnedView("imp", 3, 0)]));
        state.CanBreak("imp", TcgPrinting.Normal).Should().BeFalse();

        state.Apply(Snapshot([Card("imp", TcgElement.Fire, 1)], [new TcgOwnedView("imp", 3, 1)]));
        state.CanBreak("imp", TcgPrinting.Normal).Should().BeTrue();
        state.CanBreak("imp", TcgPrinting.NormalFoil).Should().BeTrue();
        state.CanPullOut("imp", TcgPrinting.NormalFoil).Should().BeTrue();
    }

    [Test]
    public void Craft_needs_room_for_a_copy_and_enough_dust()
    {
        var imp = Card("imp", TcgElement.Fire, 1);
        var state = new TcgCollectionState();

        state.Apply(Snapshot([imp], [], 39));
        state.CanCraft("imp").Should().BeFalse();

        state.Apply(Snapshot([imp], [], 40));
        state.CanCraft("imp").Should().BeTrue();

        state.Apply(Snapshot([imp], [new TcgOwnedView("imp", 2, 1)], 4000));
        state.CanCraft("imp").Should().BeFalse();
        state.CanCraft("nosuchcard").Should().BeFalse();
    }

    [Test]
    public void Non_craftable_catalog_cards_stay_disabled_even_with_dust_and_copy_room()
    {
        var seasonal = Card("seasonal", TcgElement.Fire, 1, rarity: TcgRarity.Rare) with { Craftable = false };
        var state = new TcgCollectionState();
        state.Apply(Snapshot([seasonal], [], 100_000));

        state.CanCraft("seasonal").Should().BeFalse();
        TcgCollectionState.Craftable(seasonal).Should().BeFalse();
        TcgCollectionState.Craftable(Card("core", TcgElement.Fire, 1, rarity: TcgRarity.Rare)).Should().BeTrue();
    }

    [Test]
    public void Pull_out_warns_about_each_deck_left_short()
    {
        var state = new TcgCollectionState();

        state.Apply(
            Snapshot(
                [Card("imp", TcgElement.Fire, 1)],
                [new TcgOwnedView("imp", 2, 0)],
                decks:
                [
                    new TcgDeckView("Fire Rush", ["imp", "imp"], TcgDeckStatus.Incomplete, 2),
                    new TcgDeckView("Embers", ["imp"], TcgDeckStatus.Incomplete, 1),
                    new TcgDeckView("Blaze", ["imp", "IMP"], TcgDeckStatus.Incomplete, 2)
                ]));

        state.PullOutWarning("imp").Should().Be("Fire Rush and Blaze will be missing a card.");

        state.Apply(Snapshot([Card("imp", TcgElement.Fire, 1)], [new TcgOwnedView("imp", 3, 0)], decks: [new TcgDeckView("Fire Rush", ["imp", "imp"], TcgDeckStatus.Incomplete, 2)]));
        state.PullOutWarning("imp").Should().BeNull();
    }

    [Test]
    public void Questions_and_deck_status_read_as_the_spec_says()
    {
        var imp = Card("imp", TcgElement.Fire, 1, "Ember Imp");
        var state = State(imp);

        state.BreakQuestion(imp, TcgPrinting.Normal).Should().Be("Break Ember Imp for 5 dust?");
        state.BreakQuestion(imp, TcgPrinting.NormalFoil).Should().Be("Break Ember Imp (Foil) for 20 dust?");
        state.CraftQuestion(imp).Should().Be("Craft Ember Imp for 40 dust?");
        TcgCollectionState.StatusText(new TcgDeckView("a", [], TcgDeckStatus.Ready, 0)).Should().Be("Ready");
        TcgCollectionState.StatusText(new TcgDeckView("a", [], TcgDeckStatus.Missing, 1)).Should().Be("Missing 1 card");
        TcgCollectionState.StatusText(new TcgDeckView("a", [], TcgDeckStatus.Missing, 2)).Should().Be("Missing 2 cards");
        TcgCollectionState.StatusText(new TcgDeckView("a", [], TcgDeckStatus.Incomplete, 31)).Should().Be("31/40");
    }

    [Test]
    public void Dust_numbers_match_the_server()
    {
        TcgCollectionState.CraftCost(TcgRarity.Common).Should().Be(40);
        TcgCollectionState.CraftCost(TcgRarity.Uncommon).Should().Be(100);
        TcgCollectionState.CraftCost(TcgRarity.Rare).Should().Be(400);
        TcgCollectionState.CraftCost(TcgRarity.Legendary).Should().Be(1600);
        TcgCollectionState.BreakValue(TcgRarity.Common, TcgPrinting.Normal).Should().Be(5);
        TcgCollectionState.BreakValue(TcgRarity.Uncommon, TcgPrinting.Normal).Should().Be(20);
        TcgCollectionState.BreakValue(TcgRarity.Rare, TcgPrinting.Normal).Should().Be(100);
        TcgCollectionState.BreakValue(TcgRarity.Legendary, TcgPrinting.Normal).Should().Be(400);
        TcgCollectionState.BreakValue(TcgRarity.Legendary, TcgPrinting.NormalFoil).Should().Be(1600);
    }

    [Test]
    public void Only_snapshots_change_the_state()
    {
        var state = State(Card("imp", TcgElement.Fire, 1));

        state.Apply(new TcgCollectionDisplayArgs { Kind = TcgCollectionDisplayKind.PackOpened, Cards = [] });
        state.Apply(new TcgCollectionDisplayArgs { Kind = TcgCollectionDisplayKind.Close, Message = "Gone." });

        state.Cards.Should().ContainSingle();
        state.Message.Should().BeEmpty();
    }

    [Test]
    public void Apply_keeps_playmats_and_selection()
    {
        var state = new TcgCollectionState();
        state.Apply(
            new TcgCollectionDisplayArgs
            {
                Kind = TcgCollectionDisplayKind.Snapshot,
                Cards = [],
                Playmats =
                [
                    new TcgPlaymatView("mileth-fields", "Mileth Fields", 0, true, null),
                    new TcgPlaymatView("morwenna", "Morwenna's Hollow", 4, false, "Own any copy of Morwenna")
                ],
                SelectedPlaymat = "mileth-fields"
            });

        state.Playmats.Should().HaveCount(2);
        state.Playmats[0].Key.Should().Be("mileth-fields");
        state.Playmats[1].Hint.Should().Be("Own any copy of Morwenna");
        state.SelectedPlaymat.Should().Be("mileth-fields");
    }

    [Test]
    public void Playmats_page_six_at_a_time_and_stay_in_range_when_the_list_shrinks()
    {
        static TcgCollectionDisplayArgs Snapshot(int count)
            => new()
            {
                Kind = TcgCollectionDisplayKind.Snapshot,
                Cards = [],
                Playmats = Enumerable.Range(0, count)
                                     .Select(i => new TcgPlaymatView($"mat{i}", $"Mat {i}", (byte)i, i % 2 == 0, null))
                                     .ToList()
            };

        var state = new TcgCollectionState();
        state.Apply(Snapshot(13));

        state.PlaymatPageCount.Should().Be(3);
        state.PlaymatPageMats.Select(mat => mat.Key).Should().Equal("mat0", "mat1", "mat2", "mat3", "mat4", "mat5");
        state.PreviousPlaymatPage();
        state.PlaymatPage.Should().Be(0);

        state.NextPlaymatPage();
        state.NextPlaymatPage();
        state.NextPlaymatPage();
        state.PlaymatPage.Should().Be(2);
        state.PlaymatPageMats.Select(mat => mat.Key).Should().Equal("mat12");
        state.PlaymatPageText.Should().Be("Page 3 of 3 - Owned 7 of 13");

        state.Apply(Snapshot(4));
        state.PlaymatPage.Should().Be(0);
        state.PlaymatPageMats.Should().HaveCount(4);

        state.Apply(Snapshot(0));
        state.PlaymatPageCount.Should().Be(1);
        state.PlaymatPageMats.Should().BeEmpty();
    }

    [Test]
    public void Select_playmat_action_carries_the_key()
    {
        TcgCollectionState.SelectPlaymatAction("abel-shore").Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.SelectPlaymat, CardKey = "abel-shore" });
    }

    [Test]
    public void Playmats_tab_is_selectable()
    {
        var state = State(Card("imp", TcgElement.Fire, 1));

        state.SetTab(TcgBinderTab.Playmats);

        state.Tab.Should().Be(TcgBinderTab.Playmats);
        state.Filtered.Should().BeEmpty();
    }

    [Test]
    public void Requests_carry_their_card_and_deck()
    {
        TcgCollectionState.OpenAction().Type.Should().Be(TcgCollectionActionType.Open);
        TcgCollectionState.CloseAction().Type.Should().Be(TcgCollectionActionType.Close);
        TcgCollectionState.PullOutAction("imp", TcgPrinting.NormalFoil).Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.PullOut, CardKey = "imp", Foil = true });
        TcgCollectionState.BreakAction("imp", TcgPrinting.Normal).Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.Break, CardKey = "imp" });
        TcgCollectionState.CraftAction("imp").Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.Craft, CardKey = "imp" });
        TcgCollectionState.RenameAction("Fire", "Blaze").Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.RenameDeck, DeckName = "Fire", NewName = "Blaze" });
        TcgCollectionState.DeleteAction("Fire").Should().BeEquivalentTo(new TcgCollectionActionArgs { Type = TcgCollectionActionType.DeleteDeck, DeckName = "Fire" });
    }
}
