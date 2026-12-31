using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Screens;

/// <summary>The lobby's public games panel. It works without the host window, so its answers go to the chat lines.</summary>
public sealed partial class WorldScreen
{
    //built on the first Queues, so players who never visit Battleworld never build it
    private BattleworldQueuesControl? BattleworldQueues;
    private uint BattleworldQueueAction;

    private void HandleBattleworldQueues(BattleworldDisplayArgs args)
    {
        if (Root is null || args.Queues is not { } queues)
            return;

        var control = EnsureBattleworldQueues();
        control.SetViewportBounds(WorldHud.ViewportBounds);

        if (!AwaitingMapData)
            control.SetMap(CurrentMapId);

        control.Show(queues);
    }

    //the panel itself shows a success; only a refusal needs words
    private void NoteBattleworldQueueAnswer(BattleworldNotice notice)
    {
        if (notice.ActionSequence == 0 || notice.ActionSequence != BattleworldQueueAction)
            return;

        BattleworldQueueAction = 0;

        if (!notice.Success && !string.IsNullOrWhiteSpace(notice.Text))
        {
            WorldState.Chat.AddOrangeBarMessage(notice.Text);
            SystemMessagePane.AddMessage(notice.Text);
        }
    }

    private void SendBattleworldQueueAction(BattleworldActionType type, string? gameKey = null)
    {
        var args = BattleworldState.BuildQueueAction(type, gameKey);
        BattleworldQueueAction = args.Sequence;
        SendBattleworldAction(args);
    }

    private BattleworldQueuesControl EnsureBattleworldQueues()
    {
        if (BattleworldQueues is not null)
            return BattleworldQueues;

        var control = new BattleworldQueuesControl(WorldHud.ViewportBounds) { ZIndex = -1 };
        control.JoinRequested += key => SendBattleworldQueueAction(BattleworldActionType.QuickMatch, key);
        control.LeaveRequested += () => SendBattleworldQueueAction(BattleworldActionType.LeaveQueue);
        control.VisibilityChanged += _ => DockSystemMessages();
        Root!.AddChild(control);
        BattleworldQueues = control;

        return control;
    }
}
