// --- HTTP Client ---
export { createApiClient } from "./client/generated-client";
export type { paths, components, operations } from "./generated/schema";
export { createHttpClient } from "./client/http-client.ts";
export { ApiError } from "./client/api-error.ts";
export type { ClientConfig, RequestOptions } from "./client/types.ts";
export type { HttpClient } from "./client/http-client.ts";

// --- Platform domain ---
export { getPlatformStatus } from "./domains/platform/endpoints.ts";
export { platformQueryKeys } from "./domains/platform/query-keys.ts";
export { platformQueryOptions } from "./domains/platform/query-options.ts";
export type { Status } from "./domains/platform/types.ts";

// --- Characters domain ---
export {
  getAbilityScores,
  getCharacterDetails,
  getCharacterPortraitOptions,
  getCharacters,
  updateAdditionalAbilityScore,
  updateBaseAbilityScore,
} from "./domains/characters/endpoints.ts";
export { characterQueryKeys } from "./domains/characters/query-keys.ts";
export { characterQueryOptions } from "./domains/characters/query-options.ts";
export type {
  AbilityScore,
  AbilityScores,
  CharacterCard,
  CharacterCards,
  CharacterDetails,
  CharacterDetailsResponse,
  CharacterPortraitOption,
  CharacterPortraitOptions,
  UpdateAbilityScoreRequest,
  UpdateAbilityScoreResponse,
} from "./domains/characters/types.ts";
