#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using Chaos.Client.Rendering.Definitions;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     The in-match Battleworld scoreboard: a small overlay at the top centre of the viewport (the HallBattle bar's
///     spot) showing the game, the current headline with the locally counted-down clock and players left, and the
///     standings. Compact by default — the top few rows plus your own wherever you sit — click it to show every row.
///     The server sends complete replacements; <see cref="BattleworldScoreboard.Hidden" /> clears and forgets.
///     The panel is exactly its content bounds and only absorbs clicks inside them, so ground clicks outside the
///     frame still reach the world.
/// </summary>
public sealed class BattleworldScoreboardControl : UIPanel
{
    /// <summary>Rows shown compactly before the player's own row is appended below them.</summary>
    public const int COMPACT_ROWS = 5;

    private const int PANEL_WIDTH = 260;
    private const int PADDING = 6;
    private const int TOP = 4;
    private const int ROW_GAP = 1;

    private static readonly Color OutColor = new(150, 150, 150);

    private readonly UILabel Title;
    private readonly UILabel Header;
    private readonly UILabel Footer;
    private readonly List<UILabel> RowLabels = [];

    private BattleworldScoreboard? Current;
    private string OwnName = string.Empty;
    private DateTime ReceivedAt;

    //the last clock/header actually shown: between packets the overlay only rebuilds its strings when the
    //displayed second changes, never per frame
    private int LastSecondsLeft = -1;
    private string LastHeader = string.Empty;

    public BattleworldScoreboardControl(Rectangle viewport)
    {
        Name = "BattleworldScoreboard";
        Width = PANEL_WIDTH;
        Visible = false;
        BackgroundColor = new Color(28, 20, 12);
        BorderColor = LegendColors.Gold;
        SetViewportBounds(viewport);

        Title = new UILabel
        {
            X = PADDING,
            Y = PADDING,
            Width = PANEL_WIDTH - (2 * PADDING),
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.Gold,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false
        };
        Header = new UILabel
        {
            X = PADDING,
            Y = PADDING + TextRenderer.CHAR_HEIGHT + ROW_GAP,
            Width = PANEL_WIDTH - (2 * PADDING),
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false
        };
        Footer = new UILabel
        {
            X = PADDING,
            Width = PANEL_WIDTH - (2 * PADDING),
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.Gold,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false,
            Visible = false
        };

        AddChild(Title);
        AddChild(Header);
        AddChild(Footer);
    }

    /// <summary>Top-centre inside the viewport, below its top edge. Chat, the orange bar and the effect strips live
    /// at the bottom of the viewport in both HUD layouts, the group column down the left and the quest tracker in
    /// the top-right corner, so this spot covers none of them.</summary>
    public static Point PositionFor(Rectangle viewport)
        => new(viewport.X + Math.Max(0, (viewport.Width - PANEL_WIDTH) / 2), viewport.Y + TOP);

    /// <summary>Re-anchors the overlay to a (possibly swapped) HUD viewport.</summary>
    public void SetViewportBounds(Rectangle viewport)
    {
        var pos = PositionFor(viewport);
        X = pos.X;
        Y = pos.Y;
    }

    public bool IsExpanded { get; private set; }
    public int ShownRowCount { get; private set; }
    public bool HasCurrent => Current is not null;

    public static string ClockText(uint secondsLeft) => $"{secondsLeft / 60}:{secondsLeft % 60:00}";

    /// <summary>Seconds left to display: the server's value counted down locally by whole elapsed seconds.</summary>
    public static uint? RemainingSeconds(BattleworldScoreboard board, DateTime receivedAt, DateTime now)
    {
        if (board.SecondsLeft is not { } seconds)
            return null;

        var elapsed = now - receivedAt;
        var whole = elapsed <= TimeSpan.Zero ? 0u : (uint)elapsed.TotalSeconds;

        return whole >= seconds ? 0u : seconds - whole;
    }

