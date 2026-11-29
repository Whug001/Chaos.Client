#region
using Chaos.Client.Data;
using Chaos.Client.Data.Definitions;
using Chaos.Client.Rendering.Models;
using DALib.Definitions;
using DALib.Drawing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>
///     Renders and caches spell/effect animations. Supports both EFA (self-contained animation) and EPF (frame-sequence
///     driven) effect formats. Call <see cref="Clear" /> on map change to evict cached textures.
/// </summary>
/// <remarks>
///     The EffectTable (effect.tbl) determines the format: an entry of [0] indicates EFA; otherwise the entry lists EPF
///     frame indices to play in order. An [0] entry with no EFA behind it but an EPF plays every EPF frame.
///     Source files are cached by <see cref="Data.Repositories.EffectsRepository" />.
/// </remarks>
public sealed class EffectRenderer : IDisposable
{
    private const int DEFAULT_FRAME_INTERVAL_MS = 100;

    //null value = effect doesn't exist (negative cache)
    private readonly Dictionary<int, SpriteAnimation?> AnimationCache = [];
    private readonly Dictionary<int, SpriteAnimation?> MefcCache = [];

    /// <inheritdoc />
    public void Dispose() => Clear();

    /// <summary>
    ///     Disposes all cached animations. Call on map change.
    /// </summary>
    public void Clear()
    {
        AnimationCache.DisposeAndClear();
        MefcCache.DisposeAndClear();
    }

