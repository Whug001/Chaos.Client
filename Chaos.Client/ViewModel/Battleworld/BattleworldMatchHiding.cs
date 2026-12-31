using Chaos.DarkAges.Definitions;

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>
///     The lobby window covers most of the screen, so it steps aside when a match starts (played or watched) and comes
///     back when the match is over. The server is not told, so it goes on sending snapshots and cannot reopen it itself.
///     Only the change counts: a player who opens the window during a match keeps it. Any show or hide not made by
///     the match itself (the player closing it, a server Open or Close) clears the match's claim, so a window
///     opened and closed again during the match does not reopen when the match ends.
/// </summary>
public sealed class BattleworldMatchHiding
{
    public enum Step { None, Hide, Show }

    private bool InMatch, HidByMatch;

    /// <summary>True while the window is hidden only because the match hid it and nobody has touched it since.</summary>
    public bool HiddenByMatch => HidByMatch;

    /// <summary>The window was shown by someone other than the match (server Open, test hook): the match no longer owns it.</summary>
    public void NoteExternalShow() => HidByMatch = false;

    /// <summary>The window was hidden by someone other than the match (player close, server Close): it stays closed.</summary>
    public void NoteExternalHide() => HidByMatch = false;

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
