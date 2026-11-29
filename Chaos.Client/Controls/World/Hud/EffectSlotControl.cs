#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Hud;

/// <summary>
///     A single slot in the effect bar: half-size spell icon + 2px-high colored duration bar.
/// </summary>
public sealed class EffectSlotControl : UIPanel
{
    private const int ICON_SIZE = 15;
    private const int ICON_OFFSET_X = 3;
    private const int ICON_OFFSET_Y = 3;
    private const int BAR_HEIGHT = 2;
    private const int BAR_MAX_WIDTH = 14;
    private const int BAR_OFFSET_X = 4;

    private readonly UIProgressBar Bar;
    private readonly UIImage Icon;

    public byte EffectIcon { get; private set; }

    /// <summary>The effect's display name from the server; empty when the server sent none.</summary>
    public string EffectName { get; private set; } = string.Empty;

    //Environment.TickCount64 at which the effect runs out; null when the server sent no countdown
    private long? ExpiresAtMs;

    /// <summary>Raised when the cursor moves onto this slot.</summary>
    public event Action<EffectSlotControl>? HoverEntered;

    /// <summary>Raised when the cursor leaves this slot, or the slot is cleared while hovered.</summary>
    public event Action<EffectSlotControl>? HoverExited;

    /// <summary>Whole seconds left on the effect (rounded up), or null when it has no countdown.</summary>
    public long? RemainingSeconds
        => ExpiresAtMs is { } expiresAt ? Math.Max(0, (expiresAt - Environment.TickCount64 + 999) / 1000) : null;

    //the stack level drawn in the icon's bottom-right corner; null draws nothing
    private string? StackText;

    /// <summary>
    ///     True if this slot currently holds an effect. Derived from <see cref="UIProgressBar.FillColor" />, which
    ///     <see cref="ApplyBarColor" /> sets to non-null for any active effect and <see cref="ClearEffect" /> resets to
    ///     null — so slot matching doesn't rely on <c>EffectIcon == 0</c> as a sentinel (icon 0 is a valid icon).
    /// </summary>
    public bool HasEffect => Bar.FillColor is not null;

    public EffectSlotControl()
    {
        Visible = false;

        Icon = new UIImage
        {
            Name = "Icon",
            X = ICON_OFFSET_X,
            Y = ICON_OFFSET_Y,
            Width = ICON_SIZE,
            Height = ICON_SIZE,

            //the slot itself is the hover target, so the name tooltip covers the whole cell
            IsHitTestVisible = false
        };

        AddChild(Icon);

        Bar = new UIProgressBar
        {
            Name = "Bar",
            X = BAR_OFFSET_X,
            Y = ICON_OFFSET_Y + ICON_SIZE + 1,
            Width = BAR_MAX_WIDTH,
            Height = BAR_HEIGHT,
            IsHitTestVisible = false
        };

        AddChild(Bar);
    }

    private void ApplyBarColor(EffectColor color)
    {
        Bar.Percent = GetBarPercent(color);
        Bar.FillColor = Bar.Percent > 0 ? GetBarColor(color) : null;
    }

    public void ClearEffect()
    {
        Icon.Texture?.Dispose();
        Icon.Texture = null;
        Bar.Percent = 0;
        Bar.FillColor = null;
        EffectIcon = 0;
        EffectName = string.Empty;
        ExpiresAtMs = null;
        StackText = null;
        Visible = false;

        //the input dispatcher won't send a leave to a slot that just vanished under the cursor
        HoverExited?.Invoke(this);
    }

    public override void OnMouseEnter() => HoverEntered?.Invoke(this);

    public override void OnMouseLeave() => HoverExited?.Invoke(this);

    private void SetInfo(string name, uint remainingSeconds)
    {
        EffectName = name;
        ExpiresAtMs = remainingSeconds > 0 ? Environment.TickCount64 + (remainingSeconds * 1000L) : null;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        if (!Visible)
            return;

        base.Draw(spriteBatch);

        if (StackText is null)
            return;

        StackNumberFont.Draw(
            spriteBatch,
            StackText,
            ScreenX + ICON_OFFSET_X + ICON_SIZE - StackNumberFont.MeasureWidth(StackText),
            ScreenY + ICON_OFFSET_Y + ICON_SIZE - StackNumberFont.GlyphHeight);
    }

    public static Color GetBarColor(EffectColor effectColor)
        => effectColor switch
        {
            EffectColor.Blue   => new Color(59, 82, 120),
            EffectColor.Green  => new Color(0, 180, 0),
            EffectColor.Yellow => Color.Yellow,
            EffectColor.Orange => new Color(255, 165, 0),
            EffectColor.Red    => Color.Red,
            EffectColor.White  => Color.White,
            _                  => Color.Transparent
        };

    public static float GetBarPercent(EffectColor effectColor)
        => effectColor switch
        {
            EffectColor.White  => 1f,
            EffectColor.Red    => 6f / 7f,
            EffectColor.Orange => 5f / 7f,
            EffectColor.Yellow => 4f / 7f,
            EffectColor.Green  => 3f / 7f,
            EffectColor.Blue   => 2f / 7f,
            _                  => 0f
        };

    public void SetEffect(
        byte iconId,
        EffectColor color,
        byte stackCount,
        string name,
        uint remainingSeconds,
        Texture2D? iconTexture)
    {
        EffectIcon = iconId;
        Icon.Texture = iconTexture;
        ApplyBarColor(color);
        SetStackCount(stackCount);
        SetInfo(name, remainingSeconds);
        Visible = true;
    }

    private void SetStackCount(byte stackCount) => StackText = stackCount > 0 ? stackCount.ToString() : null;

    public void Update(
        EffectColor color,
        byte stackCount,
        string name,
        uint remainingSeconds)
    {
        ApplyBarColor(color);
        SetStackCount(stackCount);
        SetInfo(name, remainingSeconds);
    }
}