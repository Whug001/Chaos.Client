#region
using Chaos.Client.Controls.Components;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Geometry.Abstractions.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Popups.Tcg.Match;

public sealed partial class TcgMatchWindow
{
    private static readonly Color BoardFallback = new(46, 32, 20);
    private static readonly Color StripFallback = new(58, 40, 24);
    private static readonly Color ColumnFallback = new(24, 18, 12);
    private static readonly Color PlateBack = new(0, 0, 0, 200);
    private static readonly Color TappedTint = new(150, 150, 150);
    private static readonly Color BoxBack = new(20, 14, 8);
    private static readonly Color DisabledBack = new(12, 12, 12);
    private static readonly Color BlockGlow = new(90, 170, 255);

    private Rectangle At(Rectangle rect) => new(ScreenX + rect.X, ScreenY + rect.Y, rect.Width, rect.Height);

    private void DrawBackground(SpriteBatch batch)
    {
        if (TcgMatchArt.ArtPresent() && (UiRenderer.Instance is { } ui))
        {
            DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.TABLE), At(new Rectangle(0, 0, 640, 480)), Color.White);

            if ((State.Latest is { } latest) && TcgMatchArt.PlaymatPresent(latest.Playmat))
                DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.PlaymatFile(latest.Playmat)), At(TcgMatchLayout.Battlefield), Color.White);
        }
        else
        {
            DrawRectClipped(batch, At(TcgMatchLayout.Board), BoardFallback);
            DrawRectClipped(batch, At(TcgMatchLayout.OpponentStrip), StripFallback);
            DrawRectClipped(batch, At(TcgMatchLayout.YourStrip), StripFallback);
            DrawRectClipped(batch, At(TcgMatchLayout.Column), ColumnFallback);
        }
    }

    private void DrawBoard(SpriteBatch batch, TcgDisplayArgs board, TcgDisplayArgs? latest)
    {
        if (board.Players.Count < 2)
            return;

        var clockMs = (int)(Environment.TickCount64 % int.MaxValue);
        var you = board.Players[(int)board.YourSeat];
        var them = board.Players[(int)TcgMatchRules.Other(board.YourSeat)];

        DrawOpponentStrip(batch, them);
        DrawDiscards(batch, board);

        if ((latest is not null)
            && (latest.Players.Count >= 2)
            && !board.Spectating
            && (Input.Mode == TcgInputMode.Blocking)
            && TcgMatchRules.YouDecide(latest, TcgDecision.Block))
        {
            var incoming = Input.IncomingDamage(latest);

            DrawBlockArrows(batch, latest);
            DrawIncomingDamage(batch, incoming, Input.IncomingDamageText(latest, incoming));
        } else if (ShowsConfirmedBlocks(board, Input))
            DrawConfirmedBlockArrows(batch, board);

        DrawCreaturesInFeetOrder(batch, board, them.Battlefield, you.Battlefield, clockMs);

        if (Queue.PlayingBoard is { } playing && (playing.Players.Count >= 2))
            DrawFresh(batch, playing, clockMs);

        DrawYourStrip(batch, board, you, clockMs);
        DrawButtons(batch);
    }

    private static readonly Color StackCounteredDim = new(0, 0, 0, 150);

    private void DrawStack(SpriteBatch batch, TcgDisplayArgs board)
    {
        if (board.Stack.Count == 0)
            return;

        var count = board.Stack.Count;

        for (var i = 0; i < count; i++)
        {
            var item = board.Stack[i];
            var slot = TcgMatchLayout.StackSlot(count - 1 - i, count);

            DragFace.Card = Catalog.Get(item.Key);
            DragFace.Style = item.Printing.Style;
            DragFace.Foil = item.Printing.Foil;
            DragFace.FaceDown = false;
            DragFace.FlipProgress = 1f;
            DragFace.Badge = string.Empty;
            DragFace.Owned = true;
            DragFace.Selected = false;
            DragFace.X = ScreenX + slot.X;
            DragFace.Y = ScreenY + slot.Y;
            DragFace.Draw(batch);

            var at = new Rectangle(ScreenX + slot.X, ScreenY + slot.Y, slot.Width, slot.Height);
            UIElement.DrawBorder(batch, at, item.Controller == board.YourSeat ? Color.Blue : Color.Red);

            if (!item.Countered)
                continue;

            DrawRectClipped(batch, at, StackCounteredDim);

            for (var yy = 0; yy < at.Height; yy++)
            {
                var xx = (yy * at.Width) / at.Height;
                DrawRectClipped(batch, new Rectangle(at.X + xx, at.Y + yy, 2, 2), Color.Red);
                DrawRectClipped(batch, new Rectangle(at.X + at.Width - 1 - xx, at.Y + yy, 2, 2), Color.Red);
            }
        }
    }

    private void DrawOpponentStrip(SpriteBatch batch, TcgPlayerView them)
    {
        DrawSeal(batch, TcgMatchLayout.OpponentSeal, them.Life, them.Shielded);

        for (var i = 0; i < them.Mana.Count; i++)
            DrawGem(batch, TcgMatchLayout.OpponentGems, i, them.Mana[i]);

        DrawTrapBacks(batch, TcgMatchLayout.OpponentTraps, them.Traps.Count);

        var at = At(TcgMatchLayout.OpponentCounts);
        DrawTextClipped(batch, new Vector2(at.X, at.Y), Fit(them.Name, at.Width), LegendColors.Gold, false);
        DrawTextClipped(batch, new Vector2(at.X, at.Y + 14), $"Hand {them.HandCount}", Color.White, false);
        DrawTextClipped(batch, new Vector2(at.X, at.Y + 28), $"Deck {them.DeckCount}", Color.White, false);
    }

    private void DrawYourStrip(SpriteBatch batch, TcgDisplayArgs board, TcgPlayerView you, int clockMs)
    {
        DrawSeal(batch, TcgMatchLayout.YourSeal, you.Life, you.Shielded);

        for (var i = 0; i < you.Mana.Count; i++)
            DrawGem(batch, TcgMatchLayout.YourGems, i, you.Mana[i], Input.PickedMana.Contains(you.Mana[i].Id));

        DrawTrapBacks(batch, TcgMatchLayout.YourTraps, you.Traps.Count);

        var name = Fit(you.Name, State.Spectating ? 80 : 120);
        DrawTextClipped(batch, new Vector2(ScreenX + 52, ScreenY + 373), name, LegendColors.Gold, false);
        var deck = $"Deck {you.DeckCount}";
        var deckX = ScreenX + 58 + TextRenderer.MeasureWidth(name);
        DrawTextClipped(
            batch,
            new Vector2(deckX, ScreenY + 373),
            deck,
            Color.White,
            false);

        if (State.Spectating)
            DrawTextClipped(
                batch,
                new Vector2(deckX + 6 + TextRenderer.MeasureWidth(deck), ScreenY + 373),
                $"Hand {you.HandCount}",
                Color.White,
                false);

        if (!State.NeedsRedraw && !State.Spectating)
            DrawHand(batch, board, you);
    }

    private void DrawSeal(SpriteBatch batch, Rectangle rect, int life, bool shielded)
    {
        var at = At(rect);

        if (TcgMatchArt.ArtPresent() && (UiRenderer.Instance is { } ui))
            DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.SEAL), at, Color.White);
        else
            DrawRectClipped(batch, at, StripFallback);

        var text = life.ToString();
        var x = at.X + ((at.Width - TextRenderer.MeasureWidth(text)) / 2);
        var y = at.Y + ((at.Height - TextRenderer.CHAR_HEIGHT) / 2);
        DrawTextClipped(batch, new Vector2(x, y), text, Color.White, false);

        if (shielded)
            DrawShield(batch, at);
    }

    private static readonly Color ShieldFallback = new(185, 140, 255);

    private void DrawShield(SpriteBatch batch, Rectangle seal)
    {
        var marker = new Rectangle(seal.Right - 12, seal.Y - 4, 16, 16);

        if (UiRenderer.Instance is { } ui && (ui.GetSpfFrameCount(TcgMatchArt.SHIELD) >= 1))
            DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.SHIELD), marker, Color.White);
        else
            DrawRectClipped(batch, marker, ShieldFallback);
    }

    /// <summary>tcggem.spf frame for a mana card. Light and Dark were added at the end so older files keep working.</summary>
    public static int GemFrame(TcgElement element, bool tapped)
        => element switch
        {
            TcgElement.Light => tapped ? 12 : 10,
            TcgElement.Dark  => tapped ? 13 : 11,
            _                => (int)element + (tapped ? TcgMatchArt.DARK_GEM_OFFSET : 0)
        };

    /// <summary>True when the gem file has no frame for this gem, so it draws the coloured square instead.</summary>
    public static bool GemNeedsSquare(TcgElement element, bool tapped, int frameFileCount)
        => GemFrame(element, tapped) >= frameFileCount;

    private void DrawGem(SpriteBatch batch, Rectangle row, int index, TcgManaView mana, bool picked = false)
    {
        var slot = TcgMatchLayout.Gem(row, index);
        var at = new Rectangle(ScreenX + slot.X, ScreenY + slot.Y - (picked ? 3 : 0), 16, 16);
        var frame = GemFrame(mana.Element, mana.Tapped);

        //a gem file from before Light and Dark has no frames 10-13, so those draw the missing-file square instead
        if (TcgMatchArt.ArtPresent() && (UiRenderer.Instance is { } ui) && !GemNeedsSquare(mana.Element, mana.Tapped, ui.GetSpfFrameCount(TcgMatchArt.GEM)))
            DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.GEM, frame), at, Color.White);
        else
            DrawRectClipped(batch, at, mana.Tapped ? DisabledBack : TcgCardFace.ElementColor(mana.Element));

        if (picked)
            UIElement.DrawBorder(batch, at, LegendColors.Gold);
    }

    private void DrawTrapBacks(SpriteBatch batch, Rectangle row, int count)
    {
        var art = TcgMatchArt.ArtPresent() ? UiRenderer.Instance : null;

        for (var i = 0; i < count; i++)
        {
            var slot = TcgMatchLayout.Trap(row, i);
            var at = new Rectangle(ScreenX + slot.X, ScreenY + slot.Y, 24, 34);

            if (art is not null)
                DrawTextureFitted(batch, art.GetSpfTexture(TcgMatchArt.TRAP), at, Color.White);
            else
                DrawRectClipped(batch, at, BoxBack);
        }
    }

    private void DrawCreaturesInFeetOrder(SpriteBatch batch, TcgDisplayArgs board, List<TcgCreatureView> theirs, List<TcgCreatureView> yours, int clockMs)
    {
        var entries = new List<(TcgCreatureView View, bool Yours, int Index, int Count, int Order)>();

        for (var i = 0; i < theirs.Count; i++)
        {
            var slot = DrawFeet(board, Input, theirs[i].Id, false, i, theirs.Count);
            entries.Add((theirs[i], false, i, theirs.Count, TcgMatchLayout.DrawOrder(slot)));
        }

        for (var i = 0; i < yours.Count; i++)
        {
            var slot = DrawFeet(board, Input, yours[i].Id, true, i, yours.Count);
            entries.Add((yours[i], true, i, yours.Count, TcgMatchLayout.DrawOrder(slot)));
        }

        foreach (var entry in entries.OrderBy(e => e.Order))
            DrawCreature(batch, board, entry.View, entry.Yours, entry.Index, entry.Count, clockMs);
    }

    private void DrawCreature(SpriteBatch batch, TcgDisplayArgs board, TcgCreatureView view, bool yours, int index, int count, int clockMs)
    {
        var facing = TcgMatchLayout.Facing(yours);

        if (AnimatedIds.Contains(view.Id) || DestroyedIds.Contains(view.Id) || FreshIds.Contains(view.Id))
            return;

        var slot = DrawFeet(board, Input, view.Id, yours, index, count);
        var feet = new Point(ScreenX + slot.X, ScreenY + slot.Y);
        var tint = view.Tapped ? TappedTint : Color.White;

        if (CreatureOutlined(view))
            DrawAttackerOutline(batch, slot);

        var choice = TcgCreatureBorders.ForCreature(board, Input, view, Catalog.Get, HoverCreatureId);

        if (choice.Border != TcgCreatureBorder.None)
        {
            if (!yours && (Input.Mode == TcgInputMode.Blocking) && TcgMatchRules.YouDecide(board, TcgDecision.Block))
                DrawAttackerSelectionBorder(batch, slot, choice.Border);
            else
                DrawSelectionBorder(batch, slot, choice.Border, choice.Mode);
        }

        if (yours && ReadyGlow(board, Input, view, HoverCreatureId, Catalog.Get) is var glow && (glow != TcgReadyGlow.None))
            DrawReadyGlow(batch, feet, glow == TcgReadyGlow.Attack ? LegendColors.Gold : BlockGlow, clockMs);

        if (Catalog.Get(view.Key) is { } card)
            Creature.Draw(batch, card, feet, facing, TcgBoardCreature.Pose.Idle, clockMs, tint);
        else
        {
            var box = new Rectangle(feet.X - 16, feet.Y - 32, 32, 32);
            DrawRectClipped(batch, box, BoxBack);
            DrawTextClipped(batch, new Vector2(box.X + 12, box.Y + 10), "?", tint, false);
        }

        var plate = $"{view.Attack}/{view.Health - view.Damage}";
        var plateWidth = TextRenderer.MeasureWidth(plate) + 6;
        var plateRect = new Rectangle(feet.X - (plateWidth / 2), feet.Y + 2, plateWidth, TextRenderer.CHAR_HEIGHT);
        DrawRectClipped(batch, plateRect, PlateBack);
        DrawTextClipped(batch, new Vector2(plateRect.X + 3, plateRect.Y), plate, tint, false);

        if (view.SummoningSick)
            DrawSick(batch, feet, clockMs);

        if (CreatureBadge(board, view) is { } badge)
            DrawOrderBadge(batch, slot, badge);
    }

    /// <summary>Creatures already entered or done attacking in this Update, drawn at their new-board seats.</summary>
    private void DrawFresh(SpriteBatch batch, TcgDisplayArgs playing, int clockMs)
    {
        var seats = new[] { playing.YourSeat, TcgMatchRules.Other(playing.YourSeat) };

        var past = Queue.PastEvents;

        foreach (var id in FreshIds)
        {
            if (DestroyedIds.Contains(id) || AnimatedIds.Contains(id))
                continue;

            foreach (var seat in seats)
            {
                var creatures = playing.Players[(int)seat].Battlefield;
                var index = creatures.FindIndex(creature => creature.Id == id);

                if (index < 0)
                    continue;

                var view = creatures[index];
                var fresh = FreshSeat(past, id, seat, playing.YourSeat);
                var yours = fresh.Yours;
                var slot = fresh.FromControlChange
                    ? ControlChangeFeet(playing, Input, id, fresh.Seat)
                    : DrawFeet(playing, Input, id, yours, index, creatures.Count);
                var feet = new Point(ScreenX + slot.X, ScreenY + slot.Y);
                var tint = view.Tapped ? TappedTint : Color.White;

                if (Catalog.Get(view.Key) is { } card)
                    Creature.Draw(batch, card, feet, TcgMatchLayout.Facing(yours), TcgBoardCreature.Pose.Idle, clockMs, tint);

                var plate = $"{view.Attack}/{view.Health - view.Damage}";
                var plateWidth = TextRenderer.MeasureWidth(plate) + 6;
                var plateRect = new Rectangle(feet.X - (plateWidth / 2), feet.Y + 2, plateWidth, TextRenderer.CHAR_HEIGHT);
                DrawRectClipped(batch, plateRect, PlateBack);
                DrawTextClipped(batch, new Vector2(plateRect.X + 3, plateRect.Y), plate, tint, false);

                if (view.SummoningSick)
                    DrawSick(batch, feet, clockMs);

                break;
            }
        }
    }

    private void DrawReadyGlow(SpriteBatch batch, Point feet, Color color, int clockMs)
    {
        const int HALF_WIDTH = 20;
        const int HALF_HEIGHT = 5;
        var pulse = 0.45f + (0.2f * MathF.Sin(clockMs / 250f));

        for (var row = -HALF_HEIGHT; row < HALF_HEIGHT; row++)
        {
            var y = (row + 0.5f) / HALF_HEIGHT;
            var halfWidth = (int)MathF.Round(HALF_WIDTH * MathF.Sqrt(1 - (y * y)));
            var fade = 1 - (0.5f * MathF.Abs(y));
            DrawRectClipped(batch, new Rectangle(feet.X - halfWidth, feet.Y - 1 + row, halfWidth * 2, 1), color * (pulse * fade));
        }
    }

    private void DrawSick(SpriteBatch batch, Point feet, int clockMs)
    {
        var at = new Rectangle(feet.X - 8, feet.Y - 64, 16, 16);

        if (TcgMatchArt.ArtPresent() && (UiRenderer.Instance is { } ui))
            DrawTextureFitted(batch, ui.GetSpfTexture(TcgMatchArt.ZZZ, (clockMs / 300) % 3), at, Color.White);
        else
            DrawTextClipped(batch, new Vector2(at.X + 4, at.Y + 2), "z", Color.White, false);
    }

    private static string Fit(string text, int width)
    {
        if (TextRenderer.MeasureWidth(text) <= width)
            return text;

        var dots = TextRenderer.MeasureWidth("..");

        //longest prefix that still fits with the dots; binary search keeps this per-frame trim cheap
        var lo = 0;
        var hi = text.Length;

        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;

            if (TextRenderer.MeasureWidth(text.AsSpan(0, mid)) + dots <= width)
                lo = mid;
            else
                hi = mid - 1;
        }

        if (text.Length > 0 && lo == 0)
            lo = 1;

        //never split a surrogate pair at the cut
        if ((lo > 0) && (lo < text.Length) && char.IsHighSurrogate(text[lo - 1]) && char.IsLowSurrogate(text[lo]))
            lo--;

        return text[..lo] + "..";
    }
}
