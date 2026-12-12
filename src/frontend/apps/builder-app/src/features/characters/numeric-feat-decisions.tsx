import { useState, useSyncExternalStore } from "react";
import { useQuery } from "@tanstack/react-query";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { generatedApi } from "@/lib/api-client";
import { getCharacterBuild, type CharacterBuild } from "./character-build-api";
import { readInteger, readRevision } from "./reliable-edit-state";

type Increase = { abilityId: string; amount: number };
type Decision = {
  decisionId: string; featName: string; origin: string; state: string; maximum: number;
  abilities: Array<{ id: string; name: string }>;
  options: Array<{ count: number; amount: number }>;
  increases: Increase[];
  contributions: Array<{ abilityElementId: string; requested: number; applied: number | null; suppressed: number | null }>;
};
type Projection = { revision: number; content: CharacterBuild["content"]; decisions: Decision[] };
type Request = {
  operationId: string; expectedRevision: number; expectedContent: CharacterBuild["content"];
  decisionId: string; increases: Increase[];
};

function sameContent(left: CharacterBuild["content"], right: CharacterBuild["content"]) {
  return left.packId === right.packId && left.packVersion === right.packVersion
    && left.characterElementId === right.characterElementId;
}

const pendingChanged = "starlights:numeric-feat-pending-changed";

function subscribePending(notify: () => void) {
  window.addEventListener(pendingChanged, notify);
  window.addEventListener("storage", notify);
  return () => {
    window.removeEventListener(pendingChanged, notify);
    window.removeEventListener("storage", notify);
  };
}

