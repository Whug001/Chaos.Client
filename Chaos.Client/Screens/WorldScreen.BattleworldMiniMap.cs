using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Chaos.Client.Screens;

/// <summary>The match mini-map: the server sends the markers, everything else on it the client already knows.</summary>
public sealed partial class WorldScreen
{
    //built on the first MiniMap, so players who never enter a match never build it
    private BattleworldMiniMapControl? BattleworldMiniMap;
    private MiniMapPlace? BattleworldPlace;
    private readonly RoomGloom BattleworldGloom = new();

    private void HandleBattleworldMiniMap(BattleworldDisplayArgs args)
    {
        if (Root is null || args is not { Type: BattleworldDisplayType.MiniMap, MiniMap: { } map })
            return;

        if (map.MapId != (ushort)CurrentMapId)
            return;

        BattleworldPlace = new MiniMapPlace(map.Width, map.Height, map.Inside, new Point(map.DoorX, map.DoorY), new Point(map.ExitX, map.ExitY))
        {
            Dark = map.Dark
        };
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
        {
            var tiles = MapTileColors.Build(MapFile);

            if (BattleworldPlace is { Width: > 0, Height: > 0 } place && place.Width <= MapFile.Width && place.Height <= MapFile.Height)
                control.SetMap(place.Width, place.Height, place.Crop(tiles, MapFile.Width));
            else
                control.SetMap(MapFile.Width, MapFile.Height, tiles);
        }
    }

    /// <summary>Forgets the mini-map: a new map, the end of the match, a redirect or a disconnect.</summary>
    public void ClearBattleworldMiniMap()
    {
        BattleworldMiniMap?.Clear();
        BattleworldPlace = null;
    }

    private void DrawBattleworldGloom(SpriteBatch spriteBatch, Matrix surfaceMatrix)
    {
        if (BattleworldPlace is not { Inside: true, Dark: true })
            return;

        spriteBatch.Begin(
            blendState: BlendState.NonPremultiplied,
            samplerState: GlobalSettings.Sampler,
            rasterizerState: ScissorRasterizerState,
            transformMatrix: surfaceMatrix);
        BattleworldGloom.Draw(spriteBatch, WorldHud.ViewportBounds);
        spriteBatch.End();
    }

    private BattleworldMiniMapControl EnsureBattleworldMiniMap()
    {
        if (BattleworldMiniMap is not null)
            return BattleworldMiniMap;

        var control = new BattleworldMiniMapControl(Device, WorldHud.ViewportBounds)
        {
            ZIndex = -1,
            ZoneProvider = () => AmbientEffects.Zone.State is { Current: { } zone } state
                ? OnOpenGround(new MiniMapZone(zone.CenterX, zone.CenterY, zone.Radius, state.Preview?.Radius))
                : null,
            PlayerProvider = () => WorldState.GetPlayerEntity() is { } player
                ? BattleworldPlace?.Player(new Point(player.TileX, player.TileY)) ?? new Point(player.TileX, player.TileY)
                : null
        };
        //both live in the top left corner: the messages move under the map while it shows
        control.VisibilityChanged += _ => DockSystemMessages();
        Root!.AddChild(control);
        BattleworldMiniMap = control;

        return control;
    }

    private MiniMapZone OnOpenGround(MiniMapZone zone) => BattleworldPlace?.Zone(zone) ?? zone;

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
