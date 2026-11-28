# Equippable Plush Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The crane's "Plush <Name>" becomes an Any-category weapon skin that is drawn in hand as a shrunken copy of the player who was won.

**Architecture:** The crane stores a snapshot of the won player's look (`PlushLook`) on the item. A new server packet, `HeldPlushLook` (opcode 190), sends that look to viewers right after every `DisplayAisling`. The client stores it per entity, the same way it stores guild cloak looks. The renderer swaps the Toy Doll weapon layers for the mini copy, scaled into the doll's per-frame bounding box. Flip, offsets and compositing then work as they do for any weapon.

**Tech Stack:** C# / .NET 10, TUnit + FluentAssertions, SkiaSharp (client compositing), JSON item templates (Unora).

**Spec:** `Chaos.Client/docs/superpowers/specs/2026-11-28-equippable-plush-design.md`

## Global Constraints

- Base sprite: Toy Doll, weapon sprite **167**. Panel icon stays **5044**.
- `craneplush` stays tradeable (`noTrade` false, `accountBound` false), `sellValue` 3.
- The snapshot is taken **at the drop**, from what other players see of the victim (`AislingMapperProfile.MapDisplay(victim, false)`). The weapon is never part of a look.
- New server opcode **190** (ruled during execution; 188/189 were taken) `HeldPlushLook`. Old clients ignore it and see the Toy Doll.
- Server edits happen in the `Chaos.Client/Chaos-Server` submodule on `master` (not detached). Unora edits: run `git branch --show-current` right before each commit, because other sessions share the checkout.
- Chaos.Client ignores `docs/` in git: add plan, spec and ledger files with `git add -f`.
- Nothing is pushed or deployed. Rollout order is client, then server plus Unora data.

## Review Focus

1. **Holder hides the weapon, holds none, holds a fishing rod, or an Outfit sets the weapon sprite.** No mini copy is shown and the packet carries a null look. Tests in Task 2.
2. **The Plush is traded, banked or re-equipped by a third player.** The look survives save, load and clone, because `ItemCloningService` round-trips through `ItemSchema`. Test in Task 1.
3. **`HeldPlushLook` arrives before the holder's `DisplayAisling`, or after it.** The look applies either way, using the guild-cloak dictionary pattern. Test in Task 3.
4. **The holder is mounted or morphed.** There is no weapon layer, so no plush is drawn and nothing crashes. Covered in Task 3: the plush layer is built only when the holder's `WeaponW` layer exists.
5. **The won player was holding their own Plush.** The snapshot has no weapon field, so there is no recursion. Test in Task 1.

---

### Task 1: `PlushLook` record, item field, crane snapshot (server)

**Files:**
- Create: `Chaos-Server/Chaos.DarkAges/Definitions/PlushLook.cs`
- Create: `Chaos-Server/Chaos/Services/Crane/PlushLookSnapshot.cs`
- Modify: `Chaos-Server/Chaos.Schemas/Aisling/ItemSchema.cs` (add property near `PainterName`, ~:84)
- Modify: `Chaos-Server/Chaos/Models/Panel/Item.cs` (add property near `PainterName`, ~:98)
- Modify: `Chaos-Server/Chaos/Services/MapperProfiles/ItemMapperProfile.cs` (both directions, beside `PainterName` at ~:125 and ~:227)
- Modify: `Chaos-Server/Chaos/Scripting/MapScripts/Temuair/Arcade/CraneMapScript.cs:1011-1012`
- Test: `Chaos-Server/Tests/Chaos.Tests/Arcade/PlushLookTests.cs`, plus one assertion added to `Arcade/CraneMapScriptTests.cs` `PlayerGrab_EndsInPrizeBin_OperatorGetsPlush` (~:862)

**Interfaces:**
- Produces: `public sealed record PlushLook` (namespace `Chaos.DarkAges.Definitions`) with `init` properties typed exactly like the matching `DisplayAislingArgs` properties: `BodySprite`, `BodyColor`, `Gender`, `FaceSprite`, `HeadSprite`, `HeadColor`, `ArmorSprite` (from `ArmorSprite1`), `OvercoatSprite`, `OvercoatColor`, `BootsSprite`, `BootsColor`, `PantsColor`, `OverHairSprite`, `OverHairColor`, `AccessorySprite1..3`, `AccessoryColor1..3`, `ShieldSprite`. There is no weapon field.
- Produces: `Item.PlushLook` and `ItemSchema.PlushLook`, both `PlushLook?`, defaulting to null.
- Produces: `public static PlushLook PlushLookSnapshot.From(DisplayAislingArgs args)` (namespace `Chaos.Services.Crane`). It copies the fields above and ignores `Sprite`, `IsDead`, `IsTransparent`, `IsHidden` and `WeaponSprite`. A morphed victim's args still carry their equipment fields, which gives the "plain base look" rule.

