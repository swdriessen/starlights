# SRD 5.2.1 catalog (`srd521`)

Declarative DND5E5 content for prototype catalog work. Pack identity is `srd521` version `3.0.0`. The host composes these fragments and offers `srd521:character:adventurer` as a Character creation option. This folder is not the host-bound Human Fighter/Soldier journey in [AuthoredFighter](../AuthoredFighter/).

## Source

Mechanics and lists come from [SRD_CC_v5.2.1.pdf](../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf) (physical PDF pages). The pack uses the SRD 5.2.1 CC BY 4.0 attribution in [manifest.json](./manifest.json).

## Layout

| Folder | Contents |
| --- | --- |
| [core/](./core/) | Character envelope, abilities, skills, saving throws, languages, sizes |
| [species/](./species/) | One file per SRD species |
| [backgrounds/](./backgrounds/) | One file per SRD background |
| [classes/](./classes/) | One file per SRD class |
| [feats/](./feats/) | Origin, general, fighting style, and epic boon feats |
| [equipment/](./equipment/) | Weapons, weapon masteries, armor, shields, ammunition, packs, gear, tools, mounts |
| [spells/](./spells/) | Unmodeled spell catalog notes |
| [magic-items/](./magic-items/) | Unmodeled magic-item notes |
| [monsters/](./monsters/) | Unmodeled monster notes |
| [conditions/](./conditions/) | Unmodeled condition notes |
| [rules/](./rules/) | Playing-the-game and glossary notes that are not Elements |

Compose fragments listed in [manifest.json](./manifest.json) with `tools/compose-content-pack.mjs`. JSON fragments contain only an `elements` array. Adjacent Markdown records SRD facts that current `starlights-content/1` declarations cannot express, plus a suggested JSON shape.
