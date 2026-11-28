#region
using System.Diagnostics.CodeAnalysis;
using Chaos.Client.Data;
using Chaos.Client.Data.Repositories;
using Chaos.Client.Rendering.Utility;
using Microsoft.Extensions.Caching.Memory;
using Chaos.DarkAges.Definitions;
using DALib.Definitions;
using DALib.Drawing;
using DALib.Drawing.Virtualized;
using DALib.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>
///     Visual appearance data for rendering an aisling. Set sprite IDs to 0 to skip that layer.
/// </summary>
public record struct AislingAppearance
{
    public DisplayColor Accessory1Color { get; init; }
    public int Accessory1Sprite { get; init; }
    public DisplayColor Accessory2Color { get; init; }
    public int Accessory2Sprite { get; init; }
    public DisplayColor Accessory3Color { get; init; }
    public int Accessory3Sprite { get; init; }

    /// <summary>The color of an over-hair helm (a crown or hat), drawn on its own layer above the accessories.</summary>
    public DisplayColor OverHairColor { get; init; }

    /// <summary>The accessory sprite of an over-hair helm, drawn above the three accessories (0 = none).</summary>
    public int OverHairSprite { get; init; }
    public DisplayColor ArmorColor { get; init; }
    public int ArmorSprite { get; init; }
    public int BodyColor { get; init; }
    public int BodySpriteId { get; init; }
    public DisplayColor BootsColor { get; init; }
    public int BootsSprite { get; init; }
    public int FaceSprite { get; init; }

    /// <summary>The guild cloak design id this player's cloak shows (0 = plain). Negative ids are designs painted on this client.</summary>
    public int GuildCloakDesignId { get; init; }

    /// <summary>The crane Plush this aisling holds, drawn as a mini copy in place of the Toy Doll (null = none).</summary>
    public HeldPlush? HeldPlush { get; init; }
    public required Gender Gender { get; init; }
    public DisplayColor HeadColor { get; init; }
    public int HeadSprite { get; init; }
    public DisplayColor OvercoatColor { get; init; }
    public int OvercoatSprite { get; init; }
    public DisplayColor? PantsColor { get; init; }
    public int ShieldSprite { get; init; }
    public int WeaponSprite { get; init; }
    internal char GenderPrefix => IsMale ? 'm' : 'w';

    internal bool IsMale => Gender == Gender.Male;
    internal KhanPalOverrideType OverrideType => IsMale ? KhanPalOverrideType.Male : KhanPalOverrideType.Female;
}

public readonly record struct AislingDrawParams(
    uint EntityId,
    AislingAppearance Appearance,
    int FrameIndex,
    bool Flip,
    bool IsFrontFacing,
    string AnimSuffix,
    int EmotionFrame,
    int GroundPaintHeight,
    Color GroundTintColor,
    float TileCenterX,
    float TileCenterY,
    Vector2 VisualOffset,
    EntityTintType Tint,
    Color StatusTint,
    bool IsDead,
    float Alpha = 1f,
    float Scale = 1f,
    float Rotation = 0f);

/// <summary>
///     Renders aisling sprites by compositing body, equipment, and hair layers. All layers are positioned relative to body
///     center (BODY_CENTER_X, BODY_CENTER_Y). Horizontal flipping (for Down/Left directions) mirrors around the body
///     center.
///     <br />
///     Front-facing layer order (walk frames 5-9): f → acc1G → acc2G → body → pants → face → boots → headH → armor+arms →
///     headE → weaponW+P → shield → acc1C → acc2C
///     <br />
///     Back-facing layer order (walk frames 0-4): acc1G → acc2G → shield → body → face → pants → boots → armor+arms →
///     headE → headH → headF → weaponW+P → acc1C → acc2C
/// </summary>
public sealed class AislingRenderer : IDisposable
{
    public const int BODY_ID = 1;

    /// <summary>
    ///     The head form ("005" in the khanmim/khanwim archives) — a floating head with no body beneath it.
    ///     This fork's server also uses it as the mounted-rider sprite, so gear is hidden for this id; see
    ///     the <c>isMounted</c> checks in <see cref="RenderAllLayers" />.
    /// </summary>
    public const int HEAD_BODY_ID = 5;

    private const int NO_BODY_ID = 0;
    private const int PANTS_ID = 1;
    private const int MAX_MALE_HAIR_STYLE = 18;
    private const int MAX_FEMALE_HAIR_STYLE = 17;
    private const int MAX_HAIR_COLOR = 13;
    public const string WALK_ANIM = "01";
    public const string IDLE_ANIM = "04";
    public const int BODY_WIDTH = 57;
    public const int BODY_HEIGHT = 85;
    public const int LAYER_OFFSET_PADDING = 27;
    public const int COMPOSITE_WIDTH = BODY_WIDTH + LAYER_OFFSET_PADDING * 2;
    public const int COMPOSITE_HEIGHT = BODY_HEIGHT;
    public const int BODY_CENTER_X = BODY_WIDTH / 2;
    public const int BODY_CENTER_Y = BODY_HEIGHT / 2;

    //composite canvas anchor: body center within the full padded canvas (111x85).
    //canvas is padded by LAYER_OFFSET_PADDING (27px) on each side, so body center shifts right.
    public const int CANVAS_CENTER_X = BODY_CENTER_X + LAYER_OFFSET_PADDING;

    /// <summary>
    ///     The column <see cref="Composite" /> mirrors about when it flips a sprite for the Down and Left facings.
    /// </summary>
    public const int FLIP_PIVOT_X = BODY_CENTER_X + LAYER_OFFSET_PADDING;
    public const int CANVAS_CENTER_Y = 70;

    //epfs contain frames for 2 base directions only:
    //frames 0-4: up (away-facing)
    //frames 5-9: right (front-facing)
    //down = right frames + horizontal flip, left = up frames + horizontal flip
    private const int UP_IDLE_FRAME = 0;
    private const int RIGHT_IDLE_FRAME = 5;

    //the holder's own body layers, whose outer edge is where a held Plush's arm meets the hand
    private static readonly LayerSlot[] PLUSH_HOLDER_SLOTS =
        [LayerSlot.Body, LayerSlot.BodyB, LayerSlot.Pants, LayerSlot.Boots, LayerSlot.Armor, LayerSlot.Arms];

    //the width of the held Plush's drawn arm, in composite pixels
    private const float PLUSH_ARM_WIDTH = 2;

    private static readonly HashSet<int> WALK_FRONT_FRAMES =
    [
        5,
        6,
        7,
        8,
        9
    ];

    //front-facing composite order (first drawn = back-most)
    public static readonly LayerSlot[] FRONT_ORDER =
    [
        LayerSlot.BodyB,
        LayerSlot.HeadF,
        LayerSlot.Acc1G,
        LayerSlot.Acc2G,
        LayerSlot.Acc3G,
        LayerSlot.Acc4G,
        LayerSlot.Body,
        LayerSlot.Pants,
        LayerSlot.Face,
        LayerSlot.Emotion,
        LayerSlot.Boots,
        LayerSlot.HeadH,
        LayerSlot.Armor,
        LayerSlot.Arms,
        LayerSlot.HeadE,
        LayerSlot.WeaponW,
        LayerSlot.WeaponP,
        LayerSlot.Shield,
        LayerSlot.Acc1C,
        LayerSlot.Acc2C,
        LayerSlot.Acc3C,
        LayerSlot.Acc4C
    ];

    //back-facing composite order
    public static readonly LayerSlot[] BACK_ORDER =
    [
        LayerSlot.BodyB,
        LayerSlot.Acc1G,
        LayerSlot.Acc2G,
        LayerSlot.Acc3G,
        LayerSlot.Acc4G,
        LayerSlot.Shield,
        LayerSlot.Body,
        LayerSlot.Face,
        LayerSlot.Pants,
        LayerSlot.Boots,
        LayerSlot.Armor,
        LayerSlot.Arms,
        LayerSlot.HeadE,
        LayerSlot.HeadH,
        LayerSlot.HeadF,
        LayerSlot.WeaponW,
        LayerSlot.WeaponP,
        LayerSlot.Acc1C,
        LayerSlot.Acc2C,
        LayerSlot.Acc3C,
        LayerSlot.Acc4C
    ];

    private const float GHOST_ALPHA = 0.50f;

