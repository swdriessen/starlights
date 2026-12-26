import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { useQuery } from "@tanstack/react-query";
import type { components } from "@starlights/api-client";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { Input } from "@starlights/ui-framework/input";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { generatedApi } from "@/lib/api-client";
import { getSession, sessionKey } from "@/features/identity/session-api";
import { CharacterBuildApiError, type CharacterBuild } from "./character-build-api";
import { readCharacterConflictKind, readRevision } from "./reliable-edit-state";
import { NumericFeatDecisions } from "./numeric-feat-decisions";
import { AuthoredWeapons } from "./authored-weapons";

type Binding = components["schemas"]["CharacterContentBinding"];
type Request = components["schemas"]["AuthoredLevelRequest"];
type CorrectionRequest = components["schemas"]["AuthoredGainCorrectionRequest"];
type Operation = components["schemas"]["AuthoredOperationResponse"];
type Command = "submit" | "confirm" | "cancel";
type Pending = { request: Request; preview: boolean; command: Command };
type CorrectionPending = { request: CorrectionRequest; preview: boolean; command: Command };
type Method = "fixed" | "physical-roll" | "application-roll";
type InputDraft = { method: Method; raw: string };
type RevisionValue = number | string;
type LevelOptions = components["schemas"]["AuthoredLevelOptions"];

function validOptions(options: LevelOptions) {
  return Array.isArray(options.requiredNewLevels) && Array.isArray(options.restoredGains)
    && Array.isArray(options.allowedLevels) && Number.isSafeInteger(options.die) && options.die >= 1
    && Number.isSafeInteger(options.fixed) && options.fixed >= 1 && options.fixed <= options.die;
}

function sameBinding(a: Binding, b: Binding) {
  return a.packId === b.packId && a.packVersion === b.packVersion && a.characterElementId === b.characterElementId;
}

function matchSnapshot(value: { revision: RevisionValue; content: Binding }, saved: CharacterBuild) {
  return readRevision(value.revision) === saved.revision && sameBinding(value.content, saved.content);
}

function checked<T>(data: T | undefined, response: Response, error: unknown): T {
  if (!response.ok) throw new CharacterBuildApiError(response, error);
  if (!data) throw new Error("The authored advancement response is unavailable.");
  return data;
}

async function discover(id: string, signal: AbortSignal) {
  const { data, response, error } = await generatedApi.GET("/api/characters/{characterId}/build/capabilities", {
    params: { path: { characterId: id } }, signal,
  });
  const value = checked(data, response, error);
  if (!value.content || !Array.isArray(value.capabilities)
    || !value.capabilities.every((item) => item && typeof item.id === "string" && Number.isSafeInteger(item.version)))
    throw new Error("Capability discovery returned invalid data.");
  readRevision(value.revision);
  return value;
}

/** Mounts only a server-advertised capability matching the current saved revision and pin. */
export function AuthoredCapability({ id, saved, unsaved, onRefresh }: {
  id: string; saved: CharacterBuild; unsaved: boolean; onRefresh: () => Promise<unknown>;
}) {
  const query = useQuery({
    queryKey: ["character-capabilities", id, saved.revision, saved.content.packId,
      saved.content.packVersion, saved.content.characterElementId],
    queryFn: ({ signal }) => discover(id, signal), retry: false,
  });
  const advertised = !!query.data && matchSnapshot(query.data, saved)
    && query.data.capabilities.some((item) => item.id === "dnd5e5.authored-advancement" && item.version === 1);
  const session = useQuery({ queryKey: sessionKey, queryFn: ({ signal }) => getSession(signal), retry: false,
    enabled: advertised });
  if (query.isError) return <Alert role="alert">
    <AlertTitle>Advancement capabilities unavailable</AlertTitle>
    <AlertDescription>Discovery failed; no capability has been assumed.
      <Button type="button" variant="outline" onClick={() => void query.refetch()}>Retry discovery</Button>
    </AlertDescription>
  </Alert>;
  if (!query.data) return null;
  if (!matchSnapshot(query.data, saved)) return <Alert role="alert">
    <AlertTitle>Advancement capabilities are out of date</AlertTitle>
    <AlertDescription>Reload the saved build and retry discovery.
      <Button type="button" variant="outline"
        onClick={() => void onRefresh().then(() => query.refetch()).catch(() => undefined)}>Reload saved build</Button>
    </AlertDescription>
  </Alert>;
  if (!advertised) return null;
  if (session.isError || (!session.isPending && !session.data)) return <Alert role="alert">
    <AlertTitle>Owner session unavailable</AlertTitle>
    <AlertDescription>Advancement edits are paused until the authenticated session can be verified.</AlertDescription>
  </Alert>;
  if (!session.data) return null;
  const numeric = query.data.capabilities.some((item) => item.id === "dnd5e5.numeric-feat-decisions" && item.version === 1);
  const weapons = query.data.capabilities.some((item) => item.id === "dnd5e5.authored-wield" && item.version === 1);
  return <>
    <AuthoredAdvancement id={id} owner={session.data.userId} saved={saved} unsaved={unsaved} onRefresh={onRefresh} />
    {numeric && <NumericFeatDecisions id={id} owner={session.data.userId} saved={saved} unsaved={unsaved} onRefresh={onRefresh} />}
    {weapons && <AuthoredWeapons id={id} owner={session.data.userId} saved={saved} unsaved={unsaved} onRefresh={onRefresh} />}
  </>;
}

