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
///     The in-match Battleworld scoreboard overlay, docked at the top right of the world view, clear of the
///     top-left chat/system lines, the quest tracker and the effects strip, and never reaching the middle of the
///     view where the player's own character stands. Compact by default: two short lines — the headline with the
///     locally counted-down clock, and what is left with the player's own number (a spectator sees only what is
///     left). A click opens the full list (game name plus standings, laid out only as far as the viewport allows,
///     with a "+N more" footer pinned inside it); a second click closes it. Its last line opens the Battleworld
///     window, the way out of a match or of watching one. A new match starts compact again.
///     The server sends complete replacements; <see cref="BattleworldScoreboard.Hidden" /> clears and forgets.
///     The panel is exactly its content bounds and only absorbs clicks inside them, so ground clicks outside the
///     frame still reach the world.
/// </summary>
public sealed class BattleworldScoreboardControl : UIPanel
{
    /// <summary>Rows shown compactly by <see cref="VisibleRowIndices" /> before the player's own row is appended below them.</summary>
    public const int COMPACT_ROWS = 5;

    public const int COMPACT_MAX_WIDTH = 170;
    public const int EXPANDED_MAX_WIDTH = 260;

    private const int COMPACT_MIN_WIDTH = 64;
    private const int EXPANDED_MIN_WIDTH = 180;
    private const int PADDING = 6;

    /// <summary>A label keeps one pixel free on each side of its text.</summary>
    private const int LABEL_PADDING = 2;
    private const int TOP = 4;
    private const int BOTTOM_MARGIN = 4;
    private const int ROW_GAP = 1;

    private static readonly Color OutColor = new(150, 150, 150);
    private static readonly Color CompactBackground = new(28, 20, 12, 220);
    private static readonly Color ExpandedBackground = new(28, 20, 12, 165);

    private readonly UILabel Title;
    private readonly UILabel Header;
    private readonly UILabel CompactLine1;
    private readonly UILabel CompactLine2;
    private readonly UILabel Footer;
    private readonly UILabel MenuLine;
    private readonly List<UILabel> RowLabels = [];

    private BattleworldScoreboard? Current;
    private string OwnName = string.Empty;
    private DateTime ReceivedAt;
    private Rectangle Viewport;
    private Rectangle? AppliedQuestTracker;
    private Rectangle? AppliedEffects;

    //the last clock/header actually shown: between packets the overlay only rebuilds its strings when the
    //displayed second changes, never per frame
    private int LastSecondsLeft = -1;
    private string LastHeader = string.Empty;
    private string LastCompactLine1 = string.Empty;

    /// <summary>Clock seam: where "now" comes from. Tests substitute a controlled clock.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>Bounds of the quest tracker when it is showing, else null. Polled in <see cref="Update" /> so the board moves when the tracker appears or goes.</summary>
    public Func<Rectangle?>? QuestTrackerBoundsProvider { get; set; }

    /// <summary>Bounds of the effects strip when it is showing, else null. Polled in <see cref="Update" />.</summary>
    public Func<Rectangle?>? EffectsBoundsProvider { get; set; }

    public BattleworldScoreboardControl(Rectangle viewport)
    {
        Name = "BattleworldScoreboard";
        Width = COMPACT_MAX_WIDTH;
        Visible = false;
        BackgroundColor = CompactBackground;
        BorderColor = LegendColors.Gold;
        Viewport = viewport;

        Title = new UILabel
        {
            Name = "Title",
            X = PADDING,
            Y = PADDING,
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.Gold,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false,
            Visible = false
        };
        Header = new UILabel
        {
            Name = "Header",
            X = PADDING,
            Y = PADDING + TextRenderer.CHAR_HEIGHT + ROW_GAP,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false,
            Visible = false
        };
        CompactLine1 = new UILabel
        {
            Name = "CompactLine1",
            X = PADDING,
            Y = PADDING,
            Height = TextRenderer.CHAR_HEIGHT,
            IsHitTestVisible = false
        };
        CompactLine2 = new UILabel
        {
            Name = "CompactLine2",
            X = PADDING,
            Y = PADDING + TextRenderer.CHAR_HEIGHT + ROW_GAP,
            Height = TextRenderer.CHAR_HEIGHT,
            IsHitTestVisible = false
        };
        Footer = new UILabel
        {
            Name = "Footer",
            X = PADDING,
            Width = EXPANDED_MAX_WIDTH - (2 * PADDING),
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.Gold,
            IsHitTestVisible = false,
            Visible = false
        };

        MenuLine = new UILabel
        {
            Name = "MenuLine",
            X = PADDING,
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.Gold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = "[ Battleworld window ]",
            IsHitTestVisible = false,
            Visible = false
        };

        AddChild(MenuLine);
        AddChild(Title);
        AddChild(Header);
        AddChild(CompactLine1);
        AddChild(CompactLine2);
        AddChild(Footer);

        var pos = PositionFor(viewport, Width, null, null);
        X = pos.X;
        Y = pos.Y;
    }

