#region
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.ViewModel;

public enum TcgEndOutcome : byte
{
    Victory,
    Defeat,
    Draw,
    Watched
}

public static class TcgMatchText
{
    public static string PhaseLine(TcgPhase phase, TcgSeat active, TcgSeat? you, string opponent, string? activeName = null)
    {
        var name = phase switch
        {
            TcgPhase.Redraw => null,
            TcgPhase.Main1  => "Main phase 1",
            TcgPhase.Combat => "Combat",
            TcgPhase.Main2  => "Main phase 2",
            _               => null
        };

        if (name is null)
            return phase == TcgPhase.Redraw ? "Redraw" : "Match over";

        if (you is null)
            return $"{name}, {(activeName ?? opponent)}'s turn";

        return active == you ? $"{name}, your turn" : $"{name}, {opponent}'s turn";
    }

    /// <summary>
    ///     One log line for an event, or null when the event is bookkeeping the player doesn't need to read.
    ///     <paramref name="creatureName" /> names a creature in play by id (the enthraller of a control change).
    /// </summary>
    public static string? LogLine(TcgEventView e, TcgSeat? you, IReadOnlyList<string> names, Func<string, string> cardName, Func<int, string?>? creatureName = null)
    {
        var mine = you.HasValue && (e.Seat == you.Value);
        var who = mine ? "You" : names[(int)e.Seat];
        var card = string.IsNullOrEmpty(e.Key) ? "a card" : cardName(e.Key);

        return e.Type switch
        {
            TcgEventType.CardDrawn         => mine && !string.IsNullOrEmpty(e.Key) ? $"You drew {card}." : null,
            TcgEventType.Redrew            => $"{who} put back {e.Amount} card{(e.Amount == 1 ? "" : "s")}.",
            TcgEventType.ManaPlaced        => $"{who} placed mana.",
            TcgEventType.CardCast          => $"{who} cast {card}.",
            TcgEventType.CreatureEntered   => $"{card} entered play.",
            TcgEventType.TrapSet           => $"{who} set a trap.",
            TcgEventType.TrapRevealed      => $"Trap revealed: {card}.",
            TcgEventType.SpellResolved     => $"{card} resolved.",
            TcgEventType.SpellCountered    => $"{card} was countered.",
            TcgEventType.Attacked          => $"{who} attacked.",
            TcgEventType.Blocked           => $"{who} blocked.",
            TcgEventType.Damaged           => $"A creature took {e.Amount} damage.",
            TcgEventType.PlayerDamaged     => mine ? $"You take {e.Amount} damage." : $"{who} takes {e.Amount} damage.",
            TcgEventType.LifeGained        => mine ? $"You gain {e.Amount} life." : $"{who} gains {e.Amount} life.",
            TcgEventType.Pumped            => $"{card} grew stronger.",
            TcgEventType.CreatureDestroyed => $"{card} was destroyed.",
            TcgEventType.ControlChanged    => e.SourceId != 0
                ? $"{card} is enthralled by {(creatureName?.Invoke(e.SourceId) is { Length: > 0 } taker ? taker : who)}."
                : $"{card} breaks free.",
            TcgEventType.CardDiscarded     => $"{who} discarded {card}.",
            TcgEventType.DeathEffect       => $"On death: {card}.",
            TcgEventType.Recalled          => $"{who} recalled {card}.",
            TcgEventType.Revived           => $"{who} revived {card}.",
            TcgEventType.LifeLost          => mine ? $"You lose {e.Amount} life." : $"{who} loses {e.Amount} life.",
            TcgEventType.LastingPumped     => $"{(creatureName?.Invoke(e.TargetId) is { Length: > 0 } boosted ? boosted : "A creature")} grew stronger for good.",
            TcgEventType.MatchEnded        => "The match is over.",
            _                              => null
        };
    }

