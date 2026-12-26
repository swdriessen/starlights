import { useCallback, useEffect, useReducer, useRef, useState } from "react";
import { CharacterBuildApiError } from "./character-build-api";
import {
  classifyApiFailure,
  editReducer,
  readProblemDetail,
  type AuthoritativeReadConflict,
  type EditFailureKind,
  type EditState,
  type RevisionSnapshot,
} from "./reliable-edit-state";

function failureMessage(kind: EditFailureKind, detail: string | null): string {
  switch (kind) {
    case "revision-conflict":
      return "This edit conflicts with a newer saved revision. Your input is preserved. Reload the latest revision, compare your changes, then explicitly reapply or discard them.";
    case "content-changed":
      return "The pinned content changed since this edit was prepared. Your input is preserved; reload and review the current options.";
    case "content-unavailable":
      return "The exact pinned content is unavailable. Your input is preserved; writes and reapplication are paused. No newer content was selected.";
    case "build-unsupported":
      return "This exact Character binding cannot support the build. Your input is preserved; writes and reapplication are paused.";
    case "saved-state-invalid":
      return "The saved Character state is invalid. Your input is preserved; writes and reapplication are paused. No saved state was repaired or replaced.";
    case "dependency-unavailable":
      return detail ?? "A required dependency is unavailable. Reload the current state and review the candidate reasons before trying again.";
    case "unknown-conflict":
      return "The server returned an unrecognized conflict. Your input is preserved; writes, retry, and reapplication are paused.";
    case "invalid-input":
      return detail ?? "The server rejected this input. Your draft is preserved and can be corrected before you choose whether to reapply it.";
    case "unauthorized":
      return "Your session cannot save this edit. Your input is preserved; sign in again before continuing.";
    case "not-found":
      return "This Character is unavailable to the current account. Your input is preserved; no saved-content details are disclosed.";
    case "server-error":
      return "The save outcome could not be confirmed. The server may have accepted this operation; retry is available only as an explicit action with the same operation ID.";
    case "request-rejected":
      return "The server rejected this edit. Your input is preserved; no other Character state was changed.";
    case "unconfirmed":
      return "The save outcome could not be confirmed. The server may have accepted this operation; retry is available only as an explicit action with the same operation ID.";
  }
}

export function useReliableEdits<S extends RevisionSnapshot, T>(
  snapshot: S,
  submit: (edit: { expectedRevision: number; operationId: string; action: T }) => Promise<S & { acceptedRevision?: number | null }>,
  refresh: () => Promise<S>,
  onAccepted: () => void,
  readConflict: AuthoritativeReadConflict | null = null,
) {
  const [state, dispatch] = useReducer(editReducer<S, T>, { saved: snapshot, drafts: [], active: null } satisfies EditState<S, T>);
  const [refreshError, setRefreshError] = useState<string | null>(null);
  const [lastAcceptedRevision, setLastAcceptedRevision] = useState<number | null>(null);
  const [readGate, setReadGate] = useState<{ conflict: AuthoritativeReadConflict; recovered: boolean } | null>(
    () => readConflict ? { conflict: readConflict, recovered: false } : null,
  );
  const readConflictRef = useRef(readConflict);
  readConflictRef.current = readConflict;

  useEffect(() => { dispatch({ type: "snapshot", snapshot }); }, [snapshot]);

  useEffect(() => {
    const conflict = readConflictRef.current;
    if (!conflict) return;
    setReadGate((current) => current
      && current.conflict.source === conflict.source && current.conflict.kind === conflict.kind
      ? current : { conflict, recovered: false });
  }, [readConflict?.source, readConflict?.kind]);

  useEffect(() => {
    if (readGate || readConflict || state.active || state.drafts.length === 0) return;
    const timer = setTimeout(() => dispatch({ type: "start" }), 500);
    return () => clearTimeout(timer);
  }, [readGate, readConflict, state.active, state.drafts]);

  useEffect(() => {
    const edit = state.active;
    if (!edit || edit.phase !== "sending") return;
    let disposed = false;
    void submit(edit).then((result) => {
      if (disposed) return;
      dispatch({ type: "accepted", operationId: edit.operationId, snapshot: result, acceptedRevision: result.acceptedRevision ?? undefined });
      setLastAcceptedRevision(result.acceptedRevision ?? result.revision);
      onAccepted();
    }, (error: unknown) => {
      if (disposed) return;
      const failure = error instanceof CharacterBuildApiError
        ? error.failure : classifyApiFailure(null, null, null);
      const detail = error instanceof CharacterBuildApiError && (failure.kind === "invalid-input" || failure.kind === "dependency-unavailable")
        ? readProblemDetail(error.problem) : null;
      dispatch({
        type: "failed", operationId: edit.operationId,
        phase: failure.phase,
        failure: failure.kind,
        message: failureMessage(failure.kind, detail),
      });
    });
    return () => { disposed = true; };
  }, [state.active, submit, onAccepted]);

  const reload = useCallback(async () => {
    try {
      const latest = await refresh();
      dispatch({ type: "snapshot", snapshot: latest });
      setRefreshError(null);
      setReadGate((current) => current ? { ...current, recovered: true } : current);
      return latest;
    } catch (error) {
      setRefreshError("The latest saved revision could not be loaded. Your input is still here.");
      throw error;
    }
  }, [refresh]);

  const retry = useCallback(async () => {
    if (readGate || readConflict) return;
    await reload();
    dispatch({ type: "retry" });
  }, [readGate, readConflict, reload]);

  const reapply = useCallback(async () => {
    if (readGate || readConflict) return;
    await reload();
    dispatch({ type: "reapply", operationId: crypto.randomUUID() });
  }, [readGate, readConflict, reload]);

  const resumeQueuedEdits = useCallback(() => {
    setReadGate((current) => current?.recovered ? null : current);
  }, []);

  useEffect(() => {
    if (!state.active && state.drafts.length === 0) return;
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault(); };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [state.active, state.drafts.length]);

  return {
    state, refreshError, reload, retry, reapply, readGate, lastAcceptedRevision,
    writesPaused: Boolean(readGate || readConflict), resumeQueuedEdits,
    edit: (key: string, action: T) => dispatch({ type: "edit", key, action, operationId: crypto.randomUUID() }),
    discard: () => dispatch({ type: "discard" }),
  };
}
