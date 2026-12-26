# Sizes

Physical PDF pages: 83–86, 188 (`assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`). Extracted with pypdf.

`sizes.json` includes Medium and Small only. SRD species on physical pages 83–86 use those playable sizes. Human and Tiefling choose Medium or Small. Goliath Large Form is a species trait, not a playable size Element.

## Expressed

Physical page 83–84:

> Your character’s species determines the character’s size. Individuals within a species cover a wide range of heights, and some species include such diversity of size that you can choose whether your character is Small or Medium.

Playable species sizes: Dragonborn Medium; Dwarf Medium; Elf Medium; Gnome Small; Goliath Medium; Halfling Small; Human Medium or Small; Orc Medium; Tiefling Medium or Small.

## Not expressed

Physical page 188:

> A creature or an object belongs to a size category: Tiny, Small, Medium, Large, Huge, or Gargantuan. A creature’s size determines how much space the creature occupies in combat. An object’s size affects its Hit Points.

Physical page 86:

> Large Form. Starting at character level 5, you can change your size to Large as a Bonus Action if you’re in a big enough space.

Tiny, Large, Huge, and Gargantuan are not playable size Elements here.

## Suggested JSON

```json
{
  "id": "srd521:size:large",
  "name": "Large",
  "type": "size",
  "ruleset": "DND5E5",
  "source": "source:srd-5.2.1",
  "rules": []
}
```
