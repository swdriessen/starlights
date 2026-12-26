export type RevisionSnapshot = { revision: number; status: string };

export type CharacterConflictKind =
  | "revision-conflict"
  | "content-changed"
  | "content-unavailable"
  | "build-unsupported"
  | "saved-state-invalid"
  | "dependency-unavailable"
  | "unknown-conflict";

export type EditFailureKind = CharacterConflictKind
  | "invalid-input"
  | "unauthorized"
  | "not-found"
  | "server-error"
  | "request-rejected"
  | "unconfirmed";

export type ClassifiedEditFailure = {
  phase: "conflict" | "rejected" | "unconfirmed";
  kind: EditFailureKind;
};

export type AuthoritativeReadConflict = {
  source: "owner-details" | "build-query";
  kind: CharacterConflictKind;
};

const conflictPairs = [
  {
    code: "character.revision-conflict",
    type: "urn:starlights:character:revision-conflict",
    kind: "revision-conflict",
  },
  {
    code: "character.stale-revision",
    type: "urn:starlights:character:stale-revision",
    kind: "revision-conflict",
  },
  {
    code: "character.content-changed",
    type: "urn:starlights:character:content-changed",
    kind: "content-changed",
  },
  {
    code: "character.content-unavailable",
    type: "urn:starlights:character:content-unavailable",
    kind: "content-unavailable",
  },
  {
    code: "character.build-unsupported",
    type: "urn:starlights:character:build-unsupported",
    kind: "build-unsupported",
  },
  {
    code: "character.saved-state-invalid",
    type: "urn:starlights:character:saved-state-invalid",
    kind: "saved-state-invalid",
  },
  {
    code: "character.dependency-unavailable",
    type: "urn:starlights:character:dependency-unavailable",
    kind: "dependency-unavailable",
  },
] as const;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function isProblemMediaType(contentType: string | null): boolean {
  return contentType?.split(";", 1)[0]?.trim().toLowerCase() === "application/problem+json";
}

/** Classifies only an exact, schema-valid Character 409 problem response. */
export function readCharacterConflictKind(contentType: string | null, body: unknown): CharacterConflictKind {
  if (!isProblemMediaType(contentType)
    || !isRecord(body)
    || typeof body.type !== "string"
    || typeof body.title !== "string"
    || typeof body.detail !== "string"
    || typeof body.code !== "string"
    || body.status !== 409
    || (Object.hasOwn(body, "traceId") && typeof body.traceId !== "string"))
    return "unknown-conflict";

  return conflictPairs.find((pair) => pair.code === body.code && pair.type === body.type)?.kind ?? "unknown-conflict";
}

export function characterConflictDescription(kind: CharacterConflictKind): string {
  switch (kind) {
    case "revision-conflict":
      return "The current saved revision could not be confirmed. Your input is retained; reload the latest state before deciding how to continue.";
    case "content-changed":
      return "The Character's pinned content changed. Reload the current state and review its options; no pin was changed by this edit.";
    case "content-unavailable":
      return "The exact pinned content is unavailable. Your input is retained; no newer content was selected.";
    case "build-unsupported":
      return "This exact Character binding cannot support the build. Your input is retained; no alternative was selected.";
    case "saved-state-invalid":
      return "The saved Character state is invalid. Your input is retained; no saved data was repaired or replaced.";
    case "dependency-unavailable":
      return "A required dependency is unavailable. Check the latest saved state and its candidate reasons before trying again.";
    case "unknown-conflict":
      return "The server returned an unrecognized conflict. Your input is retained and writes remain paused until you explicitly check saved state.";
  }
}

export function conflictKindFromFailure(failure: ClassifiedEditFailure): CharacterConflictKind | null {
  if (failure.phase !== "conflict") return null;
  switch (failure.kind) {
    case "revision-conflict":
    case "content-changed":
    case "content-unavailable":
    case "build-unsupported":
    case "saved-state-invalid":
    case "dependency-unavailable":
    case "unknown-conflict":
      return failure.kind;
    default:
      return null;
  }
}

/** Maps HTTP failures without treating status alone as a Character conflict category. */
export function classifyApiFailure(
  status: number | null,
  contentType: string | null,
  body: unknown,
): ClassifiedEditFailure {
  if (status === 409) return { phase: "conflict", kind: readCharacterConflictKind(contentType, body) };
  if (status === 400) return { phase: "rejected", kind: "invalid-input" };
  if (status === 401) return { phase: "rejected", kind: "unauthorized" };
  if (status === 404) return { phase: "rejected", kind: "not-found" };
  if (status === null) return { phase: "unconfirmed", kind: "unconfirmed" };
  if (status >= 500) return { phase: "unconfirmed", kind: "server-error" };
  return { phase: "rejected", kind: "request-rejected" };
}

