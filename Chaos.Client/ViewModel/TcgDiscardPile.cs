#region
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.ViewModel;

public static class TcgDiscardPile
{
    public static List<string> NewestFirst(IReadOnlyList<string> pile)
    {
        var cards = new List<string>(pile.Count);
        for (var i = pile.Count - 1; i >= 0; i--)
            cards.Add(pile[i]);
        return cards;
    }

    /// <summary>Index of the newest creature copy, so identical keys never highlight older copies.</summary>
    public static int LastFallen(IReadOnlyList<string> newestFirst, Func<string, TcgCatalogCardView?> lookup)
    {
        for (var i = 0; i < newestFirst.Count; i++)
            if (lookup(newestFirst[i])?.Type == TcgCardType.Creature)
                return i;
        return -1;
    }

    public static string? TopCard(IReadOnlyList<string> pile, Func<string, TcgCatalogCardView?> lookup)
    {
        for (var i = pile.Count - 1; i >= 0; i--)
            if (lookup(pile[i])?.Type == TcgCardType.Creature)
                return pile[i];
        return pile.Count == 0 ? null : pile[^1];
    }

    public static string Title(string name, bool yours) => yours ? "Your discard pile" : $"{name}'s discard pile";
    public static string CountText(int count) => count == 1 ? "1 card" : $"{count} cards, newest first";

    public static bool CanOpen(TcgDisplayArgs board, TcgInputMode mode, TcgSeat seat)
        => (board.Players.Count >= 2)
           && (board.Phase is not (TcgPhase.Redraw or TcgPhase.Ended))
           && (mode is not (TcgInputMode.Targeting or TcgInputMode.ConfirmConcede or TcgInputMode.Redraw))
           && (board.Players[(int)seat].Graveyard.Count > 0);

    public static bool AsksYouAnew(TcgDisplayArgs? before, TcgDisplayArgs now, Func<string, TcgCatalogCardView?> lookup)
    {
        if (now.Spectating || (now.Players.Count < 2) || (now.Decider != now.YourSeat)
            || (now.Phase is TcgPhase.Redraw or TcgPhase.Ended)
            || (now.Decision == TcgDecision.None)
            || (TcgMatchRules.AutoPassAction(now, lookup) is not null))
            return false;

        return before is null
               || (before.Decision != now.Decision)
               || (before.Decider != now.Decider)
               || (before.Phase != now.Phase)
               || (before.ActiveSeat != now.ActiveSeat)
               || (before.TurnNumber != now.TurnNumber)
               || (before.Stack.LastOrDefault()?.CardId != now.Stack.LastOrDefault()?.CardId)
               || ((now.Decision == TcgDecision.Block) && !before.Attackers.SequenceEqual(now.Attackers));
    }
}
