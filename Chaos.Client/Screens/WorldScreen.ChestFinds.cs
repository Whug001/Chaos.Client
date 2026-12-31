#region
using Chaos.Client.Collections;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World;
using Chaos.Client.Controls.World.Hud.Panel;
using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Screens;

/// <summary>
///     Chest finds: a new skill, spell or item from a Battle Royale chest flies out of the chest into its panel slot.
///     The server sends the panel packet first and a Found display right after it; this partial turns the packet
///     into a flight on the <see cref="ChestFindOverlayControl" /> under Root. The overlay never switches the
///     player's tab: an exact slot when its page is showing, its tab button otherwise.
/// </summary>
public sealed partial class WorldScreen
{
    //the wheel/slot-machine landing tick (sound 9), already used for landings in the mini-game popups
    private const int ChestFindLandingSound = 9;

    private ChestFindOverlayControl? ChestFinds;

    private ChestFindOverlayControl EnsureChestFinds()
    {
        if (ChestFinds is not null)
            return ChestFinds;

        var overlay = new ChestFindOverlayControl();
        overlay.TargetResolver = ResolveChestFindTarget;
        overlay.OccupiedProvider = IsChestFindSlotOccupied;
        overlay.IconProvider = GetChestFindIcon;
        overlay.KeepsIconProvider = IsChestFindStackGrowing;
        overlay.CancelAllProvider = () => WorldState.GetPlayerEntity()?.IsDead == true;
        overlay.LandedSound = () => Game.SoundSystem.PlaySound(ChestFindLandingSound);
        Root!.AddChild(overlay);
        ChestFinds = overlay;
        return overlay;
    }

    private void HandleBattleworldFound(BattleworldDisplayArgs args)
    {
        if (Root is null || args is not { Type: BattleworldDisplayType.Found, Found: { } found })
            return;
        //the panel packet that added the find arrives first; without the occupied slot there is nothing to fly to
        if (!IsChestFindSlotOccupied(found.Kind, found.Slot))
            return;
        if (!TryChestFindStart(found.ChestX, found.ChestY, out var start))
            return;
        EnsureChestFinds().Spawn(found.Kind, found.Slot, start);
    }

    /// <summary>Test-hook entry (<c>found skill|spell|item &lt;slot&gt;</c>): flies an occupied slot's icon from the tile below the player.</summary>
    public string? PlayChestFindForTest(BattleworldFoundKind kind, int slot)
    {
        if (Root is null)
            return "found requires a world screen";
        if (slot is < 1 or > byte.MaxValue || !IsChestFindSlotOccupied(kind, (byte)slot))
            return $"found: no {kind.ToString().ToLowerInvariant()} in slot {slot}";
        var player = WorldState.GetPlayerEntity();
        if (player is null)
            return "found requires a player";
        if (!TryChestFindStart(player.TileX, player.TileY + 1, out var start)
            && !TryChestFindStart(player.TileX, player.TileY, out start))
            return "found: player tile is off screen";
        EnsureChestFinds().Spawn(kind, (byte)slot, start);
        return null;
    }

    /// <summary>Ends every chest-find flight at once (match end and map changes call this alongside disconnect/redirect).</summary>
    public void ClearChestFinds() => ChestFinds?.ClearAll();

    private bool TryChestFindStart(int tileX, int tileY, out ChestFlyPoint start)
    {
        if (TryTileCentre(tileX, tileY, out start) && IsInViewport(start))
            return true;
        //off screen or unknown: start at the player instead
        var player = WorldState.GetPlayerEntity();
        return player is not null && TryTileCentre(player.TileX, player.TileY, out start);
    }

    private bool TryTileCentre(int tileX, int tileY, out ChestFlyPoint centre)
    {
        centre = default;
        if (MapFile is null)
            return false;
        var world = Camera.TileToWorld(tileX, tileY, MapFile.Height) + new Microsoft.Xna.Framework.Vector2(28f, 14f);
        var screen = Camera.WorldToScreen(world) + WorldHud.ViewportBounds.Location.ToVector2();
        centre = new ChestFlyPoint(screen.X, screen.Y);
        return true;
    }

    private bool IsInViewport(ChestFlyPoint point)
        => WorldHud.ViewportBounds.Contains((int)point.X, (int)point.Y);

