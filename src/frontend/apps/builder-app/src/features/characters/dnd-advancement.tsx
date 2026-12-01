import { useCallback, useEffect, useRef, useState } from "react";
import type { components } from "@starlights/api-client";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { Input } from "@starlights/ui-framework/input";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { getAdvancementOptions, type CharacterBuild, type CharacterEdit } from "./character-build-api";
import { optionsMatchContext } from "./dnd-advancement-options";
import {
  cancelHitPointOperation, confirmHitPointOperation, correctHitPointGain,
  previewHitPointCorrection, previewHitPointGains, submitHitPointGains,
  type HitPointCorrectionRequest, type HitPointGainRequest, type HitPointMethod,
  type HitPointOperation,
} from "./dnd-hit-point-api";
import {
  hitPointMethodOptions, hitPointOperationViewState, makeHitPointGain,
  operationStatusText, requiresHitPointPreview,
} from "./dnd-hit-point-workflow";
import { CharacterBuildApiError } from "./character-build-api";
import { readProblemDetail } from "./reliable-edit-state";

type Props = {
  id: string;
  saved: CharacterBuild;
  edit: (key: string, action: CharacterEdit) => void;
  unsaved: boolean;
  onRefresh: () => Promise<unknown>;
};
type Decision = components["schemas"]["DndNumericDecisionResponse"];
type Reasons = components["schemas"]["CharacterReasonResponse"][];

function abortRequest(ref: { current: AbortController | null }) {
  ref.current?.abort();
}
function invalidateRequests(ref: { current: number }) {
  ref.current++;
}

type LevelRequest = components["schemas"]["FighterHitPointLevelEditRequest"];
type OperationCommand = "submit" | "confirm" | "cancel";
type OperationPhase = "sending" | "refreshing" | "unknown" | "rejected" | "result";
type HitPointIntentBase = {
  kind: "level" | "correction";
  operationId: string;
  expectedRevision: number;
  expectedContent: LevelRequest["expectedContent"];
  usesPreview: boolean;
  command: OperationCommand;
  phase: OperationPhase;
  operation?: HitPointOperation;
  message?: string;
};
type HitPointIntent = (HitPointIntentBase & { kind: "level"; request: LevelRequest })
  | (HitPointIntentBase & { kind: "correction"; request: HitPointCorrectionRequest });

function selectHitPointMethod(value: string): HitPointMethod {
  return hitPointMethodOptions.find((item) => item.value === value)?.value ?? "fixed";
}

function operationBusy(intent: HitPointIntent | null, savedRevision: number) {
  if (!intent || intent.phase === "rejected") return false;
  if (intent.phase === "sending" || intent.phase === "refreshing" || intent.phase === "unknown") return true;
  if (!intent.operation) return true;
  return !["stale", "cancelled", "accepted"].includes(hitPointOperationViewState(intent.operation, savedRevision));
}

function failureMessage(error: unknown) {
  if (error instanceof CharacterBuildApiError) {
    const detail = readProblemDetail(error.problem);
    if (error.failure.phase === "conflict")
      return detail ?? "The saved revision or pinned content changed. This operation was not confirmed; refresh saved state before trying again.";
    if (error.failure.phase === "rejected")
      return detail ?? "The server rejected this Hit Point edit. The saved history has not been reported as changed.";
  }
  return "The outcome could not be confirmed. Keep this operation and retry it with the same ID and exact intent; application dice will not be rerolled.";
}

