#region
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>One sprite in a <see cref="FlyByFlock" />. Its position is relative to the viewport's top-left.</summary>
public sealed class Flyer
{
    internal Flyer() { }

    public Vector2 Position { get; internal set; }

    /// <summary>+1 while flying right, -1 while flying left.</summary>
    public int Direction { get; internal init; }

    /// <summary>True for the extra flyer at the back of a team, which draws <see cref="FlyByStyle.TailFrame" />.</summary>
    public bool IsTail { get; internal init; }

    internal float VelocityX { get; init; }
    internal float Drift { get; init; }
    internal float WaveAmplitude { get; init; }
    internal float WaveFreq { get; init; }
    internal float WavePhase { get; init; }
    internal float FlapRate { get; init; }
    internal float FlapPhase { get; init; }
    internal float Age { get; set; }
    internal float DartTimer { get; set; }
    internal Vector2 Dart { get; set; }
}

/// <summary>
///     The flight logic behind <see cref="FlyByRenderer" />, with no graphics: while spawning, a group of flyers enters
///     from the left or right edge after a random delay, crosses with a bob and random darts, and is removed past the
///     far edge. Camera movement shifts every flyer, so they fly over the MAP. Touched only on the game-loop thread.
/// </summary>
public sealed class FlyByFlock
{
    private readonly FlyByStyle Style;
    private readonly Random Rng;
    private readonly List<Flyer> FlyerList = [];
    private float? GroupTimer; // seconds to the next group; null while not spawning

    public FlyByFlock(FlyByStyle style, Random rng)
    {
        Style = style;
        Rng = rng;
    }

    public IReadOnlyList<Flyer> Flyers => FlyerList;

    /// <summary>How many groups have spawned since this flock was made. Tests use it to time the gaps.</summary>
    public int GroupsSpawned { get; private set; }

    /// <summary>
    ///     How far behind its leader the latest group's last flyer started, px. Zero for a scattered group, where
    ///     <see cref="FlyByStyle.SpreadAlong" /> is the limit instead.
    /// </summary>
    public float GroupDepth { get; private set; }

    /// <summary>Removes every flyer and restarts the first-group delay. Used on map change.</summary>
    public void Reset()
    {
        FlyerList.Clear();
        GroupTimer = null;
    }

    /// <summary>The index into <see cref="FlyByStyle.Frames" /> that <paramref name="flyer" /> shows now.</summary>
    public int FrameOf(Flyer flyer)
    {
        if (flyer.IsTail)
            return Style.Frames.Count;

        var cycle = Style.FrameCycle;
        var step = (int)(((flyer.Age * flyer.FlapRate) + flyer.FlapPhase) * cycle.Length);

        return cycle[step % cycle.Length];
    }

    /// <summary>
    ///     Advances every flyer by <paramref name="dt" /> seconds. While <paramref name="spawning" /> is true, counts
    ///     down to the next group. Turning spawning off forgets the countdown, so switching back on waits the first-group
    ///     delay again. A camera shift bigger than the viewport is a teleport and is ignored.
    /// </summary>
    public void Update(float dt, Vector2 viewportSize, Vector2 cameraShift, bool spawning)
    {
        if (dt <= 0f)
            return;

        if ((MathF.Abs(cameraShift.X) > viewportSize.X) || (MathF.Abs(cameraShift.Y) > viewportSize.Y))
            cameraShift = Vector2.Zero;

        if (spawning)
        {
            GroupTimer = (GroupTimer ?? Roll(Style.FirstGroupMin, Style.FirstGroupMax)) - dt;

            if (GroupTimer <= 0f)
            {
                SpawnGroup(viewportSize);
                GroupTimer = Roll(Style.GapMin, Style.GapMax);
            }
        }
        else
            GroupTimer = null;

        for (var i = FlyerList.Count - 1; i >= 0; i--)
        {
            var flyer = FlyerList[i];
            Move(flyer, dt, cameraShift);

            if (HasLeft(flyer, viewportSize.X))
                FlyerList.RemoveAt(i);
        }
    }

