import { useEffect, useRef, useState } from "react";
import type { components } from "@starlights/api-client";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { Input } from "@starlights/ui-framework/input";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { getAdvancementOptions, type CharacterBuild, type CharacterEdit } from "./character-build-api";
import { optionsMatchContext } from "./dnd-advancement-options";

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

function LevelEditor({ id, saved, edit, unsaved, onRefresh }: Props) {
  const envelope = saved.dnd!;
  const entry = envelope.advancement.entries.find((item) => item.active && item.isPrimary);
  const [target, setTarget] = useState(() => String(entry?.classLevel ?? 1));
  const [review, setReview] = useState<components["schemas"]["AdvancementOptionsResponse"] | null>(null);
  const [selected, setSelected] = useState<number[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const sequence = useRef(0);
  const controller = useRef<AbortController | null>(null);
  useEffect(() => {
    sequence.current++; abortRequest(controller); setReview(null); setSelected([]); setLoading(false);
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
    setReview(null); setSelected([]); setError(null); setLoading(true);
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
  const complete = options && options.requiredNewGains.every((gain) => selected.includes(gain.classLevel));
  return <div className="space-y-4">
    <p>{entry.label} · Class Level {entry.classLevel} · Character Level {envelope.advancement.characterLevel ?? "unavailable"}</p>
    <label className="block text-sm">Target Fighter Class Level (1–20)
      <Input type="number" min={1} max={20} step={1} value={target} className="mt-1 min-h-11"
        onChange={(event) => setTarget(event.target.value)} />
    </label>
    {!validTarget && <p role="alert" className="text-sm">Enter a whole level from 1 to 20.</p>}
    <Button type="button" variant="outline" className="min-h-11" disabled={!validTarget || unsaved || loading}
      onClick={() => void readOptions()}>{loading ? "Checking options…" : "Review level options"}</Button>
    {error && <Alert role="alert"><AlertTitle>Options unavailable</AlertTitle><AlertDescription>{error}
      <Button type="button" variant="outline" className="ml-2 min-h-11" onClick={() => void onRefresh().catch(() => undefined)}>Refresh saved state</Button>
    </AlertDescription></Alert>}
    {options && <div className="space-y-3">
      <p className="text-sm">Restored levels: {options.restoredClassLevels.length ? options.restoredClassLevels.join(", ") : "None"}.</p>
      <fieldset className="space-y-2"><legend className="font-medium">New Hit Point gains</legend>
        {options.requiredNewGains.length === 0 && <p className="text-sm">No new gain selections are required.</p>}
        {options.requiredNewGains.map((gain) => <label key={gain.classLevel} className="flex min-h-11 items-center gap-3 text-sm">
          <input type="checkbox" checked={selected.includes(gain.classLevel)} disabled={unsaved}
            onChange={(event) => setSelected((current) => event.target.checked
              ? [...current, gain.classLevel] : current.filter((value) => value !== gain.classLevel))} />
          Level {gain.classLevel}: {gain.methods[0].label} · raw input {gain.methods[0].rawInput}
        </label>)}
      </fieldset>
      {options.requiredNewGains.length > 1 && <Button type="button" variant="outline" className="min-h-11" disabled={unsaved}
        onClick={() => setSelected(options.requiredNewGains.map((gain) => gain.classLevel))}>
        Select fixed for levels {options.requiredNewGains.map((gain) => gain.classLevel).join(", ")}
      </Button>}
      <div><Button type="button" className="min-h-11" disabled={!complete || unsaved} onClick={() => {
        edit("advancement", { kind: "level", expectedContent: saved.content, entryId: entry.entryId,
          targetClassLevel: options.targetClassLevel,
          newGains: options.requiredNewGains.map((gain) => ({ classLevel: gain.classLevel, method: gain.methods[0].method })) });
        setReview(null); setSelected([]);
      }}>Save Fighter level</Button></div>
    </div>}
  </div>;
}

export function DndAdvancement(props: Props) {
  const { saved, unsaved, edit } = props;
  const envelope = saved.dnd;
  if (!envelope) return null;
  const partial = envelope.partialResults;
  return <div className="space-y-5">
    <Card><CardHeader><CardTitle>Fighter advancement</CardTitle>
      <CardDescription>Saved revision {saved.revision}. Fixed gains are explicit; retained history is reused.</CardDescription></CardHeader>
      <CardContent className="space-y-5">
        <LevelEditor {...props} />
        <section><h3 className="font-medium">Hit Point history</h3>
          {envelope.advancement.gains.length === 0 && <p className="text-sm">No gain history yet.</p>}
          <ul className="space-y-3">{envelope.advancement.gains.map((gain) => <li key={gain.gainId} className="border-t border-border pt-3 text-sm">
            <p>Level {gain.classLevel} · {gain.role === "primary-starting" ? "Automatic starting grant" : gain.method}
              {" "}· {gain.state} · {gain.activity}</p>
            <p>Raw input {gain.rawInput} · gain-time Constitution modifier {gain.constitutionModifierAtGain ?? "unavailable"}
              {" "}· accepted base {gain.acceptedBase ?? "unavailable"}</p>
            <p>Current Constitution modifier {gain.currentConstitutionModifier ?? "unavailable"}
              {" "}· adjustment {gain.currentAdjustment ?? "unavailable"} · contribution {gain.currentContribution ?? "unavailable"}</p>
            <ReasonList reasons={gain.issues} />
          </li>)}</ul>
        </section>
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