async function readBuild(id: string, signal: AbortSignal) {
  const { data, response, error } = await generatedApi.GET("/api/characters/{characterId}/authored-advancement/build", {
    params: { path: { characterId: id } }, signal,
  });
  const value = checked(data, response, error);
  if (!value.content || !Array.isArray(value.entries) || !Array.isArray(value.gains) || !Array.isArray(value.issues)
    || (value.options !== null && (!value.options || !validOptions(value.options))))
    throw new Error("The authored build response is incomplete.");
  readRevision(value.revision);
  return value;
}

async function readOptions(id: string, entryId: string, targetLevel: number, revision: number, signal: AbortSignal) {
  const { data, response, error } = await generatedApi.GET("/api/characters/{characterId}/authored-advancement/options", {
    params: { path: { characterId: id }, query: { entryId, targetLevel, expectedRevision: revision } }, signal,
  });
  const value = checked(data, response, error);
  if (!value.content || !value.options || !validOptions(value.options))
    throw new Error("The authored options response is incomplete.");
  readRevision(value.revision);
  return value;
}

const operationListeners = new Set<() => void>();
function subscribeOperation(listener: () => void) {
  operationListeners.add(listener);
  return () => { operationListeners.delete(listener); };
}
function notifyOperations() { operationListeners.forEach((listener) => listener()); }
if (typeof window !== "undefined") {
  window.addEventListener("storage", notifyOperations);
  window.addEventListener("focus", notifyOperations);
}
const invalidStorage = "\0invalid-storage";
const lostCorrectionStorage = "\0lost-correction-storage";
// Tab-lifetime memory only. This cannot recover an identity lost before this tab
// observed it, or survive losing both the profile data and the live tab.
const observedCorrections = new Map<string, Map<string, string>>();
function storedOperation(key: string) {
  try { return sessionStorage.getItem(key); }
  catch { return invalidStorage; }
}
function readPending(stored: string | null): Pending | "invalid" | null {
  try {
    if (stored === null) return null;
    const raw: unknown = JSON.parse(stored);
    if (!raw || typeof raw !== "object") throw new Error("Invalid saved operation.");
    const value = raw as Pending;
    const request = value.request;
    const uuid = (id: unknown) => typeof id === "string"
      && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id)
      && id !== "00000000-0000-0000-0000-000000000000";
    if (!request || !uuid(request.operationId) || !uuid(request.entryId)
      || !Number.isSafeInteger(request.expectedRevision) || request.expectedRevision < 0
      || !Number.isSafeInteger(request.targetLevel) || request.targetLevel < 1 || request.targetLevel > 20
      || !request.expectedContent || typeof request.expectedContent.packId !== "string"
      || !request.expectedContent.packId || typeof request.expectedContent.packVersion !== "string"
      || !request.expectedContent.packVersion || typeof request.expectedContent.characterElementId !== "string"
      || !request.expectedContent.characterElementId || !Array.isArray(request.newGains)
      || request.newGains.length > 19
      || !request.newGains.every((gain) => Number.isSafeInteger(gain.attainedLevel)
        && gain.attainedLevel >= 2 && gain.attainedLevel <= request.targetLevel
        && ["fixed", "physical-roll", "application-roll"].includes(gain.method)
        && (gain.method === "application-roll" ? gain.rawInput === null
          : Number.isSafeInteger(gain.rawInput) && gain.rawInput! > 0))
      || new Set(request.newGains.map((gain) => gain.attainedLevel)).size !== request.newGains.length
      || typeof value.preview !== "boolean"
      || value.preview !== request.newGains.some((gain) => gain.method === "application-roll")
      || !["submit", "confirm", "cancel"].includes(value.command)
      || value.command !== "submit" && !value.preview)
      throw new Error("Invalid saved operation.");
    return value;
  } catch {
    return "invalid";
  }
}