- [ ] **Step 1: Write the failing tests** in `PlushLookTests.cs`:
  - `From_copies_every_appearance_field`: build a `DisplayAislingArgs` with distinct non-default values in every field listed above. `From(args)` must have each value, and `ArmorSprite` must equal `ArmorSprite1`.
  - `From_ignores_weapon_and_morph`: `args.WeaponSprite = 167, Sprite = 500, IsDead = true`. The result `Should().BeEquivalentTo` the same args' `From` with `WeaponSprite = 0, Sprite = null, IsDead = false`.
  - `Item_round_trips_PlushLook_through_the_schema`: use the mapper the existing `ItemMapperProfile` tests use. An item with a `PlushLook` maps to a schema and back to an equal `PlushLook`. The item cloning service gives the same result.
  - `Old_item_schema_without_PlushLook_loads_null`: deserialize an `ItemSchema` JSON with no `plushLook` key. `PlushLook` is null.
  - In `CraneMapScriptTests.PlayerGrab_EndsInPrizeBin_OperatorGetsPlush`, add: the granted "Plush Sarra" has `PlushLook` equal to `PlushLookSnapshot.From(AislingMapperProfile.MapDisplay(victim, false))`.

- [ ] **Step 2: Run them and confirm they fail** (compile errors are expected). From `Chaos-Server`:
  `UNORA_DIR=~/Documents/GitHub/Unora dotnet run --project Tests/Chaos.Tests -- --treenode-filter "/*/*/PlushLookTests/**"`

- [ ] **Step 3: Implement the record, the two properties, both mapper directions and `PlushLookSnapshot.From`.** In `CraneMapScript`, right after `plush.CustomNameOverride = …` (still inside the preparation block, before any mutation), set:
  `plush.PlushLook = PlushLookSnapshot.From(AislingMapperProfile.MapDisplay(target, false));`
  `target` is the won `Aisling`. Use the variable already in scope there.

- [ ] **Step 4: Run the tests** (the filter above, then `"/*/*/CraneMapScriptTests/**"`). Expected: all pass.

- [ ] **Step 5: Commit** in the submodule on `master`: `feat(crane): snapshot the won player's look onto the Plush`.

---

### Task 2: `HeldPlushLook` packet and send rule (server + shared networking)

**Files:**
- Modify: `Chaos-Server/Chaos.Networking.Abstractions/Definitions/Enums.cs` (beside `CranePrizeReveal = 187`, ~:1775): `HeldPlushLook = 190`
- Create: `Chaos-Server/Chaos.Networking/Entities/Server/HeldPlushLookArgs.cs`
- Create: `Chaos-Server/Chaos.Networking/Converters/Server/HeldPlushLookConverter.cs` (copy the `CranePrizeRevealConverter` shape)
- Modify: `Chaos-Server/Chaos/Networking/Abstractions/IChaosWorldClient.cs` (~:555) and `Chaos-Server/Chaos/Networking/ChaosWorldClient.cs` (~:1405 and `SendDisplayAisling` ~:327)
- Create: `Chaos-Server/Chaos/Services/Crane/HeldPlush.cs`
- Test: `Chaos-Server/Tests/Chaos.Tests/Networking/HeldPlushLookConverterTests.cs`, `Chaos-Server/Tests/Chaos.Tests/Arcade/HeldPlushTests.cs`

**Interfaces:**
- Consumes: `PlushLook`, `Item.PlushLook` (Task 1).
- Produces: `public sealed record HeldPlushLookArgs : IPacketSerializable { uint Id; PlushLook? Look; }`.
- Wire order: `Id` (uint32), `hasLook` (bool), then, only if a look is present, the `PlushLook` fields in declaration order. Enums go as `byte`, except where `DisplayAislingConverter` writes that field wider: match its width for each field (head, accessory and over-hair sprites are `ushort`).
- Produces: `void IChaosWorldClient.SendHeldPlushLook(HeldPlushLookArgs args)`.
- Produces: `public static PlushLook? HeldPlush.Showing(Aisling holder, DisplayAislingArgs shown)`. It returns the skin's `PlushLook` only when all of these hold:
  - the `EquipmentSlot.WeaponSkin` item has a non-null `PlushLook`;
  - `shown.Sprite is null`;
  - `!shown.IsHidden`;
  - `shown.WeaponSprite != 0`;
  - `shown.WeaponSprite == skin.ItemSprite.DisplaySprite`.

  The last condition covers a hidden weapon, no weapon, a rod (`WeaponSkinLook` declines the skin) and an Outfit weapon override.

