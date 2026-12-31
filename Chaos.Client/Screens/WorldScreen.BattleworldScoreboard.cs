using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Screens;

/// <summary>The Battleworld match scoreboard overlay. WorldScreen.Battleworld.cs receives the packets and decides when it is forgotten.</summary>
public sealed partial class WorldScreen
{
    //built on the first Scoreboard, so players who never enter a match never build it
    private BattleworldScoreboardControl? BattleworldScoreboard;

    private void HandleBattleworldScoreboard(BattleworldDisplayArgs args)
    {
        //the world screen has not built its controls yet
        if (Root is null)
            return;

        if (args is not { Type: BattleworldDisplayType.Scoreboard, Scoreboard: { } board })
            return;

        if (board.Hidden)
        {
            BattleworldScoreboard?.Clear();
            //match over: no find may still be flying out of its chest
            ClearChestFinds();
            ClearBattleworldMiniMap();

            return;
        }

        //knocked out of the match: any flight ends cleanly, its slot icon reappears at once
        var rows = board.Rows?.Items;
        for (var i = 0; i < (rows?.Count ?? 0); i++)
            if (rows![i].State == BattleworldScoreState.Out
                && string.Equals(rows[i].Name, WorldState.PlayerName, StringComparison.Ordinal))
                ClearChestFinds();

        var overlay = EnsureBattleworldScoreboard();
        overlay.SetViewportBounds(WorldHud.ViewportBounds);
        overlay.Show(board, WorldState.PlayerName);
    }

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

        BattleworldScoreboard = new BattleworldScoreboardControl(WorldHud.ViewportBounds)
        {
            ZIndex = -1,
            //the board docks top-right and steps below/beside these neighbours whenever they show
            QuestTrackerBoundsProvider = () => QuestTracker.Visible ? QuestTracker.ScreenBounds : null,
            EffectsBoundsProvider = () => WorldHud.EffectBar.Visible ? WorldHud.EffectBar.ScreenBounds : null
        };
        //in a match there is no host to click: this is the way to Leave match and Stop watching
        BattleworldScoreboard.MenuRequested += () => SendBattleworldAction(BattleworldState.BuildOpen());
        Root!.AddChild(BattleworldScoreboard);

        return BattleworldScoreboard;
    }
}
