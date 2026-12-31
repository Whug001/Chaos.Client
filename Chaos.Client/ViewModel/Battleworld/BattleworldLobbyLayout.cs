#region
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>
///     The Battleworld lobby window's fixed geometry (600 x 464, the Commission Board's height), sized for the smallest client window
///     (the 640 x 480 virtual screen) in both HUD layouts. The header (title, activity status, notice)
///     never moves; the invitation strip sits under the notice and pushes the tabs and the tab content
///     down by its height, so <see cref="ContentBottom" /> is the line no tab content may pass even with
///     every invitation row shown.
/// </summary>
public static class BattleworldLobbyLayout
{
    public const int WIDTH = 600;
    public const int HEIGHT = 464;
    public const int LEFT = 16;
    public const int INNER_WIDTH = WIDTH - (2 * LEFT);
    public const int RIGHT = LEFT + INNER_WIDTH;

    public const int TITLE_TOP = 8;
    public const int STATUS_TOP = 28;
    public const int STATUS_WIDTH = 372;
    public const int ACTIVITY_BUTTON_WIDTH = 120;
    public const int RETURN_BUTTON_WIDTH = 132;
    public const int BUTTON_GAP = 6;
    public const int NOTICE_TOP = 54;

    public const int INVITATION_TOP = 72;
    public const int INVITATION_ROW_HEIGHT = 24;
    public const int MAX_INVITATION_ROWS = 3;

    /// <summary>The tabs row with no invitations showing.</summary>
    public const int TABS_TOP = 72;
    /// <summary>The tab content with no invitations showing.</summary>
    public const int CONTENT_TOP = 98;

    /// <summary>How far the invitations push the tabs and content down: one row per shown invitation.</summary>
    public static int InvitationHeight(int shownRows) => Math.Clamp(shownRows, 0, MAX_INVITATION_ROWS) * INVITATION_ROW_HEIGHT;

    public static int TabsTop(int shownInvitations) => TABS_TOP + InvitationHeight(shownInvitations);

    public static int ContentTop(int shownInvitations) => CONTENT_TOP + InvitationHeight(shownInvitations);

    /// <summary>Content must end by here (above the frame's bottom border and the Close button row).</summary>
    public const int CONTENT_BOTTOM = HEIGHT - 30;

    /// <summary>Content height left with every invitation row shown.</summary>
    public const int MIN_CONTENT_HEIGHT = CONTENT_BOTTOM - (CONTENT_TOP + (MAX_INVITATION_ROWS * INVITATION_ROW_HEIGHT));

    public const int TAB_COUNT = 6;
    public const int TAB_GAP = 4;
    public const int TAB_WIDTH = (INNER_WIDTH - ((TAB_COUNT - 1) * TAB_GAP)) / TAB_COUNT;

    public const int ROW_HEIGHT = 18;
    public const int LIST_HEADER_HEIGHT = 16;
    public const int PAGER_HEIGHT = 24;

    /// <summary>Rows in the tall lists (games, rooms, watch).</summary>
    public const int LIST_ROWS = 7;
    /// <summary>Rows in the member lists (room roster, party).</summary>
    public const int MEMBER_ROWS = 4;
    /// <summary>Result rows.</summary>
    public const int RESULT_ROWS = 8;
    /// <summary>Records rows.</summary>
    public const int RECORD_ROWS = 6;
    /// <summary>Setting rows shown at once (the rest page).</summary>
    public const int SETTING_ROWS = 3;

    public static Rectangle TabRect(int index, int shownInvitations)
        => new(LEFT + (index * (TAB_WIDTH + TAB_GAP)), TabsTop(shownInvitations), TAB_WIDTH, 22);

    /// <summary>The inner rectangle tab content must stay inside, for the layout tests.</summary>
    public static Rectangle ContentRect(int shownInvitations)
        => new(LEFT, ContentTop(shownInvitations), INNER_WIDTH, CONTENT_BOTTOM - ContentTop(shownInvitations));
}
