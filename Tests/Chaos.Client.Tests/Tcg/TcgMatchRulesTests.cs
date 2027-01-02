#region
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using static Chaos.Client.Tests.TcgMatchFixtures;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgMatchRulesTests
{

    [Test]
    public void Pays_element_symbols_with_their_element_and_generic_with_anything()
    {
        var mana = new List<TcgManaView> { Mana(1, TcgElement.Fire), Mana(2, TcgElement.Water) };

        TcgMatchRules.CanPay(mana, Catalog["bear"], 0).Should().BeTrue();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Water), Mana(2, TcgElement.Water)], Catalog["bear"], 0).Should().BeFalse();
    }

    [Test]
    public void Light_symbols_need_light_gems_and_the_generic_part_takes_any()
    {
        var sunbeam = Card("sunbeam", TcgCardType.Creature, generic: 1, light: 2);

        TcgMatchRules.CanPay([Mana(1, TcgElement.Fire), Mana(2, TcgElement.Fire), Mana(3, TcgElement.Fire)], sunbeam, 0).Should().BeFalse();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Light), Mana(2, TcgElement.Light)], sunbeam, 0).Should().BeFalse();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Light), Mana(2, TcgElement.Light), Mana(3, TcgElement.Fire)], sunbeam, 0).Should().BeTrue();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Light), Mana(2, TcgElement.Fire), Mana(3, TcgElement.Water)], sunbeam, 0).Should().BeFalse();
    }

    [Test]
    public void A_dark_and_fire_card_needs_one_gem_of_each()
    {
        var eclipse = Card("eclipse", TcgCardType.Creature, fire: 1, dark: 1);

        TcgMatchRules.CanPay([Mana(1, TcgElement.Fire), Mana(2, TcgElement.Dark)], eclipse, 0).Should().BeTrue();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Fire), Mana(2, TcgElement.Fire)], eclipse, 0).Should().BeFalse();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Dark), Mana(2, TcgElement.Dark)], eclipse, 0).Should().BeFalse();
    }

    [Test]
    public void A_neutral_gem_pays_the_generic_part_of_a_light_card()
    {
        var sunbeam = Card("sunbeam", TcgCardType.Creature, generic: 1, light: 2);

        //the neutral gem pays the 1 generic; it does not count as a Light symbol
        TcgMatchRules.CanPay([Mana(1, TcgElement.Light), Mana(2, TcgElement.Light), Mana(3, TcgElement.Neutral)], sunbeam, 0).Should().BeTrue();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Light), Mana(2, TcgElement.Neutral), Mana(3, TcgElement.Neutral)], sunbeam, 0).Should().BeFalse();
        TcgMatchRules.CanPay([Mana(1, TcgElement.Neutral), Mana(2, TcgElement.Neutral), Mana(3, TcgElement.Neutral)], sunbeam, 0).Should().BeFalse();
    }

    [Test]
    public void The_ward_tax_applies_to_a_dark_card()
    {
        var darkBolt = Card("darkbolt", TcgCardType.Instant, dark: 1, target: TcgTargetKind.EnemyCreature);
        var board = Board(mana: [Mana(1, TcgElement.Dark), Mana(2, TcgElement.Fire), Mana(3, TcgElement.Water)], theirs: [Creature(9, "golem")]);

        //1 Dark for the card and any 2 gems for the tax
        TcgMatchRules.LegalTargets(board, darkBolt, Lookup).Should().Equal(9);
        TcgMatchRules.CanPay(board.Players[0].Mana, darkBolt, TcgMatchRules.WARD_TAX).Should().BeTrue();

        board.Players[0].Mana.RemoveAt(2);

        TcgMatchRules.LegalTargets(board, darkBolt, Lookup).Should().BeEmpty();
        TcgMatchRules.CanPay(board.Players[0].Mana, darkBolt, TcgMatchRules.WARD_TAX).Should().BeFalse();

        //enough gems for the card and the tax, but none of them Dark
        var noDark = Board(mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Water), Mana(3, TcgElement.Earth)], theirs: [Creature(9, "golem")]);

        TcgMatchRules.LegalTargets(noDark, darkBolt, Lookup).Should().BeEmpty();
    }

    [Test]
    public void Tapped_mana_does_not_pay()
        => TcgMatchRules.CanPay([Mana(1, TcgElement.Fire, tapped: true), Mana(2, TcgElement.Fire)], Catalog["bear"], 0).Should().BeFalse();

    [Test]
    public void Greys_out_a_card_you_cannot_pay_for()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire)]);

        TcgMatchRules.Play(board, new TcgCardView(5, "bear"), Lookup, false).CanPlay.Should().BeFalse();
    }

    [Test]
    public void Allows_an_affordable_creature_and_mana_on_your_main_decision()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Earth)]);

        var play = TcgMatchRules.Play(board, new TcgCardView(5, "bear"), Lookup, false);

        play.CanPlay.Should().BeTrue();
        play.CanMana.Should().BeTrue();
    }

    [Test]
    public void Mana_greys_out_after_placing_one_this_turn()
        => TcgMatchRules.Play(Board(), new TcgCardView(5, "bear"), Lookup, true).CanMana.Should().BeFalse();

    [Test]
    public void Only_instants_play_in_a_response_window()
    {
        var board = Board(TcgDecision.Respond, mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Fire)], theirs: [Creature(9, "bear")]);

        TcgMatchRules.Play(board, new TcgCardView(5, "bear"), Lookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(board, new TcgCardView(6, "bolt"), Lookup, false).CanPlay.Should().BeTrue();
        TcgMatchRules.Play(board, new TcgCardView(6, "bolt"), Lookup, false).CanMana.Should().BeFalse();
    }

    [Test]
    public void Nothing_plays_when_it_is_not_your_decision()
        => TcgMatchRules.Play(Board(decider: TcgSeat.B, mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Fire)]), new TcgCardView(5, "bear"), Lookup, false)
                        .Should().Be(new TcgPlayChoice(false, false));

    [Test]
    public void A_targeted_card_needs_a_legal_target()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire)]);

        TcgMatchRules.Play(board, new TcgCardView(6, "bolt"), Lookup, false).CanPlay.Should().BeFalse();
    }

    [Test]
    public void A_trap_needs_a_free_trap_slot()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire)], traps: [new(1, "snare"), new(2, "snare"), new(3, "snare")]);

        TcgMatchRules.Play(board, new TcgCardView(5, "snare"), Lookup, false).CanPlay.Should().BeFalse();
    }

    [Test]
    public void Enemy_creature_targets_are_only_the_opponents_creatures()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire)], mine: [Creature(3, "bear")], theirs: [Creature(9, "bear")]);

        TcgMatchRules.LegalTargets(board, Catalog["bolt"], Lookup).Should().Equal(9);
    }

    [Test]
    public void Creature_or_player_targets_include_both_players()
    {
        var bolt = Card("zap", TcgCardType.Spell, target: TcgTargetKind.CreatureOrPlayer);

        TcgMatchRules.LegalTargets(Board(theirs: [Creature(9, "bear")]), bolt, Lookup).Should().BeEquivalentTo([9, -1, -2]);
    }

    [Test]
    public void A_ward_creature_is_a_target_only_if_you_can_pay_the_tax()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Fire)], theirs: [Creature(9, "golem")]);

        TcgMatchRules.LegalTargets(board, Catalog["bolt"], Lookup).Should().BeEmpty();

        board.Players[0].Mana.Add(Mana(3, TcgElement.Water));

        TcgMatchRules.LegalTargets(board, Catalog["bolt"], Lookup).Should().Equal(9);
    }

    [Test]
    public void Self_and_opponent_cards_need_no_target()
        => TcgMatchRules.NeedsTarget(Catalog["heal"]).Should().BeFalse();

    [Test]
    public void Spell_targets_are_the_stack()
    {
        var counter = Card("nope", TcgCardType.Instant, target: TcgTargetKind.Spell);
        var board = Board(TcgDecision.Respond);
        board.Stack.Add(new TcgStackView(14, "bolt", TcgSeat.B, 3, false));

        TcgMatchRules.LegalTargets(board, counter, Lookup).Should().Equal(14);
    }

    [Test]
    public void Only_ready_creatures_attack_in_main_phase_one()
    {
        var board = Board(mine: [Creature(1, "bear"), Creature(2, "bear", tapped: true), Creature(3, "bear", sick: true)]);

        board.Players[0].Battlefield.Where(c => TcgMatchRules.CanAttack(board, c)).Select(c => c.Id).Should().Equal(1);
        TcgMatchRules.CanAttack(Board(phase: TcgPhase.Main2, mine: [Creature(1, "bear")]), Creature(1, "bear")).Should().BeFalse();
    }

    [Test]
    public void Flying_attackers_need_flying_or_reach_blockers()
    {
        TcgMatchRules.CanBlock(Creature(1, "bear"), Creature(9, "drake"), Lookup).Should().BeFalse();
        TcgMatchRules.CanBlock(Creature(2, "owl"), Creature(9, "drake"), Lookup).Should().BeTrue();
        TcgMatchRules.CanBlock(Creature(3, "bear", tapped: true), Creature(9, "bear"), Lookup).Should().BeFalse();
    }

    [Test]
    public void An_idle_guard_that_could_block_is_a_problem()
    {
        var board = Board(TcgDecision.Block, mine: [Creature(1, "wall"), Creature(2, "bear")], theirs: [Creature(9, "bear")]);
        board.Attackers.Add(9);

        TcgMatchRules.GuardProblem(board, [], Lookup).Should().BeTrue();
        TcgMatchRules.GuardProblem(board, [new TcgBlock(1, 9)], Lookup).Should().BeFalse();
    }

    [Test]
    public void Attackers_with_two_blockers_need_an_order_until_sent()
    {
        var board = Board(TcgDecision.DamageOrder, mine: [Creature(1, "bear"), Creature(2, "bear")], theirs: [Creature(8, "bear"), Creature(9, "bear")]);
        board.Attackers.AddRange([1, 2]);
        board.Blocks.AddRange([new TcgBlock(8, 1), new TcgBlock(9, 1)]);

        TcgMatchRules.AttackersNeedingOrder(board, new HashSet<int>()).Should().Equal(1);
        TcgMatchRules.AttackersNeedingOrder(board, new HashSet<int> { 1 }).Should().BeEmpty();
    }

    private static readonly TcgCatalogCardView RecallCard = Card("recall", TcgCardType.Spell, fire: 1, needsFallen: true);
    private static readonly TcgCatalogCardView BloodCard = Card("blood", TcgCardType.Spell, fire: 1, lifeCost: 3);
    private static readonly TcgCatalogCardView RecallNowCard = Card("recallnow", TcgCardType.Instant, fire: 1, needsFallen: true);
    private static readonly TcgCatalogCardView BloodNowCard = Card("bloodnow", TcgCardType.Instant, fire: 1, lifeCost: 3);
    private static readonly TcgCatalogCardView BloodCreatureCard = Card("bloodmaw", TcgCardType.Creature, fire: 1, lifeCost: 3);
    private static readonly TcgCatalogCardView BloodTrapCard = Card("bloodtrap", TcgCardType.Trap, fire: 1, lifeCost: 3);
    private static readonly TcgCatalogCardView GraveTrapCard = Card("gravetrap", TcgCardType.Trap, fire: 1, needsFallen: true);

    private static TcgCatalogCardView? PlayLookup(string key)
        => key switch
        {
            "recall"    => RecallCard,
            "blood"     => BloodCard,
            "recallnow" => RecallNowCard,
            "bloodnow"  => BloodNowCard,
            "bloodmaw"  => BloodCreatureCard,
            "bloodtrap" => BloodTrapCard,
            "gravetrap" => GraveTrapCard,
            _           => Lookup(key)
        };

    private static TcgDisplayArgs BoardWithLife(int life, params string[] graveyard)
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire)]);

        board.Players[0].Life = life;
        board.Players[0].Graveyard.AddRange(graveyard);

        return board;
    }

    [Test]
    public void A_recall_card_needs_a_fallen_creature_but_can_always_be_mana()
    {
        TcgMatchRules.CanCast(BoardWithLife(20), RecallCard, PlayLookup).Should().BeFalse();
        TcgMatchRules.CanCast(BoardWithLife(20, "bolt"), RecallCard, PlayLookup).Should().BeFalse();
        TcgMatchRules.CanCast(BoardWithLife(20, "bolt", "bear"), RecallCard, PlayLookup).Should().BeTrue();

        var empty = TcgMatchRules.Play(BoardWithLife(20), new TcgCardView(5, "recall"), PlayLookup, false);

        empty.CanPlay.Should().BeFalse();
        empty.CanMana.Should().BeTrue();

        TcgMatchRules.Play(BoardWithLife(20, "bear"), new TcgCardView(5, "recall"), PlayLookup, false).CanPlay.Should().BeTrue();
    }

    [Test]
    public void A_life_cost_card_cannot_take_your_last_life_but_can_always_be_mana()
    {
        TcgMatchRules.CanCast(BoardWithLife(2), BloodCard, PlayLookup).Should().BeFalse();
        TcgMatchRules.CanCast(BoardWithLife(3), BloodCard, PlayLookup).Should().BeFalse();
        TcgMatchRules.CanCast(BoardWithLife(4), BloodCard, PlayLookup).Should().BeTrue();

        var atThree = TcgMatchRules.Play(BoardWithLife(3), new TcgCardView(5, "blood"), PlayLookup, false);

        atThree.CanPlay.Should().BeFalse();
        atThree.CanMana.Should().BeTrue();

        TcgMatchRules.Play(BoardWithLife(4), new TcgCardView(5, "blood"), PlayLookup, false).CanPlay.Should().BeTrue();
    }

    [Test]
    public void The_cast_checks_also_apply_while_responding()
    {
        TcgDisplayArgs Responding(int life, params string[] graveyard)
        {
            var board = Board(TcgDecision.Respond, mana: [Mana(1, TcgElement.Fire)]);

            board.Players[0].Life = life;
            board.Players[0].Graveyard.AddRange(graveyard);

            return board;
        }

        TcgMatchRules.Play(Responding(20), new TcgCardView(6, "recallnow"), PlayLookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(Responding(20, "bolt"), new TcgCardView(6, "recallnow"), PlayLookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(Responding(20, "bear"), new TcgCardView(6, "recallnow"), PlayLookup, false).CanPlay.Should().BeTrue();
        TcgMatchRules.Play(Responding(3), new TcgCardView(6, "bloodnow"), PlayLookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(Responding(4), new TcgCardView(6, "bloodnow"), PlayLookup, false).CanPlay.Should().BeTrue();
    }

    [Test]
    public void A_life_cost_creature_cannot_take_your_last_life_but_can_always_be_mana()
    {
        var atCost = TcgMatchRules.Play(BoardWithLife(3), new TcgCardView(5, "bloodmaw"), PlayLookup, false);

        atCost.CanPlay.Should().BeFalse();
        atCost.CanMana.Should().BeTrue();

        var aboveCost = TcgMatchRules.Play(BoardWithLife(4), new TcgCardView(5, "bloodmaw"), PlayLookup, false);

        aboveCost.CanPlay.Should().BeTrue();
        aboveCost.CanMana.Should().BeTrue();
    }

    [Test]
    public void Second_seat_cast_checks_read_your_own_life_and_graveyard()
    {
        TcgDisplayArgs SecondSeat(int yourLife, int otherLife, string[] yourGraveyard, string[] otherGraveyard)
        {
            var board = Board();

            board.YourSeat = TcgSeat.B;
            board.Decider = TcgSeat.B;
            board.Players[1].Mana.Add(Mana(1, TcgElement.Fire));
            board.Players[1].Life = yourLife;
            board.Players[1].Graveyard.AddRange(yourGraveyard);
            board.Players[0].Life = otherLife;
            board.Players[0].Graveyard.AddRange(otherGraveyard);

            return board;
        }

        TcgMatchRules.Play(SecondSeat(3, 20, [], []), new TcgCardView(5, "blood"), PlayLookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(SecondSeat(4, 1, [], []), new TcgCardView(5, "blood"), PlayLookup, false).CanPlay.Should().BeTrue();
        TcgMatchRules.Play(SecondSeat(20, 20, [], ["bear"]), new TcgCardView(5, "recall"), PlayLookup, false).CanPlay.Should().BeFalse();
        TcgMatchRules.Play(SecondSeat(20, 20, ["bear"], []), new TcgCardView(5, "recall"), PlayLookup, false).CanPlay.Should().BeTrue();
    }

    [Test]
    public void A_trap_is_set_even_when_a_cast_of_it_would_be_refused()
    {
        TcgMatchRules.Play(BoardWithLife(3), new TcgCardView(5, "bloodtrap"), PlayLookup, false).CanPlay.Should().BeTrue();
        TcgMatchRules.Play(BoardWithLife(20), new TcgCardView(5, "gravetrap"), PlayLookup, false).CanPlay.Should().BeTrue();
    }

    [Test]
    public void Describes_a_cost_in_words()
    {
        TcgMatchRules.CostText(Catalog["bear"]).Should().Be("1 Fire + 1 any");
        TcgMatchRules.CostText(Card("pyro", TcgCardType.Instant, fire: 1)).Should().Be("1 Fire");
        TcgMatchRules.CostText(Catalog["bear"], 2).Should().Be("1 Fire + 3 any");
        TcgMatchRules.CostText(Card("free", TcgCardType.Creature)).Should().Be("nothing");
        TcgMatchRules.CostText(Card("sunbeam", TcgCardType.Creature, generic: 1, light: 2)).Should().Be("2 Light + 1 any");
        TcgMatchRules.CostText(Card("eclipse", TcgCardType.Creature, fire: 1, dark: 1)).Should().Be("1 Fire + 1 Dark");
    }
}
