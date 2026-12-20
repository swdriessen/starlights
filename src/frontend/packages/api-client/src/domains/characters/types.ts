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
