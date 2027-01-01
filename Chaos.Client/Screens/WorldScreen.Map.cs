#region
using Chaos.Client.Chat;
using Chaos.Client.Collections;
using Chaos.Client.Data;
using Chaos.Client.Systems;
using Chaos.Client.Systems.College;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Networking.Entities.Server;
using Chaos.Pathfinding;
using DALib.Cryptography;
using DALib.Data;
using DALib.Extensions;
using Pathfinder = Chaos.Pathfinding.Pathfinder;
using TileFlags = DALib.Definitions.TileFlags;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;
#endregion

namespace Chaos.Client.Screens;

public sealed partial class WorldScreen
{
    #region Map Assembly
    private void HandleUserId(uint id, Chaos.DarkAges.Definitions.BaseClass baseClass)
    {
        WorldState.PlayerEntityId = id;

        //the UserId packet arrives as part of world entry, so unlike the SelfProfile packet (which only
        //comes when the status book is opened) this is always available for the launcher card.
        WorldState.BaseClass = baseClass;
    }

    private void HandleMapInfo(MapInfoArgs args)
    {
        //a new map ends any chest-find flight mid-air; its start tile point belongs to the old map
        if (args.MapId != CurrentMapId)
            ClearChestFinds();

        //before anything else: a different map id drops the old map's banner posts, a refresh keeps them
        WorldState.TownBannerPosts.OnMapInfo(args.MapId);

        LeaveSeatedUi();
        SeatedView.Reset();

        WorldMap.HideMap();
        
        //same map (refresh) — skip expensive teardown, just clear transient entity state. checksum must
        //also match: a server-side map edit reuses the same id but changes the bytes, so a mismatch means
        //the cached MapFile is stale and we have to take the full reload path.
        if ((args.MapId == CurrentMapId) && (args.CheckSum == CurrentMapCheckSum) && MapFile is not null)
        {
            ClearTransientState();

            //re-evaluate darkness and weather only if the flag actually changed. map info carries only the low
            //byte, so keep the ambient-effect bits above it — the SetMapEffects packet right behind updates those
            var newFlags = (MapFlags)args.Flags | (CurrentMapFlags & AmbientEffects.EXTENDED_FLAGS);

            if (newFlags != CurrentMapFlags)
            {
                CurrentMapFlags = newFlags;
                DarknessRenderer.OnMapChanged(args.MapId, CurrentMapFlags.HasFlag(MapFlags.Darkness));
                WeatherRenderer.OnMapChanged(MapEffectFilter.Visible(CurrentMapFlags));

                //same map, flag toggled live (e.g. /mapFlag) — fade effects in/out and let an in-flight strike finish
                AmbientEffects.Apply(MapEffectFilter.Visible(CurrentMapFlags), immediate: false);
            }

            SnapAmbientEffects = false;
            ApplyPendingZone();

            WorldState.CurrentZoneName = args.Name ?? string.Empty;
            UpdateHuds(HudOps.SetZoneName, WorldState.CurrentZoneName);

            return;
        }

        //new map — dispose old caches, load fresh mapfile from local files. A zone kept for this map
        //survives the clear until its size is set below, then applies (see ApplyPendingZone) instead of being lost.
        var pendingZone = PendingZone;
        ClearZone();
        AmbientEffects.Zone.State.SetMap(args.Width, args.Height);
        PendingZone = pendingZone;
        ClearBattleworldMiniMap();
        BattleworldQueues?.SetMap(null);
        BattleworldWinner?.Clear();
        TownMapControl.Hide();

        //pins from the old map would sit on the new map's image until the server's next list arrives
        WorldState.GroupPositions.Clear();

        //a bank window left open across a map change would let a player bank from anywhere, breaking the server's
        //assumption that everyone sharing a guild bank is standing on the same map. Hide() also clears the state.
        Bank.Hide();

        //same reasoning as Bank.Hide() above: a slot machine panel left open across a map change would keep
        //showing a machine the player is no longer anywhere near. WorldState.SlotMachine.Clear() (called from
        //WorldState.Clear() below via ClearTransientState) only resets the ViewModel's fields -- it does not
        //touch Visible or the panel's own cached label/reel textures, so it cannot close this on its own. Hide()
        //is what actually does that (and clears the ViewModel too, same as Bank's).
        Slots.Hide();

        //same reasoning as Slots.Hide() immediately above, for the gilded spindle wheel.
        Spindle.Hide();

        //a map change ends any lock session; Hide tells the server, which has already dropped it
        LockpickWindow.Hide();

        //and any line that was still in the water
        FishingWindow.Hide();
        RubbingWindow.Hide();

        //the server ends a crafting session by reach, so nothing to send
        HideCraftingWindows();

        //the round on the old map already let this carver go; nothing to send
        PumpkinWindow.Hide();

        //a tune from the old map (the composer, a reader, the gallery or a class showing) ends with it
        Game.TunePlayer.Stop();

        //a class quiz or debate belongs to its room; the room sends it again on the way back in
        CloseClassTools();
        ResetWorkMarks();
        TcgBattleMarks.Clear();
        TcgSpectatePrompt?.Hide();

        //a forgotten bout question must not survive the warp: Yes would send a bout for a player left behind
        TamerBoutPrompt?.Hide();
        TamerBoutTarget = null;

        //windows tied to the old map go without telling the server: the close already happened
        //map-side (Hide/CloseFromServer/Close send nothing here; the server re-sends on the way back in)
        CommissionBoardWindow?.Hide();
        HideTcgWindows();
        WarRoom?.Hide();
        HallBattleOffer?.Close();

        //the bar belongs to the battle on its own map: a move anywhere else clears it, and the server
        //re-sends Bar while the battle runs
        if (args.MapId != HallBattleBarMapId)
            HallBattleBar?.Clear();

        //a spectator who leaves the match map stops watching; a same-map refresh (above) keeps the window
        if ((args.MapId != CurrentMapId) && (TcgMatchWindow?.Spectating ?? false))
            TcgMatchWindow.Hide();

        ResetCollegeWall(CollegeRoomLayouts.IsLayoutSwap(CurrentMapId, args.MapId));

        //and for the poker table, with one difference that matters: PokerTableControl.Hide() fires Closed, which
        //sends the server a Close. That is right for a map change -- the seat tile has already lost this player
        //and will stand them up on its next poll, so the server either does that a tick early or answers
        //NotSeated to a panel that is already gone. It is NOT right for the same-map refresh above: the player
        //is still on the tile and still seated, and a Close there would forfeit whatever they have in the pot.
        //That branch leaves the panel alone, and WorldState.Clear() leaves WorldState.PokerTable alone for the
        //same reason.
        Poker.Hide();

        //the fitting room belongs to its mirror tile; the window sends nothing, so it just goes
        FittingRoom.Hide();
        //the vat's session is the server's to end; hiding here sends no Close, like the server's own Close
        DyeShop.Hide();
        MountWindow?.Hide();
        EffectWindow?.Hide();
        //leaving Undine already drops the hunter on the server, so no Leave is sent
        TurkeyShootWindow?.CloseFromServer();
        BrassRingWindow?.Close();
        CannonFairWindow?.Close();
        WorldState.FittingRoom.Clear();
        WorldState.DyeShop.Clear();

        //a new map starts with no stage lighting; a same-map refresh (above) deliberately keeps it
        ResetStageLighting();
        ResetCinema();
        ResetMirrors();
        ResetTumbleTower();
        ResetCauseway();
        ResetGlassWay();
        ResetKartRace();
        ResetCraneControls();
        ResetGuildHallEditor();
        MapRenderer.Dispose();
        MapRenderer = new MapRenderer();

        //tower floors share one map number with a new layout each time, so a file on disk is never the right floor
        MapFile = MapStreaming.IsStreamed(args.MapId)
            ? null
            : LoadMapFile(
                args.MapId,
                args.Width,
                args.Height,
                args.CheckSum);
        MapPreloaded = false;
        AmbientEffects.SetMapSurface(null);
        Lighting.SetMapLanterns(null);

        //see HandleMapChangePending — MapPathfinder's grid no longer matches MapFile's dimensions, so any right-click
        //arriving before FinalizeMapLoad would index the old PathNodes[,] out of bounds
        MapPathfinder = null;
        MapDoorTiles = [];
        AwaitingMapData = false;
        CurrentMapId = args.MapId;
        CurrentMapCheckSum = args.CheckSum;
        CurrentMapFlags = (MapFlags)args.Flags;
        ApplyPendingZone();
        MapLoading.Show();

        //local file missing, corrupt, or checksum mismatch — request from server
        if (MapFile is null)
        {
            MapFile = new MapFile(args.Width, args.Height);
            InitializeEmptyTiles(MapFile);
            AwaitingMapData = true;
            Game.Connection.RequestMapData();
        } else
        {
            //snapshot tab-map walls from pristine disk state before any DoorArgs can mutate the foreground tiles.
            //FinalizeMapLoad's later rebuild of the pathfinder intentionally reflects door state, but the tab map
            //must stay tied to the raw mapfile so clicking a door does not change how the map looks on (Tab).
            TabMapRenderer.Generate(Device, MapFile);
        }

        //clear entity + renderer caches for the new map
        ClearTransientState();
        Game.EffectRenderer.Clear();
        Game.CreatureRenderer.Clear();
        Game.AislingRenderer.ClearCache();
        Game.AislingRenderer.ClearTintedCache();
        Game.AislingRenderer.ClearLayerImageCache();
        Game.ItemRenderer.Clear();

        //reset darkness state and load hea light map for the new map
        DarknessRenderer.OnMapChanged(args.MapId, CurrentMapFlags.HasFlag(MapFlags.Darkness));
        WeatherRenderer.OnMapChanged(MapEffectFilter.Visible(CurrentMapFlags));

        //new map — snap the ambient effects so the previous map's don't linger over this one. map info carries no
        //ambient-effect bits above the low byte; the SetMapEffects packet right behind snaps those in
        AmbientEffects.Apply(MapEffectFilter.Visible(CurrentMapFlags), immediate: true);
        SnapAmbientEffects = true;

        WorldState.CurrentZoneName = args.Name ?? string.Empty;
        UpdateHuds(HudOps.SetZoneName, WorldState.CurrentZoneName);
        UpdateHuds(HudOps.ShowPersistentMessage, string.Empty);
    }

