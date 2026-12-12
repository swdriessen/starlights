# Adventuring gear

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical pages 94–100. Extraction: pypdf with Python 3.13.

Cost, weight, and use DCs are not first-class `starlights-content/1` properties. Identities and SRD descriptions are in [adventuring-gear.json](./adventuring-gear.json). Packs are in [packs.json](./packs.json). Ammunition types belong in `ammunition.json`.

Reused AuthoredFighter identities: `srd521:item:healers-kit`, `srd521:item:travelers-clothes`, `srd521:item:quiver`.

## Adventuring Gear table

Physical page 95. Pack rows are listed here and defined in [packs.json](./packs.json). Ammunition rows are omitted; see `ammunition.json`.

| Item | Weight | Cost |
| --- | --- | --- |
| Acid | 1 lb. | 25 GP |
| Alchemist's Fire | 1 lb. | 50 GP |
| Antitoxin | — | 50 GP |
| Arcane Focus | Varies | Varies |
| Backpack | 5 lb. | 2 GP |
| Ball Bearings | 2 lb. | 1 GP |
| Barrel | 70 lb. | 2 GP |
| Basket | 2 lb. | 4 SP |
| Bedroll | 7 lb. | 1 GP |
| Bell | — | 1 GP |
| Blanket | 3 lb. | 5 SP |
| Block and Tackle | 5 lb. | 1 GP |
| Book | 5 lb. | 25 GP |
| Bottle, Glass | 2 lb. | 2 GP |
| Bucket | 2 lb. | 5 CP |
| Burglar's Pack | 42 lb. | 16 GP |
| Caltrops | 2 lb. | 1 GP |
| Candle | — | 1 CP |
| Case, Crossbow Bolt | 1 lb. | 1 GP |
| Case, Map or Scroll | 1 lb. | 1 GP |
| Chain | 10 lb. | 5 GP |
| Chest | 25 lb. | 5 GP |
| Climber's Kit | 12 lb. | 25 GP |
| Clothes, Fine | 6 lb. | 15 GP |
| Clothes, Traveler's | 4 lb. | 2 GP |
| Component Pouch | 2 lb. | 25 GP |
| Costume | 4 lb. | 5 GP |
| Crowbar | 5 lb. | 2 GP |
| Diplomat's Pack | 39 lb. | 39 GP |
| Druidic Focus | Varies | Varies |
| Dungeoneer's Pack | 55 lb. | 12 GP |
| Entertainer's Pack | 58½ lb. | 40 GP |
| Explorer's Pack | 55 lb. | 10 GP |
| Flask | 1 lb. | 2 CP |
| Grappling Hook | 4 lb. | 2 GP |
| Healer's Kit | 3 lb. | 5 GP |
| Holy Symbol | Varies | Varies |
| Holy Water | 1 lb. | 25 GP |
| Hunting Trap | 25 lb. | 5 GP |
| Ink | — | 10 GP |
| Ink Pen | — | 2 CP |
| Jug | 4 lb. | 2 CP |
| Ladder | 25 lb. | 1 SP |
| Lamp | 1 lb. | 5 SP |
| Lantern, Bullseye | 2 lb. | 10 GP |
| Lantern, Hooded | 2 lb. | 5 GP |
| Lock | 1 lb. | 10 GP |
| Magnifying Glass | — | 100 GP |
| Manacles | 6 lb. | 2 GP |
| Map | — | 1 GP |
| Mirror | 1/2 lb. | 5 GP |
| Net | 3 lb. | 1 GP |
| Oil | 1 lb. | 1 SP |
| Paper | — | 2 SP |
| Parchment | — | 1 SP |
| Perfume | — | 5 GP |
| Poison, Basic | — | 100 GP |
| Pole | 7 lb. | 5 CP |
| Pot, Iron | 10 lb. | 2 GP |
| Potion of Healing | 1/2 lb. | 50 GP |
| Pouch | 1 lb. | 5 SP |
| Priest's Pack | 29 lb. | 33 GP |
| Quiver | 1 lb. | 1 GP |
| Ram, Portable | 35 lb. | 4 GP |
| Rations | 2 lb. | 5 SP |
| Robe | 4 lb. | 1 GP |
| Rope | 5 lb. | 1 GP |
| Sack | 1/2 lb. | 1 CP |
| Scholar's Pack | 22 lb. | 40 GP |
| Shovel | 5 lb. | 2 GP |
| Signal Whistle | — | 5 CP |
| Spell Scroll (Cantrip) | — | 30 GP |
| Spell Scroll (Level 1) | — | 50 GP |
| Spikes, Iron | 5 lb. | 1 GP |
| Spyglass | 1 lb. | 1,000 GP |
| String | — | 1 SP |
| Tent | 20 lb. | 2 GP |
| Tinderbox | 1 lb. | 5 SP |
| Torch | 1 lb. | 1 CP |
| Vial | — | 1 GP |
| Waterskin | 5 lb. (full) | 2 SP |

## Arcane Focuses

Physical page 96.

| Focus | Weight | Cost |
| --- | --- | --- |
| Crystal | 1 lb. | 10 GP |
| Orb | 3 lb. | 20 GP |
| Rod | 2 lb. | 10 GP |
| Staff (also a Quarterstaff) | 4 lb. | 5 GP |
| Wand | 1 lb. | 10 GP |

## Druidic Focuses

Physical page 97.

| Focus | Weight | Cost |
| --- | --- | --- |
| Sprig of mistletoe | — | 1 GP |
| Wooden staff (also a Quarterstaff) | 4 lb. | 5 GP |
| Yew wand | 1 lb. | 10 GP |

## Holy Symbols

Physical page 97.

| Symbol | Weight | Cost |
| --- | --- | --- |
| Amulet (worn or held) | 1 lb. | 5 GP |
| Emblem (borne on fabric or a Shield) | — | 5 GP |
| Reliquary (held) | 2 lb. | 5 GP |

## Suggested unsupported fields

```json
{
  "kind": "item-cost-weight",
  "cost": "25 GP",
  "weight": "1 lb."
}
```

Torch: "When you take the Attack action, you can attack with the Torch, using it as a Simple Melee weapon. On a hit, the target takes 1 Fire damage." No `weapon-v2` is declared here.

Staff / Wooden staff: SRD marks each as also a Quarterstaff. No weapon profile is declared here.

Potion of Healing and Spell Scroll (Cantrip) / Spell Scroll (Level 1) are listed on the Adventuring Gear table and described as magic items.

## Gaps

- Ammunition (Arrows, Bolts, Firearm Bullets, Sling Bullets, Needles) is owned by `ammunition.json`.
- Spellbook appears in Wizard starting equipment (physical page 77) and is not on the Adventuring Gear table.
- Book (prayers), Book (history), and Book (occult lore) in background and class equipment use the generic Book item.
- Container capacity, light radii, and utilize DCs are description text only.