- [ ] **Step 1: Write the failing tests.**
  - Converter: `RoundTrips_with_a_look` (every field distinct), `RoundTrips_null_look`, and `Null_look_is_five_bytes` (id + bool).
  - `HeldPlushTests`: with an aisling holding a 1H weapon and a `craneplush` skin with a look, `Showing(a, MapDisplay(a,false))` returns that look. It returns null when:
    - `Options.HideWeapon` is true;
    - there is no weapon;
    - the weapon category is `Fishing`;
    - the skin has no look;
    - `Outfit.WeaponSprite` is set to 5;
    - `args.IsHidden` is true.
  - Send rule (use whatever fake client the existing `ChaosWorldClient`/`SendDisplayAisling` tests use; if none exists, test through `HeldPlush.Showing` plus one test that `SendDisplayAisling` calls `Send` with a `HeldPlushLookArgs` after the `DisplayAislingArgs`): every `SendDisplayAisling(x)` is followed by exactly one `HeldPlushLookArgs { Id = x.Id }`. Its look is `Showing(...)`, or null.

- [ ] **Step 2: Run them and confirm they fail:** `--treenode-filter "/*/*/HeldPlush*/**"`.

- [ ] **Step 3: Implement.** At the end of `SendDisplayAisling`, after the existing `Send(args)`, add `Send(new HeldPlushLookArgs { Id = aisling.Id, Look = HeldPlush.Showing(aisling, args) })`. Using the final args (after the hidden/entrance edits) means a hidden holder sends null. Sending on every display, with null when nothing is showing, replaces the spec's "only when showing on first display": it is simpler, and a null packet costs five bytes.

- [ ] **Step 4: Run the tests** (the filter above, `"/*/*/Networking/**"`, then the full server suite). Expected: only the known pre-existing failures noted in the crane ledger.

- [ ] **Step 5: Commit:** `feat(crane): HeldPlushLook packet sent with every player display`.

---

### Task 3: Client receives the look and draws the mini copy

**Files:**
- Modify: `Chaos.Client.Networking/ConnectionManager.cs` (event ~:610, handler registration ~:2123, handler beside `HandleCranePrizeReveal` ~:2658)
- Create: `Chaos.Client.Rendering/HeldPlush.cs`
- Create: `Chaos.Client.Rendering/PlushLayout.cs`
- Modify: `Chaos.Client.Rendering/AislingRenderer.cs` (`AislingAppearance` ~:22-53, `Render` ~:677-756)
- Modify: `Chaos.Client/Collections/WorldState.cs` (beside `GuildCloakLooks`: :280, :437, :538, :1027, :1036-1045)
- Modify: the screen file that subscribes to connection events for the world (follow `WorldScreen.GuildCloak.cs` or `WorldScreen.Crane.cs:32/38`): subscribe and unsubscribe, and forward to `WorldState.ApplyHeldPlushLook`
- Test: `Tests/Chaos.Client.Tests/WorldStateHeldPlushTests.cs`, `Tests/Chaos.Client.Tests/PlushLayoutTests.cs`

**Interfaces:**
- Consumes: `HeldPlushLookArgs`, `PlushLook` (Task 2, shared assemblies).
- Produces: `public sealed record HeldPlush(AislingAppearance Look);` and `AislingAppearance.HeldPlush` (`HeldPlush?`, init). This is a reference record, so the record struct keeps its value equality and the composite cache invalidates when the look changes.
- Produces: `public static Dictionary<uint, HeldPlush> WorldState.HeldPlushLooks` and `public static void WorldState.ApplyHeldPlushLook(uint entityId, PlushLook? look)`.
  - A null look removes the entry and clears `Appearance.HeldPlush`.
  - A non-null look converts it with the same field mapping `AddOrUpdateAisling` uses (~:410-438, including `GetBodySpriteId`), with `WeaponSprite = 0` and `HeldPlush = null`.
  - `AddOrUpdateAisling` sets `HeldPlush = HeldPlushLooks.GetValueOrDefault(args.Id)`.
  - Removal and `Clear` drop the entry, exactly as for guild cloaks.
- Produces: `PlushLayout.OpaqueBounds(SKBitmap bitmap) : SKRectI?`, the tight box of pixels with alpha > 0, or null if there are none.
- Produces: `PlushLayout.Fit(SKRectI content, SKRectI box) : SKRect`. It scales `content` uniformly so its height equals `box.Height`, centres it horizontally on the box, and aligns its bottom with `box.Bottom`.

