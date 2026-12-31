#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>
///     Where a chest-find icon lands right now: the exact panel slot (whose control the overlay hides until the
///     icon arrives), or the book's tab button with <see cref="SlotControl" /> null when that page is not shown.
/// </summary>
public readonly record struct ChestFlyTarget(ChestFlyPoint Centre, float Width, float Height, PanelSlot? SlotControl);

/// <summary>
///     The chest-find flight overlay: one lightweight panel over the HUD that pops each new skill, spell or item icon out
///     of its chest and slides it into its panel slot (or onto its tab button). It is never hit-testable, so it
///     cannot take a click, hover or key from anything underneath. Flights come from a fixed pool: spawning
///     reuses entries and updates allocate nothing. Timing, path and scale live in <see cref="ChestFindFlight" />.
/// </summary>
public sealed class ChestFindOverlayControl : UIPanel
{
    private const int POOL_SIZE = 16;
    private const int TRAIL_STEPS = 3;
    private const float TRAIL_STEP_SECONDS = 0.045f;
    private const float ICON_SIZE = 32f;

    //finds of one chest are separate packets that may land on either side of a frame; shorter than the pop, so nobody has fanned out yet
    private const float GROUP_WINDOW_SECONDS = 0.1f;

    private static readonly Color SkillGlow = new(255, 196, 64);
    private static readonly Color SpellGlow = new(150, 120, 255);
    private static readonly Color ItemGlow = new(120, 225, 140);
    private static readonly Color FlashGold = new(255, 210, 80);

    private sealed class Entry
    {
        internal readonly ChestFindFlight Flight = new();
        internal bool Active;
        internal PanelSlot? HiddenSlot;
        internal bool KeepsIcon;
        internal Texture2D? Icon;
        internal float TargetWidth = ICON_SIZE;
        internal float TargetHeight = ICON_SIZE;
    }

    private readonly Entry[] _entries = new Entry[POOL_SIZE];
    private readonly int[] _groupMembers = new int[POOL_SIZE];
    private ChestFlyPoint _groupStart;
    private float _groupClock = -1f;
    private int _groupCount;
    private float _clock;
    private Texture2D? _glowTexture;
    private Texture2D? _ringTexture;

    public ChestFindOverlayControl()
    {
        Name = "ChestFinds";
        Width = ChaosGame.VIRTUAL_WIDTH;
        Height = ChaosGame.VIRTUAL_HEIGHT;
        Visible = false;
        IsHitTestVisible = false;
        IsPassThrough = true;
        ZIndex = 100;
        for (var i = 0; i < _entries.Length; i++)
            _entries[i] = new Entry();
    }

    /// <summary>Resolves the current landing target for a find; null means no target is known this frame.</summary>
    public Func<BattleworldFoundKind, byte, ChestFlyTarget?>? TargetResolver { get; set; }
    /// <summary>True while the find's slot still holds the ability it flew for; false cancels the flight cleanly.</summary>
    public Func<BattleworldFoundKind, byte, bool>? OccupiedProvider { get; set; }
    /// <summary>The shared cached icon for a find's slot, or null to fly without an icon.</summary>
    public Func<BattleworldFoundKind, byte, Texture2D?>? IconProvider { get; set; }
    /// <summary>
    ///     True when the slot already showed this item before the find joined it (a stack that grew): the icon then stays
    ///     drawn while another one flies in. Asked once, at the spawn.
    /// </summary>
    public Func<BattleworldFoundKind, byte, bool>? KeepsIconProvider { get; set; }
    /// <summary>True when every flight must end now (the player died); checked each update.</summary>
    public Func<bool>? CancelAllProvider { get; set; }
    /// <summary>Played once per landing.</summary>
    public Action? LandedSound { get; set; }