function correctionPrefix(owner: string, characterId: string) {
  return `starlights:authored-correction:${owner}:${characterId}:`;
}

function readCorrectionSnapshot(prefix: string) {
  try {
    const records: Array<[string, string]> = [];
    const observed = observedCorrections.get(prefix) ?? new Map<string, string>();
    observedCorrections.set(prefix, observed);
    for (let index = 0; index < localStorage.length; index++) {
      const key = localStorage.key(index);
      if (key?.startsWith(prefix))
        records.push([key, localStorage.getItem(key) ?? ""]);
    }
    records.sort((left, right) => left[0].localeCompare(right[0]));
    for (const [key, value] of records) {
      if (readCorrectionPendings(JSON.stringify([[key, value]])) !== "invalid")
        observed.set(key, value);
    }
    if ([...observed.keys()].some((key) => !records.some(([present]) => key === present)))
      return lostCorrectionStorage;
    return JSON.stringify(records);
  } catch {
    return invalidStorage;
  }
}

function readCorrectionPendings(snapshot: string): CorrectionPending[] | "invalid" | "lost" {
  try {
    if (snapshot === lostCorrectionStorage) return "lost";
    if (snapshot === invalidStorage) return "invalid";
    const rows: unknown = JSON.parse(snapshot);
    if (!Array.isArray(rows)) throw new Error("Invalid correction storage.");
    return rows.map((row) => {
      if (!Array.isArray(row) || row.length !== 2 || typeof row[0] !== "string"
        || typeof row[1] !== "string") throw new Error("Invalid correction storage.");
      const [key, serialized] = row as [string, string];
      const raw: unknown = JSON.parse(serialized);
      if (!raw || typeof raw !== "object") throw new Error("Invalid correction storage.");
      const value = raw as CorrectionPending;
      const request = value.request;
      const uuid = (id: unknown) => typeof id === "string"
        && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id)
        && id !== "00000000-0000-0000-0000-000000000000";
      if (!request || !uuid(request.operationId) || !uuid(request.gainId)
        || !Number.isSafeInteger(request.expectedRevision) || request.expectedRevision < 0
        || !request.expectedContent || typeof request.expectedContent.packId !== "string"
        || !request.expectedContent.packId || typeof request.expectedContent.packVersion !== "string"
        || !request.expectedContent.packVersion || typeof request.expectedContent.characterElementId !== "string"
        || !request.expectedContent.characterElementId
        || !["fixed", "physical-roll", "application-roll"].includes(request.method)
        || (request.method === "application-roll" ? request.rawInput !== null
          : !Number.isSafeInteger(request.rawInput) || request.rawInput! < 1)
        || typeof value.preview !== "boolean"
        || value.preview !== (request.method === "application-roll")
        || !["submit", "confirm", "cancel"].includes(value.command)
        || value.command !== "submit" && !value.preview
        || !key.endsWith(`:${request.operationId}`))
        throw new Error("Invalid correction storage.");
      return value;
    });
  } catch {
    return "invalid";
  }
}

function resolveObservedCorrection(prefix: string, operationId: string) {
  const key = `${prefix}${operationId}`;
  observedCorrections.get(prefix)?.delete(key);
  notifyOperations();
}

function verifyCorrectionResponse(value: Operation, request: CorrectionRequest) {
  const expectedRevision = readRevision(value.expectedRevision);
  const acceptedRevision = value.acceptedRevision === null ? null : readRevision(value.acceptedRevision);
  if (value.operationId !== request.operationId || expectedRevision !== request.expectedRevision
    || !["accepted", "preview-ready", "preview-stale", "preview-cancelled"].includes(value.lifecycle)
    || !value.build || !sameBinding(value.build.content, request.expectedContent)
    || !Array.isArray(value.previewGains)
    || (value.lifecycle === "accepted"
      ? acceptedRevision !== request.expectedRevision + 1
      : acceptedRevision !== null))
    throw new Error("The authored correction response did not match its saved intent.");
}

async function verifyCorrectionReadback(id: string, received: Operation, request: CorrectionRequest) {
  const fresh = await readBuild(id, new AbortController().signal);
  if (!sameBinding(fresh.content, request.expectedContent)
    || received.lifecycle === "accepted"
      && readRevision(fresh.revision) < readRevision(received.acceptedRevision)
    || received.lifecycle !== "accepted" && readRevision(fresh.revision) < request.expectedRevision)
    throw new Error("The correction outcome could not be verified against a fresh saved build.");
}