    private void ClearTransientState()
    {
        WorldState.Clear();
        Game.AislingRenderer.ClearCompositeCache();
        Overlays.Clear();
        DebugRenderer.Clear();
        NpcSession.HideAll();
        Pathfinding.Clear();
        GroupHighlightedIds.Clear();
        Game.AislingRenderer.ClearGroupTintCache();
        Game.CreatureRenderer.ClearTintCaches();
    }

    private void HandleMapData(MapDataArgs args)
    {
        if (MapFile is null)
            return;

        var y = args.CurrentYIndex;

        if (y >= MapFile.Height)
            return;

        //each tile is 6 bytes: bg(2 be), lfg(2 be), rfg(2 be)
        var data = args.MapData;
        var tileCount = Math.Min(data.Length / 6, MapFile.Width);

        for (var x = 0; x < tileCount; x++)
        {
            var offset = x * 6;
            var background = (short)((data[offset] << 8) | data[offset + 1]);
            var leftForeground = (short)((data[offset + 2] << 8) | data[offset + 3]);
            var rightForeground = (short)((data[offset + 4] << 8) | data[offset + 5]);

            MapFile.Tiles[x, y] = new MapTile
            {
                Background = background,
                LeftForeground = leftForeground,
                RightForeground = rightForeground
            };
        }

        //last row received — save to disk and finalize
        if (AwaitingMapData && (y >= (MapFile.Height - 1)))
        {
            AwaitingMapData = false;

            //snapshot tab-map walls from pristine server-delivered state before any DoorArgs can mutate tiles
            TabMapRenderer.Generate(Device, MapFile);
            if (!MapStreaming.IsStreamed(CurrentMapId))
                SaveMapFile(CurrentMapId);
            FinalizeMapLoad();
        }
    }

