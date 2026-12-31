#region
using Chaos.Networking.Entities.Server;
using Chaos.Packets;
#endregion

namespace Chaos.Client.Networking;

/// <summary>
///     Safe-zone display packets (opcode 194), kept beside the Battleworld display partial: the converter is
///     auto-registered with the other server converters, so only the dispatch and the event live here.
/// </summary>
public sealed partial class ConnectionManager
{
    /// <summary>
    ///     Fired when a zone display packet is received: an active zone (centre, radius, optional preview and
    ///     countdown) or an inactive one that clears the zone for that map.
    /// </summary>
    public event Action<ZoneDisplayArgs>? OnZoneDisplay;

    private void HandleZoneDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<ZoneDisplayArgs>(in pkt);

        OnZoneDisplay?.Invoke(args);
    }
}
