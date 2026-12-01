import type { components } from "@starlights/api-client";
import { generatedApi } from "@/lib/api-client";
import { CharacterBuildApiError } from "./character-build-api";
import { readRevision } from "./reliable-edit-state";
import { validateDndEnvelope } from "./dnd-envelope";

export type HitPointMethod = components["schemas"]["FighterHitPointGainMethod"];
export type HitPointGainRequest = components["schemas"]["FighterHitPointGainRequest"];
export type HitPointCorrectionRequest = components["schemas"]["FighterGainCorrectionRequest"];
export type HitPointOperation = components["schemas"]["DndHitPointOperationResponse"] & {
  build: ReturnType<typeof validateDndEnvelope>;
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function readLifecycleState(value: unknown): components["schemas"]["DndHitPointOperationState"] | null {
  switch (value) {
    case "preview-ready": case "preview-stale": case "preview-cancelled": case "accepted": return value;
    default: return null;
  }
}

function readProcessingStatus(value: unknown): "pending" | "ready" | "failed" | null | undefined {
  if (value === null) return null;
  if (value === "pending" || value === "ready" || value === "failed") return value;
  return undefined;
}

function readOperation(value: unknown): HitPointOperation {
  if (!isRecord(value) || typeof value.operationId !== "string" || !Array.isArray(value.gains)
    || typeof value.expectedRevision !== "number" || !Number.isSafeInteger(value.expectedRevision)
    || !(value.acceptedRevision === null
      || (typeof value.acceptedRevision === "number" && Number.isSafeInteger(value.acceptedRevision)))) {
    throw new Error("The Hit Point operation response is incomplete or invalid.");
  }

  const lifecycleState = readLifecycleState(value.lifecycleState);
  const processingStatus = readProcessingStatus(value.processingStatus);
  if (lifecycleState === null || processingStatus === undefined)
    throw new Error("The Hit Point operation response has an unsupported state.");
  const accepted = lifecycleState === "accepted";
  if (accepted !== (value.acceptedRevision !== null) || accepted !== (processingStatus !== null)) {
    throw new Error("The Hit Point operation response has inconsistent acceptance and processing state.");
  }

  const expectedRevision = readRevision(value.expectedRevision);
  const acceptedRevision = value.acceptedRevision === null ? null : readRevision(value.acceptedRevision);
  if (acceptedRevision !== null && acceptedRevision <= expectedRevision) {
    throw new Error("The accepted Hit Point operation revision is invalid.");
  }

  const build = validateDndEnvelope(value.build);
  const gains: HitPointOperation["gains"] = value.gains.map((gain) => {
    if (!isRecord(gain)
      || typeof gain.classLevel !== "number" || !Number.isSafeInteger(gain.classLevel) || gain.classLevel < 1 || gain.classLevel > 20
      || typeof gain.method !== "string" || !["starting", "fixed", "application-roll", "physical-roll"].includes(gain.method)
      || !(gain.rawInput === null || (typeof gain.rawInput === "number" && Number.isSafeInteger(gain.rawInput) && gain.rawInput >= 1 && gain.rawInput <= 10))
      || !(gain.gainId === null || typeof gain.gainId === "string")
      || !(gain.acceptedBase === null || (typeof gain.acceptedBase === "number" && Number.isSafeInteger(gain.acceptedBase) && gain.acceptedBase >= 1))) {
      throw new Error("The Hit Point operation contains an invalid gain result.");
    }
    return {
      classLevel: gain.classLevel,
      method: gain.method,
      rawInput: gain.rawInput,
      gainId: gain.gainId,
      acceptedBase: gain.acceptedBase,
    };
  });

  return {
    operationId: value.operationId,
    lifecycleState,
    expectedRevision,
    acceptedRevision,
    processingStatus,
    build,
    gains,
  };
}

async function operationResult(data: unknown, response: Response, error: unknown) {
  if (!response.ok) throw new CharacterBuildApiError(response, error);
  return readOperation(data);
}

export async function submitHitPointGains(
  characterId: string,
  request: components["schemas"]["FighterHitPointLevelEditRequest"],
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/gains", {
    params: { path: { characterId } }, body: request,
  });
  return operationResult(data, response, error);
}

export async function previewHitPointGains(
  characterId: string,
  request: components["schemas"]["FighterHitPointLevelEditRequest"],
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/gains/preview", {
    params: { path: { characterId } }, body: request,
  });
  return operationResult(data, response, error);
}

export async function correctHitPointGain(
  characterId: string,
  request: HitPointCorrectionRequest,
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/gains/corrections", {
    params: { path: { characterId } }, body: request,
  });
  return operationResult(data, response, error);
}

export async function previewHitPointCorrection(
  characterId: string,
  request: HitPointCorrectionRequest,
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/gains/corrections/preview", {
    params: { path: { characterId } }, body: request,
  });
  return operationResult(data, response, error);
}

export async function confirmHitPointOperation(
  characterId: string,
  operationId: string,
  request: components["schemas"]["FighterPreviewLifecycleRequest"],
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/operations/{operationId}/confirm", {
    params: { path: { characterId, operationId } }, body: request,
  });
  return operationResult(data, response, error);
}

export async function cancelHitPointOperation(
  characterId: string,
  operationId: string,
  request: components["schemas"]["FighterPreviewLifecycleRequest"],
) {
  const { data, response, error } = await generatedApi.POST("/api/characters/{characterId}/advancement/operations/{operationId}/cancel", {
    params: { path: { characterId, operationId } }, body: request,
  });
  return operationResult(data, response, error);
}