    public int ActiveCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _entries.Length; i++)
                if (_entries[i].Active)
                    count++;
            return count;
        }
    }

    public bool HasFlight(BattleworldFoundKind kind, byte slot)
    {
        for (var i = 0; i < _entries.Length; i++)
            if (_entries[i].Active && _entries[i].Flight.Kind == kind && _entries[i].Flight.Slot == slot)
                return true;
        return false;
    }

    /// <summary>
    ///     Starts a find flying from <paramref name="start"/> (screen pixels, captured by the caller). Finds that
    ///     spawn in the same update batch from the same point form one chest group: they stagger and fan out.
    /// </summary>
    public bool Spawn(BattleworldFoundKind kind, byte slot, ChestFlyPoint start)
    {
        var index = -1;
        for (var i = 0; i < _entries.Length; i++)
            if (!_entries[i].Active)
            {
                index = i;
                break;
            }
        if (index < 0)
        {
            //pool exhausted: end the oldest flight cleanly and reuse its entry
            var oldest = 0;
            for (var i = 1; i < _entries.Length; i++)
                if (_entries[i].Flight.Elapsed > _entries[oldest].Flight.Elapsed)
                    oldest = i;
            CancelEntry(_entries[oldest]);
            index = oldest;
        }

        var sameGroup = _groupCount > 0 && ActiveCount > 0 && _clock - _groupClock <= GROUP_WINDOW_SECONDS && start.DistanceTo(_groupStart) < ICON_SIZE * 2;
        if (!sameGroup)
        {
            _groupStart = start;
            _groupClock = _clock;
            _groupCount = 0;
        }

        var entry = _entries[index];
        entry.Flight.Reset(kind, slot, start, _groupCount);
        entry.Icon = IconProvider?.Invoke(kind, slot);
        entry.HiddenSlot = null;
        entry.KeepsIcon = KeepsIconProvider?.Invoke(kind, slot) == true;
        entry.TargetWidth = ICON_SIZE;
        entry.TargetHeight = ICON_SIZE;
        entry.Active = true;
        if (_groupCount < _groupMembers.Length)
            _groupMembers[_groupCount] = index;
        _groupCount++;
        RefanGroup();

        var target = Resolve(entry.Flight);
        if (target is { } resolved)
        {
            entry.TargetWidth = resolved.Width;
            entry.TargetHeight = resolved.Height;
        }
        ApplyHidden(entry, target);
        Visible = true;
        return true;
    }

    private void RefanGroup()
    {
        var count = Math.Min(_groupCount, _groupMembers.Length);
        for (var i = 0; i < count; i++)
        {
            var member = _entries[_groupMembers[i]];
            if (!member.Active)
                continue;
            member.Flight.SetStaggerIndex(i);
            member.Flight.FanOffsetX = ChestFindFlight.FanOffsetFor(i, _groupCount);
        }
    }

    /// <summary>Cancels the flight for one slot (cleared, moved or replaced), showing its icon again at once.</summary>
    public void CancelIf(BattleworldFoundKind kind, byte slot)
    {
        var any = false;
        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            if (entry.Active && entry.Flight.Kind == kind && entry.Flight.Slot == slot)
                CancelEntry(entry);
            else if (entry.Active)
                any = true;
        }
        Visible = any;
    }

    /// <summary>
    ///     Cancels the flight for one slot only when that slot no longer shows what is flying to it. A bag slot also changes
    ///     when its stack grows or its durability moves, and neither ends a flight.
    /// </summary>
    public void CancelIfReplaced(BattleworldFoundKind kind, byte slot)
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            if (!entry.Active || entry.Flight.Kind != kind || entry.Flight.Slot != slot)
                continue;
            if (OccupiedProvider?.Invoke(kind, slot) == false || !ReferenceEquals(IconProvider?.Invoke(kind, slot), entry.Icon))
            {
                CancelIf(kind, slot);
                return;
            }
        }
    }

    /// <summary>Cancels every flight of one book or the bag (it was cleared).</summary>
    public void CancelKind(BattleworldFoundKind kind)
    {
        var any = false;
        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            if (entry.Active && entry.Flight.Kind == kind)
                CancelEntry(entry);
            else if (entry.Active)
                any = true;
        }
        Visible = any;
    }

    /// <summary>Ends every flight without a landing: death, match end, map change, disconnect or redirect.</summary>
    public void ClearAll()
    {
        for (var i = 0; i < _entries.Length; i++)
            if (_entries[i].Active)
                CancelEntry(_entries[i]);
        _groupCount = 0;
        _groupClock = -1f;
        Visible = false;
    }

    public override void Dispose()
    {
        ClearAll();
        _glowTexture?.Dispose();
        _glowTexture = null;
        _ringTexture?.Dispose();
        _ringTexture = null;
        base.Dispose();
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible)
            return;

        var dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (float.IsNaN(dt) || dt < 0f)
            dt = 0f;
        if (dt > 4f)
            dt = 4f;
        _clock += dt;

        if (CancelAllProvider?.Invoke() == true)
        {
            ClearAll();
            return;
        }

        var anyActive = false;
        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            if (!entry.Active)
                continue;
            var flight = entry.Flight;

            if (OccupiedProvider is not null && !OccupiedProvider(flight.Kind, flight.Slot))
            {
                CancelEntry(entry);
                continue;
            }

            var target = Resolve(flight);
            if (target is { } resolved)
            {
                entry.TargetWidth = resolved.Width;
                entry.TargetHeight = resolved.Height;
            }
            //once landed the icon belongs to its slot again, while the flash ring still plays
            if (!flight.HasLanded)
                ApplyHidden(entry, target);

            var landedNow = flight.Advance(dt, target?.Centre ?? default, target is not null);
            if (landedNow)
            {
                Unhide(entry);
                LandedSound?.Invoke();
            }
            if (flight.Finished)
            {
                Unhide(entry);
                entry.Active = false;
                entry.Icon = null;
            } else
                anyActive = true;
        }
        Visible = anyActive;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        //flights cross the whole screen, whatever size it has now
        if (Parent is not null)
        {
            Width = Parent.Width;
            Height = Parent.Height;
        }

        base.Draw(spriteBatch);
        EnsureEffectTextures();

        for (var i = 0; i < _entries.Length; i++)
        {
            var entry = _entries[i];
            if (!entry.Active)
                continue;
            var flight = entry.Flight;

            if (flight.Phase == ChestFlyPhase.Landing)
            {
                DrawFlashRing(spriteBatch, entry);
                continue;
            }
            if (flight.Phase is ChestFlyPhase.Waiting or ChestFlyPhase.Done)
                continue;

            var glowColor = GlowColorFor(flight.Kind);
            if (_glowTexture is not null && flight.GlowAlpha > 0f)
            {
                var glowSize = ICON_SIZE * flight.Scale * 2.4f;
                var dest = Centred(flight.Position, glowSize, glowSize);
                DrawTextureFitted(spriteBatch, _glowTexture, dest, glowColor * (flight.GlowAlpha * 0.5f));
            }

            if (flight.Phase == ChestFlyPhase.Flying && entry.Icon is not null)
            {
                for (var step = TRAIL_STEPS; step >= 1; step--)
                {
                    flight.SampleAt(flight.LocalElapsed - step * TRAIL_STEP_SECONDS, out var ghostPos, out var ghostScale);
                    var ghostAlpha = step switch { 3 => 0.12f, 2 => 0.2f, _ => 0.3f };
                    var ghostSize = ICON_SIZE * ghostScale;
                    DrawTextureFitted(spriteBatch, entry.Icon, Centred(ghostPos, ghostSize, ghostSize), glowColor * ghostAlpha);
                }
            }

            if (entry.Icon is not null)
            {
                var size = ICON_SIZE * flight.Scale;
                DrawTextureFitted(spriteBatch, entry.Icon, Centred(flight.Position, size, size), Color.White);
            }
        }
    }

    private void DrawFlashRing(SpriteBatch spriteBatch, Entry entry)
    {
        var flight = entry.Flight;
        var baseSize = Math.Max(entry.TargetWidth, entry.TargetHeight);
        var size = baseSize * (0.7f + 0.9f * flight.FlashProgress) + 8f;
        var alpha = (1f - flight.FlashProgress) * 0.9f;
        var dest = Centred(flight.Position, size, size);
        if (_ringTexture is not null)
            DrawTextureFitted(spriteBatch, _ringTexture, dest, FlashGold * alpha);
        else
            DrawBorder(spriteBatch, dest, FlashGold * alpha);
    }

    private ChestFlyTarget? Resolve(ChestFindFlight flight)
        => TargetResolver?.Invoke(flight.Kind, flight.Slot);

    private static void ApplyHidden(Entry entry, ChestFlyTarget? target)
    {
        var slotControl = entry.KeepsIcon ? null : target?.SlotControl;
        if (entry.HiddenSlot == slotControl)
        {
            if (slotControl is not null)
                slotControl.IconHidden = true;
            return;
        }
        Unhide(entry);
        entry.HiddenSlot = slotControl;
        if (slotControl is not null)
            slotControl.IconHidden = true;
    }

    private static void Unhide(Entry entry)
    {
        if (entry.HiddenSlot is not null)
            entry.HiddenSlot.IconHidden = false;
        entry.HiddenSlot = null;
    }

    private void CancelEntry(Entry entry)
    {
        entry.Flight.Cancel();
        Unhide(entry);
        entry.Active = false;
        entry.Icon = null;
    }

    private static Color GlowColorFor(BattleworldFoundKind kind)
        => kind switch
        {
            BattleworldFoundKind.Item => ItemGlow,
            BattleworldFoundKind.Skill => SkillGlow,
            _ => SpellGlow
        };

    private static Rectangle Centred(ChestFlyPoint centre, float width, float height)
        => new((int)(centre.X - width / 2f), (int)(centre.Y - height / 2f), (int)(width + 0.5f), (int)(height + 0.5f));

    private void EnsureEffectTextures()
    {
        if (_glowTexture is not null || ChaosGame.Device is null)
            return;
        _glowTexture = BuildRadialTexture(glow: true);
        _ringTexture = BuildRadialTexture(glow: false);
    }

    private Texture2D BuildRadialTexture(bool glow)
    {
        const int size = 64;
        var data = new Color[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x - (size - 1) / 2f;
            var dy = y - (size - 1) / 2f;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            float alpha;
            if (glow)
            {
                var falloff = Math.Clamp(1f - dist / (size / 2f), 0f, 1f);
                alpha = falloff * falloff;
            } else
            {
                var ring = Math.Clamp(1f - Math.Abs(dist - 26f) / 5f, 0f, 1f);
                alpha = ring * ring;
            }
            //the ui batch blends premultiplied: every channel carries the alpha, or the corners would draw white
            data[y * size + x] = Color.White * alpha;
        }
        var texture = new Texture2D(ChaosGame.Device, size, size);
        texture.SetData(data);
        return texture;
    }
}