function OperationFeedback({ intent, savedRevision, unsaved, run, refresh, dismiss }: {
  intent: HitPointIntent | null;
  savedRevision: number;
  unsaved: boolean;
  run: (intent: HitPointIntent, command: OperationCommand) => void;
  refresh: () => Promise<unknown>;
  dismiss: () => void;
}) {
  if (!intent) return null;
  const viewState = intent.operation
    ? hitPointOperationViewState(intent.operation, savedRevision) : null;
  const retryable = intent.phase === "unknown";
  const previewReady = viewState === "preview-ready";
  const accepted = viewState === "accepted";
  const alert = intent.phase === "unknown" || intent.phase === "rejected";
  return <Alert role={alert ? "alert" : "status"} aria-live={alert ? "assertive" : "polite"}>
    <AlertTitle>
      {intent.phase === "sending" ? "Hit Point operation processing"
        : intent.phase === "refreshing" ? "Accepted operation — refreshing saved state"
        : retryable ? "Hit Point operation outcome unknown"
        : intent.phase === "rejected" ? "Hit Point operation not confirmed"
        : viewState === "preview-ready" ? "Preview ready"
        : viewState === "stale" ? "Preview stale"
        : viewState === "cancelled" ? "Preview cancelled"
        : accepted ? "Hit Point operation accepted" : "Hit Point operation status"}
    </AlertTitle>
    <AlertDescription>
      {intent.phase === "sending" ? "Waiting for the server. Do not start a replacement operation."
        : intent.phase === "refreshing" ? `Accepted at revision ${intent.operation?.acceptedRevision}; refreshing the saved build before showing the updated history.`
        : retryable ? intent.message
        : intent.phase === "rejected" ? intent.message
        : intent.operation && viewState ? operationStatusText(intent.operation, viewState)
        : "No Hit Point change has been reported as accepted."}
      {intent.operation?.lifecycleState === "preview-ready" && <>
        <p className="mt-2 font-medium">Preview results — not yet accepted</p>
        <ul className="mt-1 list-disc pl-5">
          {intent.operation.gains.map((gain, index) => <li key={`${gain.gainId ?? "pending"}:${gain.classLevel}:${index}`}>
            Level {gain.classLevel} · {gain.method}
            {gain.rawInput === null ? "" : ` · ${gain.method === "application-roll" ? "server-generated result" : "player-reported result"} ${gain.rawInput}`}
            {gain.acceptedBase === null ? " · accepted base is not available before confirmation" : ` · preview base ${gain.acceptedBase}`}
          </li>)}
        </ul>
      </>}
      {intent.message && !retryable && <p className="mt-2">{intent.message}</p>}
      <div className="mt-3 flex flex-wrap gap-2">
        {retryable && <Button type="button" variant="outline" className="min-h-11"
          onClick={() => run(intent, intent.command)}>
          Retry same operation (no new roll)
        </Button>}
        {previewReady && <Button type="button" className="min-h-11" disabled={unsaved || intent.phase === "sending"}
          onClick={() => run(intent, "confirm")}>Confirm Hit Point gains</Button>}
        {previewReady && <Button type="button" variant="outline" className="min-h-11" disabled={intent.phase === "sending"}
          onClick={() => run(intent, "cancel")}>Cancel preview</Button>}
        {(viewState === "stale" || intent.phase === "rejected" || (accepted && intent.message)) &&
          <Button type="button" variant="outline" className="min-h-11"
            onClick={() => void refresh().catch(() => undefined)}>Refresh saved state</Button>}
        {(viewState === "stale" || viewState === "cancelled" || accepted || intent.phase === "rejected") &&
          <Button type="button" variant="outline" className="min-h-11" onClick={dismiss}>Dismiss</Button>}
      </div>
    </AlertDescription>
  </Alert>;
}

function ReasonList({ reasons }: { reasons: Reasons }) {
  if (!reasons.length) return null;
  return <ul className="mt-2 space-y-1 text-sm text-muted-foreground">
    {reasons.map((reason, index) => <li key={`${reason.code}:${index}`}>{reason.message} <span className="text-xs">({reason.code})</span></li>)}
  </ul>;
}