    public static string RejectText(TcgRejectReason reason)
        => reason switch
        {
            TcgRejectReason.MatchOver         => "The match is over.",
            TcgRejectReason.NotInMatch        => "You are not in a match.",
            TcgRejectReason.NotYourDecision   => "It is not your turn to act.",
            TcgRejectReason.WrongPhase        => "You can't do that in this phase.",
            TcgRejectReason.NotInHand         => "That card is not in your hand.",
            TcgRejectReason.AlreadyPlacedMana => "You already placed mana this turn.",
            TcgRejectReason.CannotPay         => "You can't pay for that.",
            TcgRejectReason.InvalidTarget     => "That is not a legal target.",
            TcgRejectReason.TrapLimit         => "You already have 3 traps set.",
            TcgRejectReason.WrongCardType     => "You can't play that card now.",
            TcgRejectReason.NotACreature      => "That is not one of your creatures.",
            TcgRejectReason.CannotAttack      => "That creature can't attack.",
            TcgRejectReason.CannotBlock       => "That creature can't block.",
            TcgRejectReason.GuardMustBlock    => "A Guard creature must block first.",
            TcgRejectReason.AlreadyRedrew     => "You already redrew.",
            TcgRejectReason.InvalidOrder      => "That damage order is not valid.",
            TcgRejectReason.WrongMana         => "Those gems don't pay for that card.",
            TcgRejectReason.NoFallenCreature  => "None of your creatures has fallen yet.",
            TcgRejectReason.LastLife          => "That would take your last life.",
            _                                 => string.Empty
        };

    public static string EndReasonText(TcgEndReason reason)
        => reason switch
        {
            TcgEndReason.Life       => "Life reached zero.",
            TcgEndReason.EmptyDeck  => "A deck ran out.",
            TcgEndReason.Concede    => "A player conceded.",
            TcgEndReason.Disconnect => "A player stayed disconnected.",
            TcgEndReason.Draw       => "Both players fell together.",
            _                       => "The match ended."
        };

    public static string BannerText(TcgEndOutcome outcome, string? winnerName = null)
        => outcome switch
        {
            TcgEndOutcome.Victory => "Victory",
            TcgEndOutcome.Defeat  => "Defeat",
            TcgEndOutcome.Watched => string.IsNullOrEmpty(winnerName) ? "Match over" : $"{winnerName} wins!",
            _                     => "A draw."
        };

    public static string StakesResult(
        TcgEndOutcome outcome,
        TcgStakes stakes,
        int gold,
        IReadOnlyList<TcgAnteView> ante,
        TcgSeat you,
        Func<string, string> cardName,
        TcgSeat? winner = null,
        string? winnerName = null)
    {
        if (stakes == TcgStakes.None)
            return string.Empty;

        if (outcome == TcgEndOutcome.Draw)
            return "Both stakes were returned.";

        if (stakes == TcgStakes.Gold)
        {
            if (outcome == TcgEndOutcome.Watched)
                return string.IsNullOrEmpty(winnerName) ? string.Empty : $"{winnerName} won {gold * 2L:N0} gold.";

            return outcome == TcgEndOutcome.Victory ? $"You won {gold * 2L:N0} gold." : $"You lost {gold:N0} gold.";
        }

        string Describe(TcgAnteView card)
            => card.Printing == TcgPrinting.Normal ? cardName(card.Key) : $"{cardName(card.Key)} ({card.Printing.Label.ToLowerInvariant()})";

        if (outcome == TcgEndOutcome.Watched)
        {
            if (string.IsNullOrEmpty(winnerName) || (winner is null))
                return string.Empty;

            var won = ante.FirstOrDefault(card => card.Seat != winner);
            var kept = ante.FirstOrDefault(card => card.Seat == winner);

            if (won is null)
                return string.Empty;

            return kept is null ? $"{winnerName} won {Describe(won)}." : $"{winnerName} won {Describe(won)} and kept {Describe(kept)}.";
        }

        var yours = ante.FirstOrDefault(card => card.Seat == you);
        var theirs = ante.FirstOrDefault(card => card.Seat != you);

        if (outcome == TcgEndOutcome.Victory)
            return theirs is null ? string.Empty : $"You won {Describe(theirs)}{(yours is null ? "" : $" and kept {Describe(yours)}")}.";

        return yours is null ? string.Empty : $"You lost {Describe(yours)}.";
    }
}
