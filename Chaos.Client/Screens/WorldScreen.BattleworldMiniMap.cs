using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Screens;

/// <summary>The match mini-map: the server sends the markers, everything else on it the client already knows.</summary>
public sealed partial class WorldScreen
{
    //built on the first MiniMap, so players who never enter a match never build it
    private BattleworldMiniMapControl? BattleworldMiniMap;

    private void HandleBattleworldMiniMap(BattleworldDisplayArgs args)
    {
        if (Root is null || args is not { Type: BattleworldDisplayType.MiniMap, MiniMap: { } map })
            return;

        if (map.MapId != (ushort)CurrentMapId)
            return;

        var control = EnsureBattleworldMiniMap();
        control.SetViewportBounds(WorldHud.ViewportBounds);
        control.Show(map.Markers.Items);

        //otherwise FinalizeMapLoad paints it once the server has delivered the map
        if (!control.HasMap && !AwaitingMapData)
            PaintBattleworldMiniMap();
    }

    private void PaintBattleworldMiniMap()
    {
        if (MapFile is not null && BattleworldMiniMap is { Visible: true, HasMap: false } control)
            control.SetMap(MapFile.Width, MapFile.Height, MapTileColors.Build(MapFile));
    }

    /// <summary>Forgets the mini-map: a new map, the end of the match, a redirect or a disconnect.</summary>
    public void ClearBattleworldMiniMap() => BattleworldMiniMap?.Clear();

    private BattleworldMiniMapControl EnsureBattleworldMiniMap()
    {
        if (BattleworldMiniMap is not null)
            return BattleworldMiniMap;

        var control = new BattleworldMiniMapControl(Device, WorldHud.ViewportBounds)
        {
            ZIndex = -1,
            ZoneProvider = () => AmbientEffects.Zone.State is { Current: { } zone } state
                ? new MiniMapZone(zone.CenterX, zone.CenterY, zone.Radius, state.Preview?.Radius)
                : null,
            PlayerProvider = () => WorldState.GetPlayerEntity() is { } player ? new Point(player.TileX, player.TileY) : null
        };
        //both live in the top left corner: the messages move under the map while it shows
        control.VisibilityChanged += _ => DockSystemMessages();
        Root!.AddChild(control);
        BattleworldMiniMap = control;

        return control;
    }

    private void DockSystemMessages()
    {
        var viewport = WorldHud.ViewportBounds;
        SystemMessagePane.SetViewportBounds(viewport);

        if (BattleworldMiniMap is { Visible: true } map)
            SystemMessagePane.Y = map.Y + map.Height;
        else if (BattleworldQueues is { Visible: true } queues)
            SystemMessagePane.Y = queues.Y + queues.Height;
    }
}