export function DndWeaponAttacks({ attacks }: { attacks: components["schemas"]["DndWeaponAttack"][] | null | undefined }) {
  if (!attacks?.length) return null;
  return <section className="space-y-2">
    <h3 className="font-medium">Attacks</h3>
    {attacks.map((attack) => <div key={`${attack.ownedItemId}:${attack.useId}`}>
      <p>{attack.name} · {attack.state}{attack.toHit === null ? "" : ` · ${attack.toHit >= 0 ? "+" : ""}${attack.toHit} to hit`}
        {attack.damage ? ` · ${attack.damage}` : ""}</p>
      <ReasonList reasons={attack.issues} />
      {attack.mastery.state === "resolved" && <p className="text-sm">
        Mastery: {attack.mastery.effect && attack.mastery.effect[0].toUpperCase() + attack.mastery.effect.slice(1)}
        {" "}· source <span className="break-all text-xs">{attack.mastery.sources[0].answerOccurrenceId}</span>
      </p>}
      {(attack.mastery.state === "unavailable" || attack.mastery.state === "unsupported") && <div>
        <p className="text-sm">Mastery {attack.mastery.state}; not resolved.</p>
        <ReasonList reasons={attack.mastery.issues} />
      </div>}
    </div>)}
  </section>;
}

function NumericDecision({ decision, saved, edit, unsaved }: {
  decision: Decision; saved: CharacterBuild; edit: Props["edit"]; unsaved: boolean;
}) {
  const [shape, setShape] = useState("");
  const [abilities, setAbilities] = useState<string[]>([]);
  const option = decision.options.find((item) => `${item.count}:${item.amount}` === shape);
  const selected = abilities.slice(0, option?.count ?? 0);
  const canSave = decision.availability.state === "available" && !unsaved && option
    && selected.length === option.count
    && selected.every((abilityId) => decision.allowedAbilities.some((ability) => ability.abilityId === abilityId))
    && new Set(selected).size === selected.length;
  return <div className="space-y-3 border-t border-border pt-4">
    <h3 className="font-medium">Ability increase · {decision.state}</h3>
    <p className="break-all text-xs text-muted-foreground">Feat {decision.featId} · source {decision.answerOccurrenceId}</p>
    <ReasonList reasons={decision.reasons} />
    <ReasonList reasons={decision.availability.reasons} />
    {decision.intent && <ul className="space-y-1 text-sm">
      {decision.intent.increases.map((increase) => <li key={increase.abilityId}>
        {decision.allowedAbilities.find((ability) => ability.abilityId === increase.abilityId)?.label ?? increase.abilityId}:
        requested +{increase.amount}; applied {increase.applied ?? "unavailable"}; suppressed {increase.suppressed ?? "unavailable"}
      </li>)}
    </ul>}
    {decision.availability.state === "available" && <fieldset className="space-y-3" disabled={unsaved}>
      <legend className="text-sm font-medium">Choose a declared increase</legend>
      <label className="block text-sm">Increase pattern
        <NativeSelect className="mt-1 min-h-11 w-full" value={shape} onChange={(event) => {
          setShape(event.target.value); setAbilities([]);
        }}>
          <NativeSelectOption value="">Choose a pattern</NativeSelectOption>
          {decision.options.map((item) => <NativeSelectOption key={`${item.count}:${item.amount}`} value={`${item.count}:${item.amount}`}>
            {item.count} distinct {item.count === 1 ? "Ability" : "Abilities"} · +{item.amount} each
          </NativeSelectOption>)}
        </NativeSelect>
      </label>
      {option && Array.from({ length: option.count }, (_, index) => <label key={index} className="block text-sm">
        Ability {index + 1}
        <NativeSelect className="mt-1 min-h-11 w-full" value={abilities[index] ?? ""} onChange={(event) => {
          const next = Array.from({ length: option.count }, (_, i) => abilities[i] ?? "");
          next[index] = event.target.value; setAbilities(next);
        }}>
          <NativeSelectOption value="">Choose an Ability</NativeSelectOption>
          {decision.allowedAbilities.map((ability) => <NativeSelectOption key={ability.abilityId} value={ability.abilityId}>
            {ability.label}
          </NativeSelectOption>)}
        </NativeSelect>
      </label>)}
      <p className="text-xs text-muted-foreground">The server applies the declared maximum {decision.maximum}; this is not a calculated score.</p>
      <Button type="button" className="min-h-11" disabled={!canSave} onClick={() => {
        if (!option || !saved.dnd) return;
        edit(`numeric:${decision.selectionId}:${decision.featId}:${decision.childDecisionId}`, {
          kind: "numeric", expectedContent: saved.content, selectionId: decision.selectionId,
          featId: decision.featId, childDecisionId: decision.childDecisionId,
          increases: selected.map((abilityId) => ({ abilityId, amount: option.amount })),
        });
      }}>Save ability increase</Button>
    </fieldset>}
  </div>;
}

