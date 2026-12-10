# Combatant Forge

Builds a new combatant on any bird or pig rig, then uploads it into the game.

    python3 Tools/CombatantForge/forge.py        # opens http://127.0.0.1:8765/

Needs Python 3 with Pillow. Projects are saved in `projects/<id>.json`.

## What an upload writes

The combatant has its own inventory and no prefab of its own. For id `x`:

| What | Where |
| --- | --- |
| Baked art, one texture per slot | `Assets/content/4_Characters/_Forge/Baked/x/` |
| Swap-only atlas | `Forge_x_Atlas(_low)` in `MonoBehaviour`, `Material`, `Texture2D` |
| Atlas reference | one line in the base rig's prefab and `_low` prefab |
| Combatant and inventory | `pig_forge_x`, `pig_forge_x_01` |
| Items | `pig_forge_x_mainhand`, `_offhand`, `_headgear` |
| Changed or new abilities | `pig_<type>_forge_x_<name>`, with loca |

Art added through the library goes to `Assets/content/4_Characters/_Forge/<Birds|Pigs>/<Category>/`.
Any PNG placed there by hand also shows up in the library.

## How it works in the game

- Texture names are the contract: the class item's asset is `Forge_x`, and the other textures are `Forge_x_Back`,
  `Forge_x_MainHand`, `Forge_x_OffHand` and `Forge_x__<Bone>`.
- `CharacterAssetController.SetForgeFeatures` swaps `Forge_x__<Bone>` onto non-equipment bones such as Snout.
- The pirate variant uses `Forge_x_Pirate`, which triggers the existing `SetPirateVariants`. Ids stay lowercase so no
  other combatant triggers it by accident.
- `SkillBlind` reads a custom strip colour from the skill parameter `ui_color_rgb` (0xRRGGBB).
- An existing ability that isn't edited is referenced as is. An edited one becomes this combatant's own copy.
- Transforms are baked into the texture and pivot (`publish.bake_sprite`), so slots can hold any position, rotation,
  scale, skew or flip. Draw order comes from the rig's bone depths.
- A slot (a projectile: a component) can also have its own transform, `slot.xf` (same fields as a layer's, around the
  slot's origin), applied over all its layers, add-ons included. Inspector → Whole slot / Whole component; its
  "Edit whole … on canvas" toggle makes dragging move it and the gizmo handles turn / scale it (purple cross = its
  origin). On upload `publish.fold_slot` folds it into each layer (spark scale too), so baking, beams, bells, sparks,
  icons and projectile pieces need nothing new.

## Existing combatants (View existing)

`existing.py` opens any `PigBalancingData` row whose base the Forge can draw, and writes edits back into that row.
They appear in the library's Combatants tab as tiles drawn with their own equipment (`/pigicon/<NameId>`, `gamedata.rig_icon` with slots).

- Variants are pigs whose NameId extends another's (`pig_x_boss` under `pig_x`). `_birdX` names (`pig_x_bird3`,
  `pig_x_bird2_castle`) are not variants: the game builds them from `BirdXBalancingData.json` (tier ratios + special
  cases, `BirdXVariants.cs`), so they follow the base pig by themselves and Add variant refuses `birdN` suffixes.
  Updating a pig also updates its
  ticked variants (ticks: `projects/existing/_unticked.json`): changed art, abilities and settings are copied,
  Health, Attack and Scale scale by the same factor, and a new name reaches variants that had the same name.
- Rows other pigs share are never edited in place. The receivers get copies named after `<NameId>__e<rev>`
  (inventory `pig_forge_<NameId>__e<rev>_inv<n>`, items `..._mainhand` etc., name `..._name<n>`, abilities
  `pig_<type>_forge_<NameId>__e<rev>_<name>`). The revision goes up when a pig outside the update still uses the
  current copies, for example a variant that was unticked after it got them, so it keeps them.
- Edits are saved in `projects/existing/<NameId>.json` with a fingerprint of the game rows they were made on. If the
  game changed since, the pig opens fresh from the game.
- The game's turn plan (`SkillCombos`) is kept with renamed abilities swapped in; adding an ability replaces it with
  the Forge's plan. Duplicate makes a new Forge combatant from a pig and keeps its plan the same way.

## Animation and projectile per ability

- The preview steps each bone through its clip's SmoothMoves trigger frames (`TRIGGER_EVENT_TYPE`: 1 hide,
  3 depth, 4 texture, 5 pivot), so mouths, lids and so on change as in the game. Each clip lists its user events
  (Movement, Impact, Projectile).
- Attacks also choose their reach (`anim_ranged`: 1 ranged, 0 melee, absent = the main hand item decides). These options
  live on each ability, not on the main hand. The library's Projectiles category lists every prefab in
  `4_Projectiles` (`/projectileicon/<name>`); drag one onto an attack to make it fire it.