    private readonly Dictionary<uint, CompositeEntry> CompositeCache = [];

    private readonly AislingDrawDataRepository DrawData = DataContext.AislingDrawData;
    private readonly Dictionary<Texture2D, Texture2D> GroupTintCache = [];
    private readonly Dictionary<Texture2D, Texture2D> HitTintCache = [];
    private readonly LayerInfo?[] RenderLayers = new LayerInfo?[(int)LayerSlot.Count];
    private readonly Dictionary<int, Texture2D> RestFemaleEmoteFrameCache = [];
    private readonly Dictionary<int, Texture2D> RestFemaleFrameCache = [];
    private readonly Dictionary<int, Texture2D> RestMaleEmoteFrameCache = [];
    private readonly Dictionary<int, Texture2D> RestMaleFrameCache = [];
    private readonly Dictionary<int, Texture2D> SwimFemaleFrameCache = [];

    private readonly Dictionary<int, Texture2D> SwimMaleFrameCache = [];
    private readonly Dictionary<Texture2D, Texture2D> TintedTextureCache = [];
    private readonly Dictionary<(Texture2D Source, uint PackedColor), Texture2D> StatusTintCache = [];

    private static readonly TimeSpan LAYER_IMAGE_CACHE_SLIDING = TimeSpan.FromSeconds(30);
    private MemoryCache LayerImageCache = new(new MemoryCacheOptions());

    //finished held-Plush layers (the mini copy fitted into the doll's box), owned and disposed like the layer images
    private MemoryCache PlushLayerCache = new(new MemoryCacheOptions());

    private GuildCloakReferences? CloakReferences;
    private bool CloakReferencesLoaded;

    /// <summary>Guild cloak designs by id, filled by the world screen from the server and by the cloak windows.</summary>
    public GuildCloakDesignStore GuildCloaks { get; } = new();

    /// <summary>
    ///     The guild cloak's three paintable views from its male walk sheet, loaded once. Null when the game files lack the
    ///     guild cloak sprite or its frames are not the sizes <see cref="GuildCloakProtocol" /> expects.
    /// </summary>
    public GuildCloakReferences? GetGuildCloakReferences()
    {
        if (CloakReferencesLoaded)
            return CloakReferences;

        CloakReferencesLoaded = true;

        var outside = DrawData.GetEquipmentEpf('c', true, $"mc{GuildCloakProtocol.SPRITE:D3}{WALK_ANIM}");
        var inside = DrawData.GetEquipmentEpf('g', true, $"mg{GuildCloakProtocol.SPRITE:D3}{WALK_ANIM}");
        var body = DrawData.GetEquipmentEpf('m', true, $"mm{BODY_ID:D3}{WALK_ANIM}");

        if (outside is null || inside is null || (outside.Count < 6) || (inside.Count < 6))
            return null;

        var references = new GuildCloakReferences(
            outside[UP_IDLE_FRAME],
            inside[RIGHT_IDLE_FRAME],
            outside[RIGHT_IDLE_FRAME],
            body is { Count: > RIGHT_IDLE_FRAME } ? body[RIGHT_IDLE_FRAME] : null);

        CloakReferences = references.MatchesProtocol ? references : null;

        return CloakReferences;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ClearCache();
        ClearRestCache();
        ClearSwimCache();
        ClearCompositeCache();
        ClearTintedCache();
        ClearStatusTintCache();
        ClearLayerImageCache();
        ClearGroupTintCache();
        ClearHitTintCache();
    }

    /// <summary>
    ///     Clears the cached EPF files. Call on map change to free memory.
    /// </summary>
    public void ClearCache() => DrawData.ClearEpfCache();

    /// <summary>
    ///     Clears all cached composite textures. Call on map change or F5 refresh.
    /// </summary>
    public void ClearCompositeCache()
    {
        foreach (var entry in CompositeCache.Values)
            entry.Texture?.Dispose();

        CompositeCache.Clear();

        //every tint cache is keyed on the composite source textures disposed above; the bulk clear
        //bypasses DisposeCompositeTexture, so free the derived textures here to avoid leaking them
        //each map change. They are independent Texture2D objects, so this won't double-dispose.
        StatusTintCache.DisposeAndClear();
        TintedTextureCache.DisposeAndClear();
        GroupTintCache.DisposeAndClear();
        HitTintCache.DisposeAndClear();
    }

    private void DisposeCompositeTexture(Texture2D texture)
    {
        if (TintedTextureCache.Remove(texture, out var tinted))
            tinted.Dispose();

        if (GroupTintCache.Remove(texture, out var groupTinted))
            groupTinted.Dispose();

        if (HitTintCache.Remove(texture, out var hitTinted))
            hitTinted.Dispose();

        //remove all status-tint variants keyed on this source texture
        var keysToRemove = new List<(Texture2D Source, uint PackedColor)>();

        foreach (var key in StatusTintCache.Keys)
            if (key.Source == texture)
                keysToRemove.Add(key);

        foreach (var key in keysToRemove)
        {
            if (StatusTintCache.Remove(key, out var statusTinted))
                statusTinted.Dispose();
        }

        texture.Dispose();
    }

    /// <summary>
    ///     Disposes all cached group-tinted composite textures. Call when group membership changes.
    /// </summary>
    public void ClearGroupTintCache() => GroupTintCache.DisposeAndClear();

    /// <summary>
    ///     Disposes and clears the hit tint texture cache.
    /// </summary>
    public void ClearHitTintCache() => HitTintCache.DisposeAndClear();

    /// <summary>
    ///     Disposes all cached hover-highlight tinted textures. Call when the highlighted entity changes.
    /// </summary>
    public void ClearTintedCache() => TintedTextureCache.DisposeAndClear();

    /// <summary>
    ///     Disposes all cached status-tinted composite textures. Call when entity tint state changes.
    /// </summary>
    public void ClearStatusTintCache() => StatusTintCache.DisposeAndClear();

    /// <summary>
    ///     Disposes all cached per-layer SKImages. Call on map change or renderer disposal.
    /// </summary>
    /// <summary>
    ///     Disposes all cached per-layer SKImages. Call on map change or renderer disposal.
    /// </summary>
    public void ClearLayerImageCache()
    {
        var old = LayerImageCache;
        LayerImageCache = new MemoryCache(new MemoryCacheOptions());

        //Dispose alone drops the entries without running their eviction callbacks, so the SKImages would leak.
        //Clear evicts them; the callbacks run on the thread pool, which is safe because the layer images are only
        //referenced inside a synchronous Render call on the game thread and the new cache no longer hands them out.
        old.Clear();
        old.Dispose();

        var oldPlush = PlushLayerCache;
        PlushLayerCache = new MemoryCache(new MemoryCacheOptions());
        oldPlush.Clear();
        oldPlush.Dispose();
    }

    private SKImage? TryGetCachedLayerImage(in LayerCacheKey key)
        => LayerImageCache.TryGetValue(key, out SKImage? image) ? image : null;

    private void CacheLayerImage(in LayerCacheKey key, SKImage image)
    {
        var options = new MemoryCacheEntryOptions()
            .SetSlidingExpiration(LAYER_IMAGE_CACHE_SLIDING)
            .RegisterPostEvictionCallback(static (_, value, _, _) => (value as IDisposable)?.Dispose());
        
        LayerImageCache.Set(key, image, options);
    }

