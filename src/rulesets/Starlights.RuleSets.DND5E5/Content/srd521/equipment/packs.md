# Adventuring packs

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical pages 95–99 (Adventuring Gear table on page 95; pack descriptions on pages 96–99). Extraction: pypdf with Python 3.13.

`starlights-content/1` has no nested-contents property. Adventuring packs are inventory-only items, not `starting-package` Elements. Class and background packages belong in class and background fragments.

`srd521:item:dungeoneers-pack` reuses the AuthoredFighter identity.

## Cost and weight

Physical page 95.

| Item | Weight | Cost |
| --- | --- | --- |
| Burglar's Pack | 42 lb. | 16 GP |
| Diplomat's Pack | 39 lb. | 39 GP |
| Dungeoneer's Pack | 55 lb. | 12 GP |
| Entertainer's Pack | 58½ lb. | 40 GP |
| Explorer's Pack | 55 lb. | 10 GP |
| Priest's Pack | 29 lb. | 33 GP |
| Scholar's Pack | 22 lb. | 40 GP |

## Suggested nested contents

Unsupported suggested shape for a future contents contract. Quantities follow the SRD pack lists.

```json
{
  "kind": "pack-contents",
  "items": [
    { "target": "srd521:item:backpack", "quantity": 1 },
    { "target": "srd521:item:ball-bearings", "quantity": 1 },
    { "target": "srd521:item:bell", "quantity": 1 },
    { "target": "srd521:item:candle", "quantity": 10 },
    { "target": "srd521:item:crowbar", "quantity": 1 },
    { "target": "srd521:item:hooded-lantern", "quantity": 1 },
    { "target": "srd521:item:oil", "quantity": 7 },
    { "target": "srd521:item:rations", "quantity": 5 },
    { "target": "srd521:item:rope", "quantity": 1 },
    { "target": "srd521:item:tinderbox", "quantity": 1 },
    { "target": "srd521:item:waterskin", "quantity": 1 }
  ]
}
```

| Pack | Suggested `items` |
| --- | --- |
| Burglar's Pack | Backpack 1, Ball Bearings 1, Bell 1, Candle 10, Crowbar 1, Hooded Lantern 1, Oil 7, Rations 5, Rope 1, Tinderbox 1, Waterskin 1 |
| Diplomat's Pack | Chest 1, Fine Clothes 1, Ink 1, Ink Pen 5, Lamp 1, Map or Scroll Case 2, Oil 4, Paper 5, Parchment 5, Perfume 1, Tinderbox 1 |
| Dungeoneer's Pack | Backpack 1, Caltrops 1, Crowbar 1, Oil 2, Rations 10, Rope 1, Tinderbox 1, Torch 10, Waterskin 1 |
| Entertainer's Pack | Backpack 1, Bedroll 1, Bell 1, Bullseye Lantern 1, Costume 3, Mirror 1, Oil 8, Rations 9, Tinderbox 1, Waterskin 1 |
| Explorer's Pack | Backpack 1, Bedroll 1, Oil 2, Rations 10, Rope 1, Tinderbox 1, Torch 10, Waterskin 1 |
| Priest's Pack | Backpack 1, Blanket 1, Holy Water 1, Lamp 1, Rations 7, Robe 1, Tinderbox 1 |
| Scholar's Pack | Backpack 1, Book 1, Ink 1, Ink Pen 1, Lamp 1, Oil 10, Parchment 10, Tinderbox 1 |

"7 flasks of Oil" and "5 days of Rations" are counted as Oil ×7 and Rations ×5. There is no contents property on the pack Elements in [packs.json](./packs.json).
