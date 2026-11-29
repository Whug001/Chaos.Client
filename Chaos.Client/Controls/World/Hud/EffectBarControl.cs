#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Rendering;
using Chaos.Client.Rendering.Definitions;
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Hud;

/// <summary>
///     Vertical status effect bar on the right side of the HUD. Shows active persistent effects as half-size spell icons
///     with 2px-high horizontal color bars underneath each icon. Uses spelled.epf as the background strip (22x230). Only
///     visible when at least one effect is active. 10 slots, keyed by EffectIcon.
/// </summary>
public sealed class EffectBarControl : UIPanel
{
    private const int MAX_EFFECTS = 10;
    private const int SLOT_SIZE = 23;
    private const int SLOT_WIDTH = 22;

    //gap between the tooltip's right edge and the bar's left edge
    private const int TOOLTIP_GAP = 2;

    private readonly EffectSlotControl[] Slots = new EffectSlotControl[MAX_EFFECTS];
    private readonly UILabel TooltipLabel;
    private int ActiveCount;
    private EffectSlotControl? HoveredSlot;

    public EffectBarControl()
    {
        Name = "EffectBar";
        Width = SLOT_WIDTH;
        Height = MAX_EFFECTS * SLOT_SIZE;
        Visible = false;

        //only the occupied slots take the cursor (for their name tooltip); the strip itself lets clicks through
        IsPassThrough = true;

        //load background strip from spelled.epf (22x212)
        Background = UiRenderer.Instance!.GetEpfTexture("spelled.epf", 0);

        for (var i = 0; i < MAX_EFFECTS; i++)
        {
            Slots[i] = new EffectSlotControl
            {
                Name = $"Slot{i}",
                X = 0,
                Y = i * SLOT_SIZE,
                Width = SLOT_WIDTH,
                Height = SLOT_SIZE
            };

            Slots[i].HoverEntered += OnSlotHoverEntered;
            Slots[i].HoverExited += OnSlotHoverExited;
            AddChild(Slots[i]);
        }

        //name + time left for the hovered effect, drawn to the left of the bar (same look as the equipment tooltip)
        TooltipLabel = new UILabel
        {
            Name = "EffectTooltip",
            Visible = false,
            IsHitTestVisible = false,
            PaddingLeft = 1,
            PaddingTop = 1,
            BackgroundColor = new Color(0, 0, 0, 128),
            BorderColor = LegendColors.White,
            ForegroundColor = LegendColors.White,
            ZIndex = 100
        };

        //not a child of this bar: a label is clipped to its parent's bounds and the bar is only one icon wide, so the
        //owning HUD adds it (see Tooltip) where it can draw beside the bar
    }

    /// <summary>
    ///     The hover tooltip. The HUD that owns this bar must add it as its own child (after the bar) — it sits outside the
    ///     bar's narrow bounds, and a child is clipped to its parent.
    /// </summary>
    public UILabel Tooltip => TooltipLabel;

    public void ClearEffects()
    {
        for (var i = 0; i < MAX_EFFECTS; i++)
            Slots[i]
                .ClearEffect();

        ActiveCount = 0;
        UpdateVisibility();
    }

    /// <summary>"45s", "2m 05s" or "1h 05m".</summary>
    public static string FormatRemaining(long totalSeconds)
    {
        if (totalSeconds >= 3600)
            return $"{totalSeconds / 3600}h {totalSeconds % 3600 / 60:00}m";

        if (totalSeconds >= 60)
            return $"{totalSeconds / 60}m {totalSeconds % 60:00}s";

        return $"{totalSeconds}s";
    }

    private void HideTooltip()
    {
        HoveredSlot = null;
        TooltipLabel.Visible = false;
    }

    private void OnSlotHoverEntered(EffectSlotControl slot)
    {
        HoveredSlot = slot;
        RefreshTooltip();
    }

    private void OnSlotHoverExited(EffectSlotControl slot)
    {
        if (ReferenceEquals(HoveredSlot, slot))
            HideTooltip();
    }