function LevelEditor({ id, saved, edit, unsaved, operationBusy: operationIsBusy, onRefresh, onStart }:
  Props & { onStart: (intent: HitPointIntent) => void; operationBusy: boolean }) {
  const envelope = saved.dnd!;
  const entry = envelope.advancement.entries.find((item) => item.active && item.isPrimary);
  const [target, setTarget] = useState(() => String(entry?.classLevel ?? 1));
  const [review, setReview] = useState<components["schemas"]["AdvancementOptionsResponse"] | null>(null);
  const [selected, setSelected] = useState<number[]>([]);
  const [methods, setMethods] = useState<Record<number, HitPointMethod>>({});
  const [physicalInputs, setPhysicalInputs] = useState<Record<number, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const sequence = useRef(0);
  const controller = useRef<AbortController | null>(null);
  useEffect(() => {
    sequence.current++; abortRequest(controller); setReview(null); setSelected([]); setMethods({}); setPhysicalInputs({}); setLoading(false);
    // The active request can change after this effect starts; cleanup must abort the latest one.
    return () => {
      invalidateRequests(sequence);
      abortRequest(controller);
    };
  }, [saved.revision, saved.content.packId, saved.content.packVersion, saved.content.characterElementId, entry?.entryId, target]);
  if (!entry) return <p className="text-sm">Select a class above to start advancement. No level or HP gain is created here.</p>;
  const targetNumber = Number(target);
  const validTarget = /^\d+$/.test(target) && Number.isInteger(targetNumber) && targetNumber >= 1 && targetNumber <= 20;
  // Effects run after render: never expose a review from a previous target or snapshot.
  const options = review && validTarget && optionsMatchContext(review, {
    revision: saved.revision, content: saved.content, capabilityId: envelope.advancement.capabilityId,
    capabilityVersion: envelope.advancement.capabilityVersion, entryId: entry.entryId,
    currentClassLevel: entry.classLevel, targetClassLevel: targetNumber,
  }) ? review : null;
  const readOptions = async () => {
    if (!validTarget || unsaved) return;
    controller.current?.abort();
    const request = new AbortController(); controller.current = request;
    const serial = ++sequence.current;
    setReview(null); setSelected([]); setMethods({}); setPhysicalInputs({}); setError(null); setLoading(true);
    try {
      const result = await getAdvancementOptions(id, {
        revision: saved.revision, content: saved.content, capabilityId: envelope.advancement.capabilityId,
        capabilityVersion: envelope.advancement.capabilityVersion, entryId: entry.entryId,
        currentClassLevel: entry.classLevel, targetClassLevel: targetNumber,
      }, request.signal);
      if (sequence.current === serial) setReview(result);
    } catch {
      if (sequence.current === serial) setError("Options could not be confirmed for this revision. Refresh saved state and request options again.");
    } finally { if (sequence.current === serial) setLoading(false); }
  };
  const allSelected = options && options.requiredNewGains.every((gain) => selected.includes(gain.classLevel));
  const gainDrafts = options && allSelected ? options.requiredNewGains.map((gain) => {
    const method = methods[gain.classLevel] ?? "fixed";
    return makeHitPointGain(gain.classLevel, method, physicalInputs[gain.classLevel] ?? "");
  }) : [];
  const validGainRequests = gainDrafts.filter((gain): gain is HitPointGainRequest => gain !== null);
  const complete = Boolean(gainDrafts.length && validGainRequests.length === gainDrafts.length);
  const containsApplicationRoll = complete && requiresHitPointPreview(validGainRequests);
  const hasNewGains = Boolean(options?.requiredNewGains.length);
  return <div className="space-y-4">
    <p>{entry.label} · Class Level {entry.classLevel} · Character Level {envelope.advancement.characterLevel ?? "unavailable"}</p>
    <label className="block text-sm">Target Fighter Class Level (1–20)
      <Input type="number" min={1} max={20} step={1} value={target} className="mt-1 min-h-11"
        onChange={(event) => setTarget(event.target.value)} />
    </label>
    {!validTarget && <p role="alert" className="text-sm">Enter a whole level from 1 to 20.</p>}
    <Button type="button" variant="outline" className="min-h-11" disabled={!validTarget || unsaved || loading || operationIsBusy}
      onClick={() => void readOptions()}>{loading ? "Checking options…" : "Review level options"}</Button>
    {error && <Alert role="alert"><AlertTitle>Options unavailable</AlertTitle><AlertDescription>{error}
      <Button type="button" variant="outline" className="ml-2 min-h-11" onClick={() => void onRefresh().catch(() => undefined)}>Refresh saved state</Button>
    </AlertDescription></Alert>}
    {options && <div className="space-y-3">
      <p className="text-sm">Restored levels: {options.restoredClassLevels.length ? options.restoredClassLevels.join(", ") : "None"}.</p>
      <fieldset className="space-y-2"><legend className="font-medium">New Hit Point gains</legend>
        {options.requiredNewGains.length === 0 && <p className="text-sm">No new gain selections are required.</p>}
        {options.requiredNewGains.map((gain) => {
          const method = methods[gain.classLevel] ?? "fixed";
          return <div key={gain.classLevel} className="space-y-2 border-t border-border pt-3">
            <label className="flex min-h-11 items-center gap-3 text-sm">
              <input type="checkbox" checked={selected.includes(gain.classLevel)} disabled={unsaved || operationIsBusy}
                onChange={(event) => setSelected((current) => event.target.checked
                  ? [...current, gain.classLevel] : current.filter((value) => value !== gain.classLevel))} />
              Level {gain.classLevel} · server-pinned fixed value {gain.methods[0].rawInput}
            </label>
            <label className="block text-sm">Gain method
              <NativeSelect className="mt-1 min-h-11 w-full" value={method} disabled={unsaved || operationIsBusy}
                onChange={(event) => {
                  setMethods((current) => ({
                    ...current, [gain.classLevel]: selectHitPointMethod(event.target.value),
                  }));
                  setPhysicalInputs((current) => ({ ...current, [gain.classLevel]: "" }));
                }}>
                {hitPointMethodOptions.map((option) => <NativeSelectOption key={option.value} value={option.value}>
                  {option.label}
                </NativeSelectOption>)}
              </NativeSelect>
            </label>
            {method === "physical-roll" && <label className="block text-sm">Reported d10 result (1–10)
              <Input type="number" min={1} max={10} step={1} inputMode="numeric"
                className="mt-1 min-h-11" value={physicalInputs[gain.classLevel] ?? ""} disabled={unsaved || operationIsBusy}
                onChange={(event) => setPhysicalInputs((current) => ({
                  ...current, [gain.classLevel]: event.target.value,
                }))} />
            </label>}
            {method === "application-roll" && <p className="text-sm text-muted-foreground">
              The server generates and saves this roll in a preview. Nothing is accepted until you confirm.
            </p>}
          </div>;
        })}
      </fieldset>
      {options.requiredNewGains.length > 1 && <Button type="button" variant="outline" className="min-h-11" disabled={unsaved || operationIsBusy}
        onClick={() => setSelected(options.requiredNewGains.map((gain) => gain.classLevel))}>
        Select all new levels {options.requiredNewGains.map((gain) => gain.classLevel).join(", ")}
      </Button>}
      <div><Button type="button" className="min-h-11" disabled={!complete || unsaved || operationIsBusy || !hasNewGains} onClick={() => {
        const request: LevelRequest = {
          operationId: crypto.randomUUID(), expectedRevision: saved.revision, expectedContent: saved.content,
          entryId: entry.entryId, targetClassLevel: options.targetClassLevel,
          newGains: validGainRequests,
        };
        onStart({
          kind: "level", operationId: request.operationId, expectedRevision: request.expectedRevision,
          expectedContent: request.expectedContent, usesPreview: containsApplicationRoll!,
          command: "submit", request, phase: "sending",
        });
        setReview(null); setSelected([]); setMethods({}); setPhysicalInputs({});
      }}>Save Fighter level</Button></div>
    </div>}
    {options?.requiredNewGains.length === 0 && <Button type="button" className="min-h-11" disabled={unsaved || operationIsBusy}
      onClick={() => edit("advancement", { kind: "level", expectedContent: saved.content, entryId: entry.entryId,
        targetClassLevel: options.targetClassLevel, newGains: [] })}>
      Save level change
    </Button>}
  </div>;
}

