#region
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.ViewModel;

public readonly record struct TcgPlayChoice(bool CanPlay, bool CanMana);

/// <summary>
///     The client's copy of the match rules, used only to grey out and highlight. The server still judges every action.
/// </summary>
public static class TcgMatchRules
{
    public const int MAX_TRAPS = 3;
    public const int WARD_TAX = 2;

    private static readonly TcgElement[] Elements = [TcgElement.Fire, TcgElement.Water, TcgElement.Wind, TcgElement.Earth, TcgElement.Light, TcgElement.Dark];

    public static int PlayerTarget(TcgSeat seat) => seat == TcgSeat.A ? -1 : -2;

    public static bool YouDecide(TcgDisplayArgs board, TcgDecision decision)
        => (board.Decision == decision) && (board.Decider == board.YourSeat);

    public static bool CanPay(IEnumerable<TcgManaView> mana, TcgCatalogCardView card, int extraGeneric)
    {
        var free = mana.Where(m => !m.Tapped).ToList();

        foreach (var element in Elements)
        {
            var need = Symbols(card, element);

            if (free.Count(m => m.Element == element) < need)
                return false;

            for (var i = 0; i < need; i++)
                free.Remove(free.First(m => m.Element == element));
        }

        return free.Count >= card.Generic + extraGeneric;
    }

    public static bool NeedsTarget(TcgCatalogCardView card)
        => card.Target is TcgTargetKind.AnyCreature
                          or TcgTargetKind.EnemyCreature
                          or TcgTargetKind.FriendlyCreature
                          or TcgTargetKind.CreatureOrPlayer
                          or TcgTargetKind.Spell;

    public static TcgPlayChoice Play(TcgDisplayArgs board, TcgCardView handCard, Func<string, TcgCatalogCardView?> lookup, bool manaPlacedThisTurn)
    {
        if (lookup(handCard.Key) is not { } card)
            return new TcgPlayChoice(false, false);

        var you = board.Players[(int)board.YourSeat];

        if (YouDecide(board, TcgDecision.Respond))
            return new TcgPlayChoice((card.Type == TcgCardType.Instant) && CanCast(board, card, lookup) && Affordable(board, card, lookup), false);

        if (!YouDecide(board, TcgDecision.Main))
            return new TcgPlayChoice(false, false);

        //setting a trap is not a cast, so the server does not ask CanCast there either
        var canPlay = card.Type == TcgCardType.Trap
            ? (you.Traps.Count < MAX_TRAPS) && CanPay(you.Mana, card, 0)
            : CanCast(board, card, lookup) && Affordable(board, card, lookup);

        return new TcgPlayChoice(canPlay, !manaPlacedThisTurn);
    }

    /// <summary>False when the server would refuse the card whatever you pay: nothing to bring back, or it would take your last life.</summary>
    internal static bool CanCast(TcgDisplayArgs board, TcgCatalogCardView card, Func<string, TcgCatalogCardView?> lookup)
    {
        var you = board.Players[(int)board.YourSeat];

        if (card.NeedsFallen && !you.Graveyard.Any(key => lookup(key)?.Type == TcgCardType.Creature))
            return false;

        return (card.LifeCost == 0) || (you.Life > card.LifeCost);
    }

    public static List<int> LegalTargets(TcgDisplayArgs board, TcgCatalogCardView card, Func<string, TcgCatalogCardView?> lookup)
    {
        var you = board.Players[(int)board.YourSeat];

        if (card.Target == TcgTargetKind.Spell)
            return CanPay(you.Mana, card, 0) ? board.Stack.Select(item => item.CardId).ToList() : [];

        var targets = CreatureTargets(board, card.Target).Where(creature => CanPay(you.Mana, card, HasKeyword(creature.Key, TcgKeyword.Ward, lookup) ? WARD_TAX : 0))
                               .Select(creature => creature.Id)
                               .ToList();

        if ((card.Target == TcgTargetKind.CreatureOrPlayer) && CanPay(you.Mana, card, 0))
            targets.AddRange([PlayerTarget(TcgSeat.A), PlayerTarget(TcgSeat.B)]);

        return targets;
    }

    internal static bool CanCastWithoutTarget(TcgDisplayArgs board, TcgCatalogCardView card)
        => (card.Type == TcgCardType.Creature)
           && card.Target != TcgTargetKind.CreatureOrPlayer
           && (card.Target == TcgTargetKind.Spell ? board.Stack.Count == 0 : !CreatureTargets(board, card.Target).Any())
           && CanPay(board.Players[(int)board.YourSeat].Mana, card, 0);

    private static IEnumerable<TcgCreatureView> CreatureTargets(TcgDisplayArgs board, TcgTargetKind target)
    {
        var you = board.Players[(int)board.YourSeat].Battlefield;
        var them = board.Players[(int)Other(board.YourSeat)].Battlefield;

        return target switch
        {
            TcgTargetKind.AnyCreature or TcgTargetKind.CreatureOrPlayer => you.Concat(them),
            TcgTargetKind.EnemyCreature => them,
            TcgTargetKind.FriendlyCreature => you,
            _ => []
        };
    }

    public static bool CanAttack(TcgDisplayArgs board, TcgCreatureView creature)
        => (board.Phase == TcgPhase.Main1) && YouDecide(board, TcgDecision.Main) && !creature.Tapped && !creature.SummoningSick;

