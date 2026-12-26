import type { components } from "@starlights/api-client";
import { generatedApi } from "@/lib/api-client";
import { characterKey } from "./characters-api";
import { classifyApiFailure, readInteger, readRevision, type ClassifiedEditFailure } from "./reliable-edit-state";

type ApiCharacterBuild = components["schemas"]["CharacterBuildResponse"];
export type CharacterConflictProblem = components["schemas"]["CharacterConflictProblem"];
export type CharacterBuild = ReturnType<typeof result>;
export type AbilityMethod = "standard-array" | "point-buy" | "application-rolls" | "physical-dice";
export type CharacterEdit =
  | { kind: "name"; name: string }
  | { kind: "choice"; selectionId: string; answers: string[] }
  | { kind: "abilities"; inputs: Record<string, number> }
  | { kind: "ability-generation"; method: AbilityMethod; reroll: boolean; confirmReplacement: boolean }
  | { kind: "claim"; selectionId: string }
  | { kind: "equipment"; armorId: string | null; weaponId: string | null }
  | { kind: "navigation"; lastStageId: string }
  | { kind: "details"; concept: string | null; appearance: string | null; personality: string | null; backstory: string | null }
  | { kind: "sources"; sourceIds: string[] }
  | { kind: "character-option"; offerId: string; override: boolean | null };

export const characterBuildKey = (id: string) => [...characterKey(id), "build"] as const;

export class CharacterBuildApiError extends Error {
  readonly status: number;
  readonly contentType: string | null;
  readonly problem: unknown;
  readonly failure: ClassifiedEditFailure;

  constructor(response: Response, problem: unknown) {
    super(`HTTP ${response.status} ${response.statusText}`);
    this.name = "CharacterBuildApiError";
    this.status = response.status;
    this.contentType = response.headers.get("content-type");
    this.problem = problem;
    this.failure = classifyApiFailure(this.status, this.contentType, problem);
  }
}

function result(data: ApiCharacterBuild | undefined, response: Response, error: unknown) {
  if (!response.ok) throw new CharacterBuildApiError(response, error);
  if (!data || !data.status
    || !Array.isArray(data.selections) || !Array.isArray(data.abilities)
    || !Array.isArray(data.equipmentClaims) || !Array.isArray(data.ownedItems)
    || !Array.isArray(data.abilityInputOptions) || !Array.isArray(data.stages)
    || !Array.isArray(data.sources) || !Array.isArray(data.characterOptionGroups)
    || !Array.isArray(data.retainedAnswers) || !Array.isArray(data.completionIssues)
    || !Array.isArray(data.readinessIssues) || !data.content || !data.navigation
    || !data.navigation.details || !data.abilityGeneration
    || !data.selections.every((selection) => selection && Array.isArray(selection.answers) && Array.isArray(selection.options))
    || !data.characterOptionGroups.every((group) => group && Array.isArray(group.offers)))
    throw new Error("The Character build response is incomplete or has an invalid revision.");
  if (!["pending", "ready", "failed"].includes(data.status)
    || (data.status === "failed" && !data.failure)
    || (data.status !== "ready" && (data.sheet != null || data.sheetReady))
    || (data.sheetReady && data.sheet == null))
    throw new Error("The Character calculation response has inconsistent status or missing results.");
  return {
    ...data, revision: readRevision(data.revision),
    acceptedRevision: data.acceptedRevision == null ? data.acceptedRevision : readRevision(data.acceptedRevision),
    selections: data.selections.map((selection) => ({
      ...selection, count: selection.count == null ? null : readInteger(selection.count),
    })),
    abilityInputOptions: data.abilityInputOptions.map(readInteger),
    abilityGeneration: {
      ...data.abilityGeneration,
      method: readAbilityMethod(data.abilityGeneration.method),
      rolls: data.abilityGeneration.rolls.map((roll) => ({ dice: roll.dice.map(readInteger), total: readInteger(roll.total) })),
      pointsSpent: data.abilityGeneration.pointsSpent == null ? null : readInteger(data.abilityGeneration.pointsSpent),
      pointsRemaining: data.abilityGeneration.pointsRemaining == null ? null : readInteger(data.abilityGeneration.pointsRemaining),
    },
    abilities: data.abilities.map((ability) => ({
      ...ability,
      input: ability.input == null ? null : readInteger(ability.input),
      baseScore: readInteger(ability.baseScore),
      score: ability.score == null ? null : readInteger(ability.score),
      modifier: ability.modifier == null ? null : readInteger(ability.modifier),
      ordinaryScore: ability.ordinaryScore == null ? null : readInteger(ability.ordinaryScore),
      maximum: readInteger(ability.maximum),
    })),
    ownedItems: data.ownedItems.map((item) => ({ ...item, quantity: readInteger(item.quantity) })),
    sheet: data.sheet == null ? data.sheet : {
      ...data.sheet, gold: readInteger(data.sheet.gold),
      statistics: data.sheet.statistics.map((statistic) => ({ ...statistic, value: statistic.value == null ? null : readInteger(statistic.value) })),
      attacks: data.sheet.attacks.map((attack) => ({ ...attack, toHit: readInteger(attack.toHit) })),
    },
  };
}

function readAbilityMethod(value: string): AbilityMethod {
  switch (value) {
    case "standard-array": case "point-buy": case "application-rolls": case "physical-dice": return value;
    default: throw new Error("The Character response contains an unsupported ability generation method.");
  }
}

export async function getCharacterBuild(id: string, signal?: AbortSignal) {
  const { data, response, error } = await generatedApi.GET("/api/characters/{characterId}/build", {
    params: { path: { characterId: id } }, signal,
  });
  return result(data, response, error);
}

export async function submitCharacterEdit(id: string, edit: { operationId: string; expectedRevision: number; action: CharacterEdit }) {
  return submitGenericEdit(id, edit);
}

async function submitGenericEdit(id: string, edit: { operationId: string; expectedRevision: number;
  action: CharacterEdit }) {
  const params = { path: { characterId: id } };
  const common = { operationId: edit.operationId, expectedRevision: edit.expectedRevision };
  const action = edit.action;
  switch (action.kind) {
    case "name": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/name", { params, body: { ...common, name: action.name } });
      return result(data, response, error);
    }
    case "choice": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/choices", {
        params, body: { ...common, selectionId: action.selectionId, answers: action.answers },
      });
      return result(data, response, error);
    }
    case "abilities": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/ability-scores", { params, body: { ...common, inputs: action.inputs } });
      return result(data, response, error);
    }
    case "ability-generation": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/ability-generation", {
        params, body: { ...common, method: action.method, reroll: action.reroll, confirmReplacement: action.confirmReplacement },
      });
      return result(data, response, error);
    }
    case "claim": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/equipment-claims", {
        params, body: { ...common, selectionId: action.selectionId },
      });
      return result(data, response, error);
    }
    case "equipment": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/equipment", {
        params, body: { ...common, armorId: action.armorId, weaponId: action.weaponId },
      });
      return result(data, response, error);
    }
    case "navigation": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/navigation", {
        params, body: { ...common, lastStageId: action.lastStageId },
      });
      return result(data, response, error);
    }
    case "details": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/details", {
        params, body: { ...common, concept: action.concept, appearance: action.appearance,
          personality: action.personality, backstory: action.backstory },
      });
      return result(data, response, error);
    }
    case "sources": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/sources", {
        params, body: { ...common, sourceIds: action.sourceIds },
      });
      return result(data, response, error);
    }
    case "character-option": {
      const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/character-options", {
        params, body: { ...common, offerId: action.offerId, override: action.override },
      });
      return result(data, response, error);
    }
  }
}
