# Armor

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical page 92.

The armor parser allows only `kind`, `armorClass`, and optional `dexterity: "full"`. It cannot express Dexterity modifier (max 2), Strength, Stealth, don/doff time, cost, or weight.

Physical page 92:

> The table's Armor Class column tells you what your base AC is when you wear a type of armor. For example, if you wear Leather Armor, your base AC is 11 plus your Dexterity modifier, whereas your AC is 16 in Chain Mail.

> If the table shows a Strength score in the Strength column for an armor type, that armor reduces the wearer's speed by 10 feet unless the wearer has a Strength score equal to or higher than the listed score.

> If the table shows "Disadvantage" in the Stealth column for an armor type, the wearer has Disadvantage on Dexterity (Stealth) checks.

> If you wear Light, Medium, or Heavy armor and lack training with it, you have Disadvantage on any D20 Test that involves Strength or Dexterity, and you can't cast spells.

Light armor in `armor.json` uses `armorClass` plus `dexterity: "full"`. Medium and Heavy armor omit `dexterity`.

## Armor table

Physical page 92.

### Light Armor (1 Minute to Don or Doff)

| Armor | Armor Class (AC) | Strength | Stealth | Weight | Cost |
| --- | --- | --- | --- | --- | --- |
| Padded Armor | 11 + Dex modifier | — | Disadvantage | 8 lb. | 5 GP |
| Leather Armor | 11 + Dex modifier | — | — | 10 lb. | 10 GP |
| Studded Leather Armor | 12 + Dex modifier | — | — | 13 lb. | 45 GP |

### Medium Armor (5 Minutes to Don and 1 Minute to Doff)

| Armor | Armor Class (AC) | Strength | Stealth | Weight | Cost |
| --- | --- | --- | --- | --- | --- |
| Hide Armor | 12 + Dex modifier (max 2) | — | — | 12 lb. | 10 GP |
| Chain Shirt | 13 + Dex modifier (max 2) | — | — | 20 lb. | 50 GP |
| Scale Mail | 14 + Dex modifier (max 2) | — | Disadvantage | 45 lb. | 50 GP |
| Breastplate | 14 + Dex modifier (max 2) | — | — | 20 lb. | 400 GP |
| Half Plate Armor | 15 + Dex modifier (max 2) | — | Disadvantage | 40 lb. | 750 GP |

### Heavy Armor (10 Minutes to Don and 5 Minutes to Doff)

| Armor | Armor Class (AC) | Strength | Stealth | Weight | Cost |
| --- | --- | --- | --- | --- | --- |
| Ring Mail | 14 | — | Disadvantage | 40 lb. | 30 GP |
| Chain Mail | 16 | Str 13 | Disadvantage | 55 lb. | 75 GP |
| Splint Armor | 17 | Str 15 | Disadvantage | 60 lb. | 200 GP |
| Plate Armor | 18 | Str 15 | Disadvantage | 65 lb. | 1,500 GP |
