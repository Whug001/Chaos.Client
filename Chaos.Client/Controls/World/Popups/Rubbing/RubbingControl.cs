#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Definitions;
using Chaos.Client.Extensions;
using Chaos.Client.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Popups.Rubbing;

/// <summary>
///     A wordless carving rubbing: a sandstone slab split into slots, the carving's glyph images in their slots (the
///     others smooth stone), all under sand the player brushes away by holding the left mouse button and dragging. It
///     has no text at all. It closes on the X glyph, Escape or a server Close. Every Show starts fully covered.
/// </summary>
public sealed class RubbingControl : UIPanel
{
    private const int MIN_SLAB_WIDTH = 384;
    //wide enough for the widest glyph (48px) at its own size, with the slot recess and inset around it
    private const int MIN_SLOT_WIDTH = 60;
    private const int SLAB_HEIGHT = 128;
    private const int PAD = 16;
    private const int TOP_PAD = 28;
    private const int CLOSE_SIZE = 14;
    private const int CLOSE_MARGIN = 7;
    private const int BRUSH_RADIUS = 10;
    private const int SLOT_INSET = 4;
    private const int MAX_PARTICLES = 48;

    private static readonly Color Frame = new(92, 70, 42);
    private static readonly Color FrameLight = new(142, 114, 72);
    private static readonly Color Stone = new(190, 160, 112);
    private static readonly Color StoneLight = new(212, 186, 140);
    private static readonly Color StoneDark = new(150, 122, 80);
    private static readonly Color SlotFill = new(168, 140, 96);
    private static readonly Color SlotShadow = new(112, 88, 56);
    private static readonly Color SlotLight = new(214, 190, 146);
    private static readonly Color CloseGlyph = new(236, 220, 180);
    private static readonly Color CloseHover = new(255, 255, 255);
    private static readonly Color SandBase = new(222, 196, 138);
    private static readonly Color SandParticle = new(236, 212, 156);

    private readonly EffectRenderer Effects;
    private readonly Dictionary<Texture2D, Rectangle> GlyphBounds = [];
    private readonly List<Particle> Particles = [];
    private readonly Random Rng = new();
    private IReadOnlyList<(byte Slot, ushort EffectId)> Glyphs = [];
    private bool HasLast;
    private Point LastBrush;
    private SandCover? Sand;
    private Texture2D? SandTexture;
    private int SandVersion = -1;
    private byte SlotCount = 1;
    private int SlabWidth = MIN_SLAB_WIDTH;

    public RubbingControl(EffectRenderer effects)
    {
        Effects = effects;
        Name = "Rubbing";
        Visible = false;
        UsesControlStack = true;
        Width = SlabWidth + (PAD * 2);
        Height = TOP_PAD + SLAB_HEIGHT + PAD;
        this.CenterOnScreen();
    }

    private Rectangle SlabBounds => new(ScreenX + PAD, ScreenY + TOP_PAD, SlabWidth, SLAB_HEIGHT);

    private Rectangle CloseBounds => new(ScreenX + Width - CLOSE_SIZE - CLOSE_MARGIN, ScreenY + CLOSE_MARGIN, CLOSE_SIZE, CLOSE_SIZE);

    /// <summary>Opens the slab with a fresh, fully covered sand layer laid from <paramref name="seed" />.</summary>
    public void Show(byte slotCount, IReadOnlyList<(byte Slot, ushort EffectId)> glyphs, int seed)
    {
        SlotCount = Math.Max((byte)1, slotCount);
        Glyphs = glyphs;
        //effect textures are rebuilt after a map change, so the crops are re-read for each window
        GlyphBounds.Clear();
        //a long lock widens the slab rather than shrinking its glyphs
        SlabWidth = Math.Max(MIN_SLAB_WIDTH, SlotCount * MIN_SLOT_WIDTH);
        Width = SlabWidth + (PAD * 2);
        Sand = new SandCover(SlabWidth, SLAB_HEIGHT, seed);
        SandTexture?.Dispose();
        SandTexture = null;
        SandVersion = -1;
        HasLast = false;
        Particles.Clear();
        this.CenterOnScreen();

        if (!Visible)
            InputDispatcher.Instance?.PushControl(this);

        Visible = true;
    }

    public void Hide()
    {
        if (!Visible)
            return;

        InputDispatcher.Instance?.RemoveControl(this);
        Visible = false;
        HasLast = false;
        Particles.Clear();
    }

    public override void Dispose()
    {
        SandTexture?.Dispose();
        SandTexture = null;
        base.Dispose();
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Keycode == Keycode.Escape)
        {
            Hide();
            e.Handled = true;

            return;
        }

