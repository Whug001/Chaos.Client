# Woven Boots Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a look-only boots slot (`FOOT2`, equipment slot 20). Gwendolyn fills it by weaving a real pair of
boots into an account-bound copy, the way Anwen weaves armor and helmets.

**Architecture:**
- **Server (Chaos-Server):** gains `EquipmentSlot.OverBoots`/`EquipmentType.OverBoots`, a boots blank in
  `TransmogHelper`, and a display rule that draws woven boots in place of real ones. The inspect packet gets a
  second optional tail. Anwen's dialog flow moves into a shared `WeavingScriptBase` that Gwendolyn's boots-only
  script also uses.
- **Client (Chaos.Client):** maps the new `FOOT2` prefab control.
- **Unora:** packs the `FOOT2` control and socket into `setoa.dat`, and adds the `appearanceBoots` template and
  Gwendolyn's dialogs.

**Tech Stack:** C# / .NET 10, TUnit + FluentAssertions + Moq; Python 3 + Pillow + pytest for the art tool;
JSON content.

**Spec:** `docs/superpowers/specs/2026-12-03-woven-boots-design.md`. Read it first; this plan argues from it.

## Global Constraints

- **Slot and type numbers:** `EquipmentSlot.OverBoots = 20`, appended after `WeaponSkin = 19`.
  `EquipmentType.OverBoots` is appended after `WeaponSkin`. No existing enum value moves.
- **Panel size:** the server equipment panel holds 21 slots (0-20).
- **`CLIENT_VERSION`:** 825, i.e. origin/master's value + 1 at merge time. If another branch has taken 825 by
  then, use the next free number.
- **Weaving cost:** `WeavingScriptBase.GOLD_COST = 2_000_000` for both NPCs.
- **Woven boots blank:** template key `appearanceBoots`.
- **Script keys:** `gwendolynWeaving` (class `GwendolynWeavingScript`); `anwenWeaving` is unchanged.
- **Refused by Gwendolyn:** template key `arenahost_boots`, compared case-insensitively.
- **Dialog limits:** options 35 characters max; dialog text 90 characters a line and 360 in all; no `—` in
  JSON (use `-`).
- **`*_initial` dialog JSON files are never edited.** Gwendolyn's menu options are added in code.
- **Server rule:** edit Chaos-Server only through the client's `Chaos-Server` submodule path (here, the server
  worktree inside the client worktree), never a standalone clone.
- **Builds in the sandbox:** if `dotnet build` prints "Build FAILED" with 0 errors, rerun it with `-m:1`.

## Review Focus

1. **Both look-only slots worn at once.** A player wearing a weapon skin (slot 19) and woven boots (slot 20)
   keeps both through save and reload, and both draw. Pinned in Task 1 (`PanelHoldsWovenBootsBesideAWeaponSkin`)
   and Task 3 (`Display_WovenBoots_LeaveTheWeaponSkinAlone`).
2. **Opening Weave Boots with no boots in the pack.** The player gets Gwendolyn's "no boots" line, not an empty
   item list. Pinned in Task 9's playtest checklist, because `MockDialog` can't follow `Reply`.
3. **Inspecting a player with woven boots but no weapon skin.** The boots still show, because the skin tail is
   written as zeros ahead of the boots tail. Pinned in Task 4 (`RoundTrips_WovenBootsWithoutWeaponSkin`).
4. **A gendered source pair** (M/F Snow Shoes, Macabre Shoes, Pumpkin Slippers). The woven copy keeps the
   gender, so it doesn't fit the other gender and Gwendolyn refunds it after a gender swap. Pinned in Task 2
   (`WovenBootsKeepTheSourceLook`) and Task 5 (`GwendolynRefundsWovenBootsThatNoLongerFit`).
5. **Robe plus woven boots.** A robe or gown that hides boots hides the woven pair too. Players will try this to
   "fix" a robe. Pinned in Task 3 (`Display_ArmorThatHidesBoots_HidesWovenBoots`).

---

## Setup (run once, before Task 1)

The client worktree already exists: `~/Documents/GitHub/worktrees/woven-boots-client`, on branch
`feature/woven-boots`, which holds the spec and this plan. Its `Chaos-Server` folder is an uninitialised
submodule directory.

