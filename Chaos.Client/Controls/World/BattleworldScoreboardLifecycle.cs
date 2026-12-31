#region
using Chaos.Client.Networking.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     When the Battleworld scoreboard overlay is forgotten (and the next match starts compact again) versus kept.
///     Extracted from the screen's connection handlers — which need a live game to wire — so the decision itself is
///     unit-testable: disconnect, login arrival and any redirect forget it; an in-match map change reaches none of
///     those routes (the connection stays in the world state), so the overlay survives it.
/// </summary>
public static class BattleworldScoreboardLifecycle
{
    /// <summary>True when arriving in <paramref name="newState"/> starts with no overlay.</summary>
    public static bool ShouldForgetOnStateChange(ConnectionState newState)
        => newState is ConnectionState.Disconnected or ConnectionState.Login;

    /// <summary>True when a redirect (a server change) forgets the overlay.</summary>
    public static bool ShouldForgetOnRedirect() => true;

    /// <summary>
    ///     True when <paramref name="next"/> starts a new match relative to <paramref name="previous"/>: nothing was
    ///     shown, the game changed, or the players-left count jumped back up (inside a match it only falls).
    /// </summary>
    public static bool IsNewMatch(BattleworldScoreboard? previous, BattleworldScoreboard next)
    {
        if (previous is null)
            return true;

        if (!string.Equals(previous.GameName, next.GameName, StringComparison.Ordinal))
            return true;

        return next.PlayersLeft > previous.PlayersLeft;
    }

    /// <summary>
    ///     Top-right anchor for a panel of <paramref name="panelWidth"/> inside <paramref name="viewport"/>, clear of
    ///     the quest tracker (drop below it) and the effects strip (sit beside it, to its left). Pure geometry so the
    ///     placement rules are testable without a screen.
    /// </summary>
    public static Point PositionFor(Rectangle viewport, int panelWidth, Rectangle? questTracker, Rectangle? effects)
    {
        const int rightMargin = 6;
        const int top = 4;
        const int gap = 4;

        var y = viewport.Y + top;
        var rightEdge = viewport.Right - rightMargin;

        if ((questTracker is { } quest) && RangesOverlap(viewport.Right - rightMargin - panelWidth, panelWidth, quest.X, quest.Width))
            y = Math.Max(y, quest.Bottom + gap);

        if ((effects is { } fx) && (y < fx.Bottom))
            rightEdge = Math.Min(rightEdge, fx.X - gap);

        var x = Math.Clamp(rightEdge - panelWidth, viewport.X, Math.Max(viewport.X, viewport.Right - panelWidth));

        return new Point(x, y);
    }

    private static bool RangesOverlap(int aX, int aWidth, int bX, int bWidth)
        => (aX < bX + bWidth) && (bX < aX + aWidth);
}
