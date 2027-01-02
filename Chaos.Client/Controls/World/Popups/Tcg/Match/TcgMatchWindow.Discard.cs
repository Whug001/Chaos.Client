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
    private bool? HoverDiscard;
    private TcgCardFace? DiscardFace;
    private static readonly Color DiscardGold = new(165, 130, 49);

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
        if ((HoverDiscard is not null) && (HoverKey is not null))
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
        HoverDiscard = yours;
        HoverKey = key;
        HoverPrinting = TcgPrinting.Normal;
    }
}
