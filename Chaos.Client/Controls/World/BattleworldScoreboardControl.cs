#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Generic;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     The in-match Battleworld scoreboard overlay, docked at the top right of the world view, clear of the
///     top-left chat/system lines, the quest tracker and the effects strip, and never reaching the middle of the
///     view where the player's own character stands. It wears the same wooden <see cref="OrnateFrame" /> as the
///     voting panel: compact by default in the slim frame (two short lines centred in its mirrored borders — the
///     headline with the locally counted-down clock, and what is left with the player's own number; a spectator
///     sees only what is left). A click opens the full list in the full frame (game name in the top border,
///     header, divider and standings laid out only as far as the viewport allows, with a "+N more" line above the
///     ornate footer); a second click closes it. A click anywhere in that footer opens the Battleworld window,
///     the way out of a match or of watching one. A new match starts compact again.
///     The server sends complete replacements; <see cref="BattleworldScoreboard.Hidden" /> clears and forgets.
///     The panel is exactly its content bounds and only absorbs clicks inside them, so ground clicks outside the
///     frame still reach the world.
/// </summary>
public sealed class BattleworldScoreboardControl : UIPanel
{
    /// <summary>Rows shown compactly by <see cref="VisibleRowIndices" /> before the player's own row is appended below them.</summary>
    public const int COMPACT_ROWS = 5;

    public const int COMPACT_MAX_WIDTH = 220;
    public const int EXPANDED_MAX_WIDTH = 260;

    /// <summary>
    ///     Compact height: the slim frame's two mirrored borders with a sliver of fill between them, so the top
    ///     and bottom corners never cross.
    /// </summary>
    internal const int CompactHeight = OrnateFrame.CORNER_TOP_HEIGHT + OrnateFrame.BORDER_SLIM_HEIGHT;

    private const int COMPACT_MIN_WIDTH = (2 * OrnateFrame.CORNER_WIDTH) + 4;
    private const int EXPANDED_MIN_WIDTH = 180;

    //the poll panel's insets and bands: text sits 12px in from the side edges, the game name rides in the top
    //border, and the "+N more" line stops clear of the ornate footer below it
    private const int PAD = 12;
    private const int TITLE_Y = 7;
    private const int HEADER_Y = OrnateFrame.CORNER_TOP_HEIGHT + 2;
    internal const int DividerY = 40;
    private const int ROWS_TOP = 43;
    private const int FOOTER_STRIP_GAP = 2;

    /// <summary>The two compact lines sit together in the middle of the slim frame, between the corner ornaments.</summary>
    private const int COMPACT_LINE_PITCH = TextRenderer.CHAR_HEIGHT + 3;

    private const int COMPACT_LINE1_Y = (CompactHeight - COMPACT_LINE_PITCH - TextRenderer.CHAR_HEIGHT) / 2;
    private const int COMPACT_LINE2_Y = COMPACT_LINE1_Y + COMPACT_LINE_PITCH;

    /// <summary>Row text starts past the own-row marker's column, like the poll's picked-option marker.</summary>
    private const int ROW_TEXT_X = PAD + 7;

    /// <summary>A label keeps one pixel free on each side of its text; its shadow takes one more on each side.</summary>
    private const int LABEL_PADDING = 2;
    private const int SHADOW_MARGIN = 2;

    /// <summary>The shadow is drawn one row below the glyphs; a label clips to its own height, so it needs that row.</summary>
    private const int LABEL_HEIGHT = TextRenderer.CHAR_HEIGHT + 1;

    private const int BOTTOM_MARGIN = 4;
    private const int ROW_GAP = 1;
    private const int RowPitch = TextRenderer.CHAR_HEIGHT + ROW_GAP;

    //the poll panel's palette
    private static readonly Color Gold = new(252, 215, 80);
    private static readonly Color Silver = new(201, 198, 182);
    private static readonly Color White = new(255, 255, 255);
    private static readonly Color FooterColor = new(214, 190, 146);
    private static readonly Color TimerLow = new(255, 120, 92);
    private static readonly Color DividerColor = new(0, 0, 0, 120);
    private static readonly Color OutColor = new(150, 150, 150);