async function send(id: string, pending: Pending): Promise<Operation> {
  const { request, command, preview } = pending;
  const path = { characterId: id };
  const lifecycle = { expectedRevision: request.expectedRevision, expectedContent: request.expectedContent };
  const result = command === "confirm"
    ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/operations/{operationId}/confirm",
      { params: { path: { ...path, operationId: request.operationId } }, body: lifecycle })
    : command === "cancel"
      ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/operations/{operationId}/cancel",
        { params: { path: { ...path, operationId: request.operationId } }, body: lifecycle })
      : preview
        ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/gains/preview",
          { params: { path }, body: request })
        : await generatedApi.POST("/api/characters/{characterId}/authored-advancement/gains",
          { params: { path }, body: request });
  const value = checked(result.data, result.response, result.error);
  const expectedRevision = readRevision(value.expectedRevision);
  const acceptedRevision = value.acceptedRevision === null ? null : readRevision(value.acceptedRevision);
  if (value.operationId !== request.operationId || expectedRevision !== request.expectedRevision
    || !["accepted", "preview-ready", "preview-stale", "preview-cancelled"].includes(value.lifecycle)
    || !value.build || !sameBinding(value.build.content, request.expectedContent)
    || !Array.isArray(value.previewGains)
    || (value.lifecycle === "accepted") !== (acceptedRevision !== null))
    throw new Error("The authored operation response did not match its saved intent.");
  return value;
}

async function sendCorrection(id: string, pending: CorrectionPending): Promise<Operation> {
  const { request, command, preview } = pending;
  const path = { characterId: id };
  const lifecycle = { expectedRevision: request.expectedRevision, expectedContent: request.expectedContent };
  const result = command === "confirm"
    ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/operations/{operationId}/confirm",
      { params: { path: { ...path, operationId: request.operationId } }, body: lifecycle })
    : command === "cancel"
      ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/operations/{operationId}/cancel",
        { params: { path: { ...path, operationId: request.operationId } }, body: lifecycle })
      : preview
        ? await generatedApi.POST("/api/characters/{characterId}/authored-advancement/gains/corrections/preview",
          { params: { path }, body: request })
        : await generatedApi.POST("/api/characters/{characterId}/authored-advancement/gains/corrections",
          { params: { path }, body: request });
  const value = checked(result.data, result.response, result.error);
  verifyCorrectionResponse(value, request);
  return value;
}

