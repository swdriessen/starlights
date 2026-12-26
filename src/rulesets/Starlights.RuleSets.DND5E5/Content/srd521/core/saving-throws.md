# Saving throws

Physical PDF pages: 7, 9, 22 (`assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf`). Extracted with pypdf.

`saving-throws.json` applies only the ability modifier. Class files add Proficiency Bonus as a separate increase. Combining both on the class as `{ability}.modifier + proficiency-bonus` would double the modifier once these elements are granted.

## Expressed

Physical page 22:

> Some players also like to note the modifier for saving throws they’re not proficient in, which is just the relevant ability modifier.

## Not expressed on these elements

Physical page 7:

> You add your Proficiency Bonus to your saving throw if you have proficiency in that kind of save.

Physical page 9:

> Each class gives proficiency in at least two saving throws, representing that class’s training in evading or resisting certain threats. Wizards, for example, are proficient in Intelligence and Wisdom saves; they train to resist mental assault.

Physical page 22:

> For the saving throws you have proficiency in, add your Proficiency Bonus to the appropriate ability modifier and note the total.

## Suggested JSON

Class files (not authored here) add Proficiency Bonus only:

```json
{
  "id": "strength-save-proficiency",
  "kind": "statistic",
  "target": {
    "subject": "character",
    "statistic": "strength.save"
  },
  "operation": "increase",
  "value": "proficiency-bonus"
}
```