    private void RefreshTooltip()
    {
        if (HoveredSlot is not { HasEffect: true } slot
            || string.IsNullOrEmpty(slot.EffectName)
            || TooltipLabel.Parent is not { } host)
        {
            TooltipLabel.Visible = false;

            return;
        }

        var text = slot.RemainingSeconds is { } seconds ? $"{slot.EffectName} - {FormatRemaining(seconds)}" : slot.EffectName;

        if (TooltipLabel.Text != text)
        {
            TooltipLabel.Text = text;
            TooltipLabel.Width = TextRenderer.MeasureWidth(text) + 4;
            TooltipLabel.Height = TextRenderer.CHAR_HEIGHT + 4;
        }

        //prefer the side of the bar facing the middle of the screen: left of a bar on the right edge, right of a
        //bar on the left edge. then clamp so the box never leaves the screen either way
        var leftX = -TooltipLabel.Width - TOOLTIP_GAP;
        var rightX = Width + TOOLTIP_GAP;
        var fitsLeft = ScreenX + leftX >= 0;
        var fitsRight = ScreenX + rightX + TooltipLabel.Width <= ChaosGame.VIRTUAL_WIDTH;
        var relX = fitsLeft ? leftX : fitsRight ? rightX : leftX;
        var screenX = Math.Clamp(ScreenX + relX, 0, Math.Max(0, ChaosGame.VIRTUAL_WIDTH - TooltipLabel.Width));

        var relY = slot.Y + (SLOT_SIZE - TooltipLabel.Height) / 2;
        var screenY = Math.Clamp(ScreenY + relY, 0, Math.Max(0, ChaosGame.VIRTUAL_HEIGHT - TooltipLabel.Height));

        //the label lives on the host HUD, so convert screen coordinates to the host's space
        TooltipLabel.X = screenX - host.ScreenX;
        TooltipLabel.Y = screenY - host.ScreenY;
        TooltipLabel.Visible = true;
    }

    private void RemoveEffect(byte effectIcon)
    {
        for (var i = 0; i < MAX_EFFECTS; i++)
            if (Slots[i].HasEffect && (Slots[i].EffectIcon == effectIcon))
            {
                Slots[i]
                    .ClearEffect();
                ActiveCount--;
                UpdateVisibility();

                return;
            }
    }

    private static Texture2D RenderHalfSizeIcon(byte iconId) => UiRenderer.Instance!.GetHalfSizeSpellIcon(iconId);

    /// <summary>
    ///     Updates or adds an effect. EffectIcon acts as a key — only one effect per icon value. EffectColor None removes the
    ///     effect. A non-zero <paramref name="stackCount" /> is drawn as a small number on the icon. <paramref name="name" />
    ///     and <paramref name="remainingSeconds" /> (0 = no countdown) feed the hover tooltip.
    /// </summary>
    public void SetEffect(
        byte effectIcon,
        EffectColor effectColor,
        byte stackCount = 0,
        string? name = null,
        uint remainingSeconds = 0)
    {
        name ??= string.Empty;

        if (effectColor == EffectColor.None)
        {
            RemoveEffect(effectIcon);

            return;
        }

        //check if this icon already exists — update color
        for (var i = 0; i < MAX_EFFECTS; i++)
            if (Slots[i].HasEffect && (Slots[i].EffectIcon == effectIcon))
            {
                Slots[i]
                    .Update(effectColor, stackCount, name, remainingSeconds);

                return;
            }

        //find first empty slot
        for (var i = 0; i < MAX_EFFECTS; i++)
            if (!Slots[i].HasEffect)
            {
                Slots[i]
                    .SetEffect(
                        effectIcon,
                        effectColor,
                        stackCount,
                        name,
                        remainingSeconds,
                        RenderHalfSizeIcon(effectIcon));
                ActiveCount++;
                UpdateVisibility();

                return;
            }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        //the countdown ticks every frame while the tooltip is up
        if (HoveredSlot is not null)
            RefreshTooltip();
    }

    private void UpdateVisibility()
    {
        Visible = ActiveCount > 0;

        if (!Visible)
            HideTooltip();
    }
}