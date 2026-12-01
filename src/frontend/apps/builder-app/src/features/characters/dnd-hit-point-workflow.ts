import type { HitPointGainRequest, HitPointMethod, HitPointOperation } from "./dnd-hit-point-api";

export const hitPointMethodOptions: { value: HitPointMethod; label: string }[] = [
  { value: "fixed", label: "Fixed" },
  { value: "physical-roll", label: "Physical die (reported)" },
  { value: "application-roll", label: "Application roll (server generated)" },
];

export function makeHitPointGain(
  classLevel: number,
  method: HitPointMethod,
  rawInput: string,
): HitPointGainRequest | null {
  if (!Number.isSafeInteger(classLevel) || classLevel < 2 || classLevel > 20) return null;
  if (method === "fixed" || method === "application-roll")
    return rawInput === "" ? { classLevel, method, rawInput: null } : null;
  if (method !== "physical-roll" || !/^(?:[1-9]|10)$/.test(rawInput)) return null;
  return { classLevel, method, rawInput: Number(rawInput) };
}

export function requiresHitPointPreview(gains: HitPointGainRequest[]) {
  return gains.some((gain) => gain.method === "application-roll");
}

export type HitPointOperationViewState =
  | "preview-ready" | "stale" | "cancelled" | "accepted";

export function hitPointOperationViewState(operation: HitPointOperation, savedRevision: number): HitPointOperationViewState {
  if (operation.lifecycleState === "accepted") return "accepted";
  if (operation.lifecycleState === "preview-stale") return "stale";
  if (operation.lifecycleState === "preview-cancelled") return "cancelled";
  return operation.expectedRevision === savedRevision ? "preview-ready" : "stale";
}

export function operationStatusText(operation: HitPointOperation, viewState: HitPointOperationViewState): string {
  if (viewState === "preview-ready") return "Preview ready — no Hit Point change has been accepted.";
  if (viewState === "stale") return "Preview stale — saved state changed. Nothing from this preview was accepted.";
  if (viewState === "cancelled") return "Preview cancelled — no Hit Point change was accepted.";
  switch (operation.processingStatus) {
    case "pending": return `Accepted at revision ${operation.acceptedRevision}; calculation is processing.`;
    case "failed": return `Accepted at revision ${operation.acceptedRevision}; calculation failed. Check saved state before continuing.`;
    case "ready": return `Accepted at revision ${operation.acceptedRevision}; saved Hit Point history is ready.`;
    default: return `Accepted at revision ${operation.acceptedRevision}; processing status is unavailable.`;
  }
}
