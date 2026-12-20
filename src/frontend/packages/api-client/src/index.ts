// --- HTTP Client ---
export { createApiClient } from "./client/generated-client";
export type { paths, components, operations } from "./generated/schema";
export { createHttpClient } from "./client/http-client.ts";
export { ApiError } from "./client/api-error.ts";
export type { ClientConfig, RequestOptions } from "./client/types.ts";
export type { HttpClient } from "./client/http-client.ts";

// --- Characters domain ---
export {
  getCharacterDetails,
  getCharacters,
} from "./domains/characters/endpoints.ts";
export { characterQueryKeys } from "./domains/characters/query-keys.ts";
export { characterQueryOptions } from "./domains/characters/query-options.ts";
export type {
  CharacterCard,
  CharacterCards,
  CharacterDetails,
  CharacterDetailsResponse,
} from "./domains/characters/types.ts";
