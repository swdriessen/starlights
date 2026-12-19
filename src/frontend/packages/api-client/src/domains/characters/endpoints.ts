import type { HttpClient } from "../../client/http-client.ts";
import type { RequestOptions } from "../../client/types.ts";
import type {
  AbilityScores,
  CharacterCards,
  CharacterDetailsResponse,
  CharacterPortraitOptions,
  UpdateAbilityScoreResponse,
} from "./types.ts";

export function getCharacters(client: HttpClient, options?: RequestOptions): Promise<CharacterCards> {
  return client.get<CharacterCards>("/api/characters", options);
}

export function getCharacterDetails(client: HttpClient, characterId: string, options?: RequestOptions): Promise<CharacterDetailsResponse> {
  return client.get<CharacterDetailsResponse>(`/api/characters/${encodeURIComponent(characterId)}`, options);
}

export function getCharacterPortraitOptions(client: HttpClient, options?: RequestOptions): Promise<CharacterPortraitOptions> {
  return client.get<CharacterPortraitOptions>("/api/characters/portrait-options", options);
}

export function getAbilityScores(client: HttpClient, characterId: string, options?: RequestOptions): Promise<AbilityScores> {
  return client.get<AbilityScores>(`/api/characters/${encodeURIComponent(characterId)}/ability-scores`, options);
}

export function updateBaseAbilityScore(
  client: HttpClient,
  characterId: string,
  abilityScoreId: string,
  value: number,
  options?: RequestOptions,
): Promise<UpdateAbilityScoreResponse> {
  return client.post<{ value: number }, UpdateAbilityScoreResponse>(
    `/api/characters/${encodeURIComponent(characterId)}/ability-scores/${encodeURIComponent(abilityScoreId)}/base`,
    { value },
    options,
  );
}

export function updateAdditionalAbilityScore(
  client: HttpClient,
  characterId: string,
  abilityScoreId: string,
  value: number,
  options?: RequestOptions,
): Promise<UpdateAbilityScoreResponse> {
  return client.post<{ value: number }, UpdateAbilityScoreResponse>(
    `/api/characters/${encodeURIComponent(characterId)}/ability-scores/${encodeURIComponent(abilityScoreId)}/additional`,
    { value },
    options,
  );
}
