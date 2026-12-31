namespace Chaos.Client.Screens;

public sealed partial class WorldScreen
{
    /// <summary>Game-loop-thread input for a later packet handler. Countdown never predicts damage locally.</summary>
    public void SetZone(int centerX, int centerY, int radius, int? nextRadius = null, double millisecondsUntilShrink = 0)
        => AmbientEffects.Zone.State.Set(centerX, centerY, radius, nextRadius, millisecondsUntilShrink);

    public void ClearZone() => AmbientEffects?.Zone.Clear();
}