- [ ] Make the server worktree inside it, from the submodule (based on origin/master, not the client's pin):

```bash
cd ~/Documents/GitHub/worktrees/woven-boots-client
rmdir Chaos-Server
git -C ~/Documents/GitHub/Chaos.Client/Chaos-Server fetch -q origin
git -C ~/Documents/GitHub/Chaos.Client/Chaos-Server worktree add \
    ~/Documents/GitHub/worktrees/woven-boots-client/Chaos-Server -b feature/woven-boots origin/master
```

- [ ] Make the Unora worktree:

```bash
git -C ~/Documents/GitHub/Unora fetch -q origin
git -C ~/Documents/GitHub/Unora -c core.longpaths=true worktree add \
    ~/Documents/GitHub/worktrees/woven-boots-unora -b feature/woven-boots origin/main
```

- [ ] Make pytest available, since the sandbox has no network: `sudo pacman -S --needed python-pytest`. Then
  check: `python -m pytest --version` prints a version.
- [ ] Check both builds pass before any change:

```bash
cd ~/Documents/GitHub/worktrees/woven-boots-client/Chaos-Server && dotnet build Chaos.slnx
cd ~/Documents/GitHub/worktrees/woven-boots-client && dotnet build Chaos.Client.slnx
```

Server paths below are relative to `woven-boots-client/Chaos-Server`, client paths to `woven-boots-client`,
and Unora paths to `woven-boots-unora`.

Server test command (one class at a time):

```bash
dotnet run --project Tests/Chaos.Tests/Chaos.Tests.csproj -- --treenode-filter "/*/*/<ClassName>/*"
```

---

### Task 1: Slot 20, type OverBoots and the rules that list look-only types (server)

**Files:**
- Modify:
  - `Chaos.DarkAges/Definitions/Enums.cs` (`EquipmentSlot`, `EquipmentType`)
  - `Chaos.DarkAges/Extensions/EnumExtensions.cs` (`ToEquipmentSlots`)
  - `Chaos.DarkAges/Definitions/CONSTANTS.cs:23`
  - `Chaos/Collections/Equipment.cs:22`
  - `Chaos/Definitions/GearLock.cs`
  - `Chaos/Scripting/AislingScripts/DefaultAislingScript.cs:4556-4562` (`HandleItemBreaks`)
  - `Chaos/Services/Trivia/TriviaQuestionBank.cs` (`SlotName`)
- Create: `Tests/Chaos.Tests/WovenBoots/WovenBootsSlotTests.cs`

**Interfaces:**
- Produces:
  - `EquipmentSlot.OverBoots` (= 20) and `EquipmentType.OverBoots`
  - `EquipmentType.OverBoots.ToEquipmentSlots()` yields `EquipmentSlot.OverBoots`
  - `GearLock.IsLocked(EquipmentSlot.OverBoots)` and `GearLock.IsLocked(EquipmentType.OverBoots)` are false

- [ ] **Step 1: Write the failing tests** in `WovenBootsSlotTests` (namespace `Chaos.Tests.WovenBoots`):

```csharp
[Test]
public void OverBootsIsSlot20AndItsTypeFillsIt()
{
    ((byte)EquipmentSlot.OverBoots).Should().Be(20);
    EquipmentType.OverBoots.ToEquipmentSlots().Should().Equal(EquipmentSlot.OverBoots);
}

[Test]
public void PanelHoldsWovenBootsBesideAWeaponSkin()
{
    var skin = MockItem.Create("Skin");
    var boots = MockItem.Create("Woven Boots");
    var aisling = MockAisling.Create();

    aisling.Equipment.TryEquip(EquipmentType.WeaponSkin, skin, out _).Should().BeTrue();
    aisling.Equipment.TryEquip(EquipmentType.OverBoots, boots, out _).Should().BeTrue();
    aisling.Equipment[EquipmentSlot.WeaponSkin].Should().BeSameAs(skin);
    aisling.Equipment[EquipmentSlot.OverBoots].Should().BeSameAs(boots);
}

[Test]
public void LockGearLeavesWovenBootsFree()
{
    GearLock.IsLocked(EquipmentSlot.OverBoots).Should().BeFalse();
    GearLock.IsLocked(EquipmentType.OverBoots).Should().BeFalse();
    GearLock.IsLocked(EquipmentSlot.Boots).Should().BeTrue();
}
```

- [ ] **Step 2: Run them; expect a compile failure** (`OverBoots` not defined).
- [ ] **Step 3: Implement.**
  - Append `OverBoots = 20` to `EquipmentSlot` and `OverBoots` to `EquipmentType`.
  - Add `case EquipmentType.OverBoots: yield return EquipmentSlot.OverBoots; yield break;`.
  - Change the `Equipment` panel length from 20 to 21.
  - Add `OverBoots` to both `GearLock` sets, and update its doc comment ("...the weapon skin and woven boots
    stay free...").
  - Add `or EquipmentType.OverBoots` to the never-break list in `HandleItemBreaks`.
  - Add `EquipmentType.OverBoots => "Woven Boots"` to `SlotName`.
  - Set `CLIENT_VERSION = 825`.
- [ ] **Step 4: Run `WovenBootsSlotTests`; expect PASS.** Then run the whole `Chaos.Tests` and
  `Chaos.Networking.Tests` projects. Expect no new failures compared with the baseline taken in Setup, because
  a test that pinned the panel length or the enum count would show up here.
- [ ] **Step 5: Commit** (server worktree): `feat(woven-boots): equipment slot 20 and type OverBoots`.

### Task 2: Weaving boots onto the boots blank (server)

**Files:**
- Modify:
  - `Chaos/Utilities/TransmogHelper.cs` (`CreateTransmog`)
  - `Chaos/Utilities/WovenGenderRepair.cs` (`SourceTypeOf`)
- Test: `Tests/Chaos.Tests/TransmogHelperTests.cs`

**Interfaces:**
- Consumes: `EquipmentType.OverBoots` (Task 1).
- Produces:
  - `TransmogHelper.CreateTransmog(bootsItem, factory)` builds from template `appearanceBoots`
  - `WovenGenderRepair.SourceTypeOf(item)` returns `EquipmentType.Boots` for `appearanceBoots`, so
    `TransmogHelper.IsWoven` is true

- [ ] **Step 1: Write the failing tests** in `TransmogHelperTests`, using its existing `Weave(type, dyeable)`
  and `MockBlank(key)` helpers:

```csharp
[Test]
public void BootsAreWovenOntoTheBootsBlank()
    => Weave(EquipmentType.Boots, false).Template.TemplateKey.Should().Be("appearanceBoots");

[Test]
public void WovenBootsCountAsWoven()
{
    WovenGenderRepair.SourceTypeOf(MockBlank("appearanceBoots")).Should().Be(EquipmentType.Boots);
    TransmogHelper.IsWoven(Weave(EquipmentType.Boots, false)).Should().BeTrue();
}

[Test]
public void WovenBootsKeepTheSourceLook()
{
    // source: "Snow Shoes", EquipmentType.Boots, Gender.Male, ItemSprite(4097, 16), item.Color = DisplayColor.Green
    var woven = /* CreateTransmog(source, factory) with the class's factory mock */;

    woven.ItemSprite.PanelSprite.Should().Be(4097);
    woven.ItemSprite.DisplaySprite.Should().Be(16);
    woven.Color.Should().Be(DisplayColor.Green);
    woven.GenderOverride.Should().Be(Gender.Male);
    woven.AccountBound.Should().BeTrue();
    woven.DisplayName.Should().Be("Snow Shoes");
}
```

- [ ] **Step 2: Run `TransmogHelperTests`; expect the three new tests to FAIL**, with `CreateTransmog` throwing
  `ArgumentOutOfRangeException` and `SourceTypeOf` returning null.
- [ ] **Step 3: Implement.**
  - Add the arm `EquipmentType.Boots => itemFactory.Create("appearanceBoots")`. No dyeable variant, because no
    boots template is dyeable.
  - Make `SourceTypeOf` return `EquipmentType.Boots` for key `appearanceBoots` (`EqualsI`).
  - Update the doc comments that say "armor or helmet".
- [ ] **Step 4: Run `TransmogHelperTests` and `WovenClassRepairTests`; expect PASS.**
- [ ] **Step 5: Commit:** `feat(woven-boots): weave boots onto the appearanceBoots blank`.

### Task 3: Drawing woven boots (server)

**Files:**
- Modify: `Chaos/Services/MapperProfiles/AislingMapperProfile.cs` (`MapDisplay`, around lines 254-293)
- Test: `Tests/Chaos.Tests/AislingMapperProfileTests.cs`

**Interfaces:**
- Consumes: `EquipmentSlot.OverBoots`, `EquipmentType.OverBoots` (Task 1).
- Produces: `DisplayAislingArgs.BootsSprite`/`BootsColor` taken from the woven boots when they show.

- [ ] **Step 1: Write the failing tests.**
  - Use the class's `CreateGarment`, `CreateGearedAisling` (real boots are sprite 70) and `Map` helpers.
  - The woven pair is `var woven = CreateGarment("Woven", 90);` with `woven.Color = DisplayColor.Red`, equipped
    with `TryEquip(EquipmentType.OverBoots, woven, out _)`.
  - Use `Chaos.Tests.Arena.ArenaTestMaps.CreateArenaMap()` for the arena case.

| Test | Setup | Assert |
|---|---|---|
| `Display_WovenBoots_ReplaceRealBoots` | geared + woven | `BootsSprite` 90, `BootsColor` Red |
| `Display_WovenBoots_ShowWithNoRealBoots` | `MockAisling.Create` + woven only | `BootsSprite` 90 |
| `Display_HideBoots_HidesWovenBootsToo` | geared + woven, `Options.HideBoots = true` | `BootsSprite` 0, `BootsColor` Default |
| `Display_ArmorThatHidesBoots_HidesWovenBoots` | geared + woven; armor garment template `OverridesBootsSprite = true` | `BootsSprite` 0 |
| `Display_PlainLook_DropsWovenBootsKeepsRealBoots` | `AislingMapperProfile.MapDisplay(geared + woven, true)` | `BootsSprite` 70 |
| `Display_ArenaTeam_DropsWovenBootsKeepsRealBoots` | geared + woven on `CreateArenaMap()`, `Trackers.Enums.Set(ArenaTeam.Blue)` | `BootsSprite` 70 |
| `Display_Outfit_BeatsWovenBoots` | geared + woven, `Outfit = new Outfit { BootsSprite = 55 }` | `BootsSprite` 55 |
| `Display_WovenBoots_LeaveTheWeaponSkinAlone` | geared + woven + a `WeaponSkin` garment sprite 510 | `WeaponSprite` 510, `BootsSprite` 90 |

  For the last row, the geared weapon has category "" and the skin category `Any`. Copy how the existing
  weapon-skin display tests (around line 720) build their pair.
- [ ] **Step 2: Run `AislingMapperProfileTests`; expect the woven-boots rows to FAIL** (`BootsSprite` 70 or 0).
- [ ] **Step 3: Implement** the rule exactly as the spec's "Display" block gives it.
  - `overBoots` is null when `plain || hasArenaTeam`.
  - `shownBoots = overBoots ?? boots`.
  - The existing `overridesBoots || Hidden(opts.HideBoots)` gate zeroes both pairs.
  - Do not add woven boots to the `equipment` array passed to `ShouldOverrideSprite`.
  - Extend the `MapDisplay` doc comment: Plain Looks also leaves off woven boots.
- [ ] **Step 4: Run `AislingMapperProfileTests` and `Tests/Chaos.Tests/Arcade/HeldPlush*Tests`; expect PASS.**
- [ ] **Step 5: Commit:** `feat(woven-boots): draw woven boots in place of real boots`.

### Task 4: Woven boots in the inspect packet (server networking)

**Files:**
- Modify: `Chaos.Networking/Converters/Server/OtherProfileConverter.cs` (`Deserialize` lines ~96-113,
  `Serialize` lines ~167-178)
- Test: `Tests/Chaos.Networking.Tests/Converters/Server/OtherProfileConverterTests.cs`

**Interfaces:**
- Consumes: `EquipmentSlot.OverBoots` (Task 1).
- Produces: wire format. After the existing weapon-skin tail (u16 sprite + `ITEM_SPRITE_OFFSET`, u8 color), a
  woven-boots tail of the same shape. The serializer always writes it, as 0/0 when absent. The deserializer
  reads it only inside the skin-tail branch, and only when `reader.Remaining >= 3`.

- [ ] **Step 1: Write the failing tests.**
  - Extend the class's `CreateArgs(withPortrait, withSkin)` to `CreateArgs(withPortrait, withSkin,
    withWovenBoots = false)`. The woven boots are `Equipment[EquipmentSlot.OverBoots] = new ItemInfo { Sprite =
    4097, Color = DisplayColor.Green }`.
  - Tests:
    - `RoundTrips_WovenBoots(bool withPortrait)`, with skin and boots: both come back with their sprite and color
    - `RoundTrips_WovenBootsWithoutWeaponSkin(bool withPortrait)`: there is no `WeaponSkin` key, and `OverBoots`
      comes back as 4097/Green
    - `Deserialize_SkinOnlyBuffers_HaveNoWovenBoots`: serialize with skin, cut the last 3 bytes, and deserialize
      - the skin is present
      - `TryGetValue(EquipmentSlot.OverBoots, ...)` is false
  - The existing `Deserialize_OldFormatBuffers_HaveNoSkin` must keep passing.
- [ ] **Step 2: Run** `dotnet run --project Tests/Chaos.Networking.Tests/Chaos.Networking.Tests.csproj --
  --treenode-filter "/*/*/OtherProfileConverterTests/*"`. **Expect the new tests to FAIL.**
- [ ] **Step 3: Implement** the second tail in both methods, mirroring the skin code. Keep sprite-0 → absent,
  and add or subtract the offset.
- [ ] **Step 4: Run the same filter; expect PASS.**
- [ ] **Step 5: Commit:** `feat(woven-boots): inspect packet carries woven boots`.

### Task 5: Shared weaving flow, Gwendolyn's boots weaving and her menu (server)

**Files:**
- Create:
  - `Chaos/Scripting/DialogScripts/Abstractions/WeavingScriptBase.cs`
  - `Chaos/Scripting/DialogScripts/Temuair/Wilderness/GwendolynWeavingScript.cs`
  - `Tests/Chaos.Tests/WovenBoots/GwendolynWeavingTests.cs`
- Modify:
  - `Chaos/Scripting/DialogScripts/Medenia/Asilon/AnwenWeavingScript.cs` (becomes a thin subclass)
  - `Chaos/Scripting/DialogScripts/Temuair/Professions/AcceptHobbyorCraftScript.cs` (`gwendolyn_initial`
    case)
- Test: `Tests/Chaos.Tests/WovenClassRepairTests.cs` (existing; must stay green)

**Interfaces:**
- Consumes: `CreateTransmog`/`SourceTypeOf` for boots (Task 2).
- Produces:
  - `abstract class WeavingScriptBase : DialogScriptBase`, constructor `(Dialog subject, IItemFactory
    itemFactory, ICloningService<Item> itemCloner, ILogger logger)`
  - `public const int GOLD_COST = 2_000_000;`
  - `protected abstract string KeyPrefix { get; }`: `"anwen"` / `"gwendolyn"`. `OnDisplaying` dispatches on
    `{KeyPrefix}_weaving`, `_weaving_choose`, `_weaving_confirmation`, `_weaving_accepted`, `_refund_choose`,
    `_refund_confirmation` and `_refund_accepted`, exactly as Anwen's switch does today.
  - `protected abstract IReadOnlySet<EquipmentType> SourceTypes { get; }`
  - `protected virtual IReadOnlySet<string> RefusedTemplateKeys`, empty by default
  - `protected abstract string PurseTooLightLine { get; }` and `protected abstract string NothingToRefundLine {
    get; }`
  - `protected virtual string? NothingToWeaveLine => null`. When it is non-null and the weave list is empty,
    reply with it to `"top"`.
  - `public static bool CanWeave(Item item, IReadOnlySet<EquipmentType> sourceTypes, IReadOnlySet<string>
    refusedTemplateKeys)`: the template's type is in the set and its key is not refused (case-insensitive).
    The `_choose` list also requires `item.Script.Is<EquipmentScript>()`; that check stays out of `CanWeave`
    so `CanWeave` can be tested.
  - `public static bool IsRefundable(Aisling source, Item item, IReadOnlySet<EquipmentType> sourceTypes)`:
    `SourceTypeOf(item)` is in the set, and the gender doesn't fit or `!WovenClassRepair.ClassAllows`.
  - `public static int RefundFor(Item item) => item.WovenGoldPaid ?? AnwenBuyShopScript.BUY_COST;`
  - Still public and unchanged in meaning for its callers: `AnwenWeavingScript.IsRefundable(Aisling, Item)`
    (types Armor and Helmet) and `AnwenWeavingScript.RefundFor(Item)`.
  - `public static bool GwendolynWeavingScript.CanWeave(Item item)` (types {Boots}, refused
    {`arenahost_boots`}) and `public static bool GwendolynWeavingScript.IsRefundable(Aisling source, Item
    item)`.

- [ ] **Step 1: Write the failing tests** in `GwendolynWeavingTests`. Build woven items the way
  `WovenClassRepairTests.Woven(...)` does, with key `appearanceBoots` and type `OverBoots`.

```csharp
[Test] public void GwendolynWeavesBoots()
    => GwendolynWeavingScript.CanWeave(Source("Boots", EquipmentType.Boots, "boots")).Should().BeTrue();
[Test] public void GwendolynRefusesArenaHostBoots()
    => GwendolynWeavingScript.CanWeave(Source("Arena Host Boots", EquipmentType.Boots, "arenahost_boots")).Should().BeFalse();
[Test] public void GwendolynWeavesNothingButBoots()
    => GwendolynWeavingScript.CanWeave(Source("Leather Tunic", EquipmentType.Armor, "leathertunic")).Should().BeFalse();

[Test]
public void GwendolynRefundsWovenBootsThatNoLongerFit()
{
    // male aisling; woven boots GenderOverride Female -> true; GenderOverride Male -> false
}

[Test]
public void GwendolynNeverRefundsWovenArmor()
    // a woven appearanceArmor with GenderOverride Female, male aisling -> GwendolynWeavingScript.IsRefundable false
    => ...;

[Test]
public void AnwenNeverRefundsWovenBoots()
    // woven boots that don't fit -> AnwenWeavingScript.IsRefundable false
    => ...;

[Test]
public void GwendolynsMenuOffersWeavingBeforeHerCraftOptions()
{
    var dialog = MockDialog.Create("gwendolyn_initial");
    dialog.Options.Add(new DialogOption { DialogKey = "generic_buyShop_initial", OptionText = "Buy" });
    dialog.Options.Add(new DialogOption { DialogKey = "generic_sellShop_initial", OptionText = "Sell" });

    new AcceptHobbyorCraftScript(dialog, new Mock<IItemFactory>().Object).OnDisplaying(MockAisling.Create());

    dialog.Options.Select(o => (o.OptionText, o.DialogKey)).Should().StartWith(
        [("Buy", "generic_buyShop_initial"), ("Sell", "generic_sellShop_initial"),
         ("Weave Boots", "gwendolyn_weaving"), ("Woven Boots Refund", "gwendolyn_refund_choose")]);
}
```

  `Source(name, type, templateKey)` is a local helper: `MockItem.Create(name, templateSetup: t => t with {
  EquipmentType = type, TemplateKey = templateKey })`.
- [ ] **Step 2: Run `GwendolynWeavingTests`; expect a compile failure** (no `GwendolynWeavingScript`).
- [ ] **Step 3: Implement `WeavingScriptBase`** by moving `AnwenWeavingScript`'s body into it.
  - The type filters in `_choose`, `_confirmation` and `_accepted` become `CanWeave(item, SourceTypes,
    RefusedTemplateKeys)`.
  - The refund paths use `IsRefundable(source, item, SourceTypes)`.
  - `"Thy purse is too light..."` becomes `PurseTooLightLine` in all three places it appears.
  - `"Nothing I wove in your pack..."` becomes `NothingToRefundLine`.
  - The purse-too-full refund line stays in the base unchanged.
  - Logging is unchanged, using `ILogger`.
- [ ] **Step 4: Reduce `AnwenWeavingScript` to a subclass.**
  - `KeyPrefix "anwen"`, `SourceTypes {Armor, Helmet}`.
  - Its two current lines, verbatim:
    - `PurseTooLightLine`: `$"Thy purse is too light. The weaving asks {GOLD_COST:N0} gold."`
    - `NothingToRefundLine`: `"Nothing I wove in your pack is wrong for you. Bring me a woven piece you can no
      longer wear."`
  - `NothingToWeaveLine` stays null.
  - Keep the `public static IsRefundable(Aisling, Item)` and `RefundFor(Item)` wrappers.
  - Keep the class doc comments.
- [ ] **Step 5: Add `GwendolynWeavingScript`** (namespace `Chaos.Scripting.DialogScripts.Temuair.Wilderness`,
  same constructor parameters as Anwen's, logger `ILogger<GwendolynWeavingScript>`):
  - `KeyPrefix "gwendolyn"`, `SourceTypes {Boots}`, `RefusedTemplateKeys {"arenahost_boots"}`
    (`StringComparer.OrdinalIgnoreCase`)
  - `PurseTooLightLine`: `$"That's {GOLD_COST:N0} gold for a weave, and your purse is short."`
  - `NothingToRefundLine`: `"Every pair I wove for you still fits. Bring me one you can no longer wear."`
  - `NothingToWeaveLine`: `"You have no boots in your pack for me to copy."`
- [ ] **Step 6: In `AcceptHobbyorCraftScript`, `case "gwendolyn_initial"`,** before the craft options, add
  `Weave Boots` → `gwendolyn_weaving` and `Woven Boots Refund` → `gwendolyn_refund_choose`. Use the
  `if (!Subject.HasOption(...)) Subject.Options.Add(...)` pattern the case already uses.
- [ ] **Step 7: Run `GwendolynWeavingTests` and `WovenClassRepairTests`; expect PASS.** Then build `Chaos.slnx`.
- [ ] **Step 8: Commit:** `feat(woven-boots): Gwendolyn weaves boots; weaving flow shared with Anwen`.

### Task 6: FOOT2 in the client

**Files:**
- Modify:
  - `Chaos.Client/Definitions/Constants.cs` (`EquipmentSlotsByControlName`)
  - the `Chaos-Server` submodule pointer
- Test: `Tests/Chaos.Client.Tests/EquipmentSlotControlTests.cs`

**Interfaces:**
- Consumes: `EquipmentSlot.OverBoots` and `CLIENT_VERSION` 825 (Task 1), and the server branch head after
  Task 5.

- [ ] **Step 1: Write the failing test** `FOOT2MapsToTheWovenBootsSlot`:
  `Constants.EquipmentSlotsByControlName.Should().Contain(("FOOT2", EquipmentSlot.OverBoots));`
- [ ] **Step 2: Run it; expect FAIL:**
  `dotnet build Chaos.Client.slnx && dotnet run --project Tests/Chaos.Client.Tests/Chaos.Client.Tests.csproj
  --no-build -- --treenode-filter "/*/*/EquipmentSlotControlTests/*"`
- [ ] **Step 3: Implement.** Append `("FOOT2", EquipmentSlot.OverBoots)` after the `WEAPON2` row.
  `SelfProfileEquipmentTab.HideableSlots` stays unchanged, so FOOT2 gets no eye dot.
- [ ] **Step 4: Run the same command; expect PASS.** Then run the whole client test project. Expect the same
  failures as main and no new ones (5 known Linux failures on main).
- [ ] **Step 5: Commit** in the client worktree. This also stages the submodule pointer, which is the server
  worktree's HEAD: `feat(woven-boots): FOOT2 slot control (CLIENT_VERSION 825)`.

### Task 7: The FOOT2 socket in setoa.dat (Unora tool + batch)

**Files:**
- Create:
  - `Tools/WovenBootsSlot/woven_boots_slot.py`
  - `Tools/WovenBootsSlot/test_woven_boots_slot.py`
  - `Tools/WovenBootsSlot/README.md`

**Interfaces:**
- Consumes: from `Tools/WeaponSkinSlot/build.py`, loaded with `importlib.util.spec_from_file_location(
  "weaponskin_build", ...)`, because a plain `import build` would clash: `rect_of(text, name)`,
  `draw_socket(spf_bytes, src, dst)`, `check(arc_bytes, expected)` and `write_preview(spf_bytes, path,
  scale=2)`. Also `acclib.daformats.DatArchive, Spf` from `Tools/Accessories`.
- Produces, in `woven_boots_slot.py`:
  - `ROW_STEP = 39`
  - `foot2_rect(text) -> tuple[int, int, int, int]`: the `LARM` rect moved down `ROW_STEP`
  - `socket_positions(text) -> tuple[tuple[int, int], tuple[int, int]]`: (`ARMOR2` top-left − (4, 4),
    `FOOT2` top-left − (4, 4))
  - `add_control(text) -> str`: inserts a `FOOT2` control (`<TYPE> 7`, `<IMAGE>` `"_nui_eqi.spf" 6`, same
    shape as `WEAPON2`) right after the `FOOT` control, keeps the text's newline style, and is idempotent
  - `files(arc) -> dict[str, bytes]` for `_nui_eq` and `_nui_eqa` (`.txt` and `.spf`)
  - `main()`
    - `--data-dir`, default `~/.local/share/chaos-launcher/Game`
    - `--out`, default `~/Desktop/Woven boots slot batch <YYYY-MM-DD>`
    - writes `setoa.dat`, `manifest.txt`, `eq_preview.png` and `eqa_preview.png`
    - never writes into the data dir

- [ ] **Step 1: Write the failing tests.**
  - The tests read `setoa.dat` from `os.environ.get("UNORA_DATA_DIR", ~/.local/share/chaos-launcher/Game)`.
  - Reuse `blocks()` and the remove-one-control helper from `WeaponSkinSlot/test_build.py`, adapted to
    `FOOT2`.
  - Tests:
    - `test_eq_gains_foot2_after_foot`: `"<RECT> 32 199 64 231"`; the index of `"FOOT2"` is greater than the
      index of `'"FOOT"'`; the `"_nui_eqi.spf" 6` icon
    - `test_eqa_gains_foot2_after_foot`: `"<RECT> 32 216 64 248"`
    - `test_add_control_is_idempotent`, for both layouts
    - `test_eq_socket_is_copied_from_the_overcoat_socket`: `blocks(out, 28, 195) == blocks(src, 28, 78)`
    - `test_eqa_socket_is_copied_from_the_overcoat_socket`: `blocks(out, 28, 212) == blocks(src, 28, 95)`
    - `test_only_the_socket_block_changes`: eq changes only inside x 28-67, y 195-234; eqa only inside x 28-67,
      y 212-251
    - `test_text_changes_only_by_the_foot2_block`: removing the `FOOT2` block from the output gives back the
      input
- [ ] **Step 2: Run** `python -m pytest Tools/WovenBootsSlot -q`. **Expect FAIL** (module missing).
- [ ] **Step 3: Implement `woven_boots_slot.py`,** and a README in the shape of `Tools/WeaponSkinSlot/README.md`
  (what it adds, the positions, how to build, and that `setoa.dat` ships with the `CLIENT_VERSION` 825 client).
- [ ] **Step 4: Run** `python -m pytest Tools/WovenBootsSlot -q` and `python -m pytest Tools/WeaponSkinSlot -q`.
  **Expect PASS.**
- [ ] **Step 5: Build the batch:** `python Tools/WovenBootsSlot/woven_boots_slot.py`. Expect `done: <folder>`,
  and a folder `~/Desktop/Woven boots slot batch 2026-12-..` holding the four files.
- [ ] **Step 6: Commit** (Unora worktree): `feat(woven-boots): FOOT2 control and socket for setoa.dat`.

### Task 8: appearanceBoots and Gwendolyn's dialogs (Unora content)

**Files:**
- Create:
  - `Data/Configuration/Templates/Items/appearanceBoots.json`
  - nine dialogs under `Data/Configuration/Templates/Dialogs/Temauir/Wilderness/wilderness_armorsmithing/gwendolyn/`
- Not modified: `gwendolyn_initial.json`

**Interfaces:**
- Consumes: script key `gwendolynWeaving`, the dialog keys from Task 5, and type `OverBoots`.

- [ ] **Step 1: `appearanceBoots.json`:** a copy of `Templates/Items/appearanceArmor.json` with these changes:
  - `"category": "OverBoots"`
  - `"equipmentType": "OverBoots"`
  - `"templateKey": "appearanceBoots"`
- [ ] **Step 2: The dialogs.** Copy each `Dialogs/Medenia/Asilon/anwen/anwen_weaving*.json` and
  `anwen_refund*.json` to the `gwendolyn_` equivalent.
  - Keep `type`, `options` (Yes/No), `nextDialogKey` and `scriptKeys` in the same pattern. Swap `anwen` for
    `gwendolyn` in every key, and use script key `gwendolynWeaving`.
  - Replace the text with the lines below, exactly. Placeholders are filled in order, so keep
    `{ItemName}` before `{GoldCost}`.

| File | text |
|---|---|
| `gwendolyn_weaving` | `{{=q((This takes the stats off for good and leaves only the look))\n{{=aBring me a pair of boots and I'll cut a pattern from them, then stitch a light copy to wear over yours. The pattern costs the original pair, and {GoldCost} coins.` |
| `gwendolyn_weaving_choose` | `Which pair should I copy?` |
| `gwendolyn_weaving_confirmation` | `Copy {ItemName} for {GoldCost} coins? The original pair is cut up for the pattern.\n{{=b((This can't be undone. You will lose the original boots))` |
| `gwendolyn_weaving_accepted` | `Here you are, woven {ItemName}. Wear them over whatever boots you like.` |
| `gwendolyn_weaving_declined` | `Come back when you've picked a pair.` |
| `gwendolyn_refund_choose` | `Did a pair I wove stop fitting? Show me which.` |
| `gwendolyn_refund_confirmation` | `I'll take back {ItemName} and return your {GoldCost} coins. Agreed?\n{{=b((The woven pair is gone for good. The original boots do not come back))` |
| `gwendolyn_refund_accepted` | `I've taken back {ItemName}. Here are your {GoldCost} coins.` |
| `gwendolyn_refund_declined` | `Keep them, then. They look fine in a pack.` |

- [ ] **Step 3: Check the files.** Each JSON file loads. No text is over 360 characters (the client wraps long
  lines), and no `—` appears.

```bash
python - <<'EOF'
import json, glob
for f in glob.glob("Data/Configuration/Templates/Dialogs/Temauir/Wilderness/wilderness_armorsmithing/gwendolyn/gwendolyn_*.json") + ["Data/Configuration/Templates/Items/appearanceBoots.json"]:
    d = json.load(open(f, encoding="utf-8"))
    t = d.get("text", "")
    assert len(t) <= 360 and "—" not in t, f
print("ok")
EOF
```

  Expected: `ok`.
- [ ] **Step 4: Commit:** `feat(woven-boots): appearanceBoots blank and Gwendolyn's weaving dialogs`.

### Task 9: Local playtest (Claude with the owner)

- [ ] **Server and client.** Build both from the worktrees.
  - Set up a throwaway server and client in `~/Documents/Unora/WovenBootsTest`, following the local-playtest
    setup in memory (copy of the Unora worktree's `Data/`, path fixes in `appsettings*.json`, a free port range such as 4400-4402; check it with `ss -ltn`).
  - The client folder links `setoa.dat` to the Task 7 batch.
- [ ] **Checklist, done in game:**
  - the FOOT2 socket sits under the left gauntlet, in both the equipment and inspect tabs
  - Weave Boots with no boots in the pack gives "You have no boots in your pack for me to copy."
  - Arena Host Boots are not listed
  - weaving Green Boots costs 2,000,000 and gives woven Green Boots in green
  - woven boots draw over real boots, and also with no boots worn
  - Hide Boots hides both pairs
  - a robe that hides boots hides the woven pair
  - Lock Gear on: woven boots still equip and unequip
  - inspecting the player shows the woven boots in FOOT2
  - after a gender swap, Woven Boots Refund lists the pair and pays 2,000,000; Anwen's refund does not list it
- [ ] **Owner sign-off.** The owner looks at the socket and the drawn boots and approves, or asks for changes.

### Task 10: Merge and push (only after the owner says to)

- [ ] **Server:** merge `feature/woven-boots` into master in the submodule, as a merge, never a squash, because
  the client pins its commit. Push origin/master. Check that `CLIENT_VERSION` is still the next free number.
- [ ] **Client:** merge into main, point the submodule at the merged server commit, and push.
- [ ] **Unora:** merge into main and push. Check the branch before committing (the checkout is shared).
- [ ] **Rollout note for the owner:**
  1. the launcher patch: the client plus the batch `setoa.dat`
  2. then the server
  3. then Unora content
- [ ] **Cleanup:** update the woven-boots memory with the commits. Remove the worktrees once they are merged.
