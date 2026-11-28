# Equippable crane Plush: a mini copy of the won player

Date: 2026-11-28. Status: design approved in chat, spec awaiting owner review.

## Goal

The crane arcade gives the operator a **Plush &lt;Name&gt;** when they win another player (`craneplush`,
`CraneMapScript.cs`, granted at the drop). Today it is a plain inventory trophy. The owner wants players to
equip it: held in hand like the retail **Toy Doll** (weapon sprite 167), but drawn as a tiny copy of the
player who was won.

## Owner decisions

- **Look:** a shrunken copy of the won player's full appearance, not a generic doll.
- **Look source:** a snapshot taken at the moment of the win. It never changes afterwards, and it works when
  that player is offline, renamed or deleted.
- **Slot:** weapon skin, category `Any` (like Auburn Doll Skin). The real weapon keeps its stats.
- **Base sprite:** Toy Doll, weapon sprite 167. It sets the hold position and size, and it is what old
  clients and look-less plushes show.
- **Out of scope:** showing the plush with no weapon held, and any "stitched"/plush filter over the mini
  copy.

## 1. The item (Unora data)

`Data/Configuration/Templates/Items/Crane/craneplush.json` becomes an equippable weapon skin:

- `equipmentType: "WeaponSkin"`, `category: "Any"`, `displaySprite: 167`, `scriptKeys` gains `equipment`
  (with `scriptVars.equipment: {}`), as the other weapon skins have.
- It stays tradeable (`noTrade` false, `accountBound` false) and keeps `sellValue` 3 (sells for 1 gold).
- Panel icon stays 5044. Name and description unchanged, except the description may mention it can be held.

Like every weapon skin, it shows only while a weapon is held (`WeaponSkinLook.Resolve` returns 0 with no
weapon or a hidden weapon) and never over a fishing rod.

Plushes already in players' bags have no stored look: they equip and show as a plain Toy Doll.

## 2. The snapshot (server)

A new optional item field, **`PlushLook`**: a small record with the appearance parts of
`DisplayAislingArgs`, minus the weapon:

- BodySprite, BodyColor, Gender, FaceSprite, HeadSprite, HeadColor
- ArmorSprite1, ArmorSprite2, OvercoatSprite, OvercoatColor
- BootsSprite, BootsColor, PantsColor
- the over-hair helmet sprite and colour (`DisplayAislingArgs`' OverHair fields)
- AccessorySprite1-3, AccessoryColor1-3
- ShieldSprite

The weapon is left out so a plush can never hold a plush.

Plumbing:

- `ItemSchema` gets a nullable `PlushLook` property (its own schema record); `Item` gets the matching
  property.
- `ItemMapperProfile` maps it both ways; `ItemCloningService` copies it. Items without it serialize exactly
  as before (null, omitted).

Taking the snapshot:

- In `CraneMapScript`, next to `plush.CustomNameOverride = $"Plush {target.Name}"`, set
  `plush.PlushLook` from the won player's look as other players currently see it. Build it from the same
  path that builds `DisplayAislingArgs` (`AislingMapperProfile.MapDisplay`, which already applies weapon
  skins and Outfits), so the plush matches what the operator saw.
- If the won player is in a monster form, dead, or hidden, use their plain base look (the equipment/body
  path without the form, death or transparency).
- Snapshot creation happens in the existing "preparation before mutation" block, so a failure there is
  covered by the existing refund rule.

## 3. Getting it to clients (server + shared networking)

New custom server packet **`HeldPlushLook`**, opcode **190** (188 and 189 were already taken), following the `CranePrizeReveal` (187)
pattern:

- `ServerOpCode.HeldPlushLook = 190` in `Chaos.Networking.Abstractions/Definitions/Enums.cs`.
- `HeldPlushLookArgs`: `uint Id` (the holder) and a nullable look (the `PlushLook` fields). Null means "no
  plush showing".
- `HeldPlushLookConverter` in `Chaos.Networking/Converters/Server/` (shared with the client).
- `IChaosWorldClient.SendHeldPlushLook(args)` / `ChaosWorldClient`.

When it is sent:

- Right after a player is displayed to a client (the same places `DisplayAisling` is sent: coming into view,
  refreshes, appearance updates), if the displayed player is **showing** a plush with a look. Showing means
  `WeaponSkinLook.Resolve` chose the skin, which is a `craneplush` with a non-null `PlushLook`.
- On every later appearance update of a player (equip/unequip of weapon or skin, outfit change, refresh),
  send it again, with the look or with null. On first display send it only when a plush shows.
- The holder sees their own plush too: the self display path is included.

Old clients have no handler for 190 and ignore it (no disconnect, as with 187); they see the Toy Doll.

## 4. Drawing it (client)

- `ConnectionManager` gets a `HeldPlushLook` event and handler (as `HandleCranePrizeReveal`).
- World state keeps `holder id -> AislingAppearance` for plush looks: set or cleared by the packet, cleared
  when the entity is removed from the world.
- When drawing an aisling that has a plush look:
  1. Render the plush look with `AislingRenderer.Render` in the holder's current facing, flip and frame
     index (same frame as the body, so the plush faces and steps with its holder), with no weapon. Cache the
     result by (look, frame, flip, facing); the cache owns and disposes the textures.
  2. Find the bounding box of the Toy Doll's weapon layers (`w`/`p`, sprite 167) for that same frame. These
     layers are already loaded for the doll. Cache the box per (frame, flip).
  3. Leave the doll layers out of the holder's composite, scale the mini copy so its visible height matches
     the box height, and draw it centred on the box, at the weapon layer's place in the composite (including
     its −27 X offset and the flip).
- If the look fails to render, or the box is empty for a frame, draw the Toy Doll as normal.

## Error handling

- Missing or unknown sprite numbers in a look render as blank layers, as anywhere else in the renderer.
- Malformed packets are handled by the converter like any other.
- A server failure while building the snapshot falls under the crane's existing pre-credit refund rule.

## Testing

Server (`Tests/Chaos.Tests`):

- `HeldPlushLookConverter` round trip, with a look and with null.
- The crane win sets `PlushLook` from the victim's look; a monster-form victim gives the base look.
- Item save/load and clone keep `PlushLook`; old items without it load as null.
- Send rules: sent on display when the plush shows, not sent when the weapon is hidden/absent or a rod is
  held, null sent on an update after unequipping.

Client:

- Unit test for the per-frame bounding-box helper (opaque-pixel box of a layer image, empty case).

Playtest (Unora `docs/playtests/equippable-plush.md`): two clients; A wins B at the crane, A equips the Plush while
holding a weapon; both clients see a mini B in A's hand in all four facings while walking and attacking; A
unequips the weapon and the plush disappears for both; a third, older client sees a Toy Doll.

## Rollout

Client patch first, then server and the `craneplush.json` change together. No new client art and no new
appsettings.