    public static string HeaderText(BattleworldScoreboard board, uint? secondsLeft)
    {
        var parts = new List<string>(3);

        if (!string.IsNullOrEmpty(board.Headline))
            parts.Add(board.Headline);

        if (secondsLeft is { } seconds)
            parts.Add(ClockText(seconds));

        parts.Add($"{board.PlayersLeft} left");

        return string.Join(" - ", parts);
    }

    public static string RowText(BattleworldScoreRow row)
    {
        var text = row.State switch
        {
            BattleworldScoreState.Alive => $"{row.Name} (alive)",
            BattleworldScoreState.Out => $"{row.Name} (out)",
            _ => row.Place > 0 ? $"{row.Place}. {row.Name}" : row.Name
        };

        if (row.Number is not { } number)
            return text;

        return string.IsNullOrEmpty(row.NumberLabel) ? $"{text} - {number}" : $"{text} - {row.NumberLabel} {number}";
    }

    /// <summary>Index of the recipient's own row by name, or -1 for a spectator (or a nameless viewer).</summary>
    public static int OwnIndex(IReadOnlyList<BattleworldScoreRow> rows, string ownName)
    {
        if (string.IsNullOrEmpty(ownName))
            return -1;

        for (var i = 0; i < rows.Count; i++)
            if (string.Equals(rows[i].Name, ownName, StringComparison.Ordinal))
                return i;

        return -1;
    }

    /// <summary>
    ///     Row indices to show: every row expanded; otherwise the top <see cref="COMPACT_ROWS" />, with the
    ///     recipient's own row appended when it sits below them.
    /// </summary>
    public static IReadOnlyList<int> VisibleRowIndices(IReadOnlyList<BattleworldScoreRow> rows, string ownName, bool expanded)
    {
        if (expanded)
        {
            var all = new int[rows.Count];
            for (var i = 0; i < all.Length; i++)
                all[i] = i;

            return all;
        }

        var shown = Math.Min(COMPACT_ROWS, rows.Count);
        var own = OwnIndex(rows, ownName);

        if (own < shown)
            return [.. Enumerable.Range(0, shown)];

        var indices = new int[shown + 1];
        for (var i = 0; i < shown; i++)
            indices[i] = i;
        indices[shown] = own;

        return indices;
    }

    public void Show(BattleworldScoreboard board, string ownName)
    {
        if (board.Hidden)
        {
            Clear();

            return;
        }

        Current = board;
        OwnName = ownName ?? string.Empty;
        ReceivedAt = DateTime.UtcNow;
        Visible = true;
        Rebuild();
    }

    /// <summary>Hides the overlay and forgets everything about the match it showed.</summary>
    public void Clear()
    {
        Current = null;
        OwnName = string.Empty;
        IsExpanded = false;
        ShownRowCount = 0;
        LastSecondsLeft = -1;
        LastHeader = string.Empty;
        Title.Text = string.Empty;
        Header.Text = string.Empty;
        Footer.Visible = false;

        foreach (var label in RowLabels)
            label.Visible = false;

        Visible = false;
    }

    public void ToggleExpanded()
    {
        if (Current is null)
            return;

        IsExpanded = !IsExpanded;
        Rebuild();
    }

    public override void OnClick(ClickEvent e)
    {
        if (e.Button == MouseButton.Left)
            ToggleExpanded();

        //clicks inside the frame are ours; outside never reach us and fall through to the world
        e.Handled = true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (Visible && Current?.SecondsLeft is not null)
            Refresh(DateTime.UtcNow);
    }

    private void Refresh(DateTime now)
    {
        if (Current is null)
            return;

        var remaining = RemainingSeconds(Current, ReceivedAt, now);
        var shown = remaining is { } seconds ? (int)seconds : -1;

        if (shown == LastSecondsLeft)
            return;

        LastSecondsLeft = shown;
        SetHeader(HeaderText(Current, remaining));
    }

