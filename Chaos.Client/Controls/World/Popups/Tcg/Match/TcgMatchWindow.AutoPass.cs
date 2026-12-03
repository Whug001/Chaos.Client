using Chaos.Client.ViewModel;
using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Controls.World.Popups.Tcg.Match;

/// <summary>Automatically passes only after a response decision is visible and settled.</summary>
public sealed partial class TcgMatchWindow
{
    private const double AUTO_PASS_DELAY_MS = 800;

    private TcgDisplayArgs? AutoPassBoard;
    private TcgDisplayArgs? AutoPassSentBoard;
    private double AutoPassElapsedMs;

    private void SyncAutoPass(double elapsedMs)
    {
        if (!Visible || State.Spectating || (State.Ended is not null) || (State.Latest is not { } latest) || (Queue.Current is not null))
            return;

        if (!ReferenceEquals(AutoPassBoard, latest))
        {
            AutoPassBoard = latest;
            AutoPassSentBoard = null;
            AutoPassElapsedMs = 0;
        }

        if (ReferenceEquals(AutoPassSentBoard, latest))
            return;

        if (TcgMatchRules.AutoPassAction(latest, Catalog.Get) is not { } action)
            return;

        AutoPassElapsedMs += elapsedMs;

        if (AutoPassElapsedMs < AUTO_PASS_DELAY_MS)
            return;

        AutoPassSentBoard = latest;
        Raise(action);
    }

    private void ResetAutoPass()
    {
        AutoPassBoard = null;
        AutoPassSentBoard = null;
        AutoPassElapsedMs = 0;
    }
}
