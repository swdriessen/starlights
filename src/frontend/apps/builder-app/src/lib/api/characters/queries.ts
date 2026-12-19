import { useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from "@tanstack/react-query";
import {
  characterQueryKeys,
  characterQueryOptions,
  updateAdditionalAbilityScore,
  updateBaseAbilityScore,
  type AbilityScore,
  type AbilityScores,
  type CharacterCard,
  type CharacterCards,
  type CharacterDetails,
  type CharacterDetailsResponse,
  type CharacterPortraitOption,
  type CharacterPortraitOptions,
  type UpdateAbilityScoreRequest,
  type UpdateAbilityScoreResponse,
} from "@starlights/api-client";
import { apiClient } from "@/lib/api-client";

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

export function useAbilityScores(characterId: string): UseQueryResult<AbilityScores, Error> {
  return useQuery({ ...opts.abilityScores(characterId), staleTime: 60_000, refetchOnWindowFocus: false });
}

export function useUpdateBaseAbilityScore(characterId: string): UseMutationResult<UpdateAbilityScoreResponse, Error, UpdateAbilityScoreRequest> {
  const qc = useQueryClient();
  return useMutation<UpdateAbilityScoreResponse, Error, UpdateAbilityScoreRequest>({
    mutationFn: ({ abilityScoreId, value }) => updateBaseAbilityScore(apiClient, characterId, abilityScoreId, value),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: characterQueryKeys.abilityScores(characterId) }).catch(() => {});
    },
  });
}

export function useUpdateAdditionalAbilityScore(characterId: string): UseMutationResult<UpdateAbilityScoreResponse, Error, UpdateAbilityScoreRequest> {
  const qc = useQueryClient();
  return useMutation<UpdateAbilityScoreResponse, Error, UpdateAbilityScoreRequest>({
    mutationFn: ({ abilityScoreId, value }) => updateAdditionalAbilityScore(apiClient, characterId, abilityScoreId, value),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: characterQueryKeys.abilityScores(characterId) }).catch(() => {});
    },
  });
}