function HitPointHistory({ saved, unsaved, operation, onStart }: {
  saved: CharacterBuild;
  unsaved: boolean;
  operation: HitPointIntent | null;
  onStart: (intent: HitPointIntent) => void;
}) {
  const envelope = saved.dnd!;
  return <section><h3 className="font-medium">Hit Point history</h3>
    {envelope.advancement.gains.length === 0 && <p className="text-sm">No gain history yet.</p>}
    <ul className="space-y-3">{envelope.advancement.gains.map((gain) => <li key={gain.gainId} className="border-t border-border pt-3 text-sm">
      <p>Level {gain.classLevel} · {gain.role === "primary-starting" ? "Automatic starting grant" : gain.method}
        {" "}· {gain.state === "pending" ? "Pending Constitution — base not yet resolved" : gain.state} · {gain.activity}</p>
      <p>Raw input {gain.rawInput} · gain-time Constitution modifier {gain.constitutionModifierAtGain ?? "unavailable"}
        {" "}· accepted base {gain.acceptedBase ?? "unavailable"}</p>
      <p>Current Constitution modifier {gain.currentConstitutionModifier ?? "unavailable"}
        {" "}· adjustment {gain.currentAdjustment ?? "unavailable"} · contribution {gain.currentContribution ?? "unavailable"}</p>
      <ReasonList reasons={gain.issues} />
      {gain.role === "class-level-gain" && gain.gainId && gain.activity === "active" && <HitPointCorrection
        gainId={gain.gainId} classLevel={gain.classLevel} unsaved={unsaved}
        busy={operationBusy(operation, saved.revision)}
        onStart={onStart} saved={saved} />}
    </li>)}</ul>
  </section>;
}