    /// <summary>Top-right inside the viewport for a compact-width panel, clear of the tracker and the effects strip.</summary>
    public static Point PositionFor(Rectangle viewport)
        => BattleworldScoreboardLifecycle.PositionFor(viewport, COMPACT_MAX_WIDTH, null, null);

    /// <summary>Top-right inside the viewport for the given panel width, below the quest tracker and beside the effects strip when they show.</summary>
    public static Point PositionFor(Rectangle viewport, int panelWidth, Rectangle? questTracker, Rectangle? effects)
        => BattleworldScoreboardLifecycle.PositionFor(viewport, panelWidth, questTracker, effects);

    /// <summary>Re-anchors the overlay to a (possibly swapped) HUD viewport and re-lays it out against the new bounds.</summary>
    public void SetViewportBounds(Rectangle viewport)
    {
        Viewport = viewport;

        if (Current is not null)
            Rebuild();
        else
        {
            var (quest, effects) = ResolveObstacles();
            var pos = PositionFor(viewport, Width, quest, effects);
            X = pos.X;
            Y = pos.Y;
        }
    }

    /// <summary>Raised when the player clicks the full list's last line, to open the Battleworld window.</summary>
    public event Action? MenuRequested;

    public bool IsExpanded { get; private set; }
    public int ShownRowCount { get; private set; }
    public int TotalRowCount => Current?.Rows?.Items.Count ?? 0;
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

    /// <summary>The combined header used by the full list: clock, players left and headline. The headline is last, so only it can be cut.</summary>
    public static string HeaderText(BattleworldScoreboard board, uint? secondsLeft)
    {
        var parts = new List<string>(3);

        if (secondsLeft is { } seconds)
            parts.Add(ClockText(seconds));

        parts.Add($"{board.PlayersLeft} left");

        if (!string.IsNullOrEmpty(board.Headline))
            parts.Add(board.Headline);

        return string.Join(" - ", parts);
    }

    /// <summary>Compact line 1: the clock and the headline, for example "0:34 Zone shrinking". A long headline is cut, never the clock.</summary>
    public static string CompactLine1Text(BattleworldScoreboard board, uint? secondsLeft)
    {
        var parts = new List<string>(2);

        if (secondsLeft is { } seconds)
            parts.Add(ClockText(seconds));

        if (!string.IsNullOrEmpty(board.Headline))
            parts.Add(board.Headline);

        return string.Join(" ", parts);
    }

    /// <summary>Compact line 2: what is left, plus the player's own number when they have one, for example "5 left - Kills 2". A spectator sees only what is left.</summary>
    public static string CompactLine2Text(BattleworldScoreboard board, string ownName)
    {
        var text = $"{board.PlayersLeft} left";
        var rows = board.Rows?.Items;
        var own = rows is null ? -1 : OwnIndex(rows, ownName);

        if ((own < 0) || (rows![own].Number is not { } number))
            return text;

        var row = rows[own];
        return string.IsNullOrEmpty(row.NumberLabel) ? $"{text} - {number}" : $"{text} - {row.NumberLabel} {number}";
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
    ///     recipient's own row appended when it sits below them. (The compact overlay itself shows no standing
    ///     rows; expanded layout caps this list to what fits the viewport.)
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

        if (BattleworldScoreboardLifecycle.IsNewMatch(Current, board))
            IsExpanded = false;

        Current = board;
        OwnName = ownName ?? string.Empty;
        ReceivedAt = Clock();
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
        LastCompactLine1 = string.Empty;
        Title.Text = string.Empty;
        Header.Text = string.Empty;
        CompactLine1.Text = string.Empty;
        CompactLine2.Text = string.Empty;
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
        {
            if (MenuLine.Visible && (e.ScreenY >= MenuLine.ScreenY))
                MenuRequested?.Invoke();
            else
                ToggleExpanded();
        }

        //clicks inside the frame are ours; outside never reach us and fall through to the world
        e.Handled = true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (!Visible || (Current is null))
            return;

        var (quest, effects) = ResolveObstacles();
        if ((quest != AppliedQuestTracker) || (effects != AppliedEffects))
            Rebuild();
        else if (Current.SecondsLeft is not null)
            Refresh(Clock());
    }

