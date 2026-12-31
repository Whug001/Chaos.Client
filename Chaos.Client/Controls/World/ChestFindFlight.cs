#region
using Chaos.Client.Definitions;
using Chaos.DarkAges.Definitions;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>A point in virtual screen pixels. Pure geometry: no graphics types, so the flight math tests headless.</summary>
public readonly record struct ChestFlyPoint(float X, float Y)
{
    public static ChestFlyPoint operator +(ChestFlyPoint a, ChestFlyPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static ChestFlyPoint operator -(ChestFlyPoint a, ChestFlyPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static ChestFlyPoint operator *(ChestFlyPoint a, float scale) => new(a.X * scale, a.Y * scale);

    public float DistanceTo(ChestFlyPoint other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>The phase a chest-find icon is in. Landing is the flash ring after the icon arrives.</summary>
public enum ChestFlyPhase
{
    Waiting,
    Popping,
    Hanging,
    Flying,
    Landing,
    Done
}

/// <summary>
///     Pure timing, path, scale and target choice for one chest find: how long each phase lasts, where the icon
///     is at any elapsed time, and which HUD page holds a given slot. No graphics, textures or controls — the
///     overlay draws whatever this says. All times are seconds of elapsed time, never frames, so a long frame
///     lands the icon instead of skipping the landing.
/// </summary>
public sealed class ChestFindFlight
{
    public const float PopSeconds = 0.25f;
    public const float HangSeconds = 0.25f;
    public const float FlySeconds = 0.55f;
    public const float FlashSeconds = 0.30f;
    public const float StaggerSeconds = 0.18f;
    public const float HardCapSeconds = 3f;
    public const float PlannedFlyEnd = PopSeconds + HangSeconds + FlySeconds;
    public const float PopRise = 26f;
    public const float FanSpacing = 42f;
    public const float StartScale = 0.45f;
    public const float PeakScale = 1.5f;

    public BattleworldFoundKind Kind { get; private set; }
    public byte Slot { get; private set; }
    public ChestFlyPoint Start { get; private set; }
    public int IndexInChest { get; private set; }
    public float FanOffsetX { get; set; }
    public float StartDelay { get; private set; }
    public float Elapsed { get; private set; }
    public float LocalElapsed => Elapsed - StartDelay;
    public bool HasLanded { get; private set; }
    public bool Finished { get; private set; }
    public bool Cancelled { get; private set; }
    public ChestFlyPoint Position { get; private set; }
    public float Scale { get; private set; } = StartScale;
    public float GlowAlpha { get; private set; }
    public ChestFlyPhase Phase { get; private set; } = ChestFlyPhase.Waiting;
    /// <summary>0 before landing, then 0 at the ring's first moment to 1 as it fades.</summary>
    public float FlashProgress { get; private set; }
    public ChestFlyPoint Target { get; private set; }
    public bool HasTarget { get; private set; }

    private float _segmentStart;
    private float _segmentDuration = FlySeconds;
    private ChestFlyPoint _segmentFrom;
    private bool _segmentStarted;

    private float SegmentEnd => _segmentStart + _segmentDuration;

    /// <summary>Sideways hang offset for one find in a chest of <paramref name="count"/> finds: centred, evenly spaced.</summary>
    public static float FanOffsetFor(int index, int count)
        => count <= 1 ? 0f : (index - (count - 1) / 2f) * FanSpacing;

    public void Reset(BattleworldFoundKind kind, byte slot, ChestFlyPoint start, int indexInChest)
    {
        Kind = kind;
        Slot = slot;
        Start = start;
        IndexInChest = indexInChest;
        FanOffsetX = 0f;
        StartDelay = indexInChest * StaggerSeconds;
        Elapsed = 0f;
        HasLanded = false;
        Finished = false;
        Cancelled = false;
        Position = start;
        Scale = StartScale;
        GlowAlpha = 0f;
        Phase = ChestFlyPhase.Waiting;
        FlashProgress = 0f;
        Target = default;
        HasTarget = false;
        _segmentStart = 0f;
        _segmentDuration = FlySeconds;
        _segmentFrom = default;
        _segmentStarted = false;
    }

    /// <summary>A later find from the same chest batch joined: restagger and refan without restarting the clock.</summary>
    public void SetStaggerIndex(int indexInChest)
    {
        IndexInChest = indexInChest;
        StartDelay = indexInChest * StaggerSeconds;
    }

    public ChestFlyPoint HangEnd() => new(Start.X + FanOffsetX, Start.Y - PopRise);

    /// <summary>
    ///     Advances by <paramref name="dtSeconds"/> of elapsed time toward the current target. Returns true exactly
    ///     once: on the call that lands the icon, however long that frame was. A target that moves mid-flight
    ///     re-anchors the curve at the icon's current position, so the icon never jumps and still arrives on time.
    /// </summary>
    public bool Advance(float dtSeconds, ChestFlyPoint target, bool targetValid)
    {
        if (Finished)
            return false;
        if (float.IsNaN(dtSeconds) || dtSeconds < 0f)
            dtSeconds = 0f;
        if (dtSeconds > 4f)
            dtSeconds = 4f;
        Elapsed += dtSeconds;
        var local = LocalElapsed;

        // whatever happens, a find (and any slot it hides) is over within the cap
        if (Elapsed >= HardCapSeconds)
        {
            Finished = true;
            Phase = ChestFlyPhase.Done;
            GlowAlpha = 0f;
            FlashProgress = 0f;
            return false;
        }

        if (targetValid)
            HandleTarget(target, local, dtSeconds);

        SampleAt(local, out var position, out var scale, out var phase);
        Position = position;
        Scale = scale;
        Phase = phase;
        GlowAlpha = ComputeGlow(local, phase);

        var landedNow = false;
        if (!HasLanded && _segmentStarted && local >= SegmentEnd)
        {
            HasLanded = true;
            landedNow = true;
        }
        if (HasLanded && local >= SegmentEnd + FlashSeconds)
            Finished = true;
        FlashProgress = HasLanded && !Finished
            ? Math.Clamp((local - SegmentEnd) / FlashSeconds, 0f, 1f)
            : 0f;
        return landedNow;
    }

    /// <summary>Clean end without a landing: the slot is shown again at once and no flash or sound follows.</summary>
    public void Cancel()
    {
        if (Finished)
            return;
        Finished = true;
        Cancelled = true;
        Phase = ChestFlyPhase.Done;
        GlowAlpha = 0f;
        FlashProgress = 0f;
    }

    /// <summary>Position and scale at a local elapsed time (stagger offset excluded), for the flight and its trail ghosts.</summary>
    public void SampleAt(float local, out ChestFlyPoint position, out float scale)
    {
        SampleAt(local, out position, out scale, out _);
    }

    private void SampleAt(float local, out ChestFlyPoint position, out float scale, out ChestFlyPhase phase)
    {
        if (local < 0f)
        {
            position = Start;
            scale = StartScale;
            phase = ChestFlyPhase.Waiting;
            return;
        }
        if (local < PopSeconds)
        {
            var p = local / PopSeconds;
            var rise = 1f - MathF.Pow(1f - p, 3f);
            position = new ChestFlyPoint(Start.X, Start.Y - PopRise * rise);
            scale = StartScale + (PeakScale - StartScale) * EaseOutBack(p);
            phase = ChestFlyPhase.Popping;
            return;
        }
        if (local < PopSeconds + HangSeconds)
        {
            var p = (local - PopSeconds) / HangSeconds;
            var fan = p * p * (3f - 2f * p);
            position = new ChestFlyPoint(Start.X + FanOffsetX * fan, Start.Y - PopRise);
            scale = PeakScale;
            phase = ChestFlyPhase.Hanging;
            return;
        }
        if (!_segmentStarted)
        {
            position = HangEnd();
            scale = PeakScale;
            phase = ChestFlyPhase.Flying;
            return;
        }
        if (local < SegmentEnd)
        {
            var p = Math.Clamp((local - _segmentStart) / _segmentDuration, 0f, 1f);
            position = QuadraticBezier(_segmentFrom, ControlPoint(_segmentFrom, Target), Target, p * p);
            scale = PeakScale + (1f - PeakScale) * p;
            phase = ChestFlyPhase.Flying;
            return;
        }
        position = Target;
        scale = 1f;
        phase = HasLanded ? ChestFlyPhase.Landing : ChestFlyPhase.Flying;
    }

    private void HandleTarget(ChestFlyPoint newTarget, float local, float dtSeconds)
    {
        //the slide starts on schedule inside this frame, however long the frame was, but never before the last one ended
        var slideStart = Math.Max(PopSeconds + HangSeconds, local - dtSeconds);
        if (!HasTarget)
        {
            Target = newTarget;
            HasTarget = true;
            if (!_segmentStarted && local >= PopSeconds + HangSeconds)
                BeginSegment(HangEnd(), slideStart, RemainingFly(slideStart));
            return;
        }
        if (Target == newTarget)
        {
            if (!_segmentStarted && local >= PopSeconds + HangSeconds)
                BeginSegment(HangEnd(), slideStart, RemainingFly(slideStart));
            return;
        }
        if (!HasLanded && _segmentStarted && local >= _segmentStart && local < SegmentEnd)
        {
            // re-anchor at the icon's current position along the old curve; the arrival time does not move
            SampleAt(local, out var current, out _);
            var remaining = Math.Max(0.05f, SegmentEnd - local);
            Target = newTarget;
            BeginSegment(current, local, remaining);
            return;
        }
        Target = newTarget;
        if (!_segmentStarted && local >= PopSeconds + HangSeconds)
            BeginSegment(HangEnd(), slideStart, RemainingFly(slideStart));
    }

    private void BeginSegment(ChestFlyPoint from, float startLocal, float duration)
    {
        _segmentFrom = from;
        _segmentStart = startLocal;
        _segmentDuration = duration;
        _segmentStarted = true;
    }

    private static float RemainingFly(float local)
        => Math.Clamp(PlannedFlyEnd - local, 0.05f, FlySeconds);

    private float ComputeGlow(float local, ChestFlyPhase phase)
    {
        return phase switch
        {
            ChestFlyPhase.Waiting => 0f,
            ChestFlyPhase.Popping => Math.Clamp(local / PopSeconds, 0f, 1f) * 0.8f,
            ChestFlyPhase.Hanging => 0.8f,
            ChestFlyPhase.Flying => _segmentStarted
                ? 0.8f * (1f - Math.Clamp((local - _segmentStart) / _segmentDuration, 0f, 1f))
                : 0.8f,
            _ => 0f
        };
    }

    private static float EaseOutBack(float p)
    {
        const float c = 1.2f;
        var q = p - 1f;
        return 1f + (c + 1f) * q * q * q + c * q * q;
    }

    private static ChestFlyPoint ControlPoint(ChestFlyPoint from, ChestFlyPoint to)
    {
        var lift = Math.Clamp(from.DistanceTo(to) * 0.22f, 12f, 90f);
        return new ChestFlyPoint((from.X + to.X) / 2f, (from.Y + to.Y) / 2f - lift);
    }

    private static ChestFlyPoint QuadraticBezier(ChestFlyPoint a, ChestFlyPoint c, ChestFlyPoint b, float t)
    {
        var u = 1f - t;
        return new ChestFlyPoint(
            u * u * a.X + 2f * u * t * c.X + t * t * b.X,
            u * u * a.Y + 2f * u * t * c.Y + t * t * b.Y);
    }
}

/// <summary>Which HUD page holds a slot, and which tab button stands for a book when its page is not shown.</summary>
public static class ChestFlyTargeting
{
    /// <summary>Index into <c>IWorldHud.InventoryTabButtons</c> (the same mapping both HUD layouts use): items 0, skills 1, spells 2.</summary>
    public static int TabButtonIndex(BattleworldFoundKind kind)
        => kind switch
        {
            BattleworldFoundKind.Item => 0,
            BattleworldFoundKind.Skill => 1,
            _ => 2
        };

    public static HudTab TabForKind(BattleworldFoundKind kind)
        => kind switch
        {
            BattleworldFoundKind.Item => HudTab.Inventory,
            BattleworldFoundKind.Skill => HudTab.Skills,
            _ => HudTab.Spells
        };

    /// <summary>
    ///     The tab whose panel shows <paramref name="slot"/>: page 1 slots 1–36, page 2 slots 37–72, and the world
    ///     abilities page (the Tools tab) from 73 on. Items have the one bag page. Null for slot zero.
    /// </summary>
    public static HudTab? PageTabFor(BattleworldFoundKind kind, byte slot)
    {
        if (slot == 0)
            return null;
        if (kind == BattleworldFoundKind.Item)
            return HudTab.Inventory;
        if (slot <= 36)
            return kind == BattleworldFoundKind.Skill ? HudTab.Skills : HudTab.Spells;
        if (slot <= 72)
            return kind == BattleworldFoundKind.Skill ? HudTab.SkillsAlt : HudTab.SpellsAlt;
        return HudTab.Tools;
    }

    public static bool IsExactSlotVisible(BattleworldFoundKind kind, byte slot, HudTab activeTab)
        => PageTabFor(kind, slot) == activeTab;
}
