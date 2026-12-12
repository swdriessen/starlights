# Languages

Physical PDF pages: 20–21 (`assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`). Extracted with pypdf.

`languages.json` lists each Standard and Rare table language as a `language` element. `character.json` grants Common and selects two Standard languages other than Common.

## Expressed

Physical page 20:

> Your character knows at least three languages: Common plus two languages you roll or choose from the Standard Languages table.

> Every player character knows Common.

Standard Languages table (physical page 20): Common, Common Sign Language, Draconic, Dwarvish, Elvish, Giant, Gnomish, Goblin, Halfling, Orc.

Rare Languages table (physical page 20): Abyssal, Celestial, Deep Speech, Druidic, Infernal, Primordial, Sylvan, Thieves’ Cant, Undercommon.

## Not expressed

Physical page 20:

> Knowledge of a language means your character can communicate in it, read it, and write it.

> The Rare Languages table lists languages that are either secret or derived from other planes of existence and thus less widespread in the worlds of the Material Plane. Some features let a character learn a rare language.

> Primordial includes the Aquan, Auran, Ignan, and Terran dialects. Creatures that know one of these dialects can communicate with those that know a different one.

starlights-content/1 has no dialect or literacy fields. Aquan, Auran, Ignan, and Terran are not separate catalog languages.

## Suggested JSON

```json
{
  "id": "srd521:language:primordial",
  "name": "Primordial",
  "type": "language",
  "properties": [
    {
      "kind": "language-dialects",
      "dialects": ["Aquan", "Auran", "Ignan", "Terran"],
      "mutualIntelligibility": true
    }
  ]
}
```