function HitPointCorrection({ gainId, classLevel, saved, unsaved, busy, onStart }: {
  gainId: string;
  classLevel: number;
  saved: CharacterBuild;
  unsaved: boolean;
  busy: boolean;
  onStart: (intent: HitPointIntent) => void;
}) {
  const [method, setMethod] = useState<HitPointMethod>("fixed");
  const [rawInput, setRawInput] = useState("");
  const requestIsValid = method === "fixed" || method === "application-roll"
    ? rawInput === "" : makeHitPointGain(classLevel, method, rawInput) !== null;
  return <fieldset className="mt-3 space-y-2 border-t border-border pt-3" disabled={unsaved || busy}>
    <legend className="font-medium">Correct this level’s gain</legend>
    <p className="text-xs text-muted-foreground">Only this addressed gain is replaced; prior history remains visible. Reported physical dice are player-entered, not verified.</p>
    {method === "fixed" && <p className="text-xs text-muted-foreground">The server uses the fixed value pinned for this level.</p>}
    <label className="block text-sm">Replacement method
      <NativeSelect className="mt-1 min-h-11 w-full" value={method}
      onChange={(event) => { setMethod(selectHitPointMethod(event.target.value)); setRawInput(""); }}>
        {hitPointMethodOptions.map((option) => <NativeSelectOption key={option.value} value={option.value}>
          {option.label}
        </NativeSelectOption>)}
      </NativeSelect>
    </label>
    {method === "physical-roll" && <label className="block text-sm">Reported d10 result (1–10)
      <Input type="number" min={1} max={10} step={1} inputMode="numeric" className="mt-1 min-h-11"
        value={rawInput} onChange={(event) => setRawInput(event.target.value)} />
    </label>}
    {method === "application-roll" && <p className="text-sm text-muted-foreground">
      The server generates and saves the replacement in a preview. Confirm it to accept the correction.
    </p>}
    <Button type="button" variant="outline" className="min-h-11" disabled={!requestIsValid || unsaved || busy}
      onClick={() => {
        const request: HitPointCorrectionRequest = {
          operationId: crypto.randomUUID(), expectedRevision: saved.revision, expectedContent: saved.content,
          gainId, method, rawInput: method === "physical-roll" ? Number(rawInput) : null,
        };
        onStart({
          kind: "correction", operationId: request.operationId, expectedRevision: request.expectedRevision,
          expectedContent: request.expectedContent, usesPreview: method === "application-roll",
          command: "submit", request, phase: "sending",
        });
      }}>{method === "application-roll" ? "Preview correction" : "Save correction"}</Button>
  </fieldset>;
}