    private void SetHeader(string text)
    {
        if (string.Equals(text, LastHeader, StringComparison.Ordinal))
            return;

        LastHeader = text;
        Header.Text = text;
    }

    private void Rebuild()
    {
        if (Current is null)
            return;

        var rows = Current.Rows?.Items ?? [];
        var indices = VisibleRowIndices(rows, OwnName, IsExpanded);
        var own = OwnIndex(rows, OwnName);

        Title.Text = string.IsNullOrEmpty(Current.GameName) ? "Battleworld" : Current.GameName;

        var remaining = RemainingSeconds(Current, ReceivedAt, DateTime.UtcNow);
        LastSecondsLeft = remaining is { } seconds ? (int)seconds : -1;
        SetHeader(HeaderText(Current, remaining));

        while (RowLabels.Count < indices.Count)
        {
            var label = new UILabel
            {
                X = PADDING,
                Width = PANEL_WIDTH - (2 * PADDING),
                Height = TextRenderer.CHAR_HEIGHT,
                IsHitTestVisible = false
            };
            RowLabels.Add(label);
            AddChild(label);
        }

        var y = PADDING + (2 * (TextRenderer.CHAR_HEIGHT + ROW_GAP));

        for (var i = 0; i < RowLabels.Count; i++)
        {
            var label = RowLabels[i];

            if (i >= indices.Count)
            {
                label.Visible = false;
                continue;
            }

            var rowIndex = indices[i];
            var row = rows[rowIndex];
            label.Visible = true;
            label.Y = y;
            y += TextRenderer.CHAR_HEIGHT + ROW_GAP;
            label.ForegroundColor = rowIndex == own
                ? LegendColors.Gold
                : row.State == BattleworldScoreState.Out ? OutColor : LegendColors.White;
            label.Text = RowText(row);
        }

        ShownRowCount = indices.Count;

        var truncated = !IsExpanded && indices.Count < rows.Count;
        Footer.Visible = truncated || (IsExpanded && rows.Count > COMPACT_ROWS);
        Footer.Y = y;
        Footer.Text = truncated ? $"+{rows.Count - indices.Count} more - click to show all" : "Click to show fewer";

        if (Footer.Visible)
            y += TextRenderer.CHAR_HEIGHT + ROW_GAP;

        Height = y - ROW_GAP + PADDING;
        ChildOrderDirty = true;
    }

    /// <summary>A sample board for the test-hook screenshot command: every row state, with and without a number,
    /// and the viewer's own row sitting below the compact cut.</summary>
    public static BattleworldScoreboard Sample(string ownName)
    {
        var own = string.IsNullOrWhiteSpace(ownName) ? "Rowan" : ownName;

        BattleworldScoreRow Row(string name, BattleworldScoreState state, ushort place, string label, int? number)
            => new() { Name = name, State = state, Place = place, NumberLabel = label, Number = number };

        return new BattleworldScoreboard
        {
            GameName = "Battle Royale",
            Headline = "Zone shrinking",
            SecondsLeft = 754,
            PlayersLeft = 5,
            Rows = new BattleworldList<BattleworldScoreRow>
            {
                Items =
                [
                    Row("Alice", BattleworldScoreState.Place, 1, "Kills", 7),
                    Row("Bram", BattleworldScoreState.Place, 2, "Kills", 5),
                    Row("Cleo", BattleworldScoreState.Alive, 0, "Kills", 4),
                    Row("Doss", BattleworldScoreState.Alive, 0, string.Empty, null),
                    Row("Edda", BattleworldScoreState.Out, 0, string.Empty, null),
                    Row("Finn", BattleworldScoreState.Place, 0, "Score", 120),
                    Row(own, BattleworldScoreState.Place, 0, "Kills", 2),
                    Row("Gwen", BattleworldScoreState.Out, 0, "Kills", 1)
                ]
            }
        };
    }
}
