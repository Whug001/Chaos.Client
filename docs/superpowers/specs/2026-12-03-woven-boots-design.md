# Woven boots: a look-only boots slot, woven by Gwendolyn

Date: 2026-12-03. Status: design approved in chat, spec awaiting owner review.

## Goal

Players can already change how a weapon looks (weapon skins, slot 19). They can also change how an armor or
helmet looks, by having Anwen in Asilon weave it (`AnwenWeavingScript`, `TransmogHelper`). The owner wants the
same for boots, made the way Anwen weaves:

- Gwendolyn, the Temuair armorsmith, destroys a real pair of boots for gold.
- She hands back a look-only copy.
- The copy goes in a new boots-skin slot and is drawn in place of the real boots.

## Owner decisions (2026-12-03)

- **How they're made:** the woven method that Anwen uses for armor and helmets.
- **Who weaves:** Gwendolyn at Armorsmith's Ascent (`gwendolyn`, Wilderness, map instance
  `wilderness_armorsmithing`), not Anwen.
- **Slot:** a new equipment slot, `FOOT2`, in the free spot under the left gauntlet (`LARM`). This puts it in
  the left-hand column with the other two look-only slots, `ARMOR2` and `WEAPON2`.
- **Accepted as presented in chat:**
  - price 2,000,000 gold
  - the original boots are destroyed
  - Gwendolyn refunds a pair you can no longer wear
  - woven boots show even with no real boots worn
  - Hide Boots hides both pairs
  - robes that hide boots hide woven boots too
  - no new art
  - no ready-made woven boots for sale
- **Out of scope:**
  - new boot art (the boot sprite is one byte, and 243-255 are already used)
  - a separate hide toggle for woven boots
  - selling woven boots in any shop
  - Anwen weaving boots

## 1. What players see

- **Weaving.** Gwendolyn's menu gains **Weave Boots**.
  - She explains the deal and lists the boots in the player's pack.
  - Once the player picks a pair and confirms, she takes 2,000,000 gold and the boots.
  - She gives back a woven copy. It has the source's name, display sprite, panel sprite and color, and no
    stats, enchant or level requirement.
  - It is account-bound, bankable and never breaks on death.
  - It keeps the source's gender, class and advanced-class limits, as woven armor does.
- **Refunds.** Her menu also gains **Woven Boots Refund**. She takes back woven boots the player can no longer
  wear, by gender or class, and pays back what was paid for them. Anwen's refund keeps handling armor and
  helmets only and never lists boots.
- **Excluded boots.** She refuses Arena Host Boots (`arenahost_boots`) and the four honorary-position boots granted and stripped by `HonoraryPositionScript` (`lorekeeper_boots`, `artist_boots`, `historian_boots`, `philosopher_boots`), so those uniforms stay exclusive. Shop-bought regalia boots (`bard_boots`, `minstrel_boots`) can be woven.
  Woven boots can't be woven again, because their type is not `Boots`.
- **Wearing them.** Woven boots equip into `FOOT2`. They are drawn in place of the real boots' sprite and
  color, and they show even when no real boots are worn. These hide them:
  - the wearer's **Hide Boots** option (it hides real and woven boots alike)
  - an armor or overcoat that already hides boots (`OverridesBootsSprite`)
  - a viewer's **Plain Looks** option, like the other look-only layers
  - being on an arena team, which already strips the overcoat and accessories

  An outfit (mount, flag) that sets boots still wins, as it does over real boots today.
- **Other rules.** Lock Gear never blocks equipping or removing woven boots. Inspecting another player shows
  their woven boots in that window's `FOOT2` socket.

## 2. Server (Chaos-Server)

### Slot and type

- `Chaos.DarkAges/Definitions/Enums.cs`: add `EquipmentSlot.OverBoots = 20` and `EquipmentType.OverBoots`,
  both appended last so existing numbers and saved values don't move.
- `Chaos.DarkAges/Extensions/EnumExtensions.cs`: map `EquipmentType.OverBoots` to `EquipmentSlot.OverBoots`.
- `Chaos/Collections/Equipment.cs`: the panel grows from 20 slots to 21, so slot 20 fits.
- `Chaos.DarkAges/Definitions/CONSTANTS.cs`: `CLIENT_VERSION` goes from 824 to 825.

### Rules that already list the other look-only types

- `Chaos/Definitions/GearLock.cs`: `OverBoots` joins the unlocked slots and types.
- `DefaultAislingScript.HandleItemBreaks`: `OverBoots` joins the types that never break (woven boots are
  account-bound anyway).
- `TriviaQuestionBank.SlotName`: `OverBoots` maps to `"Woven boots"`. The switch already has a default; this
  just names the type.