    private void SpawnGroup(Vector2 viewportSize)
    {
        var direction = Rng.Next(2) == 0 ? 1 : -1;
        var entryX = direction > 0 ? -Style.EntryMargin : viewportSize.X + Style.EntryMargin;
        var lineY = Roll(Style.BandTop, MathF.Max(Style.BandTop, viewportSize.Y * Style.BandBottom));
        var speed = Roll(Style.SpeedMin, Style.SpeedMax);
        var drift = Roll(-Style.DriftMax, Style.DriftMax);
        var count = Rng.Next(Style.GroupMin, Style.GroupMax + 1);

        var vee = Style.Formation == FlyByFormation.Vee;
        var team = Style.Formation == FlyByFormation.Team;
        var flapPhase = Roll(0f, 1f); //a team gallops in step

        //in a V, flyer 0 leads, flyers 1..lead trail up one arm and the rest trail down the other
        var lead = vee ? Rng.Next(2, Math.Max(3, count - 2)) : 0;
        GroupDepth = 0f;

        for (var i = 0; i < count; i++)
        {
            Vector2 position;

            if (team)
            {
                var row = i / 2;
                var side = i % 2 == 0 ? -0.5f : 0.5f;

                position = new Vector2(entryX - (direction * row * Style.VeeAlong), lineY + (side * Style.VeeAcross));
                GroupDepth = MathF.Max(GroupDepth, row * Style.VeeAlong);
            }
            else if (vee)
            {
                var arm = i <= lead ? -1 : 1;
                var k = i <= lead ? i : i - lead;
                var jitter = i == 0 ? Vector2.Zero : new Vector2(Roll(-Style.VeeJitter, Style.VeeJitter), Roll(-Style.VeeJitter, Style.VeeJitter));

                position = new Vector2(
                    entryX - (direction * ((k * Style.VeeAlong) + jitter.X)),
                    lineY + (arm * k * Style.VeeAcross) + jitter.Y);

                GroupDepth = MathF.Max(GroupDepth, (k * Style.VeeAlong) + Style.VeeJitter);
            }
            else
                position = new Vector2(
                    entryX - (direction * Roll(0f, Style.SpreadAlong)),
                    lineY + Roll(-Style.SpreadAcross, Style.SpreadAcross));

            FlyerList.Add(
                new Flyer
                {
                    Direction = direction,
                    Position = position,
                    VelocityX = direction * speed * Roll(1f - Style.SpeedJitter, 1f + Style.SpeedJitter),
                    Drift = drift,
                    WaveAmplitude = Style.WaveAmplitude * Roll(0.7f, 1.3f),
                    WaveFreq = Style.WaveFreq * Roll(0.8f, 1.2f),
                    WavePhase = Roll(0f, MathF.Tau),
                    FlapRate = Roll(Style.FlapMin, Style.FlapMax),
                    FlapPhase = team ? flapPhase : Roll(0f, 1f)
                });
        }

        if (team && (Style.TailFrame is not null))
        {
            var behind = GroupDepth + (1.5f * Style.VeeAlong);
            GroupDepth = behind;

            FlyerList.Add(
                new Flyer
                {
                    Direction = direction,
                    IsTail = true,
                    Position = new Vector2(entryX - (direction * behind), lineY),
                    VelocityX = direction * speed,
                    Drift = drift
                });
        }

        GroupsSpawned++;
    }

    //velocity plus the group's drift, the bob (the derivative of a sine, so the height swings by WaveAmplitude) and the
    //current dart, plus the camera shift
    private void Move(Flyer flyer, float dt, Vector2 cameraShift)
    {
        flyer.Age += dt;

        if (Style.DartIntervalMax > 0f)
        {
            flyer.DartTimer -= dt;

            if (flyer.DartTimer <= 0f)
            {
                flyer.DartTimer = Roll(Style.DartIntervalMin, Style.DartIntervalMax);
                flyer.Dart = new Vector2(Roll(-Style.DartSpeed.X, Style.DartSpeed.X), Roll(-Style.DartSpeed.Y, Style.DartSpeed.Y));
            }
        }

        var angle = (MathF.Tau * flyer.WaveFreq * flyer.Age) + flyer.WavePhase;
        var bob = flyer.WaveAmplitude * MathF.Tau * flyer.WaveFreq * MathF.Cos(angle);
        var velocity = new Vector2(flyer.VelocityX + flyer.Dart.X, flyer.Drift + flyer.Dart.Y + bob);

        flyer.Position += cameraShift + (velocity * dt);
    }

    //gone once past the far edge, or pushed back (a player walking with the flyers) further outside the entry edge than
    //a group can stretch. a V stretches by its own depth
    private bool HasLeft(Flyer flyer, float viewportWidth)
    {
        var stretch = Style.Formation is FlyByFormation.Vee or FlyByFormation.Team ? GroupDepth : Style.SpreadAlong;
        var entryLimit = Style.EntryMargin + stretch + Style.ExitMargin;

        return flyer.Direction > 0
            ? (flyer.Position.X > viewportWidth + Style.ExitMargin) || (flyer.Position.X < -entryLimit)
            : (flyer.Position.X < -Style.ExitMargin) || (flyer.Position.X > viewportWidth + entryLimit);
    }

    private float Roll(float min, float max) => min + ((float)Rng.NextDouble() * (max - min));
}
