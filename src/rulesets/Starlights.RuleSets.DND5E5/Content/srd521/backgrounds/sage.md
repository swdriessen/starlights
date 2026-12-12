# Sage

Source: SRD 5.2.1, physical PDF page 83.

`sage.json` models ability-score choices, Arcana, History, Calligrapher’s Supplies, Magic Initiate, and equipment packages A or B. The following SRD facts are not expressed there.

## Ability Scores

Ability Scores: Constitution, Intelligence, Wisdom

A background lists three of your character’s ability scores. Increase one by 2 and another one by 1, or increase all three by 1. None of these increases can raise a score above 20.

## Feat

Feat: Magic Initiate (Wizard) (see “Feats”)

`sage.json` grants `srd521:origin-feat:magic-initiate` without locking the Wizard spell list.

Suggested JSON:

```json
{
  "id": "feat",
  "kind": "grant",
  "target": "srd521:origin-feat:magic-initiate"
}
```

## Equipment

Equipment: Choose A or B: (A) Quarterstaff, Calligrapher’s Supplies, Book (history), Parchment (8 sheets), Robe, 8 GP; or (B) 50 GP