    /// <summary>
    ///     Draws an aisling at the given position. Handles composite caching, ground tinting, and highlight/group tinting.
    ///     Returns screen-space texture bottom Y for hitbox calculation, or 0 if not drawn.
    /// </summary>
    public int Draw(SpriteBatch batch, Camera camera, in AislingDrawParams p)
    {
        if (!CompositeCache.TryGetValue(p.EntityId, out var cached)
            || (cached.Appearance != p.Appearance)
            || (cached.FrameIndex != p.FrameIndex)
            || (cached.Flip != p.Flip)
            || (cached.IsFrontFacing != p.IsFrontFacing)
            || (cached.AnimSuffix != p.AnimSuffix)
            || (cached.EmotionFrame != p.EmotionFrame)
            || (cached.GroundPaintHeight != p.GroundPaintHeight))
        {
            var appearance = p.Appearance;

            var texture = Render(
                in appearance,
                p.FrameIndex,
                out var contentBottomY,
                out var topPadding,
                p.AnimSuffix,
                p.Flip,
                p.IsFrontFacing,
                p.EmotionFrame);

            if (texture is null)
                return 0;

            if (p.GroundPaintHeight > 0)
            {
                using var scope = new PixelBufferScope(texture);
                ImageUtil.ApplyGroundTint(scope.Pixels, scope.Width, scope.Height, p.GroundPaintHeight, CANVAS_CENTER_Y + topPadding, p.GroundTintColor);
                scope.CommitTo(texture);
            }

            if (cached.Texture is not null)
                DisposeCompositeTexture(cached.Texture);

            cached = new CompositeEntry
            {
                Appearance = p.Appearance,
                FrameIndex = p.FrameIndex,
                Flip = p.Flip,
                IsFrontFacing = p.IsFrontFacing,
                AnimSuffix = p.AnimSuffix,
                EmotionFrame = p.EmotionFrame,
                GroundPaintHeight = p.GroundPaintHeight,
                Texture = texture,
                ContentBottomY = contentBottomY,
                TopPadding = topPadding
            };
            CompositeCache[p.EntityId] = cached;
        }

        if (cached.Texture is null)
            return 0;

        var drawTexture = cached.Texture;

        var baseX = p.TileCenterX + p.VisualOffset.X - CANVAS_CENTER_X;
        var baseY = p.TileCenterY + p.VisualOffset.Y - CANVAS_CENTER_Y - cached.TopPadding;
        var screenPos = camera.WorldToScreen(new Vector2(baseX, baseY));

        var finalTexture = p.Tint switch
        {
            EntityTintType.Highlight => TintedTextureCache.GetOrAdd(drawTexture, static src => ImageUtil.BuildHoverTinted(TextureConverter.Device, src)),
            EntityTintType.Group     => GroupTintCache.GetOrAdd(drawTexture, static src => ImageUtil.BuildGroupTinted(TextureConverter.Device, src)),
            EntityTintType.HitTint   => HitTintCache.GetOrAdd(drawTexture, static src => ImageUtil.BuildHitTinted(TextureConverter.Device, src)),
            EntityTintType.Status    => StatusTintCache.TryGetValue((drawTexture, p.StatusTint.PackedValue), out var st)
                ? st
                : StatusTintCache[(drawTexture, p.StatusTint.PackedValue)] = ImageUtil.BuildColorTinted(TextureConverter.Device, drawTexture, p.StatusTint),
            _                        => drawTexture
        };

        //dead aislings render as translucent ghosts via uniform alpha; the call site uses the opaque base alpha for
        //dead entities (dead wins over transparent) so we never stack both modulations here.
        var effectiveAlpha = p.IsDead ? p.Alpha * GHOST_ALPHA : p.Alpha;
        if ((p.Scale != 1f) || (p.Rotation != 0f))
        {
            //the texture pixel that sits on the tile center: scaling about it keeps the feet planted.
            var origin = new Vector2(CANVAS_CENTER_X, CANVAS_CENTER_Y + cached.TopPadding);
            var feet = screenPos + origin;
            batch.Draw(finalTexture, feet, null, Color.White * effectiveAlpha, p.Rotation, origin, p.Scale, SpriteEffects.None, 0f);

            return (int)(feet.Y + (cached.ContentBottomY - origin.Y) * p.Scale);
        }

        batch.Draw(finalTexture, screenPos, Color.White * effectiveAlpha);

        return (int)screenPos.Y + cached.ContentBottomY;
    }

    /// <summary>
    ///     Returns the X draw offset for a layer type. Weapons (w/p) and accessories (c/g) are shifted left by 27px relative
    ///     to the body center to align correctly.
    /// </summary>
    public static int GetLayerOffsetX(char typeLetter) => typeLetter is 'w' or 'p' or 'c' or 'g' ? -27 : 0;

    

    

    /// <summary>
    ///     Returns a tinted (blue-shifted) copy of a layer texture, caching it for reuse.
    /// </summary>
    

    /// <summary>
    ///     Returns true if a frame index represents a front-facing direction for the given animation suffix.
    /// </summary>
    public static bool IsFrontFacing(int frameIndex, string animSuffix)
        => animSuffix switch
        {
            "01" => WALK_FRONT_FRAMES.Contains(frameIndex),
            "02" => frameIndex is 2 or 3,
            "03" => frameIndex is 1 or 4 or 5 or 8 or 9,
            _    => frameIndex >= 5
        };

    /// <summary>
    ///     Where composite column <paramref name="x" /> ends up once the sprite is flipped.
    /// </summary>
    /// <remarks>
    ///     The flip is <c>SKCanvas.Scale(-1, 1, FLIP_PIVOT_X, 0)</c>, which maps a coordinate u to <c>2p - u</c>. A pixel
    ///     is not a coordinate: column x covers the half-open span [x, x+1), which maps to [2p-x-1, 2p-x) and so lands on
    ///     column <c>2p - 1 - x</c>. Dropping that -1 puts anything drawn on top of the composite a pixel to the right of
    ///     the sprite whenever it faces down or left. Measured against the face EPF: the head spans x50..60 unflipped and
    ///     x49..59 flipped.
    /// </remarks>
    public static int MirrorX(int x) => FLIP_PIVOT_X * 2 - 1 - x;

    /// <summary>
    ///     How far <see cref="Draw" /> shifts this entity's composite up on screen to keep an oversized sprite on its tile.
    ///     Zero for a normal-height aisling. Anything drawn on top of the composite in composite coordinates — the
    ///     sunglasses emote, for one — has to apply the same shift or it detaches from the sprite.
    /// </summary>
    /// <returns>False when the entity has no cached composite yet, in which case <paramref name="topPadding" /> is 0.</returns>
    public bool TryGetCompositeTopPadding(uint entityId, out int topPadding)
    {
        if (CompositeCache.TryGetValue(entityId, out var cached) && (cached.Texture is not null))
        {
            topPadding = cached.TopPadding;

            return true;
        }

        topPadding = 0;

        return false;
    }

    /// <summary>
    ///     Removes a single entity's cached composite. Call when an entity leaves the map.
    /// </summary>
    public void RemoveCachedEntity(uint entityId)
    {
        if (CompositeCache.Remove(entityId, out var removed) && removed.Texture is not null)
            DisposeCompositeTexture(removed.Texture);
    }

    #region Palette Resolution
    private Palette? ResolvePalette(
        PaletteLookup lookup,
        int spriteId,
        DisplayColor dyeColor,
        KhanPalOverrideType overrideType)
    {
        var paletteNumber = lookup.Table.GetPaletteNumber(spriteId, overrideType);

        if (paletteNumber >= 1000)
            paletteNumber -= 1000;

        if (!lookup.Palettes.TryGetValue(paletteNumber, out var basePalette))
            return null;

        return DrawData.ApplyDye(basePalette, dyeColor);
    }
    #endregion

    /// <summary>
    ///     Per-entity cached composite: stores the appearance state at render time alongside the composited texture, enabling
    ///     cache invalidation when any visual parameter changes.
    /// </summary>
    private record struct CompositeEntry
    {
        public AislingAppearance Appearance { get; init; }
        public int FrameIndex { get; init; }
        public bool Flip { get; init; }

        // ReSharper disable once MemberHidesStaticFromOuterClass
        public bool IsFrontFacing { get; init; }
        public string AnimSuffix { get; init; }
        public int EmotionFrame { get; init; }
        public int GroundPaintHeight { get; init; }
        public Texture2D? Texture { get; init; }
        public int ContentBottomY { get; init; }
        public int TopPadding { get; init; }
    }

    //layer image is NOT owned by this struct — lifetime is managed by LayerImageCache (LRU + sliding expiration
    //eviction disposes). Render's finally block no longer disposes per-layer images.
    private readonly record struct LayerInfo
    {
        public SKImage Image { get; }
        public char TypeLetter { get; }

        public LayerInfo(SKImage image, char typeLetter)
        {
            Image = image;
            TypeLetter = typeLetter;
        }
    }

