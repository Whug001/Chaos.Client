namespace Chaos.Client.Rendering;

/// <summary>Game-loop-thread zone input. Countdown is informational; only Set changes the damaging region.
///     While a shrink creeps in, the drawn wall glides from the current radius to one tile less and arrives when the server
///     drops that tile: it runs up to a tile ahead of the damage, never behind it.</summary>
public sealed class ZoneState
{
    public const float CURTAIN_SWEEP_SECONDS = 0.8f;
    private readonly Dictionary<int, ZoneBoundary> Cache = [];
    private int Width, Height, CenterX, CenterY;
    private float TransitionAge = CURTAIN_SWEEP_SECONDS;
    private float TransitionSeconds = CURTAIN_SWEEP_SECONDS;

    public ZoneBoundary? Current { get; private set; }
    public ZoneBoundary? Preview { get; private set; }
    public ZoneBoundary? CurtainFrom { get; private set; }
    internal ZoneSweep? Sweep { get; private set; }
    public double MillisecondsUntilShrink { get; private set; }
    /// <summary>A shrink is running: <see cref="Sweep" /> holds the wall between the current radius and the next tile.</summary>
    public bool IsCreeping { get; private set; }
    public float TransitionProgress => Math.Clamp(TransitionAge / TransitionSeconds, 0, 1);
    public bool HasMap => Width > 0 && Height > 0;
    //0 means no shrink time is known, so it must not read as urgent
    public float PreviewBlinkHz => (MillisecondsUntilShrink > 0 && MillisecondsUntilShrink <= ZoneRenderer.PREVIEW_URGENT_MILLISECONDS)
        ? ZoneRenderer.PREVIEW_URGENT_BLINK_HZ : ZoneRenderer.PREVIEW_BLINK_HZ;

    /// <summary>A new map, even with identical dimensions, discards all previous game information.</summary>
    public void SetMap(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Clear();
        Width = width;
        Height = height;
    }

    public void Set(int centerX, int centerY, int radius, int? nextRadius = null, double millisecondsUntilShrink = 0, double millisecondsUntilNextTile = 0)
    {
        if (Width <= 0 || Height <= 0) throw new InvalidOperationException("A map must be set before its zone.");
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        if (nextRadius is { } next && (next < 0 || next >= radius))
            throw new ArgumentOutOfRangeException(nameof(nextRadius), "The preview must be a smaller non-negative radius.");
        if (!double.IsFinite(millisecondsUntilShrink) || millisecondsUntilShrink < 0)
            throw new ArgumentOutOfRangeException(nameof(millisecondsUntilShrink));
        if (!double.IsFinite(millisecondsUntilNextTile) || millisecondsUntilNextTile < 0)
            throw new ArgumentOutOfRangeException(nameof(millisecondsUntilNextTile));

        var previous = Current;
        var sameCenter = previous is not null && CenterX == centerX && CenterY == centerY;
        if (!sameCenter) Cache.Clear();
        CenterX = centerX;
        CenterY = centerY;
        Current = Get(radius);
        Preview = nextRadius is { } preview ? Get(preview) : null;
        MillisecondsUntilShrink = millisecondsUntilShrink;

        var wasCreeping = IsCreeping;
        IsCreeping = millisecondsUntilNextTile > 0 && radius > 0;
        if (IsCreeping)
        {
            //the same tile announced again (a map refresh) must not pull the wall back
            if (wasCreeping && ReferenceEquals(previous, Current)) return;
            CurtainFrom = Current;
            Sweep = ZoneSweep.Build(Current, Get(radius - 1));
            TransitionSeconds = (float)(millisecondsUntilNextTile / 1000);
            TransitionAge = 0;
            return;
        }

        if (wasCreeping)
        {
            //the wall has already glided onto this border
            EndSweep();
            return;
        }

        if (!ReferenceEquals(previous, Current))
        {
            TransitionSeconds = CURTAIN_SWEEP_SECONDS;
            CurtainFrom = sameCenter ? previous : null;
            Sweep = CurtainFrom is { } from ? ZoneSweep.Build(from, Current) : null;
            TransitionAge = Sweep is null ? CURTAIN_SWEEP_SECONDS : 0;
        }
    }

    private void EndSweep()
    {
        CurtainFrom = null;
        Sweep = null;
        TransitionSeconds = TransitionAge = CURTAIN_SWEEP_SECONDS;
    }

    private ZoneBoundary Get(int radius)
    {
        if (!Cache.TryGetValue(radius, out var boundary))
        {
            boundary = ZoneBoundary.Build(CenterX, CenterY, radius, Width, Height);
            Cache.Add(radius, boundary);
        }
        return boundary;
    }

    public bool IsUnsafe(int tileX, int tileY)
        => Current is { } current && tileX >= 0 && tileY >= 0 && tileX < Width && tileY < Height
            && !ZoneBoundary.Contains(tileX, tileY, current.CenterX, current.CenterY, current.Radius);

    public void Update(float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0) return;
        MillisecondsUntilShrink = Math.Max(0, MillisecondsUntilShrink - seconds * 1000.0);
        TransitionAge = Math.Min(TransitionSeconds, TransitionAge + seconds);
        //a creeping wall waits at the next tile until the server drops it
        if (TransitionProgress >= 1 && !IsCreeping) EndSweep();
    }

    /// <summary>Retains only the map dimensions, so a later announcement can start a new zone on this map.</summary>
    public void Clear()
    {
        Current = Preview = null;
        IsCreeping = false;
        EndSweep();
        Cache.Clear();
        MillisecondsUntilShrink = 0;
    }
}
