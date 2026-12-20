import type { HttpClient } from "../../client/http-client.ts";
import type { RequestOptions } from "../../client/types.ts";
import type {
  CharacterCards,
  CharacterDetailsResponse,
} from "./types.ts";

export function getCharacters(client: HttpClient, options?: RequestOptions): Promise<CharacterCards> {
  return client.get<CharacterCards>("/api/characters", options);
}

export function getCharacterDetails(client: HttpClient, characterId: string, options?: RequestOptions): Promise<CharacterDetailsResponse> {
  return client.get<CharacterDetailsResponse>(`/api/characters/${encodeURIComponent(characterId)}`, options);
}