    //the holder's gender picks the doll's sprite sheet, so it is part of the key
    [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local")]
    private readonly record struct PlushLayerKey(
        HeldPlush Plush,
        int WeaponSprite,
        bool IsMale,
        int FrameIndex,
        string AnimSuffix,
        bool IsFrontFacing);

    [SuppressMessage("ReSharper", "NotAccessedPositionalProperty.Local")]
    private readonly record struct LayerCacheKey(
        char TypeLetter,
        int SpriteId,
        int ColorCode,
        bool IsMale,
        KhanPalOverrideType PaletteOverride,
        string AnimSuffix,
        int FrameIndex,
        int IdleFallbackFrame,
        int DesignId = 0,
        bool Flip = false);


    #region Composited Rendering (paperdoll/preview path)
    /// <summary>
    ///     Composites all layers into a single image. Used for paperdoll and character creation preview.
    /// </summary>
    private static SKImage? Composite(
        LayerInfo?[] layers,
        LayerSlot[] order,
        bool flipHorizontal,
        out int contentBottomY,
        out int topPadding)
    {
        var width = COMPOSITE_WIDTH;
        var height = COMPOSITE_HEIGHT;
        contentBottomY = 0;

        //grow the canvas to fit oversized layers (mounts extend below the body). layers are top-anchored
        //at Y=0 so this only adds rows downward; width stays fixed since the flip pivot is left-measured.
        foreach (var slot in order)
            if (layers[(int)slot] is { } sized && (sized.Image.Height > height))
                height = sized.Image.Height;

        //when a display sprite is taller than the normal body frame, the extra rows would otherwise hang
        //below the feet instead of the character fitting on the tile. topPadding tells Draw() how far to
        //shift the whole composited texture up on screen to compensate — every layer keeps its position
        //relative to the others (nothing here repositions an individual layer), only the shared anchor
        //moves. Zero for every normal-height sprite.
        topPadding = height - COMPOSITE_HEIGHT;

        using var bitmap = new SKBitmap(width, height);

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);

            if (flipHorizontal)
                canvas.Scale(
                    -1,
                    1,
                    BODY_CENTER_X + LAYER_OFFSET_PADDING,
                    0);

            //layers are all drawn at Y=0, so each layer's bottom row is its image height. the deepest layer
            //defines the content bottom — equipment extending below the feet anchor pushes the hitbox down,
            //nothing below the feet leaves the hitbox at the feet.
            foreach (var slot in order)
            {
                if (layers[(int)slot] is not { } info)
                    continue;

                var offsetX = GetLayerOffsetX(info.TypeLetter) + LAYER_OFFSET_PADDING;
                canvas.DrawImage(info.Image, offsetX, 0);

                if (info.Image.Height > contentBottomY)
                    contentBottomY = info.Image.Height;
            }
        }

