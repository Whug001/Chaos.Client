#region
using Chaos.Client.Controls.Components;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Popups.Tcg.Match;

public sealed class TcgDiscardListView : UIElement
{
    public const int COLUMNS = 6;
    public const int ROWS = 2;
    private static readonly Color Gold = new(165, 130, 49);
    private static readonly Color Back = new(20, 14, 8);
    private readonly Func<string, TcgCatalogCardView?> Lookup;
    private readonly TcgCardFace[] Faces;
    private IReadOnlyList<string>? Pile;
    private List<string> Cards = [];
    private int Fallen = -1;
    public string Title { get; private set; } = string.Empty;
    private string Count = string.Empty;

    public TcgDiscardListView(CreatureRenderer creatures, Func<string, TcgCatalogCardView?> lookup)
    {
        Lookup = lookup;
        var rect = TcgMatchLayout.DiscardList;
        X = rect.X;
        Y = rect.Y;
        Width = rect.Width;
        Height = rect.Height;
        Visible = false;
        Faces = Enumerable.Range(0, COLUMNS * ROWS).Select(_ => new TcgCardFace(creatures, 1)).ToArray();
    }

    public TcgSeat Seat { get; private set; }
    public int FirstRow { get; private set; }
    public int MaxFirstRow => Math.Max(0, ((Cards.Count + COLUMNS - 1) / COLUMNS) - ROWS);
    public event Action<int, int>? Scrolled;

    public void Open(TcgSeat seat, string title, IReadOnlyList<string> pile)
    {
        Seat = seat;
        Title = title;
        FirstRow = 0;
        SetPile(pile);
        Visible = true;
    }

    public void SetPile(IReadOnlyList<string> pile)
    {
        if (ReferenceEquals(Pile, pile))
            return;
        Pile = pile;
        Cards = TcgDiscardPile.NewestFirst(pile);
        Fallen = TcgDiscardPile.LastFallen(Cards, Lookup);
        Count = TcgDiscardPile.CountText(Cards.Count);
        FirstRow = Math.Clamp(FirstRow, 0, MaxFirstRow);
    }

    public void Close() => Visible = false;

    public string? KeyAt(int screenX, int screenY)
    {
        if (!Visible || !ScreenBounds.Contains(screenX, screenY))
            return null;
        for (var i = 0; i < Faces.Length; i++)
        {
            var index = (FirstRow * COLUMNS) + i;
            if ((index < Cards.Count) && TcgMatchLayout.DiscardSlot(i).Contains(screenX - ScreenX, screenY - ScreenY))
                return Cards[index];
        }
        return null;
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Left) && TcgMatchLayout.DiscardClose.Contains(e.ScreenX - ScreenX, e.ScreenY - ScreenY))
            Close();
        e.Handled = true;
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        var before = FirstRow;
        FirstRow = Math.Clamp(FirstRow - Math.Sign(e.Delta), 0, MaxFirstRow);
        e.Handled = true;
        if (FirstRow != before)
            Scrolled?.Invoke(e.ScreenX, e.ScreenY);
    }

    private Rectangle At(Rectangle rect) => new(ScreenX + rect.X, ScreenY + rect.Y, rect.Width, rect.Height);

    public override void Draw(SpriteBatch batch)
    {
        if (!Visible)
            return;
        UpdateClipRect();
        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        var shadow = ScreenBounds;
        shadow.Offset(3, 3);
        DrawRect(batch, shadow, new Color(0, 0, 0, 110));
        DrawBorderedRect(batch, ScreenBounds, new Color(33, 20, 8), Gold);
        var inner = ScreenBounds;
        inner.Inflate(-1, -1);
        DrawBorder(batch, inner, new Color(74, 57, 25));
        DrawTextClipped(batch, new Vector2(ScreenX + 10, ScreenY + 6), Title, Gold, false);
        DrawTextClipped(batch, new Vector2(ScreenX + 22 + TextRenderer.MeasureWidth(Title), ScreenY + 6), Count, Color.White, false);
        var close = At(TcgMatchLayout.DiscardClose);
        DrawBorderedRect(batch, close, Back, Gold);
        DrawTextClipped(batch, new Vector2(close.X + 4, close.Y + 1), "X", Color.White, false);

        for (var i = 0; i < Faces.Length; i++)
        {
            var index = (FirstRow * COLUMNS) + i;
            if (index >= Cards.Count)
                break;
            var at = At(TcgMatchLayout.DiscardSlot(i));
            var face = Faces[i];
            face.Card = Lookup(Cards[index]);
            face.Style = TcgCardStyle.Normal;
            face.Foil = false;
            face.FaceDown = false;
            face.FlipProgress = 1f;
            face.Badge = string.Empty;
            face.Owned = true;
            face.Selected = false;
            face.X = at.X;
            face.Y = at.Y;
            if (!TcgCardFace.ArtPresent())
                DrawBorderedRect(batch, at, Back, Gold);
            face.Draw(batch);
            if (index == Fallen)
            {
                at.Inflate(1, 1);
                DrawBorder(batch, at, Color.White);
                at.Inflate(1, 1);
                DrawBorder(batch, at, Color.White);
            }
        }

        var footer = Fallen >= 0
            ? "White outline: last to fall. Recall and Revive bring it back."
            : "No creature here for Recall or Revive to bring back.";
        DrawTextClipped(batch, new Vector2(ScreenX + 10, ScreenY + 207), footer, Color.White, false);
        if (MaxFirstRow <= 0)
            return;
        var track = At(TcgMatchLayout.DiscardTrack);
        DrawRectClipped(batch, track, Back);
        var totalRows = MaxFirstRow + ROWS;
        var height = track.Height * ROWS / totalRows;
        var top = track.Y + ((track.Height - height) * FirstRow / MaxFirstRow);
        DrawRectClipped(batch, new Rectangle(track.X, top, track.Width, height), Gold);
    }
}