    private void HandleMapLoadComplete()
    {
        //when awaiting server map data, ignore this — finalizemapload will be called from handlemapdata
        if (AwaitingMapData)
            return;

        FinalizeMapLoad();
    }

    private void FinalizeMapLoad()
    {
        HallTilesDirty = false;

        if (MapFile is null)
            return;

        //rooms of houses lie in an otherwise empty part of the map: no zone is drawn where there is no floor
        var ground = MapFile;
        AmbientEffects?.Zone.State.SetGround((x, y) => ground.Tiles[x, y].Background > 0);
        PaintBattleworldMiniMap();
        BattleworldQueues?.SetMap(CurrentMapId);

        if (!MapPreloaded)
        {
            MapRenderer.PreloadMapTiles(
                Device,
                MapFile,
                MapLoading.SetProgress,
                static id => DoorTable.GetVariants((short)id).Select(static v => (int)v));

            (var pathfinder, var waterTiles, var doorTiles) = BuildPathfinder(MapFile);
            MapPathfinder = pathfinder;
            MapWaterTiles = waterTiles;
            MapDoorTiles = doorTiles;
            Lighting.SetMapLanterns(MapFile);
            RefreshAmbientMapSurface();
            MapPreloaded = true;
        }

        ApplyPendingZone();
        MapLoading.Hide();
        FollowPlayerCamera();
        Game.GcRequested = true;
    }

