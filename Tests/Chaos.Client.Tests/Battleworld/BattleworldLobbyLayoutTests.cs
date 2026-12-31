#region
using Chaos.Client.ViewModel.Battleworld;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests.Battleworld;

public class BattleworldLobbyLayoutTests
{
    [Test]
    public async Task Window_fits_the_smallest_client_window()
    {
        //the client renders to a 640x480 virtual screen at its smallest (ChaosGame)
        BattleworldLobbyLayout.WIDTH.Should().BeLessThan(640);
        BattleworldLobbyLayout.HEIGHT.Should().BeLessThan(480);
        BattleworldLobbyLayout.RIGHT.Should().Be(BattleworldLobbyLayout.WIDTH - BattleworldLobbyLayout.LEFT);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Header_and_tabs_stay_inside_the_window_for_every_invitation_count()
    {
        for (var shown = 0; shown <= BattleworldLobbyLayout.MAX_INVITATION_ROWS; shown++)
        {
            var tabs = BattleworldLobbyLayout.TabRect(BattleworldLobbyLayout.TAB_COUNT - 1, shown);
            tabs.Right.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.RIGHT);
            BattleworldLobbyLayout.ContentTop(shown).Should().Be(BattleworldLobbyLayout.CONTENT_TOP + (shown * BattleworldLobbyLayout.INVITATION_ROW_HEIGHT));
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task Content_height_stays_positive_with_every_invitation_shown()
    {
        BattleworldLobbyLayout.MIN_CONTENT_HEIGHT.Should().BeGreaterThan(200);
        BattleworldLobbyLayout.ContentRect(BattleworldLobbyLayout.MAX_INVITATION_ROWS).Bottom.Should().Be(BattleworldLobbyLayout.CONTENT_BOTTOM);

        await Task.CompletedTask;
    }

    [Test]
    public async Task List_rows_fit_the_minimum_content_height()
    {
        //the tallest list page: header + rows + pager + one button row
        var tallest = BattleworldLobbyLayout.LIST_HEADER_HEIGHT
            + (BattleworldLobbyLayout.LIST_ROWS * BattleworldLobbyLayout.ROW_HEIGHT)
            + BattleworldLobbyLayout.PAGER_HEIGHT
            + 34;

        tallest.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.MIN_CONTENT_HEIGHT);
    }

    [Test]
    public async Task Room_page_fits_by_giving_up_rows_when_invitations_show()
    {
        //the room page's full height: code line, member header and rows, member pager, team row,
        //settings header and rows, invite row, button row (heights as built in the control)
        const int fullHeight = 24 + 16 + (4 * 18) + 26 + 30 + 16 + (3 * 24) + 14 + 22 + 8 + 22;

        fullHeight.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP);

        //with three invitations shown the page gives up two member rows and one setting row
        var compressed = fullHeight - (2 * BattleworldLobbyLayout.ROW_HEIGHT) - 24;
        compressed.Should().BeLessThanOrEqualTo(BattleworldLobbyLayout.MIN_CONTENT_HEIGHT);

        await Task.CompletedTask;
    }
}
