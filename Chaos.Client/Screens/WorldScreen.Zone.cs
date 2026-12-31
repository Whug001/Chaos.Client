using Chaos.Networking.Entities.Server;

namespace Chaos.Client.Screens;

public sealed partial class WorldScreen
{
    //a zone for the current map that arrived before the map's size was known; applied once the map is ready, never kept across a map change, a redirect or a disconnect
    private ZoneDisplayArgs? PendingZone;

    /// <summary>Game-loop-thread input for a later packet handler. Countdown never predicts damage locally.</summary>
    public void SetZone(int centerX, int centerY, int radius, int? nextRadius = null, double millisecondsUntilShrink = 0, double millisecondsUntilNextTile = 0)
        => AmbientEffects.Zone.State.Set(centerX, centerY, radius, nextRadius, millisecondsUntilShrink, millisecondsUntilNextTile);

    public void ClearZone()
    {
        PendingZone = null;
        AmbientEffects?.Zone.Clear();
    }

    private void HandleZoneDisplay(ZoneDisplayArgs args)
    {
        //a zone for another map is ignored entirely: it neither shows here nor clears this map's zone
        if (args.MapId != (ushort)CurrentMapId)
            return;

        if (!args.Active)
        {
            PendingZone = null;
            AmbientEffects?.Zone.Clear();
            return;
        }

        PendingZone = args;
        ApplyPendingZone();
    }

    private void ApplyPendingZone()
    {
        if (PendingZone is not { } pending)
            return;

        if (pending.MapId != (ushort)CurrentMapId)
        {
            PendingZone = null;
            return;
        }

        if ((AmbientEffects is null) || !AmbientEffects.Zone.State.HasMap)
            return;

        //consumed either way: a packet with bad values is dropped, never retried at the next map load
        PendingZone = null;

        try
        {
            SetZone(pending.CentreX, pending.CentreY, pending.Radius,
                    pending.HasNextRadius ? pending.NextRadius : null, pending.MsUntilShrink, pending.MsUntilNextTile);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException)
        {
            //a bad packet (preview not smaller, and the like) must never throw out of the packet handler
        }
    }
}
