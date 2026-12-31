#region
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>
///     Every map-flag-driven ambient overlay — fog, lightning, the tints and mists, and the particle effects — switched
///     on and off together from the current <see cref="MapFlags" />. Several can be on at once (e.g. Leaves +
///     Fireflies, or Rain + Lightning + Fog). Snow and rain stay with <see cref="WeatherRenderer" /> and darkness with
///     <see cref="DarknessRenderer" />. Touched only on the game-loop thread.
/// </summary>
public sealed class AmbientEffects : IDisposable
{
    // Server-driven game information: deliberately separate from the map-flag/filter array.
    public ZoneRenderer Zone { get; } = new();
    /// <summary>
    ///     The flag bits above the low byte. The map info packet carries only the low byte; these arrive separately, as
    ///     8 bytes, in the SetMapEffects packet.
    /// </summary>
    public const MapFlags EXTENDED_FLAGS = (MapFlags)0xFFFF_FFFF_FFFF_FF00UL;

    //draw order, back to front: cloud and goose shadows first because they lie on the ground, then tints and mists, lightning
    //flashing through them, fog over the flash (as in the original storm), then particles so glows and falling
    //things read on top of every haze, bats flying over everything, and frost on the glass in front of it all
    private readonly (MapFlags Flag, IAmbientOverlay Overlay)[] Overlays =
    [
        (MapFlags.CloudShadows, new MistRenderer(MistStyle.CloudShadows)),
        (MapFlags.GeeseShadows, new FlyByRenderer(FlyByStyle.GooseShadows)),
        (MapFlags.SleighShadow, new FlyByRenderer(FlyByStyle.SleighShadow)),
        (MapFlags.DappledLight, new DappleRenderer()),
        (MapFlags.Rain, new WetWallRenderer()),
        (MapFlags.Underwater, new MistRenderer(MistStyle.Underwater)),
        (MapFlags.Heat, new MistRenderer(MistStyle.Heat)),
        (MapFlags.Gloom, new MistRenderer(MistStyle.Gloom)),
        (MapFlags.BloodMoon, new MistRenderer(MistStyle.BloodMoon)),
        (MapFlags.HarvestMoon, new MistRenderer(MistStyle.HarvestMoon)),
        (MapFlags.Miasma, new MistRenderer(MistStyle.Miasma)),
        (MapFlags.Radiance, new MistRenderer(MistStyle.Radiance)),
        (MapFlags.HearthGlow, new MistRenderer(MistStyle.Hearth)),
        (MapFlags.Arcane, new MistRenderer(MistStyle.Arcane)),
        (MapFlags.Frost, new MistRenderer(MistStyle.Frost)),
        (MapFlags.Dust, new MistRenderer(MistStyle.Dust)),
        (MapFlags.WheatChaff, new MistRenderer(MistStyle.Chaff)),
        (MapFlags.SeaSpray, new MistRenderer(MistStyle.SeaSpray)),
        (MapFlags.Sandstorm, new MistRenderer(MistStyle.Sandstorm)),
        (MapFlags.Blizzard, new MistRenderer(MistStyle.Blizzard)),
        (MapFlags.Rainbow, new RainbowRenderer()),
        (MapFlags.Sunbeams, new LightShaftRenderer(LightShaftRenderer.Sunbeams)),
        (MapFlags.Moonbeams, new LightShaftRenderer(LightShaftRenderer.Moonbeams)),
        (MapFlags.AuroraGlow, new AuroraRenderer(AuroraRenderer.Glow)),
        (MapFlags.Aurora, new AuroraRenderer(AuroraRenderer.Curtains)),
        (MapFlags.ShootingStars, new StreakRenderer(StreakRenderer.ShootingStars)),
        (MapFlags.Meteors, new StreakRenderer(StreakRenderer.Meteors)),
        (MapFlags.Lightning, new LightningRenderer()),
        (MapFlags.RisingSteam, new SteamRenderer()),
        (MapFlags.Fog, new MistRenderer(MistStyle.Fog)),
        (MapFlags.Sandstorm, new ParticleRenderer(ParticleStyle.SandGrains)),
        (MapFlags.Underwater, new ParticleRenderer(ParticleStyle.Bubbles)),
        (MapFlags.Ash, new ParticleRenderer(ParticleStyle.Ash)),
        (MapFlags.Ash, new ParticleRenderer(ParticleStyle.Embers)),
        (MapFlags.Leaves, new ParticleRenderer(ParticleStyle.Leaves)),
        (MapFlags.Petals, new ParticleRenderer(ParticleStyle.Petals)),
        (MapFlags.Fireflies, new ParticleRenderer(ParticleStyle.Fireflies)),
        (MapFlags.Radiance, new ParticleRenderer(ParticleStyle.RadianceMotes)),
        (MapFlags.Arcane, new ParticleRenderer(ParticleStyle.ArcaneSparks)),
        (MapFlags.Frost, new ParticleRenderer(ParticleStyle.FrostSparkles)),
        (MapFlags.Dust, new ParticleRenderer(ParticleStyle.DustMotes)),
        (MapFlags.SeaSpray, new ParticleRenderer(ParticleStyle.SeaSprayFlecks)),
        (MapFlags.Blizzard, new ParticleRenderer(ParticleStyle.BlizzardFlakes)),
        (MapFlags.Blizzard, new ParticleRenderer(ParticleStyle.BlizzardStreaks)),
        (MapFlags.Wisps, new ParticleRenderer(ParticleStyle.Wisps)),
        (MapFlags.Drips, new ParticleRenderer(ParticleStyle.Drips)),
        (MapFlags.HarvestMoon, new ParticleRenderer(ParticleStyle.HarvestSparks)),
        (MapFlags.WheatChaff, new ParticleRenderer(ParticleStyle.ChaffFlecks)),
        (MapFlags.WheatChaff, new ParticleRenderer(ParticleStyle.ChaffWindLines)),
        (MapFlags.WheatChaff, new ParticleRenderer(ParticleStyle.ChaffHeads)),
        (MapFlags.TurkeyFeathers, new ParticleRenderer(ParticleStyle.TurkeyFeathers)),
        (MapFlags.HearthGlow, new ParticleRenderer(ParticleStyle.HearthEmbers)),
        (MapFlags.TwinkleLights, new ParticleRenderer(ParticleStyle.TwinkleLights)),
        (MapFlags.TinselGlitter, new ParticleRenderer(ParticleStyle.TinselGlitter)),
        (MapFlags.Confetti, new ParticleRenderer(ParticleStyle.Confetti)),
        (MapFlags.Balloons, new ParticleRenderer(ParticleStyle.Balloons)),
        (MapFlags.Ghosts, new ParticleRenderer(ParticleStyle.Ghosts)),
        (MapFlags.Bats, new FlyByRenderer(FlyByStyle.Bats)),
        (MapFlags.FrostedEdges, new FrostEdgeRenderer())
    ];

