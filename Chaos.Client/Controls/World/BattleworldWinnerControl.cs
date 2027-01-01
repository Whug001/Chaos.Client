#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Rendering;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     How a Battleworld match ended, in large letters above the player's own character. It takes no clicks and goes
///     with the arena: the next map removes it, and a timer does if no map follows.
/// </summary>
public sealed class BattleworldWinnerControl : UIPanel
{
    /// <summary>Longer than the server keeps anyone in a decided match.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(10);

    private const int MARGIN = 8;
    private const int PAD = 24;
    private const int TITLE_Y = 9;
    private const int DETAIL_GAP = 4;
    private const int TITLE_SCALE = 2;

    private static readonly Color Gold = new(252, 215, 80);
    private static readonly Color Silver = new(201, 198, 182);
    private static readonly Color White = new(255, 255, 255);

    private Rectangle Viewport;
    private DateTime ShownAt;
    private bool Won;

    public BattleworldWinnerControl(Rectangle viewport)
    {
        Name = "BattleworldWinner";
        Visible = false;
        IsHitTestVisible = false;
        Viewport = viewport;
    }

    /// <summary>Clock seam: where "now" comes from. Tests substitute a controlled clock.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    public string Title { get; private set; } = string.Empty;
    public string Detail { get; private set; } = string.Empty;

    /// <summary>Large letters, unless the title is too long for the view.</summary>
    public int TitleScale { get; private set; } = TITLE_SCALE;

    public void Show(BattleworldWinner winner)
    {
        Title = winner.Title;
        Detail = winner.Detail;
        Won = winner.Won;
        ShownAt = Clock();
        Visible = Title.Length > 0;
        Arrange();
    }

    public void SetViewportBounds(Rectangle viewport)
    {
        Viewport = viewport;
        Arrange();
    }

    public void Clear() => Visible = false;

    private void Arrange()
    {
        var room = Viewport.Width - (2 * MARGIN) - (2 * PAD);
        TitleScale = TextRenderer.MeasureWidth(Title, TITLE_SCALE) <= room ? TITLE_SCALE : 1;
        Title = Fit(Title, room);
        Detail = Fit(Detail, room);
        Width = Math.Max(TextRenderer.MeasureWidth(Title, TitleScale), TextRenderer.MeasureWidth(Detail)) + (2 * PAD);
        Height = Math.Max(
            OrnateFrame.CORNER_TOP_HEIGHT + OrnateFrame.BORDER_SLIM_HEIGHT,
            (2 * TITLE_Y) + (TextRenderer.CHAR_HEIGHT * TitleScale) + (Detail.Length > 0 ? DETAIL_GAP + TextRenderer.CHAR_HEIGHT : 0));
        X = Viewport.X + ((Viewport.Width - Width) / 2);
        //a third of the way down: below the zone arrow, above the character in the middle
        Y = Viewport.Y + (Viewport.Height / 3) - (Height / 2);
    }

    private static string Fit(string text, int width)
    {
        if (TextRenderer.MeasureWidth(text) <= width)
            return text;

        var length = text.Length;

        while (length > 0 && TextRenderer.MeasureWidth(text[..length] + "...") > width)
            length--;

        return text[..length] + "...";
    }

    public override void Update(GameTime gameTime)
    {
        if (Visible && Clock() - ShownAt >= Lifetime)
            Clear();

        base.Update(gameTime);
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        OrnateFrame.DrawSlim(spriteBatch, ScreenX, ScreenY, Width, Height);

        var titleHeight = TextRenderer.CHAR_HEIGHT * TitleScale;
        var textHeight = titleHeight + (Detail.Length > 0 ? DETAIL_GAP + TextRenderer.CHAR_HEIGHT : 0);
        var top = (Height - textHeight) / 2;
        DrawCentered(spriteBatch, Title, top, Won ? Gold : White, TitleScale);
        DrawCentered(spriteBatch, Detail, top + titleHeight + DETAIL_GAP, Silver, 1);
    }

    private void DrawCentered(SpriteBatch spriteBatch, string text, int y, Color color, int scale)
        => TextRenderer.DrawShadowedText(
            spriteBatch,
            new Vector2(ScreenX + ((Width - TextRenderer.MeasureWidth(text, scale)) / 2), ScreenY + y),
            text,
            color,
            Color.Black,
            scale: scale);
}