    private void RefreshAmbientMapSurface()
    {
        var ground = DataContext.Tiles.GroundAttributes;

        AmbientEffects.SetMapSurface(
            MapSurface.Build(
                CurrentMapId,
                MapFile!,
                IsTileWall,
                id => DoorTable.IsDoorTileId((short)id),
                id => ground.TryGetValue(id, out var attribute) && attribute.IsWalkBlocking,
                MapRenderer.GetForegroundHeight));
    }

    /// <summary>
    ///     Re-runs the player's map effect filter over the current map, after a box in F4's "Triggering or Unsettling
    ///     Map Effects" section changes. Snaps rather than fades: a player hiding lightning wants the flash gone now.
    /// </summary>
    private void ReapplyMapEffects()
    {
        var visible = MapEffectFilter.Visible(CurrentMapFlags);
        WeatherRenderer.OnMapChanged(visible);
        AmbientEffects.Apply(visible, immediate: true);
    }

    /// <summary>
    ///     The chat filter mode changed (the F4 dropdown echoes back through the server): re-render kept chat
    ///     history, orange bar history, and message pane lines from their originals plus tags so old lines follow
    ///     the new mode. Translated lines keep their display (see <see cref="ViewModel.Chat.ReapplyFilter" />).
    /// </summary>
    private void HandleChatFilterModeChanged(SettingKey key, bool value)
    {
        if (key != SettingKey.ChatFilterMode)
            return;

        var mode = WorldState.UserOptions.ChatFilterMode;
        WorldState.Chat.ReapplyFilter(mode, FantasyDictionary.Default);
        SystemMessagePane.ReapplyFilter(mode, FantasyDictionary.Default);
    }

    /// <summary>F4 "Show quest tracker" takes hold straight away: no relog or HUD swap needed.</summary>
    private void HandleQuestTrackerSettingChanged(SettingKey key, bool value)
    {
        if (key != SettingKey.ShowQuestTracker)
            return;

        QuestTracker.Refresh();
    }

    private void HandleMapEffectSettingChanged(SettingKey key, bool value)
    {
        if (MapEffectFilter.Keys.Contains(key))
            ReapplyMapEffects();
    }

    /// <summary>
    ///     Builds the static pathfinder grid. Tiles whose foreground is a door (either side) are pulled out of the wall set
    ///     and returned in <c>doorTiles</c> so <see cref="GetPathfindingBlockedPoints" /> can re-evaluate each on every
    ///     <c>FindPath</c> call against the live foreground state — this keeps the grid immutable while still reflecting
    ///     runtime door toggles. A static decoration that happens to use a door-side id is harmlessly captured and will be
    ///     re-blocked each call because <see cref="IsTileWall" /> always returns true for it.
    /// </summary>
    private static (Pathfinder Pathfinder, List<IPoint> WaterTiles, List<Point> DoorTiles) BuildPathfinder(MapFile mapFile)
    {
        var gndAttrs = DataContext.Tiles.GroundAttributes;
        var walls = new List<IPoint>();
        var waterTiles = new List<IPoint>();
        var doorTiles = new List<Point>();

        for (var y = 0; y < mapFile.Height; y++)
            for (var x = 0; x < mapFile.Width; x++)
            {
                var tile = mapFile.Tiles[x, y];

                if (DoorTable.IsDoorTileId(tile.LeftForeground) || DoorTable.IsDoorTileId(tile.RightForeground))
                {
                    doorTiles.Add(new Point(x, y));

                    continue;
                }

                if (IsTileWall(tile.LeftForeground) || IsTileWall(tile.RightForeground))
                    walls.Add(new Point(x, y));
                else if (gndAttrs.TryGetValue(tile.Background, out var gndAttr) && gndAttr.IsWalkBlocking)
                    waterTiles.Add(new Point(x, y));
            }

        var pathfinder = new Pathfinder(
            new GridDetails
            {
                Width = mapFile.Width,
                Height = mapFile.Height,
                Walls = walls,
                BlockingReactors = []
            });

        return (pathfinder, waterTiles, doorTiles);
    }

