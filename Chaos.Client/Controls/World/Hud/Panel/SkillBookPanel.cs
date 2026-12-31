#region
using Chaos.Client.Collections;
using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.Client.Data.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Hud.Panel;

/// <summary>
///     Skill book panel (S key, Shift+S for secondary). Thin view that subscribes to
///     <see cref="ViewModel.SkillBook" /> change events and renders skill icons with Progressive-style cooldowns.
/// </summary>
public sealed class SkillBookPanel : PanelBase
{
    private const int MAX_SLOTS = 89;

    public SkillBookPanel(
        ControlPrefabSet hudPrefabSet,
        SkillBookPage page = SkillBookPage.Page1,
        Texture2D? background = null,
        int normalVisibleSlots = DEFAULT_VISIBLE_SLOTS,
        int columns = DEFAULT_COLUMNS,
        int? cellCount = null,
        int gridOffsetX = 8,
        bool drawSlotNumberOverlay = true,
        bool loadFallbackBackground = true,
        int? compactGridPadding = null)
        : base(
            hudPrefabSet,
            MAX_SLOTS,
            (int)page,
            columns,
            cellCount,
            gridOffsetX,
            background: background,
            normalVisibleSlots: normalVisibleSlots,
            drawSlotNumberOverlay: drawSlotNumberOverlay,
            loadFallbackBackground: loadFallbackBackground,
            compactGridPadding: compactGridPadding)
    {
        Name = page switch
        {
            SkillBookPage.Page1 => "SkillBook",
            SkillBookPage.Page2 => "SkillBookAlt",
            SkillBookPage.Page3 => "SkillBookWorld",
            _                   => "SkillBook"
        };

        WorldState.SkillBook.SlotChanged += OnSlotChanged;
        WorldState.SkillBook.Cleared += OnCleared;
    }

    //the last cell of pages 1 and 2 is the page swap cell, not a book slot (SlotOffset is set before slots are built)
    protected override PanelSlot CreateSlot(byte slotNumber, string name)
        => AbilityPageSwap.IsSwapSlot(SlotOffset, slotNumber)
            ? new SkillSlot
            {
                Name = name,
                Slot = slotNumber,
                IsPageSwap = true,
                SlotName = AbilityPageSwap.Label(slotNumber),
                NormalTexture = AbilityPageSwap.CreateIcon()
            }
            : new SkillSlot
            {
                Name = name,
                Slot = slotNumber
            };

    //base.Dispose() walks the children, and PanelSlot.Dispose drops its own cooldown textures
    public override void Dispose()
    {
        WorldState.SkillBook.SlotChanged -= OnSlotChanged;
        WorldState.SkillBook.Cleared -= OnCleared;

        base.Dispose();
    }

    /// <summary>
    ///     Returns the SkillSlot for a 1-based slot number, or null.
    /// </summary>
    public SkillSlot? GetSkillSlot(byte slot) => FindSlot(slot) as SkillSlot;

    private void OnCleared()
    {
        foreach (var slot in Slots)
        {
            if (slot.IsPageSwap)
                continue;

            slot.NormalTexture?.Dispose();
            slot.NormalTexture = null;
            slot.IconHidden = false;
            slot.ClearCooldownTextures();
            slot.CooldownPercent = 0;
            slot.CooldownSecondsRemaining = 0;
            slot.SlotName = null;
        }
    }

    private void OnSlotChanged(byte slot)
    {
        var control = FindSlot(slot);

        if (control is null || control.IsPageSwap)
            return;

        var data = WorldState.SkillBook.GetSlot(slot);

        //the sprite may have changed, so the tinted overlays have to be rebuilt
        control.ClearCooldownTextures();

        if (data.IsOccupied)
        {
            control.NormalTexture?.Dispose();
            control.NormalTexture = RenderIcon(data.Sprite);

            if (control is SkillSlot skillSlot)
                skillSlot.Chant = data.Chant ?? string.Empty;

            SetSlotName(slot, data.Name);
        } else
        {
            control.NormalTexture?.Dispose();
            control.NormalTexture = null;
            control.IconHidden = false;
            control.SlotName = null;
            control.CooldownPercent = 0;
            control.CooldownSecondsRemaining = 0;
            control.CurrentDurability = 0;
            control.MaxDurability = 0;
        }
    }

    private Texture2D RenderGreyIcon(ushort spriteId)
    {
        var cache = UiRenderer.Instance!;

        return cache.GetCooldownTintedTexture($"skill:{spriteId}", cache.GetSkillIcon(spriteId), LegendColors.DimGray);
    }

    protected override Texture2D RenderIcon(ushort spriteId) => UiRenderer.Instance!.GetSkillIcon(spriteId);

    private Texture2D RenderTintedIcon(ushort spriteId)
    {
        var cache = UiRenderer.Instance!;

        return cache.GetCooldownTintedTexture($"skill:{spriteId}", cache.GetSkillIcon(spriteId), LegendColors.CornflowerBlue);
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        //read cooldown state each frame — progressive style: grey base with blue overlay
        for (var i = 0; (i < VisibleSlotCount) && (i < Slots.Count); i++)
        {
            var slot = (byte)(i + SlotOffset + 1);
            var control = Slots[i];
            var cooldownPercent = WorldState.SkillBook.GetCooldownPercent(slot);

            if (cooldownPercent > 0)
            {
                //build the overlays once per cooldown, not once per frame
                if ((control.GreyTexture is null) || (control.CooldownTexture is null))
                {
                    var data = WorldState.SkillBook.GetSlot(slot);

                    if (data.IsOccupied && control.NormalTexture is not null)
                    {
                        control.GreyTexture ??= RenderGreyIcon(data.Sprite);
                        control.CooldownTexture ??= RenderTintedIcon(data.Sprite);
                    }
                }

                control.CooldownSecondsRemaining = WorldState.SkillBook.GetCooldownSecondsRemaining(slot);
            } else
                control.CooldownSecondsRemaining = 0;

            control.CooldownPercent = cooldownPercent;
        }
    }
}