    private readonly UILabel Title;
    private readonly UILabel Header;
    private readonly UILabel ClockLabel;
    private readonly UILabel CompactHeadline;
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
    private string LastHeaderRest = string.Empty;
    private string LastHeadline = string.Empty;

    /// <summary>Panel-local Y of the viewer's own row marker, or -1 when no own row is shown. Test seam.</summary>
    private int OwnMarkerY = -1;

    internal int OwnRowMarkerY => OwnMarkerY;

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
        Height = CompactHeight;
        Visible = false;
        Viewport = viewport;

        Title = new UILabel
        {
            Name = "Title",
            X = OrnateFrame.CORNER_WIDTH,
            Y = TITLE_Y,
            Height = LABEL_HEIGHT,
            ForegroundColor = Gold,
            HorizontalAlignment = HorizontalAlignment.Center,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false,
            Visible = false
        };
        Header = new UILabel
        {
            Name = "Header",
            X = PAD,
            Y = HEADER_Y,
            Height = LABEL_HEIGHT,
            ForegroundColor = Silver,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false,
            Visible = false
        };
        ClockLabel = new UILabel
        {
            Name = "Clock",
            X = OrnateFrame.CORNER_WIDTH,
            Y = COMPACT_LINE1_Y,
            Height = LABEL_HEIGHT,
            ForegroundColor = Gold,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false,
            Visible = false
        };
        CompactHeadline = new UILabel
        {
            Name = "CompactHeadline",
            X = OrnateFrame.CORNER_WIDTH,
            Y = COMPACT_LINE1_Y,
            Height = LABEL_HEIGHT,
            ForegroundColor = Gold,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false
        };
        CompactLine2 = new UILabel
        {
            Name = "CompactLine2",
            X = OrnateFrame.CORNER_WIDTH,
            Y = COMPACT_LINE2_Y,
            Height = LABEL_HEIGHT,
            ForegroundColor = Silver,
            HorizontalAlignment = HorizontalAlignment.Center,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false
        };
        Footer = new UILabel
        {
            Name = "Footer",
            X = ROW_TEXT_X,
            Height = LABEL_HEIGHT,
            ForegroundColor = FooterColor,
            ShadowStyle = ShadowStyle.BothSides,
            IsHitTestVisible = false,
            Visible = false
        };

        MenuLine = new UILabel
        {
            Name = "MenuLine",
            X = OrnateFrame.CORNER_WIDTH,
            Height = LABEL_HEIGHT,
            ForegroundColor = FooterColor,
            HorizontalAlignment = HorizontalAlignment.Center,
            ShadowStyle = ShadowStyle.BothSides,
            Text = "[ Battleworld window ]",
            IsHitTestVisible = false,
            Visible = false
        };

        AddChild(MenuLine);
        AddChild(Title);
        AddChild(Header);
        AddChild(ClockLabel);
        AddChild(CompactHeadline);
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

    /// <summary>Raised when the player clicks anywhere in the full list's ornate footer, to open the Battleworld window.</summary>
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
        => secondsLeft is { } seconds ? $"{ClockText(seconds)} - {HeaderRestText(board)}" : HeaderRestText(board);

    /// <summary>The header without its clock: what is left and the headline. Drawn beside the clock, which carries its own low-time colour.</summary>
    private static string HeaderRestText(BattleworldScoreboard board)
    {
        var parts = new List<string>(2) { $"{board.PlayersLeft} left" };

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
        LastHeaderRest = string.Empty;
        LastHeadline = string.Empty;
        OwnMarkerY = -1;
        Title.Text = string.Empty;
        Title.Visible = false;
        Header.Text = string.Empty;
        Header.Visible = false;
        ClockLabel.Text = string.Empty;
        ClockLabel.Visible = false;
        CompactHeadline.Text = string.Empty;
        CompactHeadline.Visible = false;
        CompactLine2.Text = string.Empty;
        CompactLine2.Visible = false;
        Footer.Text = string.Empty;
        Footer.Visible = false;
        MenuLine.Visible = false;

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
            //anywhere in the ornate footer (not just on its words) opens the Battleworld window
            if (IsExpanded && ((e.ScreenY - ScreenY) >= (Height - OrnateFrame.BORDER_BOTTOM_HEIGHT)))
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
        ApplyClock(remaining);
        LayoutClockGroup();
    }