    /// <summary>Every map flag that switches on at least one overlay.</summary>
    public IReadOnlyCollection<MapFlags> CoveredFlags => Overlays.Select(entry => entry.Flag).ToHashSet();

    /// <summary>
    ///     Turns each overlay on or off to match <paramref name="flags" />. <paramref name="immediate" /> skips the
    ///     fades — use it on map change.
    /// </summary>
    public void Apply(MapFlags flags, bool immediate)
    {
        foreach (var (flag, overlay) in Overlays)
            overlay.SetActive(IsOn(flags, flag), immediate);

        //a snapped apply is a map change (or an F4 re-filter): effects that are off now are fully faded out,
        //so drop their GPU textures instead of carrying the old map's textures until Dispose. A fading apply
        //(immediate: false) still needs its textures to draw the fade-out.
        if (immediate)
            ReleaseInactiveTextures();
    }

    /// <summary>Advances every overlay that is on or still fading out. Call once per frame.</summary>
    public void Update(GameTime gameTime, Rectangle viewport, Vector2 worldOrigin)
    {
        Zone.Update(gameTime);
        foreach (var (_, overlay) in Overlays)
            if (overlay.IsActive)
                overlay.Update(gameTime, viewport, worldOrigin);
    }

    /// <summary>
    ///     Draws every visible overlay in screen space, each in its own batch with the blend state it needs.
    /// </summary>
    public void Draw(
        SpriteBatch spriteBatch,
        Rectangle viewport,
        Vector2 worldOrigin,
        SamplerState samplerState,
        RasterizerState rasterizerState,
        Matrix? transformMatrix = null,
        Camera? camera = null)
    {
        foreach (var (_, overlay) in Overlays)
        {
            if (!overlay.IsActive)
                continue;

            spriteBatch.Begin(blendState: overlay.BlendState, samplerState: samplerState, rasterizerState: rasterizerState, transformMatrix: transformMatrix);
            overlay.Draw(spriteBatch, viewport, worldOrigin);
            spriteBatch.End();
        }

        if (Zone.IsActive && camera is not null)
        {
            spriteBatch.Begin(blendState: BlendState.NonPremultiplied, samplerState: samplerState,
                rasterizerState: rasterizerState, transformMatrix: transformMatrix);
            Zone.Draw(spriteBatch, viewport, camera);
            spriteBatch.End();
        }
    }

    /// <inheritdoc />
    /// <summary>
    ///     Releases cached GPU textures for overlays that are no longer active (off and fully faded out).
    ///     Active overlays keep theirs; every renderer rebuilds lazily on its next draw.
    /// </summary>
    public void ReleaseInactiveTextures()
    {
        if (!Zone.IsActive) Zone.ReleaseTextures();
        foreach (var (_, overlay) in Overlays)
            if (!overlay.IsActive)
                switch (overlay)
                {
                    case AmbientOverlayBase procedural:
                        procedural.ReleaseTextures();

                        break;
                    case MistRenderer mist:
                        mist.ReleaseTextures();

                        break;
                    case ParticleRenderer particles:
                        particles.ReleaseTextures();

                        break;
                }
    }

    internal static bool IsOn(MapFlags flags, MapFlags flag)
        => flag == MapFlags.Rain ? (flags & MapFlags.Darkness) == MapFlags.Rain : flags.HasFlag(flag);

    public void SetMapSurface(MapSurface? surface)
    {
        foreach (var (_, overlay) in Overlays)
            if (overlay is IMapAwareOverlay aware)
                aware.SetSurface(surface);
    }

    public void Dispose()
    {
        Zone.Dispose();
        foreach (var (_, overlay) in Overlays)
            overlay.Dispose();
    }
}