    /// <summary>
    ///     Returns the current set of blocked points for pathfinding: entity positions, currently-closed doors (evaluated
    ///     on the fly from the live tile state so recent HandleDoor swaps are reflected), plus water tiles when the swim
    ///     gate is active and the player can't swim. GMs bypass all blocking.
    /// </summary>
    private List<IPoint> GetPathfindingBlockedPoints()
    {
        if (IsGameMaster)
            return [];

        var blocked = WorldState.GetBlockedPoints();
        blocked.AddRange(WorldState.TownBannerPosts.BlockedPoints);

        if (GlobalSettings.RequireSwimmingSkill && !WorldState.SkillBook.HasSkillByName("swimming"))
            blocked.AddRange(MapWaterTiles);

        if (MapFile is not null)
            foreach (var door in MapDoorTiles)
            {
                var tile = MapFile.Tiles[door.X, door.Y];

                if (IsTileWall(tile.LeftForeground) || IsTileWall(tile.RightForeground))
                    blocked.Add(door);
            }

        return blocked;
    }

    private bool IsTileOnMap(int tileX, int tileY)
        => MapFile is not null && (tileX >= 0) && (tileY >= 0) && (tileX < MapFile.Width) && (tileY < MapFile.Height);

    /// <summary>
    ///     True when the foreground is a walk-blocking wall. Authoritative source is <c>sotp.dat</c>, indexed by the tile's
    ///     current fgIndex (after any door-swap from <see cref="HandleDoor" />). Door open/closed state is tracked entirely
    ///     by mutating the tile's fgIndex — the open-side id's SOTP byte carries the correct walkability, so no override
    ///     is needed. Jambs and frame pieces of multi-tile doors are not in <see cref="DoorTable" /> and correctly stay
    ///     walls in both states.
    /// </summary>
    private static bool IsTileWall(int fgIndex)
    {
        if (fgIndex <= 0)
            return false;

        var sotpIndex = fgIndex - 1;
        var sotpData = DataContext.Tiles.SotpData;

        if (sotpIndex >= sotpData.Length)
            return false;

        return (sotpData[sotpIndex] & TileFlags.Wall) != 0;
    }

    private bool IsTileWallBlocked(int tileX, int tileY)
    {
        if (MapFile is null)
            return false;

        if ((tileX < 0) || (tileY < 0) || (tileX >= MapFile.Width) || (tileY >= MapFile.Height))
            return false;

        var tile = MapFile.Tiles[tileX, tileY];

        return IsTileWall(tile.LeftForeground) || IsTileWall(tile.RightForeground) || WorldState.TownBannerPosts.Blocks(tileX, tileY);
    }

    private bool IsTilePassable(int tileX, int tileY)
    {
        if (MapFile is null)
            return true;

        //check wall tiles (foreground sotp data)
        var tile = MapFile.Tiles[tileX, tileY];

        if (IsTileWall(tile.LeftForeground) || IsTileWall(tile.RightForeground))
            return false;

        //a town banner post stands like a wall
        if (WorldState.TownBannerPosts.Blocks(tileX, tileY))
            return false;

        //check gndattr walk-blocking (deep water tiles) — only when swim gate active and player can't swim
        if (GlobalSettings.RequireSwimmingSkill
            && !IsGameMaster
            && !WorldState.SkillBook.HasSkillByName("swimming")
            && DataContext.Tiles.GroundAttributes.TryGetValue(tile.Background, out var gndAttr)
            && gndAttr.IsWalkBlocking)
            return false;

        //check entities at the destination tile
        if (WorldState.HasBlockingEntityAt(tileX, tileY, WorldState.PlayerEntityId))
            return false;

        return true;
    }