    private (Rectangle? Quest, Rectangle? Effects) ResolveObstacles()
        => (QuestTrackerBoundsProvider?.Invoke(), EffectsBoundsProvider?.Invoke());

    private void Refresh(DateTime now)
    {
        if (Current is null)
            return;

        var remaining = RemainingSeconds(Current, ReceivedAt, now);
        var shown = remaining is { } seconds ? (int)seconds : -1;

        if (shown == LastSecondsLeft)
            return;

        LastSecondsLeft = shown;
        SetCompactLine1(CompactLine1Text(Current, remaining));
        SetHeader(HeaderText(Current, remaining));
    }

    private void SetHeader(string text)
    {
        if (string.Equals(text, LastHeader, StringComparison.Ordinal))
            return;

        LastHeader = text;
        Header.Text = text;
    }

    private void SetCompactLine1(string text)
    {
        if (string.Equals(text, LastCompactLine1, StringComparison.Ordinal))
            return;

        LastCompactLine1 = text;
        CompactLine1.Text = text;
    }

    private static int SizedWidth(int minWidth, int maxWidth, int neededWidth)
        => Math.Clamp(neededWidth, minWidth, maxWidth);

    private static int NeededWidth(string text) => TextRenderer.MeasureWidth(text) + (2 * PADDING) + LABEL_PADDING;

    private void Rebuild()
    {
        if (Current is null)
            return;

        var rows = Current.Rows?.Items ?? [];
        var own = OwnIndex(rows, OwnName);
        var (quest, effects) = ResolveObstacles();
        AppliedQuestTracker = quest;
        AppliedEffects = effects;

        Title.Text = string.IsNullOrEmpty(Current.GameName) ? "Battleworld" : Current.GameName;

        var remaining = RemainingSeconds(Current, ReceivedAt, Clock());
        LastSecondsLeft = remaining is { } seconds ? (int)seconds : -1;
        SetCompactLine1(CompactLine1Text(Current, remaining));
        SetHeader(HeaderText(Current, remaining));
        CompactLine2.Text = CompactLine2Text(Current, OwnName);

        if (!IsExpanded)
            RebuildCompact(quest, effects);
        else
            RebuildExpanded(rows, own, quest, effects);

        ChildOrderDirty = true;
    }

    private void RebuildCompact(Rectangle? quest, Rectangle? effects)
    {
        BackgroundColor = CompactBackground;
        Title.Visible = false;
        Header.Visible = false;
        Footer.Visible = false;
        MenuLine.Visible = false;
        CompactLine1.Visible = true;
        CompactLine2.Visible = true;

        Width = SizedWidth(COMPACT_MIN_WIDTH, COMPACT_MAX_WIDTH,
            Math.Max(NeededWidth(CompactLine1.Text), NeededWidth(CompactLine2.Text)));
        var pos = PositionFor(Viewport, Width, quest, effects);
        X = pos.X;
        Y = pos.Y;

        var innerWidth = Math.Max(0, Width - (2 * PADDING));
        CompactLine1.X = PADDING;
        CompactLine1.Width = innerWidth;
        CompactLine2.X = PADDING;
        CompactLine2.Width = innerWidth;

        foreach (var label in RowLabels)
            label.Visible = false;

        ShownRowCount = 0;
        Height = (2 * PADDING) + (2 * TextRenderer.CHAR_HEIGHT) + ROW_GAP;
    }

