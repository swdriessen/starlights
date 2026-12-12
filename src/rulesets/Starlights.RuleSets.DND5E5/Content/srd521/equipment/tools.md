# Tools

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical pages 93–94. Extraction: pypdf with Python 3.13.

Cost, weight, Ability, Utilize, Craft, and Variants are not first-class properties. Each artisan tool, other tool, and musical-instrument variant is a `tool` Element with `tool-proficiency` only. The interpreter rejects `item-role` on type `tool`, and it rejects combining `tool-proficiency` with `item-role`. Gaming-set variants are `gaming-set` Elements with `tool-proficiency` only, matching AuthoredFighter `srd521:gaming-set:dice`. Purchase data for gaming sets is in this file.

Artisan's Tools and Musical Instrument are categories. Each listed tool or variant requires a separate proficiency.

## Tool Proficiency

Physical page 93.

If you have proficiency with a tool, add your Proficiency Bonus to any ability check you make that uses the tool. If you have proficiency in a skill that's used with that check, you have Advantage on the check too.

Your features might give you proficiency with a tool. A monster has proficiency with any tool in its stat block.

## Artisan's Tools

Physical pages 93–94. Artisan's Tools are each focused on crafting items and pursuing a trade. Each of these tools requires a separate proficiency.

| Tool | Ability | Weight | Cost | Utilize | Craft |
| --- | --- | --- | --- | --- | --- |
| Alchemist's Supplies | Intelligence | 8 lb. | 50 GP | Identify a substance (DC 15), or start a fire (DC 15) | Acid, Alchemist's Fire, Component Pouch, Oil, Paper, Perfume |
| Brewer's Supplies | Intelligence | 9 lb. | 20 GP | Detect poisoned drink (DC 15), or identify alcohol (DC 10) | Antitoxin |
| Calligrapher's Supplies | Dexterity | 5 lb. | 10 GP | Write text with impressive flourishes that guard against forgery (DC 15) | Ink, Spell Scroll |
| Carpenter's Tools | Strength | 6 lb. | 8 GP | Seal or pry open a door or container (DC 20) | Club, Greatclub, Quarterstaff, Barrel, Chest, Ladder, Pole, Portable Ram, Torch |
| Cartographer's Tools | Wisdom | 6 lb. | 15 GP | Draft a map of a small area (DC 15) | Map |
| Cobbler's Tools | Dexterity | 5 lb. | 5 GP | Modify footwear to give Advantage on the wearer's next Dexterity (Acrobatics) check (DC 10) | Climber's Kit |
| Cook's Utensils | Wisdom | 8 lb. | 1 GP | Improve food's flavor (DC 10), or detect spoiled or poisoned food (DC 15) | Rations |
| Glassblower's Tools | Intelligence | 5 lb. | 30 GP | Discern what a glass object held in the past 24 hours (DC 15) | Glass Bottle, Magnifying Glass, Spyglass, Vial |
| Jeweler's Tools | Intelligence | 2 lb. | 25 GP | Discern a gem's value (DC 15) | Arcane Focus, Holy Symbol |
| Leatherworker's Tools | Dexterity | 5 lb. | 5 GP | Add a design to a leather item (DC 10) | Sling, Whip, Hide Armor, Leather Armor, Studded Leather Armor, Backpack, Crossbow Bolt Case, Map or Scroll Case, Parchment, Pouch, Quiver, Waterskin |
| Mason's Tools | Strength | 8 lb. | 10 GP | Chisel a symbol or hole in stone (DC 10) | Block and Tackle |
| Painter's Supplies | Wisdom | 5 lb. | 10 GP | Paint a recognizable image of something you've seen (DC 10) | Druidic Focus, Holy Symbol |
| Potter's Tools | Intelligence | 3 lb. | 10 GP | Discern what a ceramic object held in the past 24 hours (DC 15) | Jug, Lamp |
| Smith's Tools | Strength | 8 lb. | 20 GP | Pry open a door or container (DC 20) | Any Melee weapon (except Club, Greatclub, Quarterstaff, and Whip), Medium armor (except Hide), Heavy armor, Ball Bearings, Bucket, Caltrops, Chain, Crowbar, Firearm Bullets, Grappling Hook, Iron Pot, Iron Spikes, Sling Bullets |
| Tinker's Tools | Dexterity | 10 lb. | 50 GP | Assemble a Tiny item composed of scrap, which falls apart in 1 minute (DC 20) | Musket, Pistol, Bell, Bullseye Lantern, Flask, Hooded Lantern, Hunting Trap, Lock, Manacles, Mirror, Shovel, Signal Whistle, Tinderbox |
| Weaver's Tools | Dexterity | 5 lb. | 1 GP | Mend a tear in clothing (DC 10), or sew a Tiny design (DC 10) | Padded Armor, Basket, Bedroll, Blanket, Fine Clothes, Net, Robe, Rope, Sack, String, Tent, Traveler's Clothes |
| Woodcarver's Tools | Dexterity | 5 lb. | 1 GP | Carve a pattern in wood (DC 10) | Club, Greatclub, Quarterstaff, Ranged weapons (except Pistol, Musket, and Sling), Arcane Focus, Arrows, Bolts, Druidic Focus, Ink Pen, Needles |

## Other Tools

Physical page 94.

| Tool | Ability | Weight | Cost | Utilize | Craft / Variants |
| --- | --- | --- | --- | --- | --- |
| Disguise Kit | Charisma | 3 lb. | 25 GP | Apply makeup (DC 10) | Costume |
| Forgery Kit | Dexterity | 5 lb. | 15 GP | Mimic 10 or fewer words of someone else's handwriting (DC 15), or duplicate a wax seal (DC 20) | — |
| Gaming Set | Wisdom | — | Varies | Discern whether someone is cheating (DC 10), or win the game (DC 20) | Dice (1 SP), dragonchess (1 GP), playing cards (5 SP), three-dragon ante (1 GP) |
| Herbalism Kit | Intelligence | 3 lb. | 5 GP | Identify a plant (DC 10) | Antitoxin, Candle, Healer's Kit, Potion of Healing |
| Musical Instrument | Charisma | Varies | Varies | Play a known tune (DC 10), or improvise a song (DC 15) | Bagpipes (30 GP, 6 lb.), drum (6 GP, 3 lb.), dulcimer (25 GP, 10 lb.), flute (2 GP, 1 lb.), horn (3 GP, 2 lb.), lute (35 GP, 2 lb.), lyre (30 GP, 2 lb.), pan flute (12 GP, 2 lb.), shawm (2 GP, 1 lb.), viol (30 GP, 1 lb.) |
| Navigator's Tools | Wisdom | 2 lb. | 25 GP | Plot a course (DC 10), or determine position by stargazing (DC 15) | — |
| Poisoner's Kit | Intelligence | 2 lb. | 50 GP | Detect a poisoned object (DC 10) | Basic Poison |
| Thieves' Tools | Dexterity | 1 lb. | 25 GP | Pick a lock (DC 15), or disarm a trap (DC 15) | — |

## Suggested purchase fields

```json
{
  "kind": "item-cost-weight",
  "cost": "1 SP",
  "weight": null
}
```

Gaming-set Elements are proficiency identities. They are not also `item` Elements in [tools.json](./tools.json).
