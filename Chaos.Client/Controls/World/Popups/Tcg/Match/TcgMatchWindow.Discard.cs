#region
using Chaos.Client.Controls.Components;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Popups.Tcg.Match;

public sealed partial class TcgMatchWindow
{
    private TcgDiscardListView DiscardList = null!;
    private UIElement DiscardDismiss = null!;
    private TcgDisplayArgs? DiscardSeenBoard;
    private IReadOnlyList<string>? DiscardShownPile;
    private Point? DiscardPointer;
    private bool? HoverDiscard;
    private TcgCardFace? DiscardFace;
    private static readonly Color DiscardGold = new(165, 130, 49);

    //A UIElement lets moves bubble to the window. A panel would absorb outside clicks before they could dismiss the list.
    private sealed class DiscardDismissView(TcgMatchWindow window) : UIElement
    {
        public override void OnClick(ClickEvent e)
        {
            //Capture survives a prompt closing the list between press and release.
            window.CloseDiscardList();
            e.Handled = true;
        }

        public override void OnMouseDown(MouseDownEvent e)
        {
            if (e.Button == MouseButton.Right)
                window.CloseDiscardList();
            e.Handled = true;
        }
    }

    private void InitializeDiscards()
    {
        DiscardDismiss = new DiscardDismissView(this) { Width = Width, Height = Height, ZIndex = 3, Visible = false };
        DiscardList = new TcgDiscardListView(Creatures, Catalog.Get) { ZIndex = 4 };
        DiscardList.Scrolled += HoverDiscardList;
        DiscardList.VisibilityChanged += visible =>
        {
            DiscardDismiss.Visible = visible;
            if (!visible)
                ClearDiscardHover();
        };
        AddChild(DiscardDismiss);
        AddChild(DiscardList);
    }

    private void CloseDiscardList() => DiscardList.Close();

    private void ResetDiscardList()
    {
        CloseDiscardList();
        DiscardSeenBoard = null;
    }

    private void ClearDiscardHover()
    {
        DiscardPointer = null;
        DiscardShownPile = null;
        HoverDiscard = null;
        HoverHandId = 0;
        HoverCreatureId = 0;
        HoverKey = null;
        HoverPrinting = TcgPrinting.Normal;
        ShowBigCard(null, TcgPrinting.Normal);
    }

    private bool HandleDiscardClick(ClickEvent e)
    {
        if (DiscardList.Visible)
        {
            CloseDiscardList();
            e.Handled = true;
            return true;
        }

        var board = Queue.ShownBoard ?? State.Latest;
        if ((board is null) || (TcgMatchLayout.DiscardAt(e.ScreenX - ScreenX, e.ScreenY - ScreenY) is not { } yours))
            return false;
        var seat = yours ? board.YourSeat : TcgMatchRules.Other(board.YourSeat);
        if (!TcgDiscardPile.CanOpen(board, Input.Mode, seat))
            return false;

        if (Input.Mode == TcgInputMode.CardMenu)
        {
            Input.Cancel();
            SyncCardMenu();
        }
        ClearDiscardHover();
        var player = board.Players[(int)seat];
        DiscardShownPile = player.Graveyard;
        DiscardList.Open(seat, TcgDiscardPile.Title(player.Name, yours && !State.Spectating), player.Graveyard);
        e.Handled = true;
        return true;
    }

    private bool HandleDiscardMouseDown(MouseDownEvent e)
    {
        if (!DiscardList.Visible)
            return false;
        if (e.Button == MouseButton.Right)
            CloseDiscardList();
        e.Handled = true;
        return true;
    }

    private bool HandleDiscardKey(KeyDownEvent e)
    {
        if (!DiscardList.Visible || (e.Keycode != Keycode.Escape) || SayBox.IsFocused)
            return false;
        CloseDiscardList();
        e.Handled = true;
        return true;
    }

    private bool HandleDiscardMove(MouseMoveEvent e)
    {
        if (!DiscardList.Visible)
            return false;
        HoverDiscardList(e.ScreenX, e.ScreenY);
        return true;
    }

    private void HoverDiscardList(int screenX, int screenY)
    {
        DiscardPointer = new Point(screenX, screenY);
        HoverDiscard = null;
        HoverHandId = 0;
        HoverCreatureId = 0;
        HoverKey = DiscardList.KeyAt(screenX, screenY);
        HoverPrinting = TcgPrinting.Normal;
        ShowBigCard(HoverKey, HoverPrinting);
        SyncDiscardPrinting();
    }

