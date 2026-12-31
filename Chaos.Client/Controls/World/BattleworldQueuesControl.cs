#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     The lobby's public games, top left, in the scoreboard's slim wooden frame: per game how many wait, when the match
///     starts, and one button to join or leave its queue. It shows only on the lobby map the server named, and needs no
///     host window: the server sends it to everyone in the lobby. The countdown runs locally between updates.
/// </summary>
public sealed class BattleworldQueuesControl : UIPanel
{
    public const int PANEL_WIDTH = 204;

    /// <summary>More games than this would reach the player's own character; the host's window lists them all.</summary>
    public const int MAX_ROWS = 3;

    //the mini-map's place: a match shows that one, the lobby this one
    private const int MARGIN = 4;
    private const int LEFT_MARGIN = 10;
    private const int PAD = 12;
    private const int TITLE_Y = 7;
    private const int ROWS_TOP = OrnateFrame.CORNER_TOP_HEIGHT + 2;
    private const int LINE = TextRenderer.CHAR_HEIGHT + 2;
    private const int ROW_GAP = 6;
    internal const int ROW_HEIGHT = (3 * LINE) + ROW_GAP;
    private const int BUTTON_WIDTH = 50;
    private const int BUTTON_HEIGHT = 20;

    //a click waits this long for the server's answer before the button works again
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(2);

    private static readonly Color Gold = new(252, 215, 80);
    private static readonly Color White = new(255, 255, 255);
    private static readonly Color Silver = new(201, 198, 182);
    private static readonly Color Dim = new(130, 124, 112);
    private static readonly Color TimerLow = new(255, 120, 92);
    private static readonly Color ButtonFill = new(18, 11, 5, 200);
    private static readonly Color ButtonHot = new(92, 58, 22, 230);

    private BattleworldQueues? Current;
    private DateTime ReceivedAt;
    private DateTime BusyUntil;
    private int? MapId;
    private int HoverRow = -1;

    public BattleworldQueuesControl(Rectangle viewport)
    {
        Name = "BattleworldQueues";
        Width = PANEL_WIDTH;
        Visible = false;
        SetViewportBounds(viewport);
    }

    /// <summary>Clock seam: where "now" comes from. Tests substitute a controlled clock.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>The player wants into this game's queue.</summary>
    public event Action<string>? JoinRequested;

    /// <summary>The player wants out of the queue they are in.</summary>
    public event Action? LeaveRequested;

    public int RowCount => Math.Min(MAX_ROWS, Current?.Games.Items.Count ?? 0);

    public void SetViewportBounds(Rectangle viewport)
    {
        X = viewport.X + LEFT_MARGIN;
        Y = viewport.Y + MARGIN;
    }

    /// <summary>Replaces the queues. An update can land before its map: it then waits for <see cref="SetMap" />.</summary>
    public void Show(BattleworldQueues queues)
    {
        Current = queues;
        ReceivedAt = Clock();
        BusyUntil = default;
        Apply();
    }

    /// <summary>The map the player is on, or null while one loads.</summary>
    public void SetMap(int? mapId)
    {
        MapId = mapId;
        Apply();
    }

    public void Clear()
    {
        Current = null;
        BusyUntil = default;
        Apply();
    }

    private void Apply()
    {
        Height = ROWS_TOP + (RowCount * ROW_HEIGHT) + (OrnateFrame.BORDER_SLIM_HEIGHT / 2);
        HoverRow = -1;
        Visible = RowCount > 0 && Current!.MapId == MapId;
    }

    /// <summary>Seconds until this game's match starts, counted down from the last update; null while too few wait.</summary>
    public uint? SecondsToStart(BattleworldQueue queue)
    {
        if (queue.SecondsToStart is not { } seconds)
            return null;

        var elapsed = Clock() - ReceivedAt;
        var whole = elapsed <= TimeSpan.Zero ? 0u : (uint)elapsed.TotalSeconds;

        return whole >= seconds ? 0u : seconds - whole;
    }

    public static string QueuedText(BattleworldQueue queue) => $"{queue.QueuedPlayers} of {queue.MaximumPlayers} in queue";