    internal static MapFile? LoadMapFile(
        int mapId,
        int width,
        int height,
        ushort serverCheckSum)
    {
        var path = Path.Combine(DataContext.DataPath, "maps", $"lod{mapId}.map");

        if (!File.Exists(path))
            return null;

        try
        {
            var fileBytes = File.ReadAllBytes(path);

            if (fileBytes.Length != (width * height * 6))
                return null;

            if (CRC16.Calculate(fileBytes) != serverCheckSum)
                return null;

            //parse in-place — file format is le int16 x3 per tile, y-major x-minor
            var mapFile = new MapFile(width, height);
            var index = 0;

            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var background = (short)(fileBytes[index] | (fileBytes[index + 1] << 8));
                    var leftForeground = (short)(fileBytes[index + 2] | (fileBytes[index + 3] << 8));
                    var rightForeground = (short)(fileBytes[index + 4] | (fileBytes[index + 5] << 8));
                    index += 6;

                    mapFile.Tiles[x, y] = new MapTile
                    {
                        Background = background,
                        LeftForeground = leftForeground,
                        RightForeground = rightForeground
                    };
                }

            return mapFile;
        } catch
        {
            return null;
        }
    }

    private void SaveMapFile(int mapId)
    {
        var path = Path.Combine(DataContext.DataPath, "maps", $"lod{mapId}.map");
        MapFile!.Save(path);
    }

    private void HandleLocationChanged(int x, int y)
    {
        UpdateHuds(HudOps.SetCoords, x, y);

        var player = WorldState.GetPlayerEntity();

        if (player is null)
            return;

        //if the server position matches, nothing to reconcile
        if ((player.TileX == x) && (player.TileY == y))
            return;

        //server-authoritative position correction — snap and reset visuals.
        //InFlightWalkAcks is intentionally NOT touched: any acks the server still owes us for walks
        //we predicted will arrive after this Location and drain the counter naturally as no-ops.
        //Clearing the counter here would turn those legitimate acks into "unmatched" acks that fall
        //through HandleClientWalkResponse's rubberband path and undo the snap we just applied —
        //which is exactly the F5-during-walk symptom.
        QueuedWalkDirection = null;
        player.TileX = x;
        player.TileY = y;
        WorldState.MarkSortDirty();
        AnimationSystem.ResetToIdle(player);
        Pathfinding.Clear();
        FollowPlayerCamera();
    }

    /// <summary>
    ///     Sets Camera.Offset for the current HUD. Both HUD MAP rects share the same X origin and width; only the height
    ///     differs (large is ~116px taller, extending downward). The small HUD is calibrated to (-28, 24). The large HUD uses
    ///     (-28, -4) so the player appears ~30px lower than the small HUD on screen — not the naive ~58px that a fixed
    ///     viewport-relative offset would produce.
    /// </summary>
    private void UpdateCameraOffset(XnaRectangle viewport)
    {
        _ = viewport;
        Camera.Offset = WorldHud == SmallHud ? new XnaVector2(-28, 24) : new XnaVector2(-28, -4);
    }

    /// <summary>
    ///     Updates camera position to follow the player entity's visual position, including walk interpolation offset. In
    ///     rough scroll mode, only updates at fixed intervals for a choppier look.
    /// </summary>
    private void HandleGiantStep(uint entityId)
    {
        var player = WorldState.GetPlayerEntity();
        var entity = WorldState.GetEntity(entityId);

        if ((player is null) || (entity is null))
            return;

        //chebyshev distance on tile coordinates; only nearby steps shake the camera
        if (Math.Max(Math.Abs(player.TileX - entity.TileX), Math.Abs(player.TileY - entity.TileY)) > 8)
            return;

        GiantShake.Trigger(TumbleClock.Now);
    }

    private void FollowPlayerCamera()
    {
        if (MapFile is null)
            return;

        if (TryKartCameraTarget(out var kartCamera))
        {
            Camera.Position = kartCamera;

            return;
        }

        var player = WorldState.GetPlayerEntity();

        if (player is null)
            return;

        //on the crane's control plate the camera looks at the claw pit, not the operator
        if (CraneCamera.TryTarget(CurrentMapId, player.TileX, player.TileY, out var pitX, out var pitY))
        {
            var low = Camera.TileToWorld((int)pitX, (int)pitY, MapFile.Height);
            var high = Camera.TileToWorld((int)pitX + 1, (int)pitY + 1, MapFile.Height);
            Camera.Position = (low + high) / 2;

            return;
        }

        var tileWorld = Camera.TileToWorld(player.TileX, player.TileY, MapFile.Height);
        Camera.Position = tileWorld + player.VisualOffset;
    }

    private static void InitializeEmptyTiles(MapFile mapFile)
    {
        for (var y = 0; y < mapFile.Height; y++)
            for (var x = 0; x < mapFile.Width; x++)
                mapFile.Tiles[x, y] = new MapTile();
    }
    #endregion
}