        base.OnKeyDown(e);
    }

    public override void OnClick(ClickEvent e)
    {
        if ((e.Button == MouseButton.Left) && CloseBounds.Contains(e.ScreenX, e.ScreenY))
        {
            Hide();
            e.Handled = true;

            return;
        }

        base.OnClick(e);
    }

    /// <summary>Ticked by the world screen, in seconds. Brushes while the left button is held over the slab.</summary>
    public void Update(float seconds, bool inputBlocked)
    {
        if (!Visible || Sand is null)
            return;

        //the X is polled from this frame's button presses, the same way brushing reads the mouse, so it closes even when
        //the routed click never reaches this window
        if (!inputBlocked && WasCloseClicked())
        {
            Hide();

            return;
        }

        //virtual 640x480 coordinates (the UI's space at any window scale), and the window's own left button, not the global one
        var mouseX = InputBuffer.MouseX;
        var mouseY = InputBuffer.MouseY;
        var slab = SlabBounds;
        var held = !inputBlocked
                   && InputBuffer.IsLeftButtonHeld
                   && slab.Contains(mouseX, mouseY)
                   && !CloseBounds.Contains(mouseX, mouseY);

        if (held)
        {
            var now = new Point(mouseX - slab.X, mouseY - slab.Y);
            var from = HasLast ? LastBrush : now;
            var steps = Math.Max(1, Math.Max(Math.Abs(now.X - from.X), Math.Abs(now.Y - from.Y)) / 4);

            //brush along the drag so a fast stroke leaves no gaps
            for (var i = 1; i <= steps; i++)
                Sand.Brush(new Point(from.X + ((now.X - from.X) * i / steps), from.Y + ((now.Y - from.Y) * i / steps)), BRUSH_RADIUS);

            LastBrush = now;
            HasLast = true;
            SpawnParticles(mouseX, mouseY);
        } else
            HasLast = false;

        TickParticles(seconds);
    }

    private void SpawnParticles(int x, int y)
    {
        for (var i = 0; (i < 2) && (Particles.Count < MAX_PARTICLES); i++)
            Particles.Add(
                new Particle
                {
                    X = x + Rng.Next(-BRUSH_RADIUS / 2, (BRUSH_RADIUS / 2) + 1),
                    Y = y + Rng.Next(-2, 3),
                    VX = (float)((Rng.NextDouble() - 0.5) * 20),
                    VY = (float)(10 + (Rng.NextDouble() * 20)),
                    Life = 0.5f
                });
    }

    private void TickParticles(float seconds)
    {
        for (var i = Particles.Count - 1; i >= 0; i--)
        {
            var p = Particles[i];
            p.Life -= seconds;
            p.X += p.VX * seconds;
            p.Y += p.VY * seconds;
            p.VY += 90f * seconds;

            if (p.Life <= 0f)
                Particles.RemoveAt(i);
            else
                Particles[i] = p;
        }
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        var panel = new Rectangle(ScreenX, ScreenY, Width, Height);
        var slab = SlabBounds;

        //outer frame and the stone slab
        DrawRect(spriteBatch, panel, Frame);
        DrawBorder(spriteBatch, panel, FrameLight);
        DrawRect(spriteBatch, new Rectangle(slab.X - 3, slab.Y - 3, slab.Width + 6, slab.Height + 6), StoneDark);
        DrawRect(spriteBatch, slab, Stone);
        DrawRect(spriteBatch, new Rectangle(slab.X, slab.Y, slab.Width, 2), StoneLight);
        DrawRect(spriteBatch, new Rectangle(slab.X, slab.Y, 2, slab.Height), StoneLight);

        DrawSlots(spriteBatch, slab);
        DrawSand(spriteBatch, slab);
        DrawParticles(spriteBatch);
        DrawClose(spriteBatch);
    }

    private void DrawSlots(SpriteBatch spriteBatch, Rectangle slab)
    {
        var slotWidth = slab.Width / SlotCount;

        for (var i = 0; i < SlotCount; i++)
        {
            var slot = new Rectangle(slab.X + (i * slotWidth) + SLOT_INSET, slab.Y + SLOT_INSET, slotWidth - (SLOT_INSET * 2), slab.Height - (SLOT_INSET * 2));

            //recessed: dark top-left lip, light bottom-right lip
            DrawRect(spriteBatch, slot, SlotFill);
            DrawRect(spriteBatch, new Rectangle(slot.X, slot.Y, slot.Width, 2), SlotShadow);
            DrawRect(spriteBatch, new Rectangle(slot.X, slot.Y, 2, slot.Height), SlotShadow);
            DrawRect(spriteBatch, new Rectangle(slot.X, slot.Bottom - 2, slot.Width, 2), SlotLight);
            DrawRect(spriteBatch, new Rectangle(slot.Right - 2, slot.Y, 2, slot.Height), SlotLight);

            foreach (var glyph in Glyphs)
            {
                if (glyph.Slot != i)
                    continue;

                //frame 0 of the effect, cropped to its visible pixels (the glyph is a small mark in a large effect canvas), centred
                //in the slot at its own size, so it reads the same however many slots the lock has; shrunk only if it would not fit
                if (Effects.GetFrame(glyph.EffectId, 0) is not { } frame)
                    continue;

                var tex = frame.Texture;
                var src = VisibleBounds(tex);
                var scale = Math.Min(1f, Math.Min((slot.Width - 4) / (float)src.Width, (slot.Height - 4) / (float)src.Height));
                var w = Math.Max(1, (int)(src.Width * scale));
                var h = Math.Max(1, (int)(src.Height * scale));

                spriteBatch.Draw(tex, new Rectangle(slot.X + ((slot.Width - w) / 2), slot.Y + ((slot.Height - h) / 2), w, h), src, Color.White);
            }
        }
    }

    //the smallest rectangle holding every non-transparent pixel of a glyph frame, read once per texture
    private Rectangle VisibleBounds(Texture2D tex)
    {
        if (GlyphBounds.TryGetValue(tex, out var cached))
            return cached;

        var pixels = new Color[tex.Width * tex.Height];
        tex.GetData(pixels);

        int left = tex.Width, top = tex.Height, right = -1, bottom = -1;

        for (var y = 0; y < tex.Height; y++)
            for (var x = 0; x < tex.Width; x++)
            {
                if (pixels[(y * tex.Width) + x].A == 0)
                    continue;

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }

        var bounds = right < 0 ? new Rectangle(0, 0, tex.Width, tex.Height) : new Rectangle(left, top, right - left + 1, bottom - top + 1);
        GlyphBounds[tex] = bounds;

        return bounds;
    }

    private void DrawSand(SpriteBatch spriteBatch, Rectangle slab)
    {
        if (Sand is null)
            return;

        SandTexture ??= new Texture2D(ChaosGame.Device, SlabWidth, SLAB_HEIGHT);

        if (SandVersion != Sand.Version)
        {
            var pixels = new Color[SlabWidth * SLAB_HEIGHT];

            for (var y = 0; y < SLAB_HEIGHT; y++)
            {
                for (var x = 0; x < SlabWidth; x++)
                {
                    if (Sand.IsCleared(x, y))
                        continue;

                    //grain darkens or lightens the sand a little; premultiplied, fully opaque
                    var shade = (Sand.Grain(x, y) / 255f * 0.22f) - 0.11f;
                    pixels[(y * SlabWidth) + x] = new Color(
                        Math.Clamp(SandBase.R + (int)(shade * 255), 0, 255),
                        Math.Clamp(SandBase.G + (int)(shade * 255), 0, 255),
                        Math.Clamp(SandBase.B + (int)(shade * 255), 0, 255),
                        255);
                }
            }

            SandTexture.SetData(pixels);
            SandVersion = Sand.Version;
        }

        spriteBatch.Draw(SandTexture, slab, Color.White);
    }

    private void DrawParticles(SpriteBatch spriteBatch)
    {
        foreach (var p in Particles)
            DrawRect(spriteBatch, new Rectangle((int)p.X, (int)p.Y, 2, 2), SandParticle * Math.Clamp(p.Life * 2f, 0f, 1f));
    }

    private bool WasCloseClicked()
    {
        var close = CloseBounds;

        foreach (var evt in InputBuffer.Events)
            if ((evt.Kind == BufferedInputKind.MouseButton)
                && evt.IsPress
                && (evt.Button == MouseButton.Left)
                && close.Contains(evt.X, evt.Y))
                return true;

        return false;
    }

    //an X drawn as two diagonals of pixels, no letters
    private void DrawClose(SpriteBatch spriteBatch)
    {
        var box = CloseBounds;
        var hover = box.Contains(InputBuffer.MouseX, InputBuffer.MouseY);
        var color = hover ? CloseHover : CloseGlyph;

        DrawRect(spriteBatch, box, SlotShadow);
        DrawBorder(spriteBatch, box, FrameLight);

        for (var i = 3; i < CLOSE_SIZE - 3; i++)
        {
            DrawRect(spriteBatch, new Rectangle(box.X + i, box.Y + i, 2, 2), color);
            DrawRect(spriteBatch, new Rectangle(box.X + CLOSE_SIZE - 1 - i - 1, box.Y + i, 2, 2), color);
        }
    }

    private struct Particle
    {
        public float X;
        public float Y;
        public float VX;
        public float VY;
        public float Life;
    }
}
