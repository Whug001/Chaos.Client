using Chaos.Client.Controls.World;
using Chaos.Client.ViewModel;
using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Screens;

/// <summary>The banner that says who won a Battleworld match.</summary>
public sealed partial class WorldScreen
{
    //built on the first Winner, so players who never finish a match never build it
    private BattleworldWinnerControl? BattleworldWinner;

    private void HandleBattleworldWinner(BattleworldDisplayArgs args)
    {
        if (Root is null || args.Winner is not { } winner)
            return;

        if (BattleworldWinner is null)
        {
            BattleworldWinner = new BattleworldWinnerControl(WorldHud.ViewportBounds) { ZIndex = -1 };
            Root.AddChild(BattleworldWinner);
        }

        BattleworldWinner.SetViewportBounds(WorldHud.ViewportBounds);
        BattleworldWinner.Show(winner);
        Game.SoundSystem.PlaySound(winner.Won ? TcgSounds.VICTORY : TcgSounds.BELL);
    }
}