export function DndAdvancement(props: Props) {
  const { saved, unsaved, edit } = props;
  const envelope = saved.dnd;
  const [operation, setOperation] = useState<HitPointIntent | null>(null);
  const running = useRef(false);
  const runOperation = useCallback(async (intent: HitPointIntent, command: OperationCommand) => {
    if (running.current) return;
    running.current = true;
    const sending = { ...intent, command, phase: "sending" as const, message: undefined };
    setOperation(sending);
    try {
      const lifecycleRequest = {
        expectedRevision: intent.expectedRevision,
        expectedContent: intent.expectedContent,
      };
      let result: HitPointOperation;
      if (command === "confirm") {
        result = await confirmHitPointOperation(props.id, intent.operationId, lifecycleRequest);
      } else if (command === "cancel") {
        result = await cancelHitPointOperation(props.id, intent.operationId, lifecycleRequest);
      } else if (intent.kind === "level") {
        result = intent.usesPreview
          ? await previewHitPointGains(props.id, intent.request)
          : await submitHitPointGains(props.id, intent.request);
      } else {
        result = intent.usesPreview
          ? await previewHitPointCorrection(props.id, intent.request)
          : await correctHitPointGain(props.id, intent.request);
      }
      if (result.operationId !== intent.operationId || result.expectedRevision !== intent.expectedRevision)
        throw new Error("The server response did not match this saved Hit Point operation.");
      const completed: HitPointIntent = { ...intent, command, operation: result, phase: "result", message: undefined };
      if (result.lifecycleState === "accepted") {
        setOperation({ ...completed, phase: "refreshing" });
        try {
          await props.onRefresh();
        } catch {
          completed.message = "Accepted operation is recorded, but the latest saved build could not be refreshed. Refresh saved state before relying on the displayed history.";
        }
        setOperation(completed);
      } else if (result.lifecycleState === "preview-stale") {
        setOperation(completed);
        void props.onRefresh().catch(() => undefined);
      } else {
        setOperation(completed);
      }
    } catch (error) {
      const unconfirmed = !(error instanceof CharacterBuildApiError) || error.failure.phase === "unconfirmed";
      const rejected: HitPointIntent = {
        ...intent, command, phase: unconfirmed ? "unknown" : "rejected", message: failureMessage(error),
      };
      setOperation(rejected);
      if (!unconfirmed) void props.onRefresh().catch(() => undefined);
    } finally {
      running.current = false;
    }
  }, [props]);
  const startOperation = useCallback((intent: HitPointIntent) => {
    if (running.current || operationBusy(operation, saved.revision)) return;
    void runOperation(intent, "submit");
  }, [operation, saved.revision, runOperation]);
  const dismissOperation = useCallback(() => setOperation(null), []);
  if (!envelope) return null;
  const partial = envelope.partialResults;
  const isOperationBusy = operationBusy(operation, saved.revision);
  return <div className="space-y-5">
    <Card><CardHeader><CardTitle>Fighter advancement</CardTitle>
      <CardDescription>Saved revision {saved.revision}. Fixed gains are explicit; retained history is reused.</CardDescription></CardHeader>
      <CardContent className="space-y-5">
        <OperationFeedback intent={operation} savedRevision={saved.revision} unsaved={unsaved}
          run={(intent, command) => void runOperation(intent, command)} refresh={props.onRefresh} dismiss={dismissOperation} />
        <LevelEditor {...props} onStart={startOperation} operationBusy={isOperationBusy} />
        <HitPointHistory saved={saved} unsaved={unsaved} operation={operation} onStart={startOperation} />
        {envelope.numericDecisions.map((decision) => <NumericDecision key={`${decision.selectionId}:${decision.featId}:${decision.childDecisionId}`}
          decision={decision} saved={saved} edit={edit} unsaved={unsaved} />)}
        {envelope.historicalClassChoices.length > 0 && <section><h3 className="font-medium">Historical choices · read only</h3>
          {envelope.historicalClassChoices.map((choice) => <div key={choice.selectionId} className="border-t border-border py-3">
            <p>{choice.state} · {choice.answers.map((answer) => answer.answerName).join(", ")}</p>
            <ReasonList reasons={choice.reasons} />
            <p className="text-xs text-muted-foreground">This retained historical intent is not presented as an active effect or editable here.</p>
          </div>)}
        </section>}
      </CardContent>
    </Card>
    <Card><CardHeader><CardTitle>Current-revision results</CardTitle>
      <CardDescription>Calculation {partial.calculationStatus} · revision {partial.calculationRevision}. Partial results are not a complete sheet.</CardDescription></CardHeader>
      <CardContent className="space-y-4">
        {!partial.statistics && <p>Results are unavailable while calculation is {partial.calculationStatus}.</p>}
        {partial.statistics?.map((item) => <div key={item.id}>
          <p>{item.name}: {item.value ?? "Unavailable"}{item.unit ? ` ${item.unit}` : ""}</p>
          <ReasonList reasons={item.issues} /><p className="break-all text-xs text-muted-foreground">{item.sources.join(" · ")}</p>
        </div>)}
        {partial.entries?.map((item) => <div key={item.id}>
          <h3 className="font-medium">{item.name} · {item.state}</h3>
          {item.description && <p className="text-sm">{item.description}</p>}{item.usage && <p className="text-sm">{item.usage}</p>}
          <ReasonList reasons={item.issues} /><p className="break-all text-xs text-muted-foreground">{item.sources.join(" · ")}</p>
        </div>)}
        {partial.featSenses && <section><h3 className="font-medium">Senses · Fighter feat results</h3>
          {partial.featSenses.filter((sense) => sense.state === "resolved").map((sense) => <p key={`${sense.effectId}:${sense.sources[0]}`}>
            Truesight {sense.rangeFeet} ft · source <span className="break-all text-xs">{sense.sources[0]}</span>
          </p>)}
          {partial.featSenses.filter((sense) => sense.state === "unresolved").map((sense) => <div key={`${sense.effectId}:${sense.sources[0]}`}>
            <p>Possible sense unresolved; not granted.</p><ReasonList reasons={sense.issues} />
          </div>)}
          <p className="text-xs text-muted-foreground">This is not an exhaustive senses list and does not make the sheet complete.</p>
        </section>}
        <DndWeaponAttacks attacks={partial.weaponAttacks} />
      </CardContent>
    </Card>
  </div>;
}