    private void ApplyClock(uint? remaining)
    {
        var text = remaining is { } seconds ? ClockText(seconds) : string.Empty;

        if (!string.Equals(ClockLabel.Text, text, StringComparison.Ordinal))
            ClockLabel.Text = text;

        //the poll timer's low-time colour for the last ten seconds
        var color = remaining is <= 10u ? TimerLow : Gold;

        if (ClockLabel.ForegroundColor != color)
            ClockLabel.ForegroundColor = color;

        ClockLabel.Visible = remaining is not null;
    }

    private void ApplyHeadline(string text)
    {
        if (string.Equals(text, LastHeadline, StringComparison.Ordinal))
            return;

        LastHeadline = text;
        CompactHeadline.Text = text;
    }

    private void ApplyHeaderRest(string text)
    {
        if (string.Equals(text, LastHeaderRest, StringComparison.Ordinal))
            return;

        LastHeaderRest = text;
        Header.Text = text;
    }

    /// <summary>
    ///     Centres the clock and the line beside it as one group inside the current mode's band: the headline
    ///     (compact) between the corner ornaments, the header rest (expanded) between the side pads. Only the
    ///     label after the clock can be cut when the group outgrows the band — never the clock itself.
    /// </summary>
    private void LayoutClockGroup()
    {
        int bandX;
        int bandWidth;
        UILabel rest;
        int separatorWidth;
        int groupY;

        if (IsExpanded)
        {
            bandX = PAD;
            bandWidth = Math.Max(0, Width - (2 * PAD));
            rest = Header;
            separatorWidth = 3 * TextRenderer.CHAR_WIDTH;
            groupY = HEADER_Y;
        } else
        {
            bandX = OrnateFrame.CORNER_WIDTH;
            bandWidth = Math.Max(0, Width - (2 * OrnateFrame.CORNER_WIDTH));
            rest = CompactHeadline;
            separatorWidth = TextRenderer.CHAR_WIDTH;
            groupY = COMPACT_LINE1_Y;
        }

        var clockShown = ClockLabel.Visible && (ClockLabel.Text.Length > 0);
        var restShown = rest.Text.Length > 0;
        var clockWanted = clockShown ? SegmentWidth(ClockLabel.Text) : 0;
        var restWanted = restShown ? SegmentWidth(rest.Text) : 0;
        var separator = (clockShown && restShown) ? separatorWidth : 0;

        var clockSegment = Math.Min(clockWanted, bandWidth);
        var restSegment = Math.Min(restWanted, Math.Max(0, bandWidth - clockSegment - separator));

        if (restSegment <= 0)
            separator = 0;

        var total = clockSegment + separator + restSegment;
        var startX = bandX + Math.Max(0, (bandWidth - total) / 2);

        ClockLabel.X = startX;
        ClockLabel.Width = clockSegment;
        ClockLabel.Y = groupY;
        ClockLabel.Visible = clockShown && (clockSegment > 0);
        rest.X = startX + clockSegment + separator;
        rest.Width = restSegment;
        rest.Y = groupY;
        rest.Visible = restShown && (restSegment > 0);
    }

    private static int SizedWidth(int minWidth, int maxWidth, int neededWidth)
        => Math.Clamp(neededWidth, minWidth, maxWidth);

    /// <summary>Width a label segment needs so its shadowed text is never cut: glyphs plus shadow and label padding.</summary>
    private static int SegmentWidth(string text)
        => TextRenderer.MeasureWidth(text) + SHADOW_MARGIN + LABEL_PADDING;

    private static int NeededWidth(string text, int sideInset)
        => SegmentWidth(text) + (2 * sideInset);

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
        ApplyClock(remaining);
        ApplyHeadline(Current.Headline);
        ApplyHeaderRest(HeaderRestText(Current));
        CompactLine2.Text = CompactLine2Text(Current, OwnName);

        if (!IsExpanded)
            RebuildCompact(quest, effects);
        else
            RebuildExpanded(rows, own, quest, effects);