- [ ] **Step 1: Write the failing tests.**
  - `WorldStateHeldPlushTests`, mirroring `WorldStateGuildCloakLookTests` (`[NotInParallel]`, `WorldState.Clear()` before and after):
    - a look that arrives before the display applies;
    - a look that arrives after the display patches the entity;
    - a later `AddOrUpdateAisling` keeps the look;
    - a null look clears it;
    - `RemoveEntity` forgets it;
    - the converted look has `WeaponSprite == 0`.
  - `PlushLayoutTests`:
    - `OpaqueBounds` of a 10x10 bitmap with pixels at (2,3) and (5,8) is `SKRectI(2,3,6,9)`;
    - an empty bitmap gives null;
    - `Fit(new SKRectI(0,0,20,40), new SKRectI(10,10,20,30))` is `SKRect(10,10,20,30)` (scale 0.5, width 10, centred at x 15, bottom 30).

- [ ] **Step 2: Run them and confirm they fail:** `dotnet build Chaos.Client.slnx && dotnet run --project Tests/Chaos.Client.Tests/Chaos.Client.Tests.csproj --no-build -- --treenode-filter "/*/*/*Plush*/**"` (`dotnet test` does not work with this SDK).

- [ ] **Step 3: Implement the networking event, the handler, the WorldState plumbing and `PlushLayout`.**

- [ ] **Step 4: Implement the renderer swap in `AislingRenderer.Render`.**
  1. Split the body of `Render(... out contentBottomY, out topPadding ...)` into a private `RenderComposite(...)` that returns the `SKImage`. `Render` keeps converting it to `Texture2D`.
  2. When `appearance.HeldPlush is { } plush && appearance.WeaponSprite > 0`: before the holder's own layers are touched (`RenderLayers` is a shared array, and a nested render would overwrite it), render the mini with `RenderComposite(plush.Look, frameIndex, animSuffix, flipHorizontal: false, isFrontFacing: isFront)`, and copy it to an owned `SKBitmap`.
  3. After `RenderAllLayers` for the holder: if `layers[WeaponW]` exists, take the union of `OpaqueBounds` of the `WeaponW` and `WeaponP` images, which share the same −27 X offset. Make a transparent bitmap the size of the `WeaponW` image. Draw the mini, cropped to its own `OpaqueBounds`, into `PlushLayout.Fit(miniBounds, dollBounds)`. Put the result in `layers[WeaponW]` as `new LayerInfo(image, 'w')` and set `layers[WeaponP] = null`.
  4. If any step yields nothing (no mini, empty bounds), leave the doll layers untouched.
  5. Cache the finished plush layer `SKImage` in a new `MemoryCache` keyed by `(HeldPlush, WeaponSprite, frameIndex, animSuffix, isFront)`. Use a 30 s sliding expiry and dispose on eviction, following `LayerImageCache` (:215, reset at :346). These images are owned by that cache, like the layer images: do not dispose them in `Render`'s `finally`.

- [ ] **Step 5: Run the client tests** (the filter above, then the full client suite) and build the client: `dotnet build Chaos.Client.slnx`. Expected: tests pass and the build succeeds.

- [ ] **Step 6: Commit** in Chaos.Client: `feat(crane): draw a held Plush as a mini copy of the won player`. Also stage the submodule pointer bump if Tasks 1-2 are committed in the submodule.

---

### Task 4: Unora data, docs and playtest

**Files:**
- Modify: `Unora/Data/Configuration/Templates/Items/Crane/craneplush.json`
- Modify: `Unora/docs/crane-arcade.md` (the "Plush" row at ~:193 and the win paragraph at ~:52)
- Create: `Unora/docs/playtests/equippable-plush.md`

- [ ] **Step 1: Edit the template.** Add `"equipmentType": "WeaponSkin"`, set `"category": "Any"`, `"displaySprite": 167`, `"scriptKeys": ["equipment"]` and `"scriptVars": {"equipment": {}}`. Keep every other key. New description: `"A plush won from the crane. It looks a lot like someone you know. Hold it over any weapon."`

- [ ] **Step 2: Check that it loads.** Run the server's template-loading tests: `--treenode-filter "/*/*/*Crane*/**"` with `UNORA_DIR` pointing at this checkout. Expected: pass. Also check that no test pins `craneplush`'s category as `Crane`; if one does, update it in the submodule in the same task.

- [ ] **Step 3: Update `docs/crane-arcade.md`.** Say that the Plush is now an Any weapon skin on Toy Doll 167, stores the won player's look at the drop, and shows as a mini copy through opcode 190 (old clients see a Toy Doll). Then write the playtest from spec §Testing as numbered steps with expected results.

- [ ] **Step 4: Commit** in Unora, after `git branch --show-current` shows `main`, staging only these three paths: `Crane Plush: equippable weapon skin showing the won player`.

---

## Done when

- All four tasks are committed in the server submodule, Chaos.Client and Unora. Nothing is pushed.
- A final whole-branch review has run.
- The owner has the playtest doc and knows the rollout order: client, then server + `craneplush.json`.