- Checked and needing no change:
  - `EquipEligibility`, because woven pieces carry their source's limits as overrides
  - `TownImportItems`, `DyeShopLooks` and `MarketSearchControl`, because woven boots are account-bound and
    never on sale

### Weaving

- **`TransmogHelper.CreateTransmog`** gains `EquipmentType.Boots => itemFactory.Create("appearanceBoots")`. No
  boots template is dyeable, so there is no dyeable variant. Everything else is unchanged:
  - name, sprites and color copied from the source
  - account-bound
  - gender and class overrides
  - enchant stripped
- **`WovenGenderRepair.SourceTypeOf`** returns `EquipmentType.Boots` for `appearanceBoots`. That makes
  `TransmogHelper.IsWoven` true, so the bank's own-lot rule covers woven boots with no further change.
- **Shared flow.** `AnwenWeavingScript` holds the whole weave/refund dialog flow. Move it into an abstract
  `WeavingScriptBase` (same namespace area as other dialog bases). Each subclass supplies:
  - the dialog-key prefix (`anwen` / `gwendolyn`)
  - the source types it weaves (`Armor`, `Helmet` / `Boots`)
  - any template keys it refuses (none / `arenahost_boots`)
  - the gold cost (2,000,000 for both)
  - its reply lines
- **`AnwenWeavingScript`** becomes a thin subclass. Its dialog keys, texts and behavior don't change. Its
  public statics stay, because tests call them:
  - `IsRefundable(source, item)` now also requires the woven piece's source type to be armor or helmet
  - `RefundFor(item)` is unchanged
- **New `GwendolynWeavingScript`**, script key `gwendolynWeaving`, is a subclass for boots. Its refund amount
  is `item.WovenGoldPaid`, which weaving always sets. The fallback is Anwen's shop price, as in `RefundFor`.

### Display (`AislingMapperProfile.MapDisplay`)

After `boots` is read:

```
var overBoots = plain || hasArenaTeam ? null : obj.Equipment[EquipmentSlot.OverBoots];
var shownBoots = overBoots ?? boots;
var bootsSprite = overridesBoots || Hidden(opts.HideBoots) ? 0 : shownBoots?.ItemSprite.DisplaySprite ?? 0;
var bootsColor  = bootsSprite != 0 ? shownBoots!.Color : DisplayColor.Default;
```

- Woven boots are not added to the `equipment` array used for `ShouldOverrideSprite`. Boots never override
  themselves, and the robe rule must still come from armor and overcoat only.
- The outfit block afterwards is unchanged, so outfits still win.
- `MapDisplay(unmounted: true)` (crane Plush snapshots) gets woven boots through the same code.

### Inspect packet (`OtherProfileConverter`)

After the weapon-skin tail (u16 sprite + u8 color), write a second optional tail of the same shape for
`EquipmentSlot.OverBoots`. Sprite 0 means none; otherwise it carries the panel sprite plus
`ITEM_SPRITE_OFFSET`, the same as the skin. The reader adds it only if `reader.Remaining >= 3` after the skin
tail, so a packet without it still reads. The server already copies every equipped slot into
`OtherProfileArgs.Equipment` (`obj.Equipment.ToDictionary(...)` in `AislingMapperProfile`), so slot 20 arrives
with no mapper change.

## 3. Client (Chaos.Client)

- `Definitions/Constants.cs`: add `("FOOT2", EquipmentSlot.OverBoots)` to `EquipmentSlotsByControlName`.
  Both the equipment tab and the inspect tab build their slots from this list.
- Client equipment state is a dictionary keyed by slot (`ViewModel/Equipment.cs`), so slot 20 needs no
  storage change.
- **No eye dot.** `SelfProfileEquipmentTab.HideableSlots` is unchanged, so `FOOT2` gets no hide dot (as
  `WEAPON2` has none). The Boots dot (Hide Boots) hides both pairs.
- Clicking `FOOT2` unequips like any other slot.
- No rendering change: the client draws the boots sprite and color the server sends.
- Bump the Chaos-Server submodule pin to the server commit carrying `CLIENT_VERSION` 825.

## 4. Art: the FOOT2 socket (Unora `Tools/`)

Extend `Tools/WeaponSkinSlot/build.py`, or add a sibling `Tools/WovenBootsSlot/` that imports its helpers,
to add a `FOOT2` control and socket to both layouts in `setoa.dat`:

| Layout | `FOOT2` rect | Socket target (top-left) | Socket source |
|---|---|---|---|
| `_nui_eq` (own) | `32 199 64 231` | (28, 195) | `ARMOR2` block at (28, 78) |
| `_nui_eqa` (inspect) | `32 216 64 248` | (28, 212) | `ARMOR2` block at (28, 95) |