function AuthoredAdvancement({ id, owner, saved, unsaved, onRefresh }: {
  id: string; owner: string; saved: CharacterBuild; unsaved: boolean; onRefresh: () => Promise<unknown>;
}) {
  const storageKey = `starlights:authored:${owner}:${id}`;
  const correctionStorageKey = correctionPrefix(owner, id);
  const stored = useSyncExternalStore(subscribeOperation, () => storedOperation(storageKey), () => null);
  const correctionSnapshot = useSyncExternalStore(subscribeOperation,
    () => readCorrectionSnapshot(correctionStorageKey), () => "[]");
  const parsed = owner ? readPending(stored) : "invalid";
  const pending = parsed === "invalid" ? null : parsed;
  const storageInvalid = parsed === "invalid";
  const [result, setResult] = useState<Operation | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [rejectedOperation, setRejectedOperation] = useState<string | null>(null);
  const running = useRef(false);
  const [target, setTarget] = useState<{ revision: number; entryId: string; level: number } | null>(null);
  const [drafts, setDrafts] = useState<Record<number, InputDraft>>({});
  const correctionPendings = owner ? readCorrectionPendings(correctionSnapshot) : "invalid";
  const correctionStorageLost = correctionPendings === "lost";
  const correctionStorageInvalid = correctionPendings === "invalid" || correctionStorageLost;
  const unresolvedCorrections: CorrectionPending[] = typeof correctionPendings === "string" ? [] : correctionPendings;
  const [correctionResults, setCorrectionResults] = useState<Record<string, Operation>>({});
  const [correctionGainId, setCorrectionGainId] = useState<string | null>(null);
  const [correctionDrafts, setCorrectionDrafts] = useState<Record<string, InputDraft>>({});
  const [correctionMessage, setCorrectionMessage] = useState<string | null>(null);
  const build = useQuery({
    queryKey: ["authored-build", id, saved.revision, saved.content.packId, saved.content.packVersion,
      saved.content.characterElementId],
    queryFn: ({ signal }) => readBuild(id, signal), retry: false,
  });
  const current = build.data && matchSnapshot(build.data, saved) ? build.data : null;
  const entry = current?.entries.find((item) => item.active) ?? null;
  const selected = target?.revision === saved.revision && target.entryId === entry?.entryId
    ? target.level : entry?.level ?? null;
  // The build already includes the current-level options for this exact revision.
  // Avoid a redundant read which can race an unrelated saved edit.
  const baseOptions = current?.options && entry && current.options.entryId === entry.entryId
    && current.options.currentLevel === entry.level && current.options.targetLevel === entry.level
    ? current.options : null;
  const options = useQuery({
    queryKey: ["authored-options", id, saved.revision, saved.content.packId, saved.content.packVersion,
      saved.content.characterElementId, entry?.entryId, selected],
    queryFn: ({ signal }) => readOptions(id, entry!.entryId, selected!, saved.revision, signal),
    enabled: Boolean(entry && selected && baseOptions && selected !== baseOptions.targetLevel), retry: false,
  });
  const available = !baseOptions ? null : baseOptions.targetLevel === selected ? baseOptions
    : options.data && matchSnapshot(options.data, saved)
      && options.data.options.entryId === entry?.entryId && options.data.options.currentLevel === entry?.level
      && options.data.options.targetLevel === selected ? options.data.options : null;

  useEffect(() => { setDrafts({}); }, [entry?.entryId, saved.revision]);

  async function run(next: Pending) {
    if (running.current || !owner) return;
    // Persist the exact request before sending so interruption cannot create a fresh roll.
    try { sessionStorage.setItem(storageKey, JSON.stringify(next)); }
    catch { setMessage("This browser cannot retain the operation identity. No operation was sent."); return; }
    notifyOperations();
    setBusy(true);
    setMessage(null);
    setRejectedOperation(null);
    running.current = true;
    let resolved = false;
    try {
      const received = await send(id, next);
      setResult(received);
      if (received.lifecycle === "accepted" || received.lifecycle === "preview-cancelled"
        || received.lifecycle === "preview-stale") {
        resolved = true;
        if (storedOperation(storageKey) === JSON.stringify(next)) {
          sessionStorage.removeItem(storageKey);
          notifyOperations();
        }
        await onRefresh();
      }
    } catch (error) {
      const problem = error instanceof CharacterBuildApiError ? error.problem : null;
      const staleDirect = next.command === "submit" && !next.preview
        && error instanceof CharacterBuildApiError
        && readCharacterConflictKind(error.contentType, problem) === "revision-conflict"
        && typeof problem === "object" && problem !== null && "code" in problem
        && problem.code === "character.stale-revision";
      if (staleDirect) setRejectedOperation(next.request.operationId);
      setMessage(resolved ? "The operation is resolved, but the latest saved build could not be refreshed."
        : staleDirect ? "This direct change was rejected because the saved revision changed. Reload and review it again."
        : error instanceof CharacterBuildApiError && error.failure.phase !== "unconfirmed"
        ? "The operation was not confirmed. Refresh and review the saved state; the original request is retained."
        : "The outcome is unknown. Retry the same operation; do not generate a replacement roll.");
    } finally {
      running.current = false;
      setBusy(false);
    }
  }

  async function runCorrection(next: CorrectionPending, previous?: CorrectionPending) {
    if (running.current || !owner) return;
    const operationKey = `${correctionStorageKey}${next.request.operationId}`;
    const serialized = JSON.stringify(next);
    try {
      const snapshot = readCorrectionPendings(readCorrectionSnapshot(correctionStorageKey));
      if (typeof snapshot === "string") {
        notifyOperations();
        return;
      }
      const currentValue = localStorage.getItem(operationKey);
      if (previous
        ? currentValue !== JSON.stringify(previous)
        : currentValue !== null && currentValue !== serialized) {
        setCorrectionMessage("This correction identity changed in another tab. Reload and resolve it before continuing.");
        return;
      }
      if (!previous && currentValue === null && unresolvedCorrections.length > 0) {
        setCorrectionMessage("Resolve every saved correction before starting another.");
        return;
      }
      localStorage.setItem(operationKey, serialized);
      if (localStorage.getItem(operationKey) !== serialized) throw new Error("Correction identity was not retained.");
    } catch {
      notifyOperations();
      setCorrectionMessage("This browser cannot safely retain the correction identity. No operation was sent.");
      return;
    }
    notifyOperations();
    setBusy(true);
    setCorrectionMessage(null);
    running.current = true;
    try {
      const received = await sendCorrection(id, next);
      setCorrectionResults((value) => ({ ...value, [next.request.operationId]: received }));
      if (received.lifecycle === "accepted" || received.lifecycle === "preview-cancelled"
        || received.lifecycle === "preview-stale") {
        await onRefresh();
        await verifyCorrectionReadback(id, received, next.request);
        if (localStorage.getItem(operationKey) !== serialized)
          throw new Error("The retained correction identity changed before resolution.");
        localStorage.removeItem(operationKey);
        if (localStorage.getItem(operationKey) !== null)
          throw new Error("The resolved correction identity could not be removed.");
        resolveObservedCorrection(correctionStorageKey, next.request.operationId);
        notifyOperations();
        setCorrectionGainId(null);
        setCorrectionMessage(received.lifecycle === "accepted"
          ? "The accepted gain correction was saved and reloaded."
          : `The correction operation is ${received.lifecycle}. The saved build was reloaded.`);
      }
    } catch (error) {
      setCorrectionMessage(error instanceof CharacterBuildApiError && error.failure.phase !== "unconfirmed"
        ? "The correction was not confirmed. Its original identity is retained; reload and review before retrying."
        : "The correction outcome is unknown. Retry the same operation; do not create a replacement.");
    } finally {
      running.current = false;
      setBusy(false);
    }
  }

  function startCorrection(gainId: string) {
    if (!current || !entry || !available || unsaved || busy || pending || storageInvalid
      || correctionStorageInvalid || unresolvedCorrections.length !== 0 || !owner) return;
    const draft = correctionDrafts[gainId];
    if (!draft || !["fixed", "physical-roll", "application-roll"].includes(draft.method)) {
      setCorrectionMessage("Choose a replacement method before reviewing the correction.");
      return;
    }
    if (!available) {
      setCorrectionMessage("Current gain options are unavailable. Reload the saved build before correcting it.");
      return;
    }
    const rawInput = draft.method === "application-roll" ? null
      : draft.method === "fixed" ? available.fixed : Number(draft.raw);
    if (draft.method === "physical-roll"
      && (!Number.isSafeInteger(rawInput) || rawInput! < 1 || rawInput! > available.die)) {
      setCorrectionMessage(`Enter a physical result from 1 through ${available.die}.`);
      return;
    }
    const request: CorrectionRequest = { operationId: crypto.randomUUID(),
      expectedRevision: saved.revision, expectedContent: saved.content, gainId,
      method: draft.method, rawInput };
    void runCorrection({ request, command: "submit", preview: draft.method === "application-roll" });
  }

  async function recoverRejected() {
    if (!pending || pending.request.operationId !== rejectedOperation || running.current) return;
    const original = storedOperation(storageKey);
    if (original !== JSON.stringify(pending)) return;
    setBusy(true);
    try {
      await onRefresh();
      if (storedOperation(storageKey) === original) {
        sessionStorage.removeItem(storageKey);
        notifyOperations();
      }
      setRejectedOperation(null);
      setMessage("The saved build was refreshed. Review the level change before submitting again.");
    } catch {
      setMessage("The saved build could not be refreshed. The rejected request is retained.");
    } finally { setBusy(false); }
  }

  function start() {
    if (!entry || !available || selected === null || unsaved || pending || !owner || storageInvalid) return;
    const newGains = available.requiredNewLevels.map((level) => {
      const draft = drafts[level] ?? { method: "fixed" as Method, raw: "" };
      return { attainedLevel: level, method: draft.method,
        rawInput: draft.method === "fixed" ? available.fixed
          : draft.method === "application-roll" ? null : Number(draft.raw) };
    });
    if (newGains.some((gain) => gain.method === "physical-roll"
      && (!Number.isSafeInteger(gain.rawInput) || gain.rawInput! < 1 || gain.rawInput! > available.die))) {
      setMessage(`Enter each physical result from 1 through ${available.die}.`);
      return;
    }
    const request: Request = { operationId: crypto.randomUUID(), expectedRevision: saved.revision,
      expectedContent: saved.content, entryId: entry.entryId, targetLevel: selected, newGains };
    void run({ request, command: "submit", preview: newGains.some((gain) => gain.method === "application-roll") });
  }

  return <Card>
    <CardHeader><CardTitle>Class advancement</CardTitle>
      <CardDescription>Level and Hit Point gains use this Character's declared progression.</CardDescription></CardHeader>
    <CardContent className="space-y-4">
      {build.isError && <p role="alert">The authored advancement could not be loaded.</p>}
      {!current && !build.isError && <p role="status">Loading advancement for the saved revision…</p>}
      {current && !entry && <p>Choose an available class to begin advancement.</p>}
      {entry && current && <>
        <p>Current level {entry.level} · Hit Points {current.hitPoints ?? "unavailable"}</p>
        {current.issues.map((issue, index) => <p role="status" key={`${issue.code}:${index}`}>{issue.message} ({issue.code})</p>)}
        <ul className="space-y-1 text-sm">
          {current.gains.map((gain) => {
            const correctable = gain.entryId === entry.entryId && gain.attainedLevel > 1
              && gain.attainedLevel <= entry.level
              && (gain.state === "accepted" || gain.state === "pending");
            const correctionDraft = correctionDrafts[gain.gainId];
            return <li key={gain.gainId} className="space-y-2">
              <p>Level {gain.attainedLevel} · {gain.kind}
                {" "}· {gain.entryId !== entry.entryId || gain.attainedLevel > entry.level ? "dormant" : gain.state}
                {gain.rawInput === null ? "" : ` · input ${gain.rawInput}`}
                {gain.acceptedBase === null ? " · base unavailable" : ` · base ${gain.acceptedBase}`}</p>
              {correctable && <Button type="button" variant="outline"
                disabled={unsaved || busy || Boolean(pending) || storageInvalid || correctionStorageInvalid
                  || unresolvedCorrections.length > 0}
                onClick={() => setCorrectionGainId((value) => value === gain.gainId ? null : gain.gainId)}>
                {correctionGainId === gain.gainId ? "Close correction" : "Correct gain"}
              </Button>}
              {correctable && correctionGainId === gain.gainId && available && <fieldset
                className="space-y-2 border p-3" disabled={unsaved || busy || Boolean(pending)
                  || unresolvedCorrections.length > 0 || correctionStorageInvalid}>
                <legend>Replace level {gain.attainedLevel} gain</legend>
                <label className="block text-sm">Replacement method
                  <NativeSelect className="mt-1 min-h-11 w-full"
                    value={correctionDraft?.method ?? ""}
                    onChange={(event) => setCorrectionDrafts((value) => ({
                      ...value, [gain.gainId]: { method: event.target.value as Method, raw: "" }
                    }))}>
                    <NativeSelectOption value="">Choose a method</NativeSelectOption>
                    <NativeSelectOption value="fixed">Fixed ({available.fixed})</NativeSelectOption>
                    <NativeSelectOption value="physical-roll">Report a physical roll</NativeSelectOption>
                    <NativeSelectOption value="application-roll">Generate an application roll</NativeSelectOption>
                  </NativeSelect>
                </label>
                {correctionDraft?.method === "physical-roll" && <label className="block text-sm">
                  Physical result (1–{available.die})
                  <Input type="number" min={1} max={available.die} value={correctionDraft.raw}
                    onChange={(event) => setCorrectionDrafts((value) => ({
                      ...value, [gain.gainId]: { ...correctionDraft, raw: event.target.value }
                    }))} />
                </label>}
                <Button type="button" disabled={!correctionDraft?.method}
                  onClick={() => startCorrection(gain.gainId)}>Review gain correction</Button>
              </fieldset>}
            </li>;
          })}
        </ul>
        {(correctionMessage || unresolvedCorrections.length > 0) && <Alert role="alert">
          <AlertTitle>Gain correction operation</AlertTitle>
          <AlertDescription>{correctionMessage ?? "A correction operation needs resolution. Retry its exact identity."}</AlertDescription>
        </Alert>}
        {correctionStorageInvalid && <Alert role="alert">
          <AlertTitle>{correctionStorageLost ? "Correction outcome unknown — saved identity lost"
            : "Saved correction identity unavailable"}</AlertTitle>
          <AlertDescription>{correctionStorageLost
            ? "An observed unresolved correction disappeared from browser storage. New corrections remain paused. The lost key cannot be reconstructed or replaced."
            : "Correction storage is unavailable or malformed. New correction operations are paused to protect any unresolved roll."}</AlertDescription>
        </Alert>}
        {unresolvedCorrections.map((savedCorrection) => {
          const correctionResult = correctionResults[savedCorrection.request.operationId];
          return <div key={savedCorrection.request.operationId} className="space-y-2 border p-3"
            aria-label={`Correction operation ${savedCorrection.request.operationId}`}>
            <p>Level gain correction · {savedCorrection.request.method} ·
              {" "}{correctionResult?.lifecycle ?? "outcome unresolved"}</p>
            {correctionResult?.lifecycle === "preview-ready" && <>
              <p>Preview result — not yet accepted
                {correctionResult.previewGains.map((item) =>
                  ` · level ${item.attainedLevel}: ${item.method} ${item.rawInput}`)}</p>
            </>}
            <div className="flex flex-wrap gap-2">
              <Button type="button" variant="outline" disabled={busy || unsaved}
                onClick={() => void runCorrection(savedCorrection)}>Retry same operation</Button>
              {correctionResult?.lifecycle === "preview-ready" && <>
                <Button type="button" disabled={busy || unsaved}
                  onClick={() => void runCorrection({ ...savedCorrection, command: "confirm" }, savedCorrection)}>
                  Confirm correction
                </Button>
                <Button type="button" variant="outline" disabled={busy}
                  onClick={() => void runCorrection({ ...savedCorrection, command: "cancel" }, savedCorrection)}>
                  Cancel preview
                </Button>
              </>}
            </div>
          </div>;
        })}
        {correctionStorageInvalid && <p role="status">
          A correction request cannot be retried if its operation identity is unavailable.
        </p>}
        <label className="block text-sm">Target level
          <NativeSelect className="mt-1 min-h-11 w-full" value={selected ?? ""}
            disabled={unsaved || busy || Boolean(pending) || Boolean(correctionGainId)
              || unresolvedCorrections.length > 0 || correctionStorageInvalid}
            onChange={(event) => {
              setTarget({ revision: saved.revision, entryId: entry.entryId, level: Number(event.target.value) });
              setDrafts({});
            }}>
            {(baseOptions?.allowedLevels ?? []).map((level) =>
              <NativeSelectOption key={level} value={level}>{level}</NativeSelectOption>)}
          </NativeSelect>
        </label>
        {(entry && !baseOptions || selected !== baseOptions?.targetLevel && options.isError)
          && <p role="alert">Level options are unavailable. Reload the saved build.</p>}
        {available?.restoredGains.length ? <p>Retained gains at levels {available.restoredGains.map((gain) => gain.attainedLevel).join(", ")} will be restored unchanged.</p> : null}
        {available?.requiredNewLevels.map((level) => {
          const draft = drafts[level] ?? { method: "fixed" as Method, raw: "" };
          return <fieldset key={level} className="space-y-2" disabled={unsaved || busy || Boolean(pending)
            || unresolvedCorrections.length > 0 || correctionStorageInvalid}>
            <legend>Level {level} gain (d{available.die})</legend>
            <label className="block text-sm">Method
              <NativeSelect className="mt-1 min-h-11 w-full" value={draft.method}
                onChange={(event) => setDrafts((value) => ({ ...value, [level]: { method: event.target.value as Method, raw: "" } }))}>
                <NativeSelectOption value="fixed">Fixed ({available.fixed})</NativeSelectOption>
                <NativeSelectOption value="physical-roll">Report a physical roll</NativeSelectOption>
                <NativeSelectOption value="application-roll">Generate an application roll</NativeSelectOption>
              </NativeSelect>
            </label>
            {draft.method === "physical-roll" && <label className="block text-sm">Physical result
              <Input type="number" min={1} max={available.die} value={draft.raw}
                onChange={(event) => setDrafts((value) => ({ ...value, [level]: { ...draft, raw: event.target.value } }))} />
            </label>}
          </fieldset>;
        })}
        <Button type="button" disabled={!available || selected === entry.level || unsaved || busy || Boolean(pending)
          || !owner || storageInvalid || unresolvedCorrections.length > 0 || correctionStorageInvalid}
          onClick={start}>Review level change</Button>
      </>}
      {(message || pending) && <Alert role="alert"><AlertTitle>Advancement operation</AlertTitle><AlertDescription>
        {message ?? "A saved operation needs confirmation. Retry the same operation."}
      </AlertDescription></Alert>}
      {message && !pending && <Button type="button" variant="outline" onClick={() => void onRefresh().catch(() => undefined)}>
        Reload saved build
      </Button>}
      {storageInvalid && <Alert role="alert"><AlertTitle>Saved operation identity unavailable</AlertTitle>
        <AlertDescription>A retained operation could not be read. New advancement operations are paused to avoid replacing an unknown roll.</AlertDescription>
      </Alert>}
      {result?.lifecycle === "preview-ready" && <div role="status">
        <p>Preview results — not yet accepted</p>
        <ul>{result.previewGains.map((gain) => <li key={gain.gainId}>
          Level {gain.attainedLevel} · {gain.method} · result {gain.rawInput}</li>)}</ul>
      </div>}
      {pending && <div className="flex flex-wrap gap-2">
        {rejectedOperation === pending.request.operationId && <Button type="button" variant="outline"
          disabled={busy} onClick={() => void recoverRejected()}>Reload and review rejected change</Button>}
        {(message || !result) && <Button type="button" variant="outline" disabled={busy} onClick={() => void run(pending)}>
          Retry same operation
        </Button>}
        {result?.lifecycle === "preview-ready" && <>
          <Button type="button" disabled={busy || unsaved} onClick={() => void run({ ...pending, command: "confirm" })}>
            Confirm gains
          </Button>
          <Button type="button" variant="outline" disabled={busy}
            onClick={() => void run({ ...pending, command: "cancel" })}>Cancel preview</Button>
        </>}
      </div>}
    </CardContent>
  </Card>;
}