    /// <summary>What the queue waits for.</summary>
    public string StatusText(BattleworldQueue queue)
    {
        if (Current?.Activity == BattleworldActivityType.Match && Current.GameKey == queue.Key)
            return "Match starting...";

        if (SecondsToStart(queue) is { } seconds)
            return seconds == 0 ? "Starting..." : $"Starts in {BattleworldScoreboardControl.ClockText(seconds)}";

        if (queue.QueuedPlayers == 0)
            return queue.PlayingPlayers > 0 ? $"{queue.PlayingPlayers} playing now" : "Be the first to join";

        return queue.QueuedPlayers < queue.MinimumPlayers
            ? $"Needs {queue.MinimumPlayers - queue.QueuedPlayers} more"
            : "Waiting for players";
    }

    private bool IsMine(BattleworldQueue queue) => Current?.Activity == BattleworldActivityType.Queued && Current.GameKey == queue.Key;

    /// <summary>The button's word, or null while the player is busy with something else.</summary>
    public string? ButtonText(BattleworldQueue queue)
        => IsMine(queue) ? "Leave" : Current?.Activity == BattleworldActivityType.None ? "Join" : null;

    /// <summary>A row's button in panel-local pixels.</summary>
    internal static Rectangle ButtonRect(int row)
        => new(PANEL_WIDTH - PAD - BUTTON_WIDTH, ROWS_TOP + (row * ROW_HEIGHT) + LINE - 1, BUTTON_WIDTH, BUTTON_HEIGHT);

    private int ButtonAt(int screenX, int screenY)
    {
        for (var row = 0; row < RowCount; row++)
            if (ButtonRect(row).Contains(screenX - ScreenX, screenY - ScreenY))
                return row;

        return -1;
    }

    public override void OnMouseMove(MouseMoveEvent e) => HoverRow = ButtonAt(e.ScreenX, e.ScreenY);

    public override void OnMouseLeave() => HoverRow = -1;

    public override void OnClick(ClickEvent e)
    {
        //the frame is solid: a click on it never walks the player
        e.Handled = true;

        if (e.Button != MouseButton.Left || Clock() < BusyUntil || ButtonAt(e.ScreenX, e.ScreenY) is not (>= 0 and var row))
            return;

        var queue = Current!.Games.Items[row];

        if (ButtonText(queue) is null)
            return;

        BusyUntil = Clock() + AnswerWait;

        if (IsMine(queue))
            LeaveRequested?.Invoke();
        else
            JoinRequested?.Invoke(queue.Key);
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        OrnateFrame.DrawSlim(spriteBatch, ScreenX, ScreenY, Width, Height);
        DrawCentered(spriteBatch, "Public games", new Rectangle(0, TITLE_Y, Width, TextRenderer.CHAR_HEIGHT), Gold);

        for (var row = 0; row < RowCount; row++)
        {
            var queue = Current!.Games.Items[row];
            var y = ROWS_TOP + (row * ROW_HEIGHT);
            var seconds = SecondsToStart(queue);
            DrawText(spriteBatch, queue.Name, y, IsMine(queue) ? White : Gold);
            DrawText(spriteBatch, QueuedText(queue), y + LINE, Silver);
            DrawText(spriteBatch, StatusText(queue), y + (2 * LINE), seconds is null ? Silver : seconds <= 10 ? TimerLow : White);
            DrawButton(spriteBatch, row, ButtonText(queue));
        }
    }

    private void DrawButton(SpriteBatch spriteBatch, int row, string? text)
    {
        if (text is null)
            return;

        var usable = Clock() >= BusyUntil;
        var rect = ButtonRect(row);
        var screen = new Rectangle(ScreenX + rect.X, ScreenY + rect.Y, rect.Width, rect.Height);
        DrawRectClipped(spriteBatch, screen, usable ? Gold : Dim);
        screen.Inflate(-1, -1);
        DrawRectClipped(spriteBatch, screen, Color.Black);
        DrawRectClipped(spriteBatch, screen, usable && HoverRow == row ? ButtonHot : ButtonFill);
        DrawCentered(spriteBatch, text, rect, usable ? White : Dim);
    }

    private void DrawText(SpriteBatch spriteBatch, string text, int y, Color color)
        => TextRenderer.DrawShadowedText(spriteBatch, new Vector2(ScreenX + PAD, ScreenY + y), text, color, Color.Black);

    private void DrawCentered(SpriteBatch spriteBatch, string text, Rectangle local, Color color)
        => TextRenderer.DrawShadowedText(
            spriteBatch,
            new Vector2(
                ScreenX + local.X + ((local.Width - TextRenderer.MeasureWidth(text)) / 2),
                ScreenY + local.Y + ((local.Height - TextRenderer.CHAR_HEIGHT) / 2)),
            text,
            color,
            Color.Black);
}