        return SKImage.FromBitmap(bitmap);
    }

    /// <summary>
    ///     Renders a full aisling with all visible equipment layers into a single composited texture. Used by both world
    ///     rendering (via Draw, which caches the result per entity) and paperdoll/preview contexts.
    /// </summary>
    public Texture2D? Render(
        in AislingAppearance appearance,
        int frameIndex,
        string animSuffix = WALK_ANIM,
        bool flipHorizontal = false,
        bool? isFrontFacing = null,
        int emotionFrame = -1)
        => Render(
            in appearance,
            frameIndex,
            out _,
            out _,
            animSuffix,
            flipHorizontal,
            isFrontFacing,
            emotionFrame);

    public Texture2D? Render(
        in AislingAppearance appearance,
        int frameIndex,
        out int contentBottomY,
        out int topPadding,
        string animSuffix = WALK_ANIM,
        bool flipHorizontal = false,
        bool? isFrontFacing = null,
        int emotionFrame = -1)
    {
        using var composite = RenderComposite(
            in appearance,
            frameIndex,
            out contentBottomY,
            out topPadding,
            animSuffix,
            flipHorizontal,
            isFrontFacing,
            emotionFrame);

        return composite is not null ? TextureConverter.ToTexture2D(composite) : null;
    }

    private SKImage? RenderComposite(
        in AislingAppearance appearance,
        int frameIndex,
        out int contentBottomY,
        out int topPadding,
        string animSuffix,
        bool flipHorizontal,
        bool? isFrontFacing,
        int emotionFrame)
    {
        contentBottomY = 0;
        topPadding = 0;
        var isFront = isFrontFacing ?? IsFrontFacing(frameIndex, animSuffix);

        //a held Plush is drawn as a mini copy of its look. the mini renders through the shared RenderLayers array,
        //so it is rendered here, before the holder's own layers are filled. a cached plush layer needs no mini.
        PlushLayerKey? plushKey = null;
        SKImage? plushLayer = null;
        SKImage? mini = null;

        if (PlushLayout.ShouldDrawPlush(in appearance) && appearance.HeldPlush is { } plush && (appearance.BodySpriteId != HEAD_BODY_ID))
        {
            var key = new PlushLayerKey(
                plush,
                appearance.WeaponSprite,
                appearance.IsMale,
                frameIndex,
                animSuffix,
                isFront);

            plushKey = key;
            plushLayer = PlushLayerCache.TryGetValue(key, out SKImage? cachedPlush) ? cachedPlush : null;

            if (plushLayer is null)
                mini = RenderComposite(
                    plush.Look,
                    frameIndex,
                    out _,
                    out _,
                    animSuffix,
                    false,
                    isFront,
                    -1);
        }

        var layers = RenderLayers;
        Array.Clear(layers, 0, layers.Length);

        try
        {
            var idleFallbackFrame = animSuffix == IDLE_ANIM ? isFront ? RIGHT_IDLE_FRAME : UP_IDLE_FRAME : -1;

            RenderAllLayers(
                layers,
                in appearance,
                frameIndex,
                animSuffix,
                idleFallbackFrame,
                flipHorizontal);

            //the Plush replaces the doll only where the holder draws a doll (not mounted or morphed)
            if (plushKey is { } plushCacheKey && layers[(int)LayerSlot.WeaponW] is { } doll)
            {
                if ((plushLayer is null) && mini is not null)
                {
                    plushLayer = BuildPlushLayer(
                        mini,
                        doll.Image,
                        layers[(int)LayerSlot.WeaponP]?.Image,
                        PLUSH_HOLDER_SLOTS.Select(slot => layers[(int)slot]).OfType<LayerInfo>());

                    if (plushLayer is not null)
                        CachePlushLayer(plushCacheKey, plushLayer);
                }

                if (plushLayer is not null)
                {
                    layers[(int)LayerSlot.WeaponW] = new LayerInfo(plushLayer, 'w');
                    layers[(int)LayerSlot.WeaponP] = null;
                }
            }

            var emotionsEpf = DrawData.EmotionsEpf;

            if (isFront && (emotionFrame >= 0) && emotionsEpf is not null && (emotionFrame < emotionsEpf.Count))
            {
                //sentinel typeLetter '!' prevents collision with the face layer ('o') which uses the same palette.
                var emotionKey = new LayerCacheKey(
                    '!',
                    0,
                    appearance.BodyColor,
                    false,
                    KhanPalOverrideType.None,
                    string.Empty,
                    emotionFrame,
                    -1);

                var cachedEmotion = TryGetCachedLayerImage(in emotionKey);

                if (cachedEmotion is not null)
                    layers[(int)LayerSlot.Emotion] = new LayerInfo(cachedEmotion, 'o');
                else if (DrawData.BodyPalettes.TryGetValue(appearance.BodyColor, out var palette))
                {
                    var frame = emotionsEpf[emotionFrame];
                    var image = Graphics.RenderImage(frame, palette);

                    // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                    if (image is not null)
                    {
                        CacheLayerImage(in emotionKey, image);
                        layers[(int)LayerSlot.Emotion] = new LayerInfo(image, 'o');
                    }
                }
            }

            //a blank form legitimately has no body layer, so an empty body is not the "sprite failed to
            //load" signal it is for every other form.
            if ((appearance.BodySpriteId != NO_BODY_ID)
                && !layers[(int)LayerSlot.Body].HasValue
                && !layers[(int)LayerSlot.BodyB].HasValue)
                return null;

            var order = isFront ? FRONT_ORDER : BACK_ORDER;

            return Composite(layers, order, flipHorizontal, out contentBottomY, out topPadding);
        } finally
        {
            //layer SKImages are owned by LayerImageCache (plush layers by PlushLayerCache) — do not dispose them here,
            //just release references.
            Array.Clear(layers, 0, layers.Length);
            mini?.Dispose();
        }
    }

    /// <summary>
    ///     The plush layer: a transparent image with the mini copy, cropped to its visible pixels, standing beside the top
    ///     of the box the doll's 'w' and 'p' layers fill (they share the same X offset) with a drawn arm raised to the
    ///     holder's hand. Null when the mini or the doll has no visible pixels, so the doll is drawn as is.
    /// </summary>
    private static SKImage? BuildPlushLayer(SKImage mini, SKImage doll, SKImage? dollP, IEnumerable<LayerInfo> holderLayers)
    {
        using var miniBitmap = SKBitmap.FromImage(mini);

        if (PlushLayout.OpaqueBounds(miniBitmap) is not { } miniBounds)
            return null;

        SKRectI? dollBounds;

        using (var dollBitmap = SKBitmap.FromImage(doll))
            dollBounds = PlushLayout.OpaqueBounds(dollBitmap);

        if (dollP is not null)
        {
            using var dollPBitmap = SKBitmap.FromImage(dollP);

            if (PlushLayout.OpaqueBounds(dollPBitmap) is { } pBounds)
                dollBounds = dollBounds is { } wBounds ? SKRectI.Union(wBounds, pBounds) : pBounds;
        }

        if (dollBounds is not { } box)
            return null;

        //a 'w' layer is drawn at -LAYER_OFFSET_PADDING + LAYER_OFFSET_PADDING = 0 in the composite, so its coordinates are
        //the composite's (as are the holder layers' with their offsets) and the body centre is the flip pivot
        const float HOLDER_CENTER_X = BODY_CENTER_X + LAYER_OFFSET_PADDING;
        var nearLeft = HOLDER_CENTER_X < (box.Left + box.Right) / 2f;
        var holderBitmaps = holderLayers.Select(info => (Bitmap: SKBitmap.FromImage(info.Image),
                                                   OffsetX: GetLayerOffsetX(info.TypeLetter) + LAYER_OFFSET_PADDING))
                                        .ToList();
        int? holderEdge;

        try
        {
            //the mini stands on the side away from the holder's centre, so the holder's edge there is its rightmost
            //pixel when the mini is to the right
            holderEdge = PlushLayout.OuterEdge(holderBitmaps, PlushLayout.HandRow(box), rightmost: nearLeft);
        } finally
        {
            foreach (var (holderBitmap, _) in holderBitmaps)
                holderBitmap.Dispose();
        }

        var hold = PlushLayout.HoldWithArm(miniBounds, box, HOLDER_CENTER_X, holderEdge);
        var armColor = PlushLayout.ArmColor(miniBitmap, miniBounds, hold.NearLeft);

        //at least the composite's width so the mini is not clipped sideways; the doll's height unless the mini stands
        //lower, so the holder's hitbox only grows when it must
        using var bitmap = new SKBitmap(
            Math.Max(doll.Width, COMPOSITE_WIDTH),
            Math.Max(doll.Height, (int)Math.Ceiling(hold.Rect.Bottom)));

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(mini, miniBounds, hold.Rect, new SKSamplingOptions(SKCubicResampler.Mitchell));

            //the raised arm, drawn over the mini's shoulder so it reads as reaching up to the holder's hand
            if (armColor is { } color)
            {
                using var paint = new SKPaint();
                paint.Color = color;
                paint.StrokeWidth = PLUSH_ARM_WIDTH;
                paint.StrokeCap = SKStrokeCap.Square;
                paint.IsAntialias = false;
                canvas.DrawLine(hold.Shoulder, hold.Hand, paint);
            }
        }

        return SKImage.FromBitmap(bitmap);
    }

    private void CachePlushLayer(PlushLayerKey key, SKImage image)
    {
        var options = new MemoryCacheEntryOptions()
            .SetSlidingExpiration(LAYER_IMAGE_CACHE_SLIDING)
            .RegisterPostEvictionCallback(static (_, value, _, _) => (value as IDisposable)?.Dispose());

        PlushLayerCache.Set(key, image, options);
    }

    /// <summary>
    ///     Renders a character creation preview (body + hair layers only).
    /// </summary>
    public Texture2D? RenderPreview(
        Gender gender,
        byte hairStyle,
        DisplayColor hairColor,
        int directionIndex = 3,
        int walkFrame = 0)
    {
        var isMale = gender == Gender.Male;
        var maxHairStyle = isMale ? MAX_MALE_HAIR_STYLE : MAX_FEMALE_HAIR_STYLE;

        if (hairStyle > maxHairStyle)
            return null;

        if ((int)hairColor > MAX_HAIR_COLOR)
            return null;

        var appearance = new AislingAppearance
        {
            Gender = gender,
            BodySpriteId = BODY_ID,
            HeadSprite = hairStyle,
            HeadColor = hairColor
        };

        var baseFrame = directionIndex is 0 or 3 ? UP_IDLE_FRAME : RIGHT_IDLE_FRAME;
        var frameIndex = baseFrame + Math.Clamp(walkFrame, 0, 4);
        var flip = directionIndex is 2 or 3;

        return Render(
            in appearance,
            frameIndex,
            WALK_ANIM,
            flip);
    }
    #endregion

    #region Layer Rendering (composited path)
    private void RenderAllLayers(
        LayerInfo?[] layers,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame = -1,
        bool flip = false)
    {
        var bodySpriteId = appearance.BodySpriteId;

        //this fork's server sends the head form to mean "mounted" (MountEffect, WolfHuntMountEffect),
        //so the whole equipped look is replaced by the mount overcoat art for this id.
        var isMounted = bodySpriteId == HEAD_BODY_ID;

        //head forms have no 'b' outline layer — only the skin layer, which is a floating head.
        //blank forms have neither, so no body composites at all.
        if (bodySpriteId is not (NO_BODY_ID or HEAD_BODY_ID))
            layers[(int)LayerSlot.BodyB] = RenderEquipLayer(
                'b',
                bodySpriteId,
                DisplayColor.Default,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        if (bodySpriteId is BODY_ID or HEAD_BODY_ID)
            layers[(int)LayerSlot.Body] = RenderBodyPaletteLayer(
                'm',
                bodySpriteId,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        //mounted riders have their legs hidden behind the mount overcoat art, so pants would
        //otherwise float free of any body layer beneath them — omit until dismounted.
        if (appearance.PantsColor.HasValue && !isMounted)
            layers[(int)LayerSlot.Pants] = RenderEquipLayer(
                'n',
                PANTS_ID,
                appearance.PantsColor.Value,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        if (appearance.FaceSprite > 0)
            layers[(int)LayerSlot.Face] = RenderBodyPaletteLayer(
                'o',
                appearance.FaceSprite,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        if ((appearance.BootsSprite > 0) && !isMounted)
            layers[(int)LayerSlot.Boots] = RenderEquipLayer(
                'l',
                appearance.BootsSprite,
                appearance.BootsColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        if (appearance.HeadSprite > 0)
        {
            layers[(int)LayerSlot.HeadH] = RenderEquipLayer(
                'h',
                appearance.HeadSprite,
                appearance.HeadColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

            layers[(int)LayerSlot.HeadE] = RenderEquipLayer(
                'e',
                appearance.HeadSprite,
                appearance.HeadColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

            layers[(int)LayerSlot.HeadF] = RenderEquipLayer(
                'f',
                appearance.HeadSprite,
                appearance.HeadColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);
        }

        if (appearance.OvercoatSprite > 0)
            RenderArmorLayers(
                layers,
                appearance.OvercoatSprite,
                appearance.OvercoatColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);
        else if (appearance.ArmorSprite > 0)
            RenderArmorLayers(
                layers,
                appearance.ArmorSprite,
                appearance.ArmorColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        //mounted riders have weapons/shield/accessories hidden along with the rest of their gear —
        //the mount overcoat art replaces the whole equipped look until dismounted.
        if ((appearance.WeaponSprite > 0) && !isMounted)
        {
            layers[(int)LayerSlot.WeaponW] = RenderEquipLayer(
                'w',
                appearance.WeaponSprite,
                DisplayColor.Default,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

            layers[(int)LayerSlot.WeaponP] = RenderEquipLayer(
                'p',
                appearance.WeaponSprite,
                DisplayColor.Default,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);
        }

        if ((appearance.ShieldSprite > 0) && !isMounted)
            layers[(int)LayerSlot.Shield] = RenderEquipLayer(
                's',
                appearance.ShieldSprite,
                DisplayColor.Default,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame);

        if ((appearance.Accessory1Sprite > 0) && !isMounted)
        {
            layers[(int)LayerSlot.Acc1C] = RenderAccessoryLayer(
                'c',
                appearance.Accessory1Sprite,
                appearance.Accessory1Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);

            layers[(int)LayerSlot.Acc1G] = RenderAccessoryLayer(
                'g',
                appearance.Accessory1Sprite,
                appearance.Accessory1Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);
        }

        if ((appearance.Accessory2Sprite > 0) && !isMounted)
        {
            layers[(int)LayerSlot.Acc2C] = RenderAccessoryLayer(
                'c',
                appearance.Accessory2Sprite,
                appearance.Accessory2Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);

            layers[(int)LayerSlot.Acc2G] = RenderAccessoryLayer(
                'g',
                appearance.Accessory2Sprite,
                appearance.Accessory2Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);
        }

        if ((appearance.Accessory3Sprite > 0) && !isMounted)
        {
            layers[(int)LayerSlot.Acc3C] = RenderAccessoryLayer(
                'c',
                appearance.Accessory3Sprite,
                appearance.Accessory3Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);

            layers[(int)LayerSlot.Acc3G] = RenderAccessoryLayer(
                'g',
                appearance.Accessory3Sprite,
                appearance.Accessory3Color,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);
        }

        if ((appearance.OverHairSprite > 0) && !isMounted)
        {
            layers[(int)LayerSlot.Acc4C] = RenderAccessoryLayer(
                'c',
                appearance.OverHairSprite,
                appearance.OverHairColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);

            layers[(int)LayerSlot.Acc4G] = RenderAccessoryLayer(
                'g',
                appearance.OverHairSprite,
                appearance.OverHairColor,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);
        }
    }

    private void RenderArmorLayers(
        LayerInfo?[] layers,
        int spriteId,
        DisplayColor color,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame = -1)
    {
        var isOverType = spriteId >= 1000;
        var adjustedId = isOverType ? spriteId - 1000 : spriteId;
        var bodyLetter = isOverType ? 'i' : 'u';
        var armsLetter = isOverType ? 'j' : 'a';

        layers[(int)LayerSlot.Armor] = RenderEquipLayer(
            bodyLetter,
            adjustedId,
            color,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);

        layers[(int)LayerSlot.Arms] = RenderEquipLayer(
            armsLetter,
            adjustedId,
            color,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);
    }

    private LayerInfo? RenderBodyPaletteLayer(
        char typeLetter,
        int spriteId,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame = -1)
    {
        if (spriteId <= 0)
            return null;

        var cacheKey = new LayerCacheKey(
            typeLetter,
            spriteId,
            appearance.BodyColor,
            appearance.IsMale,
            KhanPalOverrideType.None,
            anim,
            frameIndex,
            idleFallbackFrame);

        var cachedImage = TryGetCachedLayerImage(in cacheKey);

        if (cachedImage is not null)
            return new LayerInfo(cachedImage, typeLetter);

        (var epf, var resolvedFrame) = ResolveLayerEpf(
            typeLetter,
            spriteId,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);

        if (epf is null || (resolvedFrame < 0))
            return null;

        var frame = epf[resolvedFrame];

        if (!DrawData.BodyPalettes.TryGetValue(appearance.BodyColor, out var palette))
            return null;

        var image = Graphics.RenderImage(frame, palette);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (image is null)
            return null;

        CacheLayerImage(in cacheKey, image);

        return new LayerInfo(image, typeLetter);
    }

    /// <summary>
    ///     True for the head layers, whose fade rows come from the h frame so hair, e and f line up.
    ///     Every other layer fades over its own frame's dye rows.
    /// </summary>
    internal static bool UsesHeadFadeRows(char typeLetter) => typeLetter is 'h' or 'e' or 'f';

    /// <summary>
    ///     Whether a layer is drawn see-through by brightness. A palette number of 1000 or more in the weapon tables
    ///     (palw, palp) means "the palette minus 1000, luminance-blended", the same rule effects use. Other worn layers
    ///     are still drawn solid whatever their table says.
    /// </summary>
    internal static bool BlendsByLuminance(char typeLetter, int paletteNumber)
        => typeLetter is 'w' or 'p' && (paletteNumber >= 1000);

    /// <summary>
    ///     A copy of the palette where each color's brightest channel sets its opacity (DALib's alpha table): 250 and up
    ///     is solid, below 75 is invisible.
    /// </summary>
    internal static Palette WithLuminanceAlpha(Palette palette) => new(palette.Select(color => color.WithLutAlpha()));

    private LayerInfo? RenderEquipLayer(
        char typeLetter,
        int spriteId,
        DisplayColor dyeColor,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame = -1)
    {
        if (spriteId <= 0)
            return null;

        // Shields always use the male override since the EPF file is loaded from khanmns.
        var paletteOverride = typeLetter == 's' ? KhanPalOverrideType.Male : appearance.OverrideType;

        var cacheKey = new LayerCacheKey(
            typeLetter,
            spriteId,
            (int)dyeColor,
            appearance.IsMale,
            paletteOverride,
            anim,
            frameIndex,
            idleFallbackFrame);

        var cachedImage = TryGetCachedLayerImage(in cacheKey);

        if (cachedImage is not null)
            return new LayerInfo(cachedImage, typeLetter);

        (var epf, var resolvedFrame) = ResolveLayerEpf(
            typeLetter,
            spriteId,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);

        if (epf is null || (resolvedFrame < 0))
            return null;

        var frame = epf[resolvedFrame];

        //empty-frame marker — equipment has no visual at this animation pose.
        //Return null so the layer is skipped during composition; body and other layers still
        //render normally so the body animation keeps its timing/progression.
        if ((frame.PixelWidth == 0) || (frame.PixelHeight == 0))
            return null;

        var lookup = DrawData.GetPaletteLookup(typeLetter);

        var palette = ResolvePalette(
            lookup,
            spriteId,
            dyeColor,
            paletteOverride);

        if (palette is null)
            return null;

        //a weapon with a blend line in its palette table is see-through by brightness (glass, light)
        var blended = BlendsByLuminance(typeLetter, lookup.Table.GetPaletteNumber(spriteId, paletteOverride));

        if (blended)
            palette = WithLuminanceAlpha(palette);

        var image = OmbreDyes.TryGet(dyeColor, out var ombre)
            ? RenderOmbreLayer(
                typeLetter,
                lookup,
                spriteId,
                ombre,
                paletteOverride,
                frame,
                palette,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame)
            : Graphics.RenderImage(frame, palette, blended ? SKAlphaType.Unpremul : SKAlphaType.Premul);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (image is null)
            return null;

        CacheLayerImage(in cacheKey, image);

        return new LayerInfo(image, typeLetter);
    }

    /// <summary>
    ///     Draws an ombre equipment layer. <paramref name="rootPalette" /> is already the root, because color0.tbl entries
    ///     72-88 hold the root ramps. Head layers take their fade rows from the h frame of the same sprite and pose,
    ///     so the e and f layers fade over the same rows as the hair. Every other layer fades over its own frame's
    ///     dye rows, falling back to plain root-palette art when the fade frame has no dye pixels or the tip
    ///     palette is missing.
    /// </summary>
    private SKImage RenderOmbreLayer(
        char typeLetter,
        PaletteLookup lookup,
        int spriteId,
        OmbreDye ombre,
        KhanPalOverrideType paletteOverride,
        EpfFrame frame,
        Palette rootPalette,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame)
    {
        var tipPalette = ResolvePalette(lookup, spriteId, (DisplayColor)ombre.Tip, paletteOverride);

        if (tipPalette is null || ReferenceEquals(tipPalette, rootPalette) || !DrawData.DyeColorTable.Contains(ombre.Tip))
            return Graphics.RenderImage(frame, rootPalette);

        var fadeFrame = frame;

        if (UsesHeadFadeRows(typeLetter))
        {
            (var hairEpf, var hairFrame) = ResolveLayerEpf('h', spriteId, in appearance, frameIndex, anim, idleFallbackFrame);

            if (hairEpf is not null && (hairFrame >= 0))
                fadeFrame = hairEpf[hairFrame];
        }

        var rows = OmbreHairPainter.HairRows(fadeFrame.PixelWidth, fadeFrame.PixelHeight, fadeFrame.Data);

        if (rows is null && !ReferenceEquals(fadeFrame, frame))
        {
            fadeFrame = frame;
            rows = OmbreHairPainter.HairRows(frame.PixelWidth, frame.PixelHeight, frame.Data);
        }

        if (rows is null)
            return Graphics.RenderImage(frame, rootPalette);

        var pixels = OmbreHairPainter.Paint(
            frame.PixelWidth,
            frame.PixelHeight,
            frame.Top,
            frame.Data,
            rootPalette,
            tipPalette,
            fadeFrame.Top + rows.Value.First,
            fadeFrame.Top + rows.Value.Last);

        return GuildCloakPainter.ToImage(frame, pixels);
    }

    /// <summary>An accessory layer: the guild cloak paints its wearer's design when that design is loaded; everything else dyes as usual.</summary>
    private LayerInfo? RenderAccessoryLayer(
        char typeLetter,
        int spriteId,
        DisplayColor dyeColor,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame,
        bool flip)
    {
        if ((spriteId == GuildCloakProtocol.SPRITE) && GuildCloaks.TryGet(appearance.GuildCloakDesignId, out var design))
        {
            var painted = RenderGuildCloakLayer(
                typeLetter,
                spriteId,
                appearance.GuildCloakDesignId,
                design,
                in appearance,
                frameIndex,
                anim,
                idleFallbackFrame,
                flip);

            if (painted.HasValue)
                return painted;
        }

        return RenderEquipLayer(
            typeLetter,
            spriteId,
            dyeColor,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);
    }

    /// <summary>
    ///     One guild cloak layer with a design painted on. A frame faces the viewer when its behind-the-body (<c>g</c>) layer
    ///     has pixels: then the <c>g</c> layer uses the lining grid and the <c>c</c> layer the collar grid. Otherwise both use
    ///     the back grid. Null when the art or the design cannot be used, so the caller draws the plain cloak.
    /// </summary>
    private LayerInfo? RenderGuildCloakLayer(
        char typeLetter,
        int spriteId,
        int designId,
        GuildCloakDesign design,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame,
        bool flip)
    {
        var references = GetGuildCloakReferences();

        if (references is null)
            return null;

        var cacheKey = new LayerCacheKey(
            typeLetter,
            spriteId,
            0,
            appearance.IsMale,
            appearance.OverrideType,
            anim,
            frameIndex,
            idleFallbackFrame,
            designId,
            flip);

        var cachedImage = TryGetCachedLayerImage(in cacheKey);

        if (cachedImage is not null)
            return new LayerInfo(cachedImage, typeLetter);

        //checked only before painting a new layer; a cached layer was painted from a design that passed this check
        if (!design.IsValid())
            return null;

        (var epf, var resolvedFrame) = ResolveLayerEpf(
            typeLetter,
            spriteId,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);

        if (epf is null || (resolvedFrame < 0))
            return null;

        var frame = epf[resolvedFrame];

        if ((frame.PixelWidth == 0) || (frame.PixelHeight == 0))
            return null;

        (var behindEpf, var behindFrame) = ResolveLayerEpf(
            'g',
            spriteId,
            in appearance,
            frameIndex,
            anim,
            idleFallbackFrame);

        var frontFacing = behindEpf is not null && (behindFrame >= 0) && GuildCloakGrid.HasPixels(behindEpf[behindFrame]);

        //a cape flying out behind a side-on body shows its inside: no lining layer, and none of the old art's rune or hem
        var insideView = (typeLetter == 'c') && !frontFacing && GuildCloakGrid.IsInsideView(frame);

        var part = insideView
            ? GuildCloakPart.Lining
            : (typeLetter, frontFacing) switch
            {
                ('g', true) => GuildCloakPart.Lining,
                ('c', true) => GuildCloakPart.Collar,
                _           => GuildCloakPart.Back
            };

        var palette = ResolvePalette(
            DrawData.GetPaletteLookup(typeLetter),
            spriteId,
            DisplayColor.Default,
            appearance.OverrideType);

        if (palette is null)
            return null;

        var pixels = GuildCloakPainter.Paint(
            frame,
            palette,
            references.Grid(part),
            GuildCloakReferences.Cells(design, part),
            GuildCloakPainter.ToColors(design.Colors),
            flip,
            part == GuildCloakPart.Back);

        var image = GuildCloakPainter.ToImage(frame, pixels);
        CacheLayerImage(in cacheKey, image);

        return new LayerInfo(image, typeLetter);
    }
    #endregion

    #region Swimming
    /// <summary>
    ///     Gets the max frame width across all swimming frames for a gender. Used for consistent horizontal centering.
    /// </summary>
    public int GetSwimMaxFrameWidth(bool isFemale)
    {
        var data = DrawData.GetSwimData(isFemale);

        return data?.MaxFrameWidth ?? 0;
    }

    /// <summary>
    ///     Gets the total number of swimming frames available for a gender. Returns 0 if no swimming sprite is available.
    /// </summary>
    public int GetSwimFrameCount(bool isFemale)
    {
        var data = DrawData.GetSwimData(isFemale);

        return data?.Epf.Count ?? 0;
    }

    /// <summary>
    ///     Gets a cached swimming frame texture by index. Returns null if unavailable.
    /// </summary>
    public Texture2D? GetSwimFrame(bool isFemale, int frameIndex)
    {
        var data = DrawData.GetSwimData(isFemale);

        if (data is not { } swim)
            return null;

        if ((frameIndex < 0) || (frameIndex >= swim.Epf.Count))
            return null;

        var cache = isFemale ? SwimFemaleFrameCache : SwimMaleFrameCache;

        if (cache.TryGetValue(frameIndex, out var cached))
            return cached;

        var frame = swim.Epf[frameIndex];

        using var image = Graphics.RenderImage(frame, swim.Palette);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (image is null)
            return null;

        var texture = TextureConverter.ToTexture2D(image);
        cache[frameIndex] = texture;

        return texture;
    }

    /// <summary>
    ///     Draws a single swimming frame for an aisling. Handles horizontal centering via maxWidth, flip compensation, and
    ///     CANVAS_CENTER_Y-based vertical anchoring. Returns the screen-space Y of the texture bottom, or 0 if the frame
    ///     texture is unavailable.
    /// </summary>
    public int DrawSwimming(
        SpriteBatch batch,
        Camera camera,
        bool isFemale,
        int swimFrame,
        bool flip,
        float tileCenterX,
        float tileCenterY,
        Vector2 visualOffset)
    {
        var texture = GetSwimFrame(isFemale, swimFrame);

        if (texture is null)
            return 0;

        var maxWidth = GetSwimMaxFrameWidth(isFemale);
        var drawX = tileCenterX + visualOffset.X - maxWidth / 2;

        //when flipped, compensate for the difference between maxwidth and actual texture width
        //so the flip pivot stays at the center of maxwidth rather than the center of the texture
        if (flip)
            drawX += maxWidth - texture.Width;

        var drawY = tileCenterY + visualOffset.Y - CANVAS_CENTER_Y;
        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));
        var effects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

        batch.Draw(
            texture,
            screenPos,
            null,
            Color.White,
            0f,
            Vector2.Zero,
            1f,
            effects,
            0f);

        return (int)screenPos.Y + texture.Height;
    }

    /// <summary>
    ///     Clears all cached swimming frame textures.
    /// </summary>
    public void ClearSwimCache()
    {
        foreach (var tex in SwimMaleFrameCache.Values)
            tex.Dispose();

        foreach (var tex in SwimFemaleFrameCache.Values)
            tex.Dispose();

        SwimMaleFrameCache.Clear();
        SwimFemaleFrameCache.Clear();
    }
    #endregion

    #region Rest Position
    /// <summary>
    ///     Gets a cached rest position frame texture. Base SPFs have 2 frames: frame 0 = away (Up/Left), frame 1 = front
    ///     (Right/Down). Emote SPFs have 42 front-facing frames matching emot01.epf indices.
    /// </summary>
    public Texture2D? GetRestFrame(bool isFemale, RestPosition restPos, bool isFrontFacing, int emoteFrame = -1)
    {
        var pos = (int)restPos;

        if (pos is < 1 or > 3)
            return null;

        //front-facing with active emote: use the emote spf composite
        if (isFrontFacing && (emoteFrame >= 0))
        {
            var emoteSpf = DrawData.GetRestSpf(isFemale, pos, true);

            if (emoteSpf is not null && (emoteFrame < emoteSpf.Count))
            {
                var emoteCache = isFemale ? RestFemaleEmoteFrameCache : RestMaleEmoteFrameCache;
                var emoteCacheKey = pos * 100 + emoteFrame;

                if (emoteCache.TryGetValue(emoteCacheKey, out var emoteCached))
                    return emoteCached;

                using var emoteImage = SpfRenderer.RenderFrame(emoteSpf, emoteFrame);

                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (emoteImage is null)
                    return null;

                var emoteTexture = TextureConverter.ToTexture2D(emoteImage);
                emoteCache[emoteCacheKey] = emoteTexture;

                return emoteTexture;
            }
        }

        //base rest sprite
        var spf = DrawData.GetRestSpf(isFemale, pos, false);

        if (spf is null || (spf.Count < 2))
            return null;

        var frameIndex = isFrontFacing ? 1 : 0;
        var cacheKey = pos * 10 + frameIndex;
        var cache = isFemale ? RestFemaleFrameCache : RestMaleFrameCache;

        if (cache.TryGetValue(cacheKey, out var cached))
            return cached;

        using var image = SpfRenderer.RenderFrame(spf, frameIndex);

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (image is null)
            return null;

        var texture = TextureConverter.ToTexture2D(image);
        cache[cacheKey] = texture;

        return texture;
    }

    /// <summary>
    ///     Draws a rest position sprite (Kneel/Lay/Sprawl) for an aisling. When front-facing with an active emote, renders the
    ///     full body+emote composite from the "e" SPF variant. Otherwise renders the base rest SPF. Emotes are only visible
    ///     from the front — away-facing always shows the plain rest sprite.
    /// </summary>
    public int DrawResting(
        SpriteBatch batch,
        Camera camera,
        bool isFemale,
        RestPosition restPos,
        bool isFrontFacing,
        bool flip,
        float tileCenterX,
        float tileCenterY,
        Vector2 visualOffset,
        int emoteFrame = -1)
    {
        var texture = GetRestFrame(isFemale, restPos, isFrontFacing, emoteFrame);

        if (texture is null)
            return 0;

        var drawX = tileCenterX + visualOffset.X - BODY_CENTER_X;
        var drawY = tileCenterY + visualOffset.Y - CANVAS_CENTER_Y;

        //flip compensation: SpriteEffects.FlipHorizontally mirrors around texture.Width/2,
        //but the canonical SPF canvas is 2*BODY_CENTER_X wide. shift to keep the canvas
        //center as the mirror axis instead of the bounding-box center.
        if (flip)
            drawX += 2 * BODY_CENTER_X - texture.Width;

        var screenPos = camera.WorldToScreen(new Vector2(drawX, drawY));
        var effects = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

        batch.Draw(
            texture,
            screenPos,
            null,
            Color.White,
            0f,
            Vector2.Zero,
            1f,
            effects,
            0f);

        return (int)screenPos.Y + texture.Height;
    }

    /// <summary>
    ///     Clears all cached rest position frame textures.
    /// </summary>
    public void ClearRestCache()
    {
        foreach (var tex in RestMaleFrameCache.Values)
            tex.Dispose();

        foreach (var tex in RestFemaleFrameCache.Values)
            tex.Dispose();

        foreach (var tex in RestMaleEmoteFrameCache.Values)
            tex.Dispose();

        foreach (var tex in RestFemaleEmoteFrameCache.Values)
            tex.Dispose();

        RestMaleFrameCache.Clear();
        RestFemaleFrameCache.Clear();
        RestMaleEmoteFrameCache.Clear();
        RestFemaleEmoteFrameCache.Clear();
    }
    #endregion

    #region Helpers
    /// <summary>
    ///     Loads the EPF for a layer, handling idle animation ("04") frame wrapping and fallback to walk animation ("01") when
    ///     the requested animation file doesn't exist.
    /// </summary>
    private (EpfView? Epf, int FrameIndex) ResolveLayerEpf(
        char typeLetter,
        int spriteId,
        in AislingAppearance appearance,
        int frameIndex,
        string anim,
        int idleFallbackFrame)
    {
        // Shields always load from the male archive (khanmns.dat) regardless of gender.
        // Retail hardcodes the filename prefix to 'm' for the shield slot; khanwns.dat
        // only contains vestigial entries for 3 sprite IDs that the paperdoll builder
        // never requests.
        var useMale = typeLetter == 's' || appearance.IsMale;
        var genderPrefix = useMale ? 'm' : 'w';

        var fileName = $"{genderPrefix}{typeLetter}{spriteId:D3}{anim}";
        var epf = TryLoadEpf(typeLetter, useMale, fileName);

        if ((anim == IDLE_ANIM) && epf is not null && (epf.Count >= 2) && (idleFallbackFrame >= 0))
        {
            var framesPerDir = epf.Count / 2;
            var dirBase = idleFallbackFrame == RIGHT_IDLE_FRAME ? framesPerDir : 0;
            frameIndex = dirBase + frameIndex % framesPerDir;
        } else if ((epf is null || (frameIndex >= epf.Count)) && (idleFallbackFrame >= 0))
        {
            fileName = $"{genderPrefix}{typeLetter}{spriteId:D3}{WALK_ANIM}";
            epf = TryLoadEpf(typeLetter, useMale, fileName);
            frameIndex = idleFallbackFrame;
        }

        if (epf is null || (frameIndex >= epf.Count))
            return (null, -1);

        return (epf, frameIndex);
    }

    private EpfView? TryLoadEpf(char typeLetter, bool isMale, string fileName) => DrawData.GetEquipmentEpf(typeLetter, isMale, fileName);

    /// <summary>
    ///     Returns the maximum idle animation frame count (per direction) across all equipped layers that have an idle ("04")
    ///     EPF file. Returns 0 if no layers have idle animations.
    /// </summary>
    public int GetIdleAnimFrameCount(in AislingAppearance appearance)
    {
        var maxFrames = 0;

        CheckIdleEpf(
            ref maxFrames,
            'c',
            appearance.Accessory1Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'g',
            appearance.Accessory1Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'c',
            appearance.Accessory2Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'g',
            appearance.Accessory2Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'c',
            appearance.Accessory3Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'g',
            appearance.Accessory3Sprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'c',
            appearance.OverHairSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'g',
            appearance.OverHairSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'h',
            appearance.HeadSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'e',
            appearance.HeadSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'f',
            appearance.HeadSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'w',
            appearance.WeaponSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'p',
            appearance.WeaponSprite,
            in appearance);

        CheckIdleEpf(
            ref maxFrames,
            'l',
            appearance.BootsSprite,
            in appearance);

        return maxFrames;
    }

    private void CheckIdleEpf(
        ref int maxFrames,
        char typeLetter,
        int spriteId,
        in AislingAppearance appearance)
    {
        if (spriteId <= 0)
            return;

        var fileName = $"{appearance.GenderPrefix}{typeLetter}{spriteId:D3}{IDLE_ANIM}";
        var epf = TryLoadEpf(typeLetter, appearance.IsMale, fileName);

        if (epf is not null && (epf.Count >= 2))
            maxFrames = Math.Max(maxFrames, epf.Count / 2);
    }

    /// <summary>
    ///     Returns true if the displayed armor/overcoat supports the given body animation. Some armor sprites lack
    ///     ability-specific animation frames and must fall back to the default body animation.
    /// </summary>
    public bool HasArmorAnimation(in AislingAppearance appearance, BodyAnimation anim)
    {
        var spriteId = appearance.OvercoatSprite > 0
            ? appearance.OvercoatSprite
            : appearance.ArmorSprite > 0
                ? appearance.ArmorSprite
                : 0;

        return DataContext.AislingDrawData.AbilityAnimations.IsAbilityAnimationAllowed(anim, spriteId);
    }
    #endregion
}