- An ability can name its clip and an attack its projectile. They are stored as skill parameters `anim_clip` and
  `anim_projectile`: a 24-bit FNV-1a hash of the name (`publish.clip_hash`, `ForgeSkillAnimation.Hash`). The game
  plays the clip in `CharacterControllerBattleGroundBase.PlaySkillClip`, and a projectile makes the attack ranged
  (`AttackSkillTemplate`), fired on the clip's Projectile event or halfway through it.

## Encoding

- Unity open: each JSON is written in place, then the tool waits for the watcher's `Reimported` log line.
- Unity closed: the tool encodes in batch mode and restores the other languages' loca `.bytes`.

## Eye beams

- A beams layer (`kind: 'beams'`, `beams.py`) sits in a slot's layer stack but is never baked. It follows an art layer
  (eyes are in that art's pixels, from its centre, y up) or has its own placement, and it lists the abilities that turn
  it on (every support / every attack, or ticked ones). Library: Features → Eye_Beams (drop it on a slot or a layer row).
- Art with the game's own beams (the basic Stoneguard helmet) brings a beams layer along, from the "builtin" entries
  of `Assets/Resources/HelmetBeams.json`.
- Upload writes the slot's beams under its texture name into that file (kinds as `Support`/`Attack`, ticked abilities
  as `skill:<NameId>`), plus `Resources/ForgeBeams/*_cover.png` for the slot's layers above the beams.
  The game side is `HelmetBeams.cs`, hooked into `PlaySupport/Attack/RageSkillAnimation`.

## Bells

- A bells layer (`kind: 'bells'`, `bells.py`) is a ring with a big and a small brass bell hanging off the art layer it
  follows (ring centre in that art's pixels) or its own placement; any number per slot (each its own set in the game,
  later sets drawn in front), never baked. On the Slots tab, drag a set by its ring or a bell to move it. Its panel sets the ring
  (whole, the Dark Cupid handle-cut ring, none), "Place" on the canvas, "Game spot" on art with a preset, and what rings
  it out: "any knock (always)", every attack / support / rage, or ticked abilities (those also jolt the bells as their
  clip starts). Library: Features → Bells. Hide/Show on the layer row hides them.
- Each bell's metal (Big bell / Small bell: Brass, Silver (sterling), Bronze (bell metal); layer `materials`) changes
  its sprite and, from the config's `materials` table (E, density, decay against the recording's brass): pitch
  ×sqrt((E/ρ)/(E/ρ)brass), ring length (the strike's decay e^-t/τ reshaped to τ·decay), mass (swing damping, knocks,
  loudness). Silver ≈ ×0.754 pitch, ×0.75 ring, ×1.21 mass; bronze ≈ ×0.959, ×1.35, ×1.03.
  Surface per metal: `roughness` (art: polished cel bands + glint vs bronze's as-cast matte gradients and pitting;
  physics: hanger-loop friction on the ring), `patina` (art: tarnish in the recesses), `restitution` (clapper and
  bell-on-bell bounce, from hardness: bronze 0.45, brass 0.35, sterling 0.28).
- The preview runs ScytheBells.cs's physics (pendulums on the ring, clappers, bell-on-bell knocks) and plays each bell's
  strike from `bell_ring.wav` through WebAudio (`/bellsound`, re-encoded to 16-bit), pitch 1/size, volume from impact
  speed, at the physics step's time. "Sound" in the panel turns it off (remembered per browser).
- Upload writes the slot's bells into `Assets/Resources/ScytheBellsConfig.json` "weapons" (matched by texture; `on`
  tokens `Always`/`Attack`/`Support`/`Rage`/`skill:<NameId>`), plus `Resources/ForgeBells/*_bells_cover.png` for the
  slot's layers above the bells, which hide the bells only where they overlap them (game: stencil shaders in
  `Resources/ScytheBellsShaders`; preview: the set is drawn on its own canvas and the cover drawn `source-atop`); a set
  whose slot is behind the body draws behind the character, as ScytheBells.BehindBody does. "builtin" entries (the belled Dark Cupid item) and "presets" come from
  `ArtSource/ScytheBells/bells.py`, which keeps Forge entries when it regenerates the file.

## Fuse spark

- A spark layer (`kind: 'spark'`, `sparks.py`) is the PigBomb's lit-fuse spark (`Resources/FuseSpark/FX_Outer` +
  `FX_Inner`) on the fuse tip of the art layer it follows (tip in that art's pixels) or its own placement; one per slot
  (the game keeps one FuseSpark per slot), never baked. Library: Features → Fuse_Spark. Art the config knows (the grilled
  corn dynamite) brings its spark along when dropped or swapped in (library item `spark` = its preset). On the Slots tab
  drag the spark to move it; its panel has "Place", "Fuse tip" (the preset) and Size.
- The preview plays the PigBomb's Idle keys, read from `FuseSpark.cs` by `/api/spark` (24 fps, flat-tangent easing,
  random start per layer). Like the game, the spark isn't turned with the bone: it rocks upright, scaled with the bone.
  It draws in front of the whole character, so its own art (the fuse) never hides it; the slot's layers above it are
  drawn over the spark's pixels only.
