import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import {
  characterQueryOptions,
  type CharacterCard,
  type CharacterCards,
  type CharacterDetails,
  type CharacterDetailsResponse,
  type CharacterPortraitOption,
  type CharacterPortraitOptions,
} from "@starlights/api-client";
import { apiClient } from "@/lib/api-client";

export type {
  CharacterCard,
  CharacterCards,
  CharacterDetails,
  CharacterDetailsResponse,
  CharacterPortraitOption,
  CharacterPortraitOptions,
};

const opts = characterQueryOptions(apiClient);

export function useCharacterPortraitOptions(): UseQueryResult<CharacterPortraitOptions, Error> {
  return useQuery({ ...opts.portraitOptions(), staleTime: Infinity, refetchOnWindowFocus: false });
}

export function useCharacterCards(): UseQueryResult<CharacterCards, Error> {
  return useQuery({ ...opts.list(), staleTime: 5_000, refetchOnWindowFocus: true });
}

export function useCharacterDetails(characterId: string): UseQueryResult<CharacterDetailsResponse, Error> {
  return useQuery({ ...opts.detail(characterId), staleTime: 60_000, refetchOnWindowFocus: false });
}
