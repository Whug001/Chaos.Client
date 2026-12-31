#region
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Chaos.Packets;
#endregion

namespace Chaos.Client.Networking;

/// <summary>
///     Battleworld lobby display packets (opcode 193). Kept in its own partial so the scoreboard overlay and the
///     lobby window can each subscribe without either merge touching the other's dispatch.
/// </summary>
public sealed partial class ConnectionManager
{
    /// <summary>
    ///     Fired when a Battleworld display packet is received: snapshot, open, close, notice, scoreboard,
    ///     records or a chest find. Malformed packets decode as <see cref="BattleworldDisplayType.Invalid" /> and never fire.
    /// </summary>
    public event Action<BattleworldDisplayArgs>? OnBattleworldDisplay;

    private void HandleBattleworldDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<BattleworldDisplayArgs>(in pkt);

        if (args.Type == BattleworldDisplayType.Invalid)
            return;

        OnBattleworldDisplay?.Invoke(args);
    }
}
