import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import {
  characterQueryOptions,
  type CharacterCard,
  type CharacterCards,
  type CharacterDetails,
  type CharacterDetailsResponse,
} from "@starlights/api-client";
import { apiClient } from "@/lib/api-client";

export type {
  CharacterCard,
  CharacterCards,
  CharacterDetails,
  CharacterDetailsResponse,
};

const opts = characterQueryOptions(apiClient);

export function useCharacterCards(): UseQueryResult<CharacterCards, Error> {
  return useQuery({ ...opts.list(), staleTime: 5_000, refetchOnWindowFocus: true });
}

export function useCharacterDetails(characterId: string): UseQueryResult<CharacterDetailsResponse, Error> {
  return useQuery({ ...opts.detail(characterId), staleTime: 60_000, refetchOnWindowFocus: false });
}
