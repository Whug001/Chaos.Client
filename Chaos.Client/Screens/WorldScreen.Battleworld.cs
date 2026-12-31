using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Screens;

/// <summary>
///     Battleworld displays: only the match scoreboard overlay lives here. Snapshot/Open/Close/Notice/Records
///     belong to the lobby window and are ignored by this partial.
/// </summary>
public sealed partial class WorldScreen
{
    //built on the first Scoreboard, so players who never enter a match never build it
    private BattleworldScoreboardControl? BattleworldScoreboard;

    private void WireBattleworldScoreboard()
    {
        Game.Connection.OnBattleworldDisplay += HandleBattleworldDisplay;
        Game.Connection.StateChanged += HandleBattleworldStateChanged;
        Game.Connection.OnRedirectReceived += HandleBattleworldRedirect;
    }

    private void UnwireBattleworldScoreboard()
    {
        Game.Connection.OnBattleworldDisplay -= HandleBattleworldDisplay;
        Game.Connection.StateChanged -= HandleBattleworldStateChanged;
        Game.Connection.OnRedirectReceived -= HandleBattleworldRedirect;
    }

    private void HandleBattleworldDisplay(BattleworldDisplayArgs args)
    {
        //the world screen has not built its controls yet
        if (Root is null)
            return;

        if (args is not { Type: BattleworldDisplayType.Scoreboard, Scoreboard: { } board })
            return;

        if (board.Hidden)
        {
            BattleworldScoreboard?.Clear();

            return;
        }

        var overlay = EnsureBattleworldScoreboard();
        overlay.SetViewportBounds(WorldHud.ViewportBounds);
        overlay.Show(board, WorldState.PlayerName);
    }

    //a new connection starts with no overlay: disconnect, login arrival and any redirect (a server change)
    //all forget it. A map change inside the match reaches none of these, so the overlay survives it.
    private void HandleBattleworldStateChanged(ConnectionState _, ConnectionState newState)
    {
        if (newState is ConnectionState.Disconnected or ConnectionState.Login)
            BattleworldScoreboard?.Clear();
    }

    private void HandleBattleworldRedirect(RedirectInfo _) => BattleworldScoreboard?.Clear();

    /// <summary>Forgets the scoreboard overlay, as a Hidden scoreboard or a disconnect would.</summary>
    public void ClearBattleworldScoreboard() => BattleworldScoreboard?.Clear();

    /// <summary>Shows the overlay with sample data (the test-hook screenshot command).</summary>
    public string? ShowSampleBattleworldScoreboard()
    {
        if (Root is null)
            return "scoreboard requires a world screen";

        var overlay = EnsureBattleworldScoreboard();
        overlay.SetViewportBounds(WorldHud.ViewportBounds);
        overlay.Show(BattleworldScoreboardControl.Sample(WorldState.PlayerName), WorldState.PlayerName);

        return null;
    }

    private BattleworldScoreboardControl EnsureBattleworldScoreboard()
    {
        if (BattleworldScoreboard is not null)
            return BattleworldScoreboard;

        BattleworldScoreboard = new BattleworldScoreboardControl(WorldHud.ViewportBounds) { ZIndex = -1 };
        Root.AddChild(BattleworldScoreboard);

        return BattleworldScoreboard;
    }
}