    private void SyncDiscardList()
    {
        var before = DiscardSeenBoard;
        var latest = State.Latest;
        DiscardSeenBoard = latest;
        var shown = Queue.ShownBoard ?? latest;
        if (!DiscardList.Visible)
        {
            if ((HoverDiscard is { } yours) && (shown is { Players.Count: >= 2 }))
            {
                var hoveredPile = shown.Players[(int)(yours ? shown.YourSeat : TcgMatchRules.Other(shown.YourSeat))].Graveyard;
                if (!ReferenceEquals(DiscardShownPile, hoveredPile))
                {
                    DiscardShownPile = hoveredPile;
                    HoverKey = TcgDiscardPile.TopCard(hoveredPile, Catalog.Get);
                    HoverPrinting = TcgPrinting.Normal;
                    if (HoverKey is null)
                        ClearDiscardHover();
                    else
                        ShowBigCard(HoverKey, HoverPrinting);
                }
            }
            return;
        }
        if ((State.Ended is not null) || (latest is null) || (shown is null) || (shown.Players.Count < 2)
            || (shown.Players[(int)DiscardList.Seat].Graveyard.Count == 0)
            || TcgDiscardPile.AsksYouAnew(before, latest, Catalog.Get))
        {
            CloseDiscardList();
            return;
        }
        var pile = shown.Players[(int)DiscardList.Seat].Graveyard;
        DiscardList.SetPile(pile);
        if (!ReferenceEquals(DiscardShownPile, pile))
        {
            DiscardShownPile = pile;
            if (DiscardPointer is { } pointer)
                HoverDiscardList(pointer.X, pointer.Y);
        }
    }

    private void DrawDiscards(SpriteBatch batch, TcgDisplayArgs board)
    {
        foreach (var yours in new[] { false, true })
        {
            var seat = yours ? board.YourSeat : TcgMatchRules.Other(board.YourSeat);
            var pile = board.Players[(int)seat].Graveyard;
            var at = At(TcgMatchLayout.DiscardPile(yours));
            if (pile.Count == 0)
            {
                DrawRectClipped(batch, at, new Color(0, 0, 0, 70));
                for (var x = 0; x < at.Width; x += 6)
                {
                    DrawRectClipped(batch, new Rectangle(at.X + x, at.Y, 3, 1), DiscardGold);
                    DrawRectClipped(batch, new Rectangle(at.X + x, at.Bottom - 1, 3, 1), DiscardGold);
                }
                for (var y = 0; y < at.Height; y += 6)
                {
                    DrawRectClipped(batch, new Rectangle(at.X, at.Y + y, 1, 3), DiscardGold);
                    DrawRectClipped(batch, new Rectangle(at.Right - 1, at.Y + y, 1, 3), DiscardGold);
                }
            } else
            {
                DrawRectClipped(batch, new Rectangle(at.X - 2, at.Y + 82, 62, 4), new Color(0, 0, 0, 90));
                for (var layer = Math.Min(2, pile.Count - 1); layer > 0; layer--)
                {
                    var under = at;
                    under.Offset((yours ? -2 : 2) * layer, -2 * layer);
                    if (TcgCardFace.ArtPresent() && (UiRenderer.Instance is { } ui))
                        DrawTextureFitted(batch, ui.GetSpfTexture(TcgCardFace.FRAME_FILE, 0), under, Color.White);
                    else
                        UIElement.DrawBorderedRect(batch, under, BoxBack, DiscardGold);
                }

                DiscardFace ??= new TcgCardFace(Creatures, 1);
                DiscardFace.Card = Catalog.Get(TcgDiscardPile.TopCard(pile, Catalog.Get)!);
                DiscardFace.Style = TcgCardStyle.Normal;
                DiscardFace.Foil = false;
                DiscardFace.FaceDown = false;
                DiscardFace.FlipProgress = 1f;
                DiscardFace.Badge = string.Empty;
                DiscardFace.Owned = true;
                DiscardFace.Selected = false;
                DiscardFace.X = at.X;
                DiscardFace.Y = at.Y;
                if (!TcgCardFace.ArtPresent())
                    UIElement.DrawBorderedRect(batch, at, BoxBack, DiscardGold);
                DiscardFace.Draw(batch);
                if (HoverDiscard == yours)
                    UIElement.DrawBorder(batch, at, DiscardGold);
            }

            var text = $"Discard {pile.Count}";
            var width = TextRenderer.MeasureWidth(text);
            var plate = new Rectangle(at.X + ((at.Width - width) / 2) - 3, at.Y + 87, width + 6, TextRenderer.CHAR_HEIGHT);
            DrawRectClipped(batch, plate, PlateBack);
            DrawTextClipped(batch, new Vector2(plate.X + 3, plate.Y), text, (pile.Count > 0) && (HoverDiscard == yours) ? DiscardGold : Color.White, false);
        }
    }

    private void SyncDiscardPrinting()
    {
        //Graveyards carry keys only, even when an ante with the same key is foil.
        if (((HoverDiscard is not null) || DiscardList.Visible) && (HoverKey is not null))
        {
            BigCard.Style = TcgCardStyle.Normal;
            BigCard.Foil = false;
        }
    }

    private void HoverDiscardPile(TcgDisplayArgs board, int x, int y)
    {
        if ((board.Players.Count < 2) || (TcgMatchLayout.DiscardAt(x, y) is not { } yours))
            return;
        var seat = yours ? board.YourSeat : TcgMatchRules.Other(board.YourSeat);
        if (TcgDiscardPile.TopCard(board.Players[(int)seat].Graveyard, Catalog.Get) is not { } key)
            return;
        DiscardShownPile = board.Players[(int)seat].Graveyard;
        HoverDiscard = yours;
        HoverKey = key;
        HoverPrinting = TcgPrinting.Normal;
    }
}
