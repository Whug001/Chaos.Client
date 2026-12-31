#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World.Popups.Battleworld;
using Chaos.Client.Rendering;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using FluentAssertions;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Tests.Battleworld;

public class BattleworldLobbyLayoutTests
{
    //the window is 600x464 with 16px side margins, sized for the 640x480 smallest client window
    private const int ScreenRight = 584;

    private static int RightOf(int x, int width) => x + width;

    [Test]
    public async Task Window_fits_the_smallest_client_window()
    {
        BattleworldLobbyLayout.WIDTH.Should().Be(600);
        BattleworldLobbyLayout.HEIGHT.Should().Be(464);
        BattleworldLobbyLayout.WIDTH.Should().BeLessThan(640);
        BattleworldLobbyLayout.HEIGHT.Should().BeLessThan(480);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Header_buttons_stay_inside_the_window_for_every_invitation_count()
    {
        //status label, activity button and Return button share one row: no overlap, nothing past the right margin
        RightOf(BattleworldLobbyLayout.ACTIVITY_BUTTON_X, BattleworldLobbyLayout.ACTIVITY_BUTTON_WIDTH)
            .Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.RETURN_BUTTON_X);
        BattleworldLobbyLayout.RETURN_BUTTON_X.Should().BeGreaterThan(0);
        BattleworldLobbyLayout.HEADER_RIGHT.Should().BeLessThanOrEqualTo(ScreenRight);
        RightOf(BattleworldLobbyLayout.RETURN_BUTTON_X, BattleworldLobbyLayout.RETURN_BUTTON_WIDTH)
            .Should().BeLessThanOrEqualTo(ScreenRight);

        for (var shown = 0; shown <= 3; shown++)
        {
            var tabs = BattleworldLobbyLayout.TabRect(BattleworldLobbyLayout.TAB_COUNT - 1, shown);
            tabs.Right.Should().BeLessThanOrEqualTo(ScreenRight);
            BattleworldLobbyLayout.ContentTop(shown).Should().Be(98 + (shown * 24));
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task Team_buttons_fit_the_row_for_every_team_count()
    {
        for (var teams = 1; teams <= 32; teams++)
        {
            var width = BattleworldLobbyLayout.TeamButtonWidth(teams);
            width.Should().BeGreaterThan(0, $"team count {teams} still gets clickable buttons");

            var previousRight = BattleworldLobbyLayout.TEAM_BUTTON_X0;

            //Auto plus one button per team
            for (var i = 0; i <= teams; i++)
            {
                var x = BattleworldLobbyLayout.TeamButtonX(i, teams);
                x.Should().BeGreaterThanOrEqualTo(previousRight, $"team count {teams} button {i} must not overlap the previous one");
                RightOf(x, width).Should().BeLessThanOrEqualTo(ScreenRight, $"team count {teams} button {i} must stay in the window");
                previousRight = RightOf(x, width);
            }
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task Every_list_columns_fill_the_inner_width_exactly_once()
    {
        var lists = new IReadOnlyList<int>[]
        {
            BattleworldLobbyLayout.PlayColumns,
            BattleworldLobbyLayout.RoomsColumns,
            BattleworldLobbyLayout.MemberColumns,
            BattleworldLobbyLayout.PartyColumns,
            BattleworldLobbyLayout.WatchColumns,
            BattleworldLobbyLayout.ResultsColumns
        };

        foreach (var widths in lists)
        {
            widths.Sum().Should().Be(568, "the columns together fill the inner width (600 - 2*16)");

            var x = 0;

            for (var i = 0; i < widths.Count; i++)
            {
                widths[i].Should().BeGreaterThan(0);
                BattleworldLobbyLayout.ColumnLeft(widths, i).Should().Be(x);
                x += widths[i];
            }

            BattleworldLobbyLayout.ColumnLeft(widths, 0).Should().Be(0);
            BattleworldLobbyLayout.ColumnLeft(widths, widths.Count - 1).Should().Be(568 - widths[^1]);
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task Row_columns_start_under_their_headers()
    {
        var row = new BattleworldRow(568, 4) { X = 16 };
        row.SetWidths(BattleworldLobbyLayout.PlayColumns);

        var labels = row.Children.OfType<UILabel>().ToList();
        labels.Should().HaveCount(4);

        //headers sit at LEFT + cumulative width + 4; row labels sit at their column's left + 4 inside the row
        labels[0].X.Should().Be(4);
        labels[1].X.Should().Be(244);
        labels[2].X.Should().Be(344);
        labels[3].X.Should().Be(454);
        labels[0].Width.Should().Be(232);
        labels[1].Width.Should().Be(92);
        labels[2].Width.Should().Be(102);
        labels[3].Width.Should().Be(110);
        labels.Sum(l => l.Width + 8).Should().Be(568);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Results_rows_start_below_the_header_row()
    {
        //a text row is 12px tall: the title at the top, then the header row, then the first result row
        BattleworldLobbyLayout.RESULT_HEADER_TOP.Should().BeGreaterThanOrEqualTo(12);
        BattleworldLobbyLayout.RESULT_ROWS_TOP.Should().BeGreaterThanOrEqualTo(BattleworldLobbyLayout.RESULT_HEADER_TOP + 12);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Records_filter_buttons_are_wide_enough_for_the_usual_labels()
    {
        //the client font is 6px per character; the usual filter labels run to about 40 characters
        BattleworldLobbyLayout.RECORD_FILTER_BUTTON_WIDTH.Should().BeGreaterThanOrEqualTo(240);

        for (var i = 0; i < BattleworldLobbyLayout.RECORD_FILTER_BUTTONS; i++)
        {
            var (x, y) = BattleworldLobbyLayout.RecordFilterButtonPos(i, BattleworldLobbyLayout.RECORD_FILTER_TOP);
            x.Should().BeGreaterThanOrEqualTo(16);
            RightOf(x, BattleworldLobbyLayout.RECORD_FILTER_BUTTON_WIDTH).Should().BeLessThanOrEqualTo(ScreenRight);
            y.Should().BeGreaterThanOrEqualTo(BattleworldLobbyLayout.RECORD_FILTER_TOP);
        }

        BattleworldLobbyLayout.RECORD_FILTER_BUTTONS.Should().Be(4);
        await Task.CompletedTask;
    }

    [Test]
    public async Task Content_height_stays_positive_with_every_invitation_shown()
    {
        BattleworldLobbyLayout.ContentHeight(0).Should().Be(336);
        BattleworldLobbyLayout.ContentHeight(3).Should().Be(264);
        BattleworldLobbyLayout.ContentRect(3).Bottom.Should().Be(434);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Lists_use_the_room_left_when_no_invitation_shows_and_still_fit_when_they_do()
    {
        var pages = new (Func<int, int> Rows, int Reserved, int Minimum)[]
        {
            (BattleworldLobbyLayout.PlayRows, BattleworldLobbyLayout.PLAY_RESERVED, 7),
            (BattleworldLobbyLayout.RoomsRows, BattleworldLobbyLayout.ROOMS_RESERVED, 7),
            (BattleworldLobbyLayout.WatchRows, BattleworldLobbyLayout.WATCH_RESERVED, 7),
            (BattleworldLobbyLayout.ResultsRows, BattleworldLobbyLayout.RESULTS_RESERVED, 8),
            (BattleworldLobbyLayout.RecordsRows, BattleworldLobbyLayout.RECORDS_RESERVED, 4),
            (BattleworldLobbyLayout.PartyRows, BattleworldLobbyLayout.PARTY_RESERVED, 4)
        };

        foreach (var (rows, reserved, _) in pages)
            for (var shown = 0; shown <= 3; shown++)
            {
                var count = rows(shown);
                count.Should().BeGreaterThan(0);
                (count * 18).Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.ContentHeight(shown) - reserved, "the page must fit the frame");
                (count * 18 + reserved).Should().BeGreaterThan(BattleworldLobbyLayout.ContentHeight(shown) - 18, "the list uses the space instead of leaving a blank tail");
            }

        foreach (var (rows, _, minimum) in pages)
        {
            rows(3).Should().BeGreaterThanOrEqualTo(minimum, "every invitation showing still leaves the old row count");
            rows(0).Should().BeGreaterThan(rows(3), "with room to spare the list grows into it");
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task Settings_paging_steps_by_the_shown_count()
    {
        BattleworldLobbyLayout.SettingsShown(0).Should().Be(3);
        BattleworldLobbyLayout.SettingsShown(1).Should().Be(2);
        BattleworldLobbyLayout.SettingsShown(3).Should().Be(2);
        BattleworldLobbyLayout.MembersShown(0).Should().Be(4);
        BattleworldLobbyLayout.MembersShown(2).Should().Be(3);
        BattleworldLobbyLayout.MembersShown(3).Should().Be(2);

        //exactly three settings with an invitation showing two at a time: the third row is reachable
        var pager = BattleworldLobbyLayout.Pager(0, 3, BattleworldLobbyLayout.SettingsShown(1));
        pager.Visible.Should().BeTrue();
        pager.NextEnabled.Should().BeTrue();
        pager.PrevEnabled.Should().BeFalse();

        var second = BattleworldLobbyLayout.Pager(2, 3, BattleworldLobbyLayout.SettingsShown(1));
        second.First.Should().Be(1, "the first shown row clamps so the page is full");
        second.PrevEnabled.Should().BeTrue();
        second.NextEnabled.Should().BeFalse();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Pager_hides_when_there_is_only_one_page()
    {
        BattleworldLobbyLayout.Pager(0, 5, 7).Visible.Should().BeFalse("one page needs no pager");
        BattleworldLobbyLayout.Pager(0, 7, 7).Visible.Should().BeFalse();
        BattleworldLobbyLayout.Pager(0, 0, 7).Visible.Should().BeFalse();
        BattleworldLobbyLayout.Pager(0, 8, 7).Visible.Should().BeTrue();
        BattleworldLobbyLayout.Pager(0, 8, 7).NextEnabled.Should().BeTrue();
        BattleworldLobbyLayout.Pager(7, 8, 7).First.Should().Be(1);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Records_columns_fit_the_server_headings_and_a_game_name()
    {
        //the headings the server sends for each list (PanelRecords), at the client font's 6px per character;
        //a column's text area is its width minus the 4px padding on each side
        var lists = new (BattleworldRecordsType Type, string[] Headers, int GameColumn)[]
        {
            (BattleworldRecordsType.MyStatistics, ["Game", "Matches", "Wins", "Losses", "Best score", "Win streak", "Best streak", "Top statistics"], 0),
            (BattleworldRecordsType.MatchHistory, ["Date", "Game", "Result", "Score", "Place"], 1),
            (BattleworldRecordsType.Leaderboard, ["Rank", "Player", "Wins", "Matches", "Win rate"], -1),
            (BattleworldRecordsType.Seasons, ["Season", "Starts", "Ends", "Status"], -1)
        };

        foreach (var (type, headers, gameColumn) in lists)
        {
            var widths = BattleworldLobbyLayout.RecordsColumns(type, headers.Length);
            widths.Sum().Should().Be(568, $"{type} columns fill the inner width");

            for (var i = 0; i < headers.Length; i++)
            {
                TextRenderer.MeasureWidth(headers[i]).Should().BeLessThanOrEqualTo(widths[i] - 8, $"{type} heading \"{headers[i]}\" must not be cut");
                RightOf(BattleworldLobbyLayout.LEFT + BattleworldLobbyLayout.ColumnLeft(widths, i), widths[i]).Should().BeLessThanOrEqualTo(ScreenRight);
            }

            if (gameColumn >= 0)
                TextRenderer.MeasureWidth("Battle Royale").Should().BeLessThanOrEqualTo(widths[gameColumn] - 8, $"{type} must fit a normal game name");
        }

        //match history dates ("2026-12-30 14:05") fit their column too
        var history = BattleworldLobbyLayout.RecordsColumns(BattleworldRecordsType.MatchHistory, 5);
        TextRenderer.MeasureWidth("2026-12-30 14:05").Should().BeLessThanOrEqualTo(history[0] - 8);

        //an unrecognised column count still fills the width evenly
        BattleworldLobbyLayout.RecordsColumns(BattleworldRecordsType.Seasons, 3).Sum().Should().Be(568);
        BattleworldLobbyLayout.RecordsColumns(BattleworldRecordsType.Seasons, 0).Should().BeEmpty();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Room_page_fits_inside_the_content_area()
    {
        //code line, member header and rows, member pager, team row, settings header and rows, invite row, button row
        const int fullHeight = 24 + 16 + (4 * 18) + 26 + 30 + 16 + (3 * 24) + 14 + 22 + 8 + 22;
        fullHeight.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.ContentHeight(0));

        var compressed = fullHeight
            - ((BattleworldLobbyLayout.MEMBER_ROWS - BattleworldLobbyLayout.MembersShown(3)) * 18)
            - ((BattleworldLobbyLayout.SETTING_ROWS - BattleworldLobbyLayout.SettingsShown(3)) * 24);
        compressed.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.ContentHeight(3));

        await Task.CompletedTask;
    }
}
