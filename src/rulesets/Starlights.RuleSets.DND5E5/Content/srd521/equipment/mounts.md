# Mounts and vehicles

Source: [SRD_CC_v5.2.1.pdf](../../../../../../../assets/rulesets/DND5E5/SRD_CC_v5.2.1.pdf), physical pages 100–101. Extraction: pypdf with Python 3.13.

No mount or vehicle mechanic contract is registered. Entries in [mounts.json](./mounts.json) are inventory-only items. Speed, carrying capacity, crew, passengers, cargo, AC, HP, and damage threshold are recorded here.

A mount can help you move more quickly through the wilderness, but its primary purpose is to carry gear that would otherwise slow you down. The Mounts and Other Animals table shows each animal's carrying capacity. See "Monsters" for the animals' stat blocks.

## Mounts and Cargo

Physical page 100.

An animal pulling a carriage, cart, chariot, sled, or wagon can move weight up to five times its base carrying capacity, including the weight of the vehicle. If multiple animals pull the same vehicle, add their carrying capacities together.

## Barding

Physical page 100.

Barding is armor designed for a mount. Any type of armor on the Armor table in "Equipment" can be purchased as barding. The cost is four times the normal cost, and it weighs twice as much.

Barding is not a separate item list in [mounts.json](./mounts.json).

## Mounts and Other Animals

Physical page 100.

| Item | Carrying Capacity | Cost |
| --- | --- | --- |
| Camel | 450 lb. | 50 GP |
| Elephant | 1,320 lb. | 200 GP |
| Horse, Draft | 540 lb. | 50 GP |
| Horse, Riding | 480 lb. | 75 GP |
| Mastiff | 195 lb. | 25 GP |
| Mule | 420 lb. | 8 GP |
| Pony | 225 lb. | 30 GP |
| Warhorse | 540 lb. | 400 GP |

```json
{
  "kind": "mount-capacity",
  "carryingCapacity": "450 lb."
}
```

## Tack, Harness, and Drawn Vehicles

Physical page 100.

| Item | Weight | Cost |
| --- | --- | --- |
| Carriage | 600 lb. | 100 GP |
| Cart | 200 lb. | 15 GP |
| Chariot | 100 lb. | 250 GP |
| Feed per day | 10 lb. | 5 CP |
| Exotic Saddle | 40 lb. | 60 GP |
| Military Saddle | 30 lb. | 20 GP |
| Riding Saddle | 25 lb. | 10 GP |
| Sled | 300 lb. | 20 GP |
| Stabling per day | — | 5 SP |
| Wagon | 400 lb. | 35 GP |

## Airborne and Waterborne Vehicles

Physical page 101. Speed, crew, passengers, cargo, AC, HP, and damage threshold notes are on physical pages 100–101.

| Ship | Speed | Crew | Passengers | Cargo (Tons) | AC | HP | Damage Threshold | Cost |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Airship | 8 mph | 10 | 20 | 1 | 13 | 300 | — | 40,000 GP |
| Galley | 4 mph | 80 | — | 150 | 15 | 500 | 20 | 30,000 GP |
| Keelboat | 1 mph | 1 | 6 | 1/2 | 15 | 100 | 10 | 3,000 GP |
| Longship | 3 mph | 40 | 150 | 10 | 15 | 300 | 15 | 10,000 GP |
| Rowboat | 1½ mph | 1 | 3 | — | 11 | 50 | — | 50 GP |
| Sailing Ship | 2 mph | 20 | 20 | 100 | 15 | 300 | 15 | 10,000 GP |
| Warship | 2½ mph | 60 | 60 | 200 | 15 | 500 | 20 | 25,000 GP |

```json
{
  "kind": "vehicle-statistics",
  "speed": "8 mph",
  "crew": 10,
  "passengers": 20,
  "cargoTons": 1,
  "armorClass": 13,
  "hitPoints": 300,
  "damageThreshold": null,
  "cost": "40,000 GP"
}
```

A Rowboat can be carried and weighs 100 pounds.

Lifestyle expenses, food, drink, lodging, and hirelings begin on physical page 101 and are outside this fragment.