/** Editor for a discovered, exact-pin numeric feat capability. */
export function NumericFeatDecisions({ id, owner, saved, unsaved, onRefresh }: {
  id: string; owner: string; saved: CharacterBuild; unsaved: boolean; onRefresh: () => Promise<unknown>;
}) {
  const key = `starlights:numeric-feat:${owner}:${id}`;
  const query = useQuery({
    queryKey: ["numeric-feat-decisions", id, saved.revision, saved.content.packId, saved.content.packVersion,
      saved.content.characterElementId],
    queryFn: async ({ signal }): Promise<Projection> => {
      const { data, response } = await generatedApi.GET("/api/characters/{characterId}/numeric-feat-decisions",
        { params: { path: { characterId: id } }, signal });
      if (!response.ok || !data || !Array.isArray(data.decisions)) throw new Error("Numeric decisions unavailable.");
      return { ...data, revision: readRevision(data.revision), decisions: data.decisions.map((item) => ({
        ...item, maximum: readInteger(item.maximum),
        options: item.options.map((option) => ({ count: readInteger(option.count), amount: readInteger(option.amount) })),
        increases: item.increases.map((increase) => ({ ...increase, amount: readInteger(increase.amount) })),
        contributions: item.contributions.map((contribution) => ({ ...contribution,
          requested: readInteger(contribution.requested),
          applied: contribution.applied === null ? null : readInteger(contribution.applied),
          suppressed: contribution.suppressed === null ? null : readInteger(contribution.suppressed) })),
      })) };
    }, retry: false,
  });
  const rawPending = useSyncExternalStore(subscribePending, () => {
    try { return sessionStorage.getItem(key); } catch { return "invalid"; }
  });
  const pending: Request | "invalid" | null = (() => {
    try {
      if (!rawPending) return null;
      const value: Request = JSON.parse(rawPending);
      return typeof value.operationId === "string" && Number.isSafeInteger(value.expectedRevision)
        && value.expectedContent && typeof value.expectedContent.packId === "string"
        && typeof value.expectedContent.packVersion === "string"
        && typeof value.expectedContent.characterElementId === "string"
        && typeof value.decisionId === "string" && Array.isArray(value.increases)
        && value.increases.every((item) => item && typeof item.abilityId === "string" && Number.isSafeInteger(item.amount))
        ? value : "invalid";
    } catch { return "invalid"; }
  })();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [refreshRequired, setRefreshRequired] = useState(false);

  async function send(request: Request) {
    setBusy(true);
    setError("");
    try {
      const { data: result, response } = await generatedApi.POST("/api/characters/{characterId}/numeric-feat-decisions",
        { params: { path: { characterId: id } }, body: request });
      if (!response.ok || !result || result.operationId !== request.operationId
        || !sameContent(result.build.content, request.expectedContent))
        throw new Error("The operation response could not be verified.");
      const acceptedRevision = readRevision(result.acceptedRevision);
      const current = await getCharacterBuild(id);
      if (!sameContent(current.content, request.expectedContent) || current.revision < acceptedRevision)
        throw new Error("The accepted operation was not visible in the current build.");
      // Refreshing the parent can unmount this editor. Clear the durable retry
      // only after authoritative readback, but before that remount can read it.
      const stored = sessionStorage.getItem(key);
      if (stored && JSON.parse(stored)?.operationId === request.operationId) {
        sessionStorage.removeItem(key);
        window.dispatchEvent(new Event(pendingChanged));
      }
    } catch {
      setError("The decision could not be confirmed. Retry the same operation before making another change.");
      setBusy(false);
      return;
    }
    try {
      await onRefresh();
    } catch {
      setRefreshRequired(true);
      setError("The decision was confirmed, but the saved build could not be refreshed. Reload it before editing.");
    } finally { setBusy(false); }
  }

  function submit(decisionId: string, increases: Increase[]) {
    const request: Request = { operationId: crypto.randomUUID(), expectedRevision: saved.revision,
      expectedContent: saved.content, decisionId, increases };
    try {
      sessionStorage.setItem(key, JSON.stringify(request));
      window.dispatchEvent(new Event(pendingChanged));
      void send(request);
    } catch {
      setError("This tab cannot retain an operation for safe retry; no decision was sent.");
    }
  }

  if (query.isError) return <Alert role="alert"><AlertTitle>Ability decisions unavailable</AlertTitle>
    <AlertDescription>Reload the saved build and try again.</AlertDescription></Alert>;
  if (!query.data) return null;
  if (!sameContent(query.data.content, saved.content) || query.data.revision !== saved.revision)
    return <Alert role="alert"><AlertTitle>Ability decisions are out of date</AlertTitle>
      <AlertDescription>Reload the saved build before editing.</AlertDescription></Alert>;
  if (query.data.decisions.length === 0 && !pending && !error) return null;
  return <Card><CardHeader><CardTitle><h2>Ability score improvements</h2></CardTitle>
    <CardDescription>Choose an authored increase for each selected feat.</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-4">
      {error && <Alert role="alert"><AlertTitle>{refreshRequired ? "Saved build unavailable" : "Decision not confirmed"}</AlertTitle><AlertDescription>{error}</AlertDescription></Alert>}
      {refreshRequired && <Button type="button" disabled={busy} onClick={() => {
        setBusy(true);
        void onRefresh().then(() => { setRefreshRequired(false); setError(""); })
          .catch(() => undefined).finally(() => setBusy(false));
      }}>Reload saved build</Button>}
      {pending === "invalid" && <Alert role="alert"><AlertTitle>Saved operation unavailable</AlertTitle>
        <AlertDescription>Edits are paused because this tab's saved operation cannot be verified.</AlertDescription></Alert>}
      {pending && pending !== "invalid" && <Button type="button" disabled={busy || unsaved}
        onClick={() => void send(pending)}>Retry pending ability decision</Button>}
      {query.data.decisions.map((decision) => <DecisionEditor key={decision.decisionId} decision={decision}
        disabled={unsaved || busy || refreshRequired || pending !== null} onSubmit={(increases) => submit(decision.decisionId, increases)} />)}
    </CardContent></Card>;
}

function DecisionEditor({ decision, disabled, onSubmit }: {
  decision: Decision; disabled: boolean; onSubmit: (increases: Increase[]) => void;
}) {
  const [optionIndex, setOptionIndex] = useState(0);
  const [targets, setTargets] = useState<string[]>([]);
  const option = decision.options[optionIndex];
  const valid = option && targets.slice(0, option.count).length === option.count
    && targets.slice(0, option.count).every(Boolean)
    && new Set(targets.slice(0, option.count)).size === option.count;
  return <section className="flex flex-col gap-2 border-t border-border pt-3">
    <p><strong>{decision.featName}</strong> · {decision.state}</p>
    <p className="break-all text-sm text-muted-foreground">{decision.origin} · maximum {decision.maximum}</p>
    {decision.contributions.map((item) => <p key={item.abilityElementId} className="text-sm">
      {decision.abilities.find((ability) => ability.id === item.abilityElementId)?.name ?? item.abilityElementId}:
      {" "}{item.requested} requested, {item.applied ?? "unresolved"} applied, {item.suppressed ?? "unresolved"} suppressed
    </p>)}
    {decision.state !== "dormant" && <>
      <label htmlFor={`${decision.decisionId}-option`}>Increase option</label>
      <NativeSelect id={`${decision.decisionId}-option`} value={String(optionIndex)} disabled={disabled}
        onChange={(event) => { setOptionIndex(Number(event.target.value)); setTargets([]); }}>
        {decision.options.map((item, index) => <NativeSelectOption key={`${item.count}:${item.amount}`} value={String(index)}>
          {item.count} {item.count === 1 ? "ability" : "abilities"} by +{item.amount}
        </NativeSelectOption>)}
      </NativeSelect>
      {option && Array.from({ length: option.count }, (_, index) => <div key={index} className="flex flex-col gap-1">
        <label htmlFor={`${decision.decisionId}-ability-${index}`}>Ability {index + 1}</label>
        <NativeSelect id={`${decision.decisionId}-ability-${index}`} value={targets[index] ?? ""} disabled={disabled}
          onChange={(event) => setTargets((current) => {
            const next = [...current]; next[index] = event.target.value; return next;
          })}>
          <NativeSelectOption value="">Choose an ability</NativeSelectOption>
          {decision.abilities.map((ability) => <NativeSelectOption key={ability.id} value={ability.id}>
            {ability.name}
          </NativeSelectOption>)}
        </NativeSelect>
      </div>)}
      <Button type="button" disabled={disabled || !valid}
        onClick={() => onSubmit(targets.slice(0, option.count).map((abilityId) => ({ abilityId, amount: option.amount })))}>
        Save ability improvement
      </Button>
    </>}
    {decision.increases.length > 0 && <Button type="button" variant="outline" disabled={disabled}
      onClick={() => onSubmit([])}>Clear ability improvement</Button>}
  </section>;
}