- **Deriving positions.** As with `WEAPON2`, derive the numbers from each layout's own text:
  - the rect is the `LARM` rect moved 39 px down (the left column's row step: 82, 121, 160, 199)
  - the socket is the 40x40 `ARMOR2` block (top-left minus 4, 4), copied to `FOOT2`'s top-left minus (4, 4)
- **Control.** `<TYPE> 7` with `"_nui_eqi.spf" 6` as its empty icon, inserted after `FOOT`. Running the tool
  twice must not add it twice.
- **Checked clear.** The new socket (y 195-235 in `_nui_eq`) stays above the STR/INT labels and clear of the
  `LEG` socket (x from 81).
- **Which setoa.dat to build from.** Per the Desktop-batch rule, build from the pending batch
  `~/Desktop/TCG playmats batch 2026-11-30/setoa.dat` and write the result back into that batch. On
  2026-12-03 its sha256 matched the launcher Game folder's `setoa.dat`, so either base gives the same bytes.
  Confirm with the owner whether that batch has shipped before choosing which folder the result goes in.
- **Outputs.** `manifest.txt` and 2x previews of both layouts, to check by eye.
- **Tests.** Pytest in the tool folder, mirroring `test_build.py`:
  - rect and socket positions
  - running twice adds nothing
  - the `_nui_eq` output is unchanged apart from the new control and socket

## 5. Content (Unora `Data/`)

- `Templates/Items/appearanceBoots.json`: a copy of `appearanceArmor.json` with `"category": "OverBoots"` and
  `"equipmentType": "OverBoots"`, following the `Overcoat`/`OverHelm` categories of the other blanks.
- Gwendolyn's dialogs go in `Templates/Dialogs/Temauir/Wilderness/wilderness_armorsmithing/gwendolyn/`,
  copying Anwen's set:
  - `gwendolyn_weaving`
  - `gwendolyn_weaving_choose`
  - `gwendolyn_weaving_confirmation`
  - `gwendolyn_weaving_accepted`
  - `gwendolyn_weaving_declined`
  - `gwendolyn_refund_choose`
  - `gwendolyn_refund_confirmation`
  - `gwendolyn_refund_accepted`
  - `gwendolyn_refund_declined`

  All are in her voice (a working armorsmith, not Anwen's swindler). They must keep to the dialog limits:
  90 characters a line, 360 in all, options 35 at most, no em dashes.
- **Menu options.** Gwendolyn's menu gains **Weave Boots** and **Woven Boots Refund**. `gwendolyn_initial.json`
  is not edited (repo rule: never edit `*_initial`). Instead, the `gwendolyn_initial` case of
  `AcceptHobbyOrCraftScript`, which already builds her menu at runtime, adds the two options after Buy and Sell
  and before its craft options. That code lives in Chaos-Server.

## 6. Testing

- **Server (TUnit, `Tests/Chaos.Tests`):**
  - display rule:
    - woven over real boots
    - woven with no real boots
    - Hide Boots hides both
    - a robe hides both
    - Plain Looks and arena team drop woven boots but keep real ones
    - an outfit wins
  - `CreateTransmog` for boots: template, name, sprites, color, overrides, account-bound
  - `SourceTypeOf` / `IsWoven` for `appearanceBoots`
  - refunds:
    - Gwendolyn refunds only woven boots
    - `AnwenWeavingScript.IsRefundable` is false for woven boots
    - the existing `WovenClassRepairTests` still pass
  - `GearLock` lets `OverBoots` through
  - `EquipmentType.OverBoots` maps to slot 20, and the 21-slot panel accepts it
  - `OtherProfileConverter` round-trips the second tail, and still reads a packet without it
- **Client (TUnit):** `EquipmentSlotControlTests` covers `FOOT2` → `OverBoots`.
- **Art:** pytest for the socket tool, then compare the previews by eye.
- **Playtest** on a local server and client (see the local-playtest setup), with the new `setoa.dat` linked
  in:
  - weave a pair at Gwendolyn
  - equip it with and without real boots
  - check Hide Boots, a robe and an inspect window
  - refund after a gender swap

## 7. Build and rollout

- **Branches.** `feature/woven-boots` in three worktrees under `~/Documents/GitHub/worktrees/`:
  - `woven-boots-client`
  - its `Chaos-Server` submodule as a worktree of the submodule
  - `woven-boots-unora`
- **Who codes.** Codex writes the code from the plan (`codex exec ... -c model_reasoning_effort="medium"`,
  with `< /dev/null` when run in the background).
- **Merge order.** Server first, without squashing, because the client pins its commit. Then the client, then
  Unora.
- **Rollout** is the same as for weapon skins:
  1. the launcher patch (client with `CLIENT_VERSION` 825, plus the batch `setoa.dat`)
  2. then the server
  3. then the Unora content (`appearanceBoots.json`, Gwendolyn's dialogs)

  A server running 825 refuses older clients, so the client patch must be out first.
