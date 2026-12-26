import type { CharacterCardData } from "ui-framework"

function character(
  name: string,
  build: string,
  portrait: string,
  [ac, hp, speed]: [ac: number, hp: number, speed: number]
): CharacterCardData {
  return {
    id: name.toLowerCase().replace(/[^a-z]+/g, "-"),
    name,
    build,
    portrait: `/portraits/${portrait}`,
    stats: [
      { label: "AC", value: `${ac}` },
      { label: "HP", value: `${hp}` },
      { label: "Speed", value: `${speed} ft` },
    ],
  }
}

/** The first four match the original Character Grid example. */
export const exampleCharacters = [
  character("Drizzt Do'Urden", "Level 11 Gloom Stalker Ranger", "portrait-10.png", [17, 93, 40]),
  character("Catti-brie", "Level 10 Arcane Archer Fighter", "portrait-4.jpg", [16, 84, 30]),
  character("Bruenor Battlehammer", "Level 10 Champion Fighter", "portrait-15.png", [19, 104, 30]),
  character("Jarlaxle Baenre", "Level 11 Swashbuckler Rogue", "portrait-1.jpg", [18, 80, 30]),
  character("Kaelen Thorne", "Level 5 Hunter Ranger", "portrait-11.png", [15, 44, 30]),
  character("Ysolde Frost", "Level 8 Oath of Vengeance Paladin", "portrait-12.png", [18, 68, 30]),
  character("Brannoc Ember", "Level 6 Berserker Barbarian", "portrait-13.png", [14, 65, 40]),
  character("Aldric Vane", "Level 7 Battle Master Fighter", "portrait-14.png", [18, 60, 30]),
  character("Tzila Redbraid", "Level 4 Zealot Barbarian", "portrait-16.jpg", [15, 41, 30]),
  character("Seraphine Aurelle", "Level 9 Light Domain Cleric", "portrait-18.png", [17, 66, 30]),
  character("Vaelis Nightwind", "Level 12 Fiend Warlock", "portrait-19.png", [15, 87, 30]),
  character("Rhazgar", "Level 3 Draconic Sorcerer", "portrait-2.jpg", [13, 23, 30]),
  character("Osric Greymantle", "Level 14 Evoker Wizard", "portrait-7.jpg", [13, 86, 30]),
  character("Lenna Rosethorn", "Level 2 Wizard", "portrait-8.jpg", [12, 14, 30]),
  character("Nyxara", "Level 10 Great Old One Warlock", "portrait-9.jpg", [14, 73, 30]),
]