- Upload writes `Assets/Resources/FuseSparkConfig.json` entries with `"forge": true`, matched by the slot's texture name,
  with the tip as `local` (sprite-local pixels, like the bells' ringCentre), plus `Resources/ForgeSparks/*_spark_cover.png`
  for the slot's layers above the spark (game: stencil shaders in `Resources/FuseSparkShaders`, Ref 92). Entries without
  `forge` (written by `ArtSource/GrilledCorn/grilled_corn.py`) are the presets; a `_NoSpark` texture also matches the art
  without that suffix.

## Add-ons on projectiles

- Fuse spark, Eye beams and Bells layers also go on a projectile's components. They follow an art layer of the
  component and are drawn on every piece of it (projectiles.js `drawPieceAddons`, reusing app.js `drawSparkOne` /
  `drawBeamOne` / `drawBellOne`): the spark rocks upright, scaled with the piece; beams turn and flip with it; each piece
  swings its own bells (simulation key `<layer uid>#<piece id>`, at rest again on a new shot); all fade with it, and the
  component's art layers above each add-on draw back over it. Place / drag on the canvas work in the Visuals tab.
- A projectile's bells ring on any knock ("always") or only after a jolt; jolts (layer `on.proj`: `spawn` / `hit` /
  `bounce`) shake them and let them ring out, as an ability does on a combatant.
- A projectile's beams shine on projectile triggers instead of abilities (layer `on.proj`): `always` (steady), `spawn`
  (a flash as each piece appears; a fired one at launch), `hit` / `bounce` (a flash each time its shot hits / bounces).
- Upload (projectiles.publish → `_addons`): add-ons aren't baked into the component's picture; its JSON entry gets
  `sparks` [{x, y, scale, cover...}], `beams` [{eyes, dirX, dirY, look, on, cover...}] and `bells` (ScytheBells
  WeaponEntry from bells.py `_entry`, `on` Always/Jolted, `shake`) in component pixels, plus
  `<uid>_<kind><n>_cover.png` for the art above each. Game: `ForgeProjectileAddons.cs` on each pooled piece sprite
  (ForgeProjectileRunner passes the piece's age and its shot's hits/bounces), using FuseSpark's art/clip/stencil,
  HelmetBeams' cones, and ScytheBells in free mode (`AttachFree`: hangs from the piece sprite, Hidden/Alpha/Shake).

## Art that changes on disk

- `art_links.json` links library art to the file it was made from (`<path under _Forge>` → `<path in the project>`, e.g.
  the corn art in `ArtSource/*/out/`). `/api/art_stamp` copies a changed source over its library copy, then returns a stamp
  of every library picture (uploads, the game atlases read so far, FuseSparkConfig.json). Open windows poll it every 2 s:
  on a change they drop their pictures (sprite URLs get `?v=<stamp>`), reload the library and give layers whose art changed
  size the new size. Atlas sprites re-read a repacked atlas (parse_atlas and the sprite cache check the atlas' mtimes).

## Merged abilities (variants)

- **Merge…** on an attack or support card makes it and another ability one move (`web/variants.js`). In the game the
  combatant lists only the merged move: one ability card, one text. Each time it is used, once its target is picked, the
  game runs the variant whose condition holds, with that variant's own charge, clip, projectile, effects (slow motion,
  after-images, sprite changes...) and damage.
- Conditions (`VARIANT_RULES` in variants.js): **New target** (the target wasn't picked the last time the move was used,
  or it is the first use), **Same target**, **Otherwise**. A variant still charging keeps charging whatever is picked.
- The card shows the decision (target picked → one branch per variant, with its condition, numbers, ▶ play and ✎ edit
  for its own Values / Animation / Effects), and **Try it**: a run of uses on targets A/B/C laid out turn by turn,
  charges included. The top bar's ▶ buttons play each variant.
- Text: `{variant_N_damage}` (one hit), `{variant_N_hits}`, `{variant_N_charge}`, `{variant_N}` (the variant's own text).
  **Rewrite text** writes it again from the variants ("Charge: 2 turns. Deals 2x 17 damage. If the target is the same as
  the last time, deals 2x 4 damage with no charge instead.").
- Project data: the merged ability has `variants` (uids in order); each variant stays a full ability entry with
  `variantOf` and `when`. Upload: each variant is its own skill row (not in the combatant's SkillNameIds or plan), the
  merged one is a `ForgeVariantSkill` row with `variant:<NameId>` = order × 100 + rule code that targets like its first
  variant. An existing pig's game turn plan keeps its chances: the merged move takes the place of its first variant's
  game skill.
- Game: `ForgeVariantSkill.cs`; `SkillBattleDataBase.ResolveVariant` is called in `CharacterControllerBattleGround.DoTurn`
  (AI, before the charge starts) and `DoTurnAfterInput` (player picks: birds and Bacon Draft pigs), so it works on
  either side. Health preview: the variant the hovered target would get.
- A new rule: an entry in `VARIANT_RULES` (with its `holds` test), a code in `publish.VARIANT_RULES`, a case in
  `ForgeVariantSkill.Holds`.