    private ChestFlyTarget? ResolveChestFindTarget(BattleworldFoundKind kind, byte slot)
    {
        var panel = ChestFindPanel(kind, slot);
        var slotControl = panel?.GetSlotControl(slot);
        if (slotControl is { IsPageSwap: false, Visible: true }
            && panel is not null && PanelChainVisible(panel)
            && IsChestFindSlotOccupied(kind, slot))
        {
            return new ChestFlyTarget(
                new ChestFlyPoint(slotControl.ScreenX + slotControl.Width / 2f, slotControl.ScreenY + slotControl.Height / 2f),
                slotControl.Width,
                slotControl.Height,
                slotControl);
        }

        var buttons = WorldHud.InventoryTabButtons;
        var index = ChestFlyTargeting.TabButtonIndex(kind);
        if (index < buttons.Length && buttons[index] is { } button)
        {
            return new ChestFlyTarget(
                new ChestFlyPoint(button.ScreenX + button.Width / 2f, button.ScreenY + button.Height / 2f),
                button.Width,
                button.Height,
                null);
        }
        return null;
    }

    private PanelBase? ChestFindPanel(BattleworldFoundKind kind, byte slot)
    {
        var page2 = slot > 36;
        var page3 = slot > 72;
        return (kind, page3, page2) switch
        {
            (BattleworldFoundKind.Item, _, _) => WorldHud.Inventory,
            (BattleworldFoundKind.Skill, true, _) => WorldHud.Tools.WorldSkills,
            (BattleworldFoundKind.Skill, _, true) => WorldHud.SkillBookAlt,
            (BattleworldFoundKind.Skill, _, _) => WorldHud.SkillBook,
            (BattleworldFoundKind.Spell, true, _) => WorldHud.Tools.WorldSpells,
            (BattleworldFoundKind.Spell, _, true) => WorldHud.SpellBookAlt,
            _ => WorldHud.SpellBook
        };
    }

    private static bool PanelChainVisible(UIElement panel)
    {
        for (UIElement? current = panel; current is not null; current = current.Parent)
            if (!current.Visible)
                return false;
        return true;
    }

    //the panel packet has already raised the count, so more than one means the stack was there before this find
    private static bool IsChestFindStackGrowing(BattleworldFoundKind kind, byte slot)
        => kind == BattleworldFoundKind.Item && WorldState.Inventory.GetSlot(slot) is { Stackable: true, Count: > 1 };

    private static bool IsChestFindSlotOccupied(BattleworldFoundKind kind, byte slot)
    {
        if (kind == BattleworldFoundKind.Item)
            return WorldState.Inventory.GetSlot(slot).IsOccupied;
        if (kind == BattleworldFoundKind.Skill)
        {
            var skill = WorldState.SkillBook.GetSlot(slot);
            return skill.IsOccupied;
        }
        var spell = WorldState.SpellBook.GetSlot(slot);
        return spell.IsOccupied;
    }

    private static Texture2D? GetChestFindIcon(BattleworldFoundKind kind, byte slot)
    {
        if (UiRenderer.Instance is not { } renderer)
            return null;
        if (kind == BattleworldFoundKind.Item)
        {
            var item = WorldState.Inventory.GetSlot(slot);
            return renderer.GetItemIcon(item.Sprite, item.Color);
        }
        if (kind == BattleworldFoundKind.Skill)
        {
            var skill = WorldState.SkillBook.GetSlot(slot);
            return renderer.GetSkillIcon(skill.Sprite);
        }
        var spell = WorldState.SpellBook.GetSlot(slot);
        return renderer.GetSpellIcon(spell.Sprite);
    }

    private void OnChestFindSkillSlotChanged(byte slot) => ChestFinds?.CancelIf(BattleworldFoundKind.Skill, slot);
    private void OnChestFindSpellSlotChanged(byte slot) => ChestFinds?.CancelIf(BattleworldFoundKind.Spell, slot);
    private void OnChestFindItemSlotChanged(byte slot) => ChestFinds?.CancelIfReplaced(BattleworldFoundKind.Item, slot);
    private void OnChestFindInventoryCleared() => ChestFinds?.CancelKind(BattleworldFoundKind.Item);
    private void OnChestFindSkillBookCleared() => ChestFinds?.CancelKind(BattleworldFoundKind.Skill);
    private void OnChestFindSpellBookCleared() => ChestFinds?.CancelKind(BattleworldFoundKind.Spell);
}
