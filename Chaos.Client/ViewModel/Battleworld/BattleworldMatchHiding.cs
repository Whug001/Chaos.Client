using Chaos.DarkAges.Definitions;

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>
///     The lobby window covers most of the screen, so it steps aside when a match starts (played or watched) and comes
///     back when the match is over. The server is not told, so it goes on sending snapshots and cannot reopen it itself.
///     Only the change counts: a player who opens the window during a match keeps it.
/// </summary>
public sealed class BattleworldMatchHiding
{
    public enum Step { None, Hide, Show }

    private bool InMatch, HidByMatch;

    public Step OnActivity(BattleworldActivityType activity, bool windowVisible)
    {
        var inMatch = activity is BattleworldActivityType.Match or BattleworldActivityType.Watching;

        if (inMatch == InMatch)
            return Step.None;

        InMatch = inMatch;

        if (inMatch)
        {
            HidByMatch = windowVisible;
            return windowVisible ? Step.Hide : Step.None;
        }

        var show = HidByMatch && !windowVisible;
        HidByMatch = false;
        return show ? Step.Show : Step.None;
    }

    public void Reset() => InMatch = HidByMatch = false;
}