    /// <summary>
    ///     Draws a single effect frame at the given tile center. For non-normal blend modes it asks the
    ///     <see cref="BatchBlendScope" /> to switch blend (breaking the Deferred batch) and restores AlphaBlend afterward.
    /// </summary>
    public void Draw(
        BatchBlendScope scope,
        Camera camera,
        int effectId,
        int currentFrame,
        EffectBlendMode blendMode,
        float tileCenterX,
        float tileCenterY,
        Vector2 visualOffset)
    {
        var spriteFrame = GetFrame(effectId, currentFrame);

        if (spriteFrame is null)
            return;

        var frame = spriteFrame.Value;
        var drawX = tileCenterX + visualOffset.X - frame.CenterX + Math.Min(0, (int)frame.Left);
        var drawY = tileCenterY + visualOffset.Y - frame.CenterY + Math.Min(0, (int)frame.Top);
        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));

        if (blendMode != EffectBlendMode.Normal)
            scope.Require(blendMode switch
            {
                EffectBlendMode.Additive  => BlendState.Additive,
                EffectBlendMode.SelfAlpha => BlendStates.Screen,
                _                         => BlendState.AlphaBlend
            });

        scope.Batch.Draw(frame.Texture, screenPos, Color.White);

        if (blendMode != EffectBlendMode.Normal)
            scope.Require(BlendState.AlphaBlend);
    }

    /// <summary>
    ///     Returns playback metadata for an effect (frame count, timing, format, blend mode). Returns null if the effect ID is
    ///     invalid.
    /// </summary>
    public (int FrameCount, int FrameIntervalMs, bool IsEfa, EffectBlendMode BlendMode)? GetEffectInfo(int effectId)
    {
        var animation = GetOrLoadAnimation(effectId);

        if (animation is null)
            return null;

        return (animation.FrameCount, animation.FrameIntervalMs, animation.IsEfa, animation.BlendMode);
    }

    /// <summary>
    ///     Returns the rendered texture and positioning data for a single animation frame of an effect.
    /// </summary>
    public SpriteFrame? GetFrame(int effectId, int frameIndex)
    {
        var animation = GetOrLoadAnimation(effectId);

        return animation?.GetFrame(frameIndex);
    }

    private SpriteAnimation? GetOrLoadAnimation(int effectId)
    {
        if (AnimationCache.TryGetValue(effectId, out var existing))
            return existing;

        var animation = LoadAnimation(effectId);

        AnimationCache[effectId] = animation;

        return animation;
    }

    private SpriteAnimation? LoadAnimation(int effectId)
    {
        //check the effecttable to determine the frame sequence and format
        var tableEntry = DataContext.Effects.GetEffectTableEntry(effectId);

        if (tableEntry is null || (tableEntry.FrameSequence.Count == 0))
            return null;

        //a single-element [0] entry means this is an efa effect. An imported epf is sometimes written with [0] too, the
        //efa marker, rather than its frame list: with no efa to load, it plays every frame of its epf in order
        if (tableEntry.FrameSequence is [0])
            return LoadEfaAnimation(effectId) ?? LoadEpfAnimation(effectId, null);

        //otherwise, it's an epf effect with a specific frame sequence from the table
        return LoadEpfAnimation(effectId, tableEntry.FrameSequence);
    }

    private SpriteAnimation? LoadEfaAnimation(int effectId)
    {
        var efaFile = DataContext.Effects.GetEfaEffect(effectId);

        if (efaFile is null)
            return null;

        var frames = new SpriteFrame[efaFile.Count];

        for (var i = 0; i < efaFile.Count; i++)
        {
            var efaFrame = efaFile[i];
            using var skImage = Graphics.RenderImage(efaFrame, efaFile.BlendingType);
            var texture = TextureConverter.ToTexture2D(skImage);

            frames[i] = new SpriteFrame(
                texture,
                efaFrame.CenterX,
                efaFrame.CenterY,
                efaFrame.Left,
                efaFrame.Top);
        }

        var intervalMs = efaFile.FrameIntervalMs > 0 ? efaFile.FrameIntervalMs : DEFAULT_FRAME_INTERVAL_MS;

        var blendMode = efaFile.BlendingType switch
        {
            EfaBlendingType.Additive  => EffectBlendMode.Additive,
            EfaBlendingType.SelfAlpha => EffectBlendMode.SelfAlpha,
            _                         => EffectBlendMode.Normal
        };

        return new SpriteAnimation(
            frames,
            intervalMs,
            blendMode,
            true);
    }

    /// <param name="effectId">The effect to load.</param>
    /// <param name="frameSequence">The epf frames to play, in order; null plays every frame of the epf.</param>
    private SpriteAnimation? LoadEpfAnimation(int effectId, IReadOnlyList<int>? frameSequence)
    {
        var epfEffect = DataContext.Effects.GetEpfEffect(effectId);

        if (epfEffect is null)
            return null;

        var epfFile = epfEffect.Entity;
        var palette = epfEffect.Palette;
        frameSequence ??= Enumerable.Range(0, epfFile.Count).ToList();
        var alphaType = DataContext.Effects.UsesLuminanceBlending(effectId) ? SKAlphaType.Unpremul : SKAlphaType.Premul;

        //load per-frame center points from the .tbl file (e.g. eff246.tbl)
        var centerPoints = DataContext.Effects.GetEffectCenterPoints(effectId, epfFile.Count);
        var frames = new SpriteFrame[frameSequence.Count];

        for (var i = 0; i < frameSequence.Count; i++)
        {
            var epfFrameIndex = frameSequence[i];

            if (epfFrameIndex >= epfFile.Count)
                continue;

            var epfFrame = epfFile[epfFrameIndex];
            using var skImage = Graphics.RenderImage(epfFrame, palette, alphaType);
            var texture = TextureConverter.ToTexture2D(skImage);

            //use center point from .tbl if available, otherwise fall back to the standard tile-bottom-center anchor
            var centerX = centerPoints is not null ? centerPoints[epfFrameIndex].X : (short)28;
            var centerY = centerPoints is not null ? centerPoints[epfFrameIndex].Y : (short)70;

            frames[i] = new SpriteFrame(
                texture,
                centerX,
                centerY,
                epfFrame.Left,
                epfFrame.Top);
        }

        return new SpriteAnimation(frames);
    }

    private SpriteAnimation? LoadMefcAnimation(int mefcId)
    {
        var spf = DataContext.Effects.GetMefcSprite(mefcId);

        if (spf is null)
            return null;

        var frames = new List<SpriteFrame>(spf.Count);

        for (var i = 0; i < spf.Count; i++)
        {
            var spfFrame = spf[i];

            using var skImage = SpfRenderer.RenderFrame(spf, i);

            //a frame can fail to render (e.g. malformed/missing frame data) -- skip it rather than crash
            if (skImage is null)
                continue;

            var texture = TextureConverter.ToTexture2D(skImage);

            var centerX = spfFrame.HasCenterPoint ? spfFrame.CenterX : (short)28;
            var centerY = spfFrame.HasCenterPoint ? spfFrame.CenterY : (short)70;

            frames.Add(
                new SpriteFrame(
                    texture,
                    centerX,
                    centerY,
                    (short)spfFrame.Left,
                    (short)spfFrame.Top));
        }

        if (frames.Count == 0)
            return null;

        return new SpriteAnimation(frames.ToArray());
    }

    internal SpriteAnimation? GetOrLoadMefcAnimation(int mefcId)
    {
        if (MefcCache.TryGetValue(mefcId, out var cached))
            return cached;

        cached = LoadMefcAnimation(mefcId);
        MefcCache[mefcId] = cached;

        return cached;
    }

    public void DrawProjectile(
        SpriteBatch batch,
        Camera camera,
        int mefcId,
        int frameIndex,
        float worldX,
        float worldY)
    {
        var animation = GetOrLoadMefcAnimation(mefcId);

        if (animation is null)
            return;

        var clampedFrame = Math.Clamp(frameIndex, 0, animation.FrameCount - 1);
        var frame = animation.GetFrame(clampedFrame);

        if (frame is null)
            return;

        var drawX = worldX - frame.Value.CenterX + Math.Min(0, (int)frame.Value.Left);
        var drawY = worldY - frame.Value.CenterY + Math.Min(0, (int)frame.Value.Top);
        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));

        batch.Draw(frame.Value.Texture, screenPos, Color.White);
    }
}