export function readProblemDetail(body: unknown): string | null {
  return isRecord(body) && typeof body.detail === "string" ? body.detail : null;
}

export function canReapplyFailure(failure: EditFailureKind | undefined, hasCorrectedDraft = false): boolean {
  return failure === "revision-conflict" || (failure === "invalid-input" && hasCorrectedDraft);
}

export function readInteger(value: unknown): number {
  if (typeof value !== "number" && (typeof value !== "string" || !/^-?\d+$/.test(value)))
    throw new Error("The Character response contains an invalid integer.");
  const integer = Number(value);
  if (!Number.isSafeInteger(integer))
    throw new Error("The Character response contains an integer that cannot be represented safely.");
  return integer;
}

export function readRevision(value: unknown): number {
  const revision = readInteger(value);
  if (revision < 0) throw new Error("The Character revision is invalid.");
  return revision;
}

export type EditDraft<T> = { key: string; operationId: string; expectedRevision: number; action: T };
export type ActiveEdit<T> = EditDraft<T> & {
  phase: "sending" | "unconfirmed" | "conflict" | "rejected";
  failure?: EditFailureKind;
  attempt: number;
  message?: string;
};
export type EditState<S extends RevisionSnapshot, T> = {
  saved: S;
  drafts: EditDraft<T>[];
  active: ActiveEdit<T> | null;
};
export type EditEvent<S, T> =
  | { type: "edit"; key: string; operationId: string; action: T }
  | { type: "start" }
  | { type: "snapshot"; snapshot: S }
  | { type: "accepted"; operationId: string; snapshot: S; acceptedRevision?: number }
  | { type: "failed"; operationId: string; phase: "unconfirmed" | "conflict" | "rejected"; failure: EditFailureKind; message: string }
  | { type: "retry" }
  | { type: "reapply"; operationId: string }
  | { type: "discard" };

function newest<S extends RevisionSnapshot>(current: S, incoming: S): S {
  if (incoming.revision < current.revision) return current;
  // A delayed pending response cannot undo a terminal result at the same revision.
  if (incoming.revision === current.revision && current.status !== "pending" && incoming.status === "pending") return current;
  return incoming;
}

export function editReducer<S extends RevisionSnapshot, T>(
  state: EditState<S, T>, event: EditEvent<S, T>,
): EditState<S, T> {
  switch (event.type) {
    case "edit": {
      const previous = state.drafts.find((draft) => draft.key === event.key);
      const draft: EditDraft<T> = {
        key: event.key, operationId: event.operationId, action: event.action,
        expectedRevision: previous?.expectedRevision ?? state.active?.expectedRevision ?? state.saved.revision,
      };
      return { ...state, drafts: [...state.drafts.filter((item) => item.key !== event.key), draft] };
    }
    case "start": {
      if (state.active || state.drafts.length === 0) return state;
      const [draft, ...drafts] = state.drafts;
      return { ...state, drafts, active: { ...draft, phase: "sending", attempt: 0 } };
    }
    case "snapshot":
      return { ...state, saved: newest(state.saved, event.snapshot) };
    case "accepted": {
      if (state.active?.operationId !== event.operationId) return state;
      const base = state.active.expectedRevision;
      return {
        saved: newest(state.saved, event.snapshot),
        active: null,
        drafts: state.drafts.map((draft) => draft.expectedRevision === base
          ? { ...draft, expectedRevision: event.acceptedRevision ?? event.snapshot.revision } : draft),
      };
    }
    case "failed":
      return state.active?.operationId === event.operationId
        ? { ...state, active: { ...state.active, phase: event.phase, failure: event.failure, message: event.message } } : state;
    case "retry":
      return state.active?.phase === "unconfirmed"
        ? { ...state, active: { ...state.active, phase: "sending", attempt: state.active.attempt + 1 } } : state;
    case "reapply": {
      const active = state.active;
      if (!active) return state;
      const correctedDraft = state.drafts.some((draft) =>
        draft.key === active.key
        && draft.operationId !== active.operationId
        && JSON.stringify(draft.action) !== JSON.stringify(active.action));
      if (!canReapplyFailure(active.failure, correctedDraft)) return state;
      return {
        ...state,
        active: null,
        drafts: [
          ...(!state.drafts.some((draft) => draft.key === active.key)
            ? [{ key: active.key, action: active.action, operationId: event.operationId, expectedRevision: state.saved.revision }] : []),
          ...state.drafts.map((draft) => ({ ...draft, expectedRevision: state.saved.revision })),
        ],
      };
    }
    case "discard":
      // An unconfirmed operation may already be committed; resolve it before discarding intent.
      return state.active?.phase === "unconfirmed" || state.active?.phase === "sending"
        ? state : { ...state, active: null, drafts: [] };
  }
}