    private void RebuildExpanded(IReadOnlyList<BattleworldScoreRow> rows, int own, Rectangle? quest, Rectangle? effects)
    {
        BackgroundColor = ExpandedBackground;
        Title.Visible = true;
        Header.Visible = true;
        CompactLine1.Visible = false;
        CompactLine2.Visible = false;

        var needed = Math.Max(NeededWidth(Title.Text), NeededWidth(Header.Text));
        for (var i = 0; i < rows.Count; i++)
            needed = Math.Max(needed, NeededWidth(RowText(rows[i])));

        Width = SizedWidth(EXPANDED_MIN_WIDTH, EXPANDED_MAX_WIDTH, needed);
        var pos = PositionFor(Viewport, Width, quest, effects);
        X = pos.X;
        Y = pos.Y;

        //the list may use the rest of the world view, but never past its bottom edge (the HUD lives below it)
        //and never over the tile at the view's centre when the panel's columns reach that far
        var bottomLimit = Viewport.Bottom - BOTTOM_MARGIN;
        var tile = new Rectangle(
            Viewport.X + (Viewport.Width / 2) - 24,
            Viewport.Y + (Viewport.Height / 2) - 24,
            48,
            48);
        if ((X < tile.Right) && (tile.X < X + Width))
            bottomLimit = Math.Min(bottomLimit, tile.Y);

        var availableHeight = Math.Max(0, bottomLimit - Y);
        var pitch = TextRenderer.CHAR_HEIGHT + ROW_GAP;

        int HeightFor(int rowCount, bool footerVisible)
            => (2 * PADDING) - ROW_GAP + ((3 + rowCount + (footerVisible ? 1 : 0)) * pitch);

        var capacityWithFooter = Math.Max(0, (availableHeight - HeightFor(0, true)) / pitch);
        var capacityWithoutFooter = Math.Max(0, (availableHeight - HeightFor(0, false)) / pitch);

        bool footerVisible;
        string footerText;
        int shown;
        if (rows.Count <= capacityWithoutFooter)
        {
            shown = rows.Count;
            footerVisible = (rows.Count > COMPACT_ROWS) && (rows.Count <= capacityWithFooter);
            footerText = "Click to show fewer";
        }
        else
        {
            shown = Math.Min(rows.Count, capacityWithFooter);
            footerVisible = true;
            footerText = $"+{rows.Count - shown} more";
        }

        while (RowLabels.Count < shown)
        {
            var label = new UILabel
            {
                Name = $"Row{RowLabels.Count}",
                X = PADDING,
                Height = TextRenderer.CHAR_HEIGHT,
                IsHitTestVisible = false
            };
            RowLabels.Add(label);
            AddChild(label);
        }

        var innerWidth = Math.Max(0, Width - (2 * PADDING));
        Title.Width = innerWidth;
        Header.Width = innerWidth;
        Footer.Width = innerWidth;
        Footer.Visible = footerVisible;
        Footer.Text = footerText;

        var y = PADDING + (2 * pitch);
        for (var i = 0; i < RowLabels.Count; i++)
        {
            var label = RowLabels[i];

            if (i >= shown)
            {
                label.Visible = false;
                continue;
            }

            var row = rows[i];
            label.Visible = true;
            label.X = PADDING;
            label.Width = innerWidth;
            label.Y = y;
            y += pitch;
            label.ForegroundColor = i == own
                ? LegendColors.Gold
                : row.State == BattleworldScoreState.Out ? OutColor : LegendColors.White;
            label.Text = RowText(row);
        }

        Footer.Y = y;
        MenuLine.Visible = true;
        MenuLine.Width = innerWidth;
        MenuLine.Y = footerVisible ? y + pitch : y;
        ShownRowCount = shown;
        Height = Math.Min(HeightFor(shown, footerVisible), availableHeight);
    }

    /// <summary>A sample board for the test-hook screenshot command: every row state, with and without a number,
    /// and the viewer's own row sitting below the compact cut. Place rows carry their rank; alive/out rows carry none.</summary>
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
                    Row("Finn", BattleworldScoreState.Alive, 0, "Score", 120),
                    Row(own, BattleworldScoreState.Alive, 0, "Kills", 2),
                    Row("Gwen", BattleworldScoreState.Out, 0, "Kills", 1)
                ]
            }
        };
    }
}