        ChildOrderDirty = true;
    }

    private void RebuildCompact(Rectangle? quest, Rectangle? effects)
    {
        Title.Visible = false;
        Header.Visible = false;
        Footer.Visible = false;
        MenuLine.Visible = false;
        CompactLine2.Visible = true;
        OwnMarkerY = -1;

        var clockShown = ClockLabel.Text.Length > 0;
        var headlineShown = CompactHeadline.Text.Length > 0;
        var line1Needed = 0;

        if (clockShown)
            line1Needed += SegmentWidth(ClockLabel.Text);

        if (headlineShown)
            line1Needed += SegmentWidth(CompactHeadline.Text);

        if (clockShown && headlineShown)
            line1Needed += TextRenderer.CHAR_WIDTH;

        line1Needed += 2 * OrnateFrame.CORNER_WIDTH;

        Width = SizedWidth(COMPACT_MIN_WIDTH, COMPACT_MAX_WIDTH,
            Math.Max(line1Needed, NeededWidth(CompactLine2.Text, OrnateFrame.CORNER_WIDTH)));
        Height = CompactHeight;
        var pos = PositionFor(Viewport, Width, quest, effects);
        X = pos.X;
        Y = pos.Y;

        LayoutClockGroup();

        CompactLine2.X = OrnateFrame.CORNER_WIDTH;
        CompactLine2.Width = Math.Max(0, Width - (2 * OrnateFrame.CORNER_WIDTH));
        CompactLine2.Y = COMPACT_LINE2_Y;

        foreach (var label in RowLabels)
            label.Visible = false;

        ShownRowCount = 0;
    }

    /// <summary>
    ///     Expanded height for a row count: title in the top border, header and divider, the rows, the optional
    ///     "+N more" line, then the deep ornate footer that holds the Battleworld-window line.
    /// </summary>
    private static int ExpandedHeightFor(int rowCount, bool footerVisible)
    {
        var contentBottom = footerVisible
            ? ROWS_TOP + (rowCount * RowPitch) + TextRenderer.CHAR_HEIGHT
            : ROWS_TOP + (rowCount * RowPitch) - ROW_GAP;

        return contentBottom + FOOTER_STRIP_GAP + OrnateFrame.BORDER_BOTTOM_HEIGHT;
    }

    /// <summary>
    ///     Height the full list may use from <paramref name="pos" />: the rest of the world view, but never past its
    ///     bottom edge (the HUD lives below it) and never over the tile at the view's centre when the panel's
    ///     columns reach that far.
    /// </summary>
    private int AvailableHeight(Point pos)
    {
        var bottomLimit = Viewport.Bottom - BOTTOM_MARGIN;
        var tile = new Rectangle(
            Viewport.X + (Viewport.Width / 2) - 24,
            Viewport.Y + (Viewport.Height / 2) - 24,
            48,
            48);

        if ((pos.X < tile.Right) && (tile.X < pos.X + Width))
            bottomLimit = Math.Min(bottomLimit, tile.Y);

        return Math.Max(0, bottomLimit - pos.Y);
    }

    private void RebuildExpanded(IReadOnlyList<BattleworldScoreRow> rows, int own, Rectangle? quest, Rectangle? effects)
    {
        Title.Visible = true;
        Header.Visible = true;
        CompactHeadline.Visible = false;
        CompactLine2.Visible = false;
        OwnMarkerY = -1;

        //wide enough for the game name between the top corners, the header group, every row past its marker
        //column, the longest "+N more" wording, and the footer line between the bottom corners
        var needed = Math.Max(
            NeededWidth(Title.Text, OrnateFrame.CORNER_WIDTH),
            NeededWidth(MenuLine.Text, OrnateFrame.CORNER_WIDTH));
        needed = Math.Max(needed, NeededWidth("Click to show fewer", PAD) + ROW_TEXT_X - PAD);

        var headerNeeded = SegmentWidth(Header.Text) + (2 * PAD);

        if (ClockLabel.Text.Length > 0)
            headerNeeded += SegmentWidth(ClockLabel.Text) + (3 * TextRenderer.CHAR_WIDTH);

        needed = Math.Max(needed, headerNeeded);

        for (var i = 0; i < rows.Count; i++)
            needed = Math.Max(needed, SegmentWidth(RowText(rows[i])) + ROW_TEXT_X + PAD);

        Width = SizedWidth(EXPANDED_MIN_WIDTH, EXPANDED_MAX_WIDTH, needed);
        var pos = PositionFor(Viewport, Width, quest, effects);
        var availableHeight = AvailableHeight(pos);

        //a long quest tracker can leave no room for even one row under it. The list was opened on purpose and its
        //footer is the way out of the match, so it then covers the tracker until it is closed again
        if (availableHeight < ExpandedHeightFor(1, true))
        {
            pos = PositionFor(Viewport, Width, null, effects);
            availableHeight = AvailableHeight(pos);
        }

        X = pos.X;
        Y = pos.Y;

        var capacityWithFooter = Math.Max(0, (availableHeight - ExpandedHeightFor(0, true)) / RowPitch);
        var capacityWithoutFooter = Math.Max(0, (availableHeight - ExpandedHeightFor(0, false)) / RowPitch);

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
                X = ROW_TEXT_X,
                Height = LABEL_HEIGHT,
                ForegroundColor = Silver,
                ShadowStyle = ShadowStyle.BothSides,
                IsHitTestVisible = false
            };
            RowLabels.Add(label);
            AddChild(label);
        }

        Title.X = OrnateFrame.CORNER_WIDTH;
        Title.Width = Math.Max(0, Width - (2 * OrnateFrame.CORNER_WIDTH));
        Title.Y = TITLE_Y;
        LayoutClockGroup();

        var rowWidth = Math.Max(0, Width - ROW_TEXT_X - PAD);
        Footer.X = ROW_TEXT_X;
        Footer.Width = rowWidth;
        Footer.Visible = footerVisible;
        Footer.Text = footerText;
        Footer.Y = ROWS_TOP + (shown * RowPitch);

        var y = ROWS_TOP;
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
            label.X = ROW_TEXT_X;
            label.Width = rowWidth;
            label.Y = y;

            if (i == own)
                OwnMarkerY = y;

            y += RowPitch;
            label.ForegroundColor = i == own
                ? White
                : row.State == BattleworldScoreState.Out ? OutColor : Silver;
            label.Text = RowText(row);
        }

        ShownRowCount = shown;
        Height = Math.Min(ExpandedHeightFor(shown, footerVisible), availableHeight);

        //the Battleworld-window line rides in the ornate footer, where the poll shows its hint
        MenuLine.Visible = true;
        MenuLine.X = OrnateFrame.CORNER_WIDTH;
        MenuLine.Width = Math.Max(0, Width - (2 * OrnateFrame.CORNER_WIDTH));
        MenuLine.Y = Height - OrnateFrame.BORDER_BOTTOM_HEIGHT + 6;
    }

    /// <summary>The poll's thin divider under the header, in panel-local pixels. Test seam for the layout checks.</summary>
    internal static Rectangle DividerRect(int panelWidth)
        => new(PAD, DividerY, Math.Max(0, panelWidth - (2 * PAD)), 1);

    /// <summary>The small gold marker beside the viewer's own row, in panel-local pixels. Test seam for the layout checks.</summary>
    internal static Rectangle OwnMarkerRect(int rowY)
        => new(PAD, rowY + 2, 4, 7);

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        EnsureChildOrder();

        if (IsExpanded)
            OrnateFrame.Draw(spriteBatch, ScreenX, ScreenY, Width, Height);
        else
            OrnateFrame.DrawSlim(spriteBatch, ScreenX, ScreenY, Width, Height);

        if (IsExpanded)
        {
            var divider = DividerRect(Width);
            DrawRectClipped(
                spriteBatch,
                new Rectangle(ScreenX + divider.X, ScreenY + divider.Y, divider.Width, divider.Height),
                DividerColor);

            if (OwnMarkerY >= 0)
            {
                var marker = OwnMarkerRect(OwnMarkerY);
                DrawRectClipped(
                    spriteBatch,
                    new Rectangle(ScreenX + marker.X, ScreenY + marker.Y, marker.Width, marker.Height),
                    Gold);
            }
        }

        foreach (var child in Children)
            if (child.Visible)
            {
                child.Draw(spriteBatch);
                DebugOverlay.DrawElement(spriteBatch, child);
            }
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