    public static bool CanBlock(TcgCreatureView blocker, TcgCreatureView attacker, Func<string, TcgCatalogCardView?> lookup)
        => !blocker.Tapped
           && (!HasKeyword(attacker.Key, TcgKeyword.Flying, lookup)
               || HasKeyword(blocker.Key, TcgKeyword.Flying, lookup)
               || HasKeyword(blocker.Key, TcgKeyword.Reach, lookup));

    /// <summary>True when the blocker could block at least one declared attacker.</summary>
    public static bool CanBlockAny(TcgDisplayArgs board, TcgCreatureView blocker, Func<string, TcgCatalogCardView?> lookup)
    {
        if (board.Players.Count < 2)
            return false;

        return board.Players[(int)Other(board.YourSeat)]
                    .Battlefield
                    .Any(attacker => board.Attackers.Contains(attacker.Id) && CanBlock(blocker, attacker, lookup));
    }

    /// <summary>True when an idle Guard creature could still block an attacker nobody is blocking (the server refuses that).</summary>
    public static bool GuardProblem(TcgDisplayArgs board, IReadOnlyList<TcgBlock> blocks, Func<string, TcgCatalogCardView?> lookup)
    {
        var you = board.Players[(int)board.YourSeat];
        var them = board.Players[(int)Other(board.YourSeat)];
        var blocking = blocks.Select(block => block.BlockerId).ToHashSet();

        var unblocked = them.Battlefield
                            .Where(attacker => board.Attackers.Contains(attacker.Id) && blocks.All(block => block.AttackerId != attacker.Id))
                            .ToList();

        return you.Battlefield
                  .Where(guard => HasKeyword(guard.Key, TcgKeyword.Guard, lookup) && !blocking.Contains(guard.Id))
                  .Any(guard => unblocked.Any(attacker => CanBlock(guard, attacker, lookup)));
    }

    public static List<int> AttackersNeedingOrder(TcgDisplayArgs board, IReadOnlySet<int> alreadyOrdered)
    {
        if (!YouDecide(board, TcgDecision.DamageOrder))
            return [];

        return board.Attackers
                    .Where(id => !alreadyOrdered.Contains(id) && (board.Blocks.Count(block => block.AttackerId == id) >= 2))
                    .ToList();
    }

    /// <summary>
    ///     The action sent for the player when they have no answer: Pass in a response window with no castable instant, an
    ///     empty block when no creature can block. Null when there is a real choice. The server opens windows either way, so
    ///     only the client, which sees its own hand, can skip them.
    /// </summary>
    public static TcgActionArgs? AutoPassAction(TcgDisplayArgs board, Func<string, TcgCatalogCardView?> lookup)
    {
        //spectators get no hand, so an empty one says nothing about the seat they watch
        if (board.Spectating || (board.Players.Count < 2) || (board.Phase == TcgPhase.Ended) || (board.Rejected != TcgRejectReason.None))
            return null;

        if (YouDecide(board, TcgDecision.Respond))
            return board.Players[(int)board.YourSeat].Hand.Any(card => Play(board, card, lookup, false).CanPlay)
                ? null
                : new TcgActionArgs { Type = TcgActionType.Pass };

        if (!YouDecide(board, TcgDecision.Block))
            return null;

        return board.Players[(int)board.YourSeat].Battlefield.Any(creature => CanBlockAny(board, creature, lookup))
            ? null
            : new TcgActionArgs { Type = TcgActionType.DeclareBlockers, Blocks = [] };
    }

    public static TcgSeat Other(TcgSeat seat) => seat == TcgSeat.A ? TcgSeat.B : TcgSeat.A;

    /// <summary>A card's cost in words for chat, e.g. "1 Fire + 2 any".</summary>
    public static string CostText(TcgCatalogCardView card, int extraGeneric = 0)
    {
        var parts = new List<string>();

        if (card.Fire > 0)
            parts.Add($"{card.Fire} Fire");

        if (card.Water > 0)
            parts.Add($"{card.Water} Water");

        if (card.Wind > 0)
            parts.Add($"{card.Wind} Wind");

        if (card.Earth > 0)
            parts.Add($"{card.Earth} Earth");

        if (card.Light > 0)
            parts.Add($"{card.Light} Light");

        if (card.Dark > 0)
            parts.Add($"{card.Dark} Dark");

        var generic = card.Generic + extraGeneric;

        if (generic > 0)
            parts.Add($"{generic} any");

        return parts.Count == 0 ? "nothing" : string.Join(" + ", parts);
    }

    private static bool Affordable(TcgDisplayArgs board, TcgCatalogCardView card, Func<string, TcgCatalogCardView?> lookup)
        => NeedsTarget(card)
            ? LegalTargets(board, card, lookup).Count > 0 || CanCastWithoutTarget(board, card)
            : CanPay(board.Players[(int)board.YourSeat].Mana, card, 0);

    private static bool HasKeyword(string key, TcgKeyword keyword, Func<string, TcgCatalogCardView?> lookup)
        => lookup(key) is { } card && ((card.Keywords & keyword) != 0);

    private static int Symbols(TcgCatalogCardView card, TcgElement element)
        => element switch
        {
            TcgElement.Fire  => card.Fire,
            TcgElement.Water => card.Water,
            TcgElement.Wind  => card.Wind,
            TcgElement.Earth => card.Earth,
            TcgElement.Light => card.Light,
            TcgElement.Dark  => card.Dark,
            _                => 0
        };
}
