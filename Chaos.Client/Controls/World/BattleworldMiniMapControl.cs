#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Screens;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     The Battle Royale mini-map, top left: the whole map, the safe zone and its next border, houses, shrines, living monsters,
///     teammates and the player. The server never sends opponents. It takes no clicks: the world under it stays clickable.
/// </summary>
public sealed class BattleworldMiniMapControl : UIPanel
{
    private const int MARGIN = 4;
    //clears the vines along the left edge of the screen
    private const int LEFT_MARGIN = 10;
    private const double BLINK_SECONDS = 0.8;

    private static readonly Color Asleep = new(200, 190, 240);
    private static readonly Color Waking = new(255, 170, 60);
    private static readonly Color Awake = new(255, 232, 90);
    private static readonly Color Spent = new(70, 66, 76);
    private static readonly Color Monster = new(235, 50, 45);
    private static readonly Color Teammate = new(90, 225, 110);
    private static readonly Color HouseRoof = new(255, 150, 60);
    private static readonly Color HouseWall = new(255, 225, 170);

    private readonly GraphicsDevice Device;
    private BattleworldMiniMapPainter? Painter;
    private Texture2D? Texture;
    private MiniMapZone? PaintedZone;
    private IReadOnlyList<BattleworldMarker> Markers = [];
    private double Clock;

    public BattleworldMiniMapControl(GraphicsDevice device, Rectangle viewport)
    {
        Device = device;
        Name = "BattleworldMiniMap";
        Width = BattleworldMiniMapPainter.WIDTH;
        Height = BattleworldMiniMapPainter.HEIGHT;
        Visible = false;
        IsHitTestVisible = false;
        IsPassThrough = true;
        SetViewportBounds(viewport);
    }

    /// <summary>The safe zone right now, or null while there is none.</summary>
    public Func<MiniMapZone?>? ZoneProvider { get; set; }

    /// <summary>The tile the player stands on, or null while unknown.</summary>
    public Func<Point?>? PlayerProvider { get; set; }

    public bool HasMap => Painter is not null;

    public void SetViewportBounds(Rectangle viewport)
    {
        X = viewport.X + LEFT_MARGIN;
        Y = viewport.Y + MARGIN;
    }

    /// <summary>Starts a map from one colour per tile, row by row.</summary>
    public void SetMap(int width, int height, IReadOnlyList<Color> tiles)
    {
        Painter = new BattleworldMiniMapPainter(width, height, tiles);
        Repaint(ZoneProvider?.Invoke());
    }

    /// <summary>Replaces every marker and shows the map.</summary>
    public void Show(IReadOnlyList<BattleworldMarker> markers)
    {
        Markers = markers;
        Visible = true;
    }

    /// <summary>Hides the map and forgets it: the next one is another match.</summary>
    public void Clear()
    {
        Visible = false;
        Markers = [];
        Painter = null;
        PaintedZone = null;
        Texture?.Dispose();
        Texture = null;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (!Visible || Painter is null)
            return;

        Clock += gameTime.ElapsedGameTime.TotalSeconds;
        var zone = ZoneProvider?.Invoke();

        if (zone != PaintedZone)
            Repaint(zone);
    }

    private void Repaint(MiniMapZone? zone)
    {
        PaintedZone = zone;
        Texture ??= new Texture2D(Device, BattleworldMiniMapPainter.WIDTH, BattleworldMiniMapPainter.HEIGHT);
        Texture.SetData(Painter!.Paint(zone));
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible || Painter is null || Texture is null)
            return;

        base.Draw(spriteBatch);
        spriteBatch.Draw(Texture, new Vector2(ScreenX, ScreenY), Color.White * 0.92f);
        var bright = Clock % BLINK_SECONDS < BLINK_SECONDS / 2;

        //what matters most is drawn last, so nothing covers it
        foreach (var marker in Markers)
            if (marker.Kind is BattleworldMarkerKind.House or BattleworldMarkerKind.HouseSpent)
                DrawHouse(spriteBatch, marker, marker.Kind == BattleworldMarkerKind.HouseSpent);

        foreach (var marker in Markers)
            switch (marker.Kind)
            {
                case BattleworldMarkerKind.ShrineSpent: DrawShrine(spriteBatch, marker, 2, Spent); break;
                case BattleworldMarkerKind.ShrineAsleep: DrawShrine(spriteBatch, marker, 3, Asleep); break;
                case BattleworldMarkerKind.ShrineWaking: DrawShrine(spriteBatch, marker, 3, bright ? Waking : Asleep); break;
                case BattleworldMarkerKind.ShrineAwake: DrawShrine(spriteBatch, marker, bright ? 5 : 4, Awake); break;
            }

        foreach (var marker in Markers)
            if (marker.Kind == BattleworldMarkerKind.Monster)
                WorldScreen.DrawKartDot(spriteBatch, At(marker.X, marker.Y), 2, Monster);

        foreach (var marker in Markers)
            if (marker.Kind == BattleworldMarkerKind.Teammate)
                WorldScreen.DrawKartDot(spriteBatch, At(marker.X, marker.Y), 2, Teammate);

        if (PlayerProvider?.Invoke() is { } player)
            WorldScreen.DrawKartDot(spriteBatch, At(player.X, player.Y), 2, Color.White);
    }

    private Vector2 At(int tileX, int tileY) => new Vector2(ScreenX, ScreenY) + Painter!.Project(tileX, tileY);

    //a small house standing on its door
    private void DrawHouse(SpriteBatch batch, BattleworldMarker marker, bool spent)
    {
        var at = At(marker.X, marker.Y);
        var x = (int)MathF.Round(at.X);
        var y = (int)MathF.Round(at.Y);
        DrawRect(batch, new Rectangle(x - 4, y - 4, 9, 5), Color.Black);
        DrawRect(batch, new Rectangle(x - 3, y - 6, 7, 2), Color.Black);
        DrawRect(batch, new Rectangle(x - 1, y - 7, 3, 1), Color.Black);
        DrawRect(batch, new Rectangle(x, y - 6, 1, 1), spent ? Spent : HouseRoof);
        DrawRect(batch, new Rectangle(x - 1, y - 5, 3, 1), spent ? Spent : HouseRoof);
        DrawRect(batch, new Rectangle(x - 3, y - 4, 7, 1), spent ? Spent : HouseRoof);
        DrawRect(batch, new Rectangle(x - 2, y - 3, 5, 3), spent ? Spent : HouseWall);
        DrawRect(batch, new Rectangle(x, y - 2, 1, 2), Color.Black);
    }

    private void DrawShrine(SpriteBatch batch, BattleworldMarker marker, int radius, Color color)
    {
        var at = At(marker.X, marker.Y);
        DrawDiamond(batch, at, radius + 1, Color.Black);
        DrawDiamond(batch, at, radius, color);
    }

    private static void DrawDiamond(SpriteBatch batch, Vector2 at, int radius, Color color)
    {
        var x = (int)MathF.Round(at.X);
        var y = (int)MathF.Round(at.Y);

        for (var row = -radius; row <= radius; row++)
        {
            var half = radius - Math.Abs(row);
            DrawRect(batch, new Rectangle(x - half, y + row, half * 2 + 1, 1), color);
        }
    }

    public override void Dispose()
    {
        Texture?.Dispose();
        Texture = null;
        base.Dispose();
    }
}
