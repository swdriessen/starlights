// --- Character portrait ---

export type CharacterPortraitOption = {
  url: string;
  description: string;
};

export type CharacterPortraitOptions = {
  portraits: CharacterPortraitOption[];
};

// --- Character list ---

export type CharacterCard = {
  characterId: string;
  name: string;
  portraitUrl?: string;
  level: number;
  build: string;
  isFavorite: boolean;
};

export type CharacterCards = {
  characters: CharacterCard[];
};

// --- Character detail ---

export type CharacterDetails = {
  characterId: string;
  name: string;
  portraitUrl?: string;
  build: string;
  level: number;
  isFavorite: boolean;
};

export type CharacterDetailsResponse = {
  character: CharacterDetails;
};

// --- Ability scores ---

export type AbilityScore = {
  id: string;
  abilityScoreId: string;
  name: string;
  abbreviation: string;
  baseScore: number;
  additionalScore: number;
  calculatedScore: number;
  calculatedModifier: number;
};

export type AbilityScores = {
  abilityScores: AbilityScore[];
};

// --- Mutations: Ability score updates ---

export type UpdateAbilityScoreRequest = {
  abilityScoreId: string;
  value: number;
};

export type UpdateAbilityScoreResponse = AbilityScore;
