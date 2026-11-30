import { useEffect, useMemo, useState } from "react";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Badge } from "@starlights/ui-framework/badge";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { Checkbox } from "@starlights/ui-framework/checkbox";
import { Field, FieldDescription, FieldGroup, FieldLabel } from "@starlights/ui-framework/field";
import { Input } from "@starlights/ui-framework/input";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { ScrollArea } from "@starlights/ui-framework/scroll-area";
import { Textarea } from "@starlights/ui-framework/textarea";
import { CharacterAbilities } from "./character-abilities";
import { CharacterDescription } from "./character-description";
import type { CharacterBuild, CharacterEdit } from "./character-build-api";
import {
  candidatesForSections,
  eligibilityLabel,
  filterBrowseCandidates,
  packageClaimLabel,
  retainVisibleFocus,
  resolveBuildStage,
  selectedUnclaimedPackages,
  stageStateLabel,
  updateCharacterDetails,
  type BrowseCandidate,
  type ResolvedSection,
} from "./character-build-projection";

type Props = {
  saved: CharacterBuild;
  stageId: string | null;
  onNavigate: (stageId: string) => void;
  onRefresh: () => Promise<unknown>;
  local: (key: string) => CharacterEdit | undefined;
  edit: (key: string, action: CharacterEdit) => void;
  unsaved: boolean;
  latestSnapshotUnavailable: boolean;
};

function reasonList(reasons: CharacterBuild["completionIssues"], label: string) {
  if (reasons.length === 0) return null;
  return <div className="flex flex-col gap-2">
    <h3 className="font-medium">{label}</h3>
    <ul className="flex flex-col gap-2 text-sm">
      {reasons.map((reason, index) => <li key={`${reason.code}:${reason.subject.id}:${index}`}>
        <p>{reason.message}</p>
        <p className="break-all text-xs text-muted-foreground">
          {reason.code} · {reason.subject.kind}: {reason.subject.id}
          {reason.dependencies.length > 0 && ` · Depends on ${reason.dependencies.map((item) => `${item.kind}:${item.id}`).join(", ")}`}
        </p>
      </li>)}
    </ul>
  </div>;
}

function detailsFor(build: CharacterBuild, edit: (key: string, action: CharacterEdit) => void, local: Props["local"]) {
  const pending = local("details");
  const details = pending?.kind === "details" ? pending : build.navigation.details;
  const pendingName = local("name");
  const name = pendingName?.kind === "name" ? pendingName.name : build.name;
  const fields = [
    ["concept", "Concept"],
    ["appearance", "Appearance"],
    ["personality", "Personality"],
    ["backstory", "Backstory"],
  ] as const;
  return <Card>
    <CardHeader><CardTitle>Personal details</CardTitle>
      <CardDescription>Optional details are saved to this Character and never block build completion.</CardDescription></CardHeader>
    <CardContent><FieldGroup>
      <Field>
        <FieldLabel htmlFor="edit-character-name">Character name</FieldLabel>
        <Input className="min-h-11" id="edit-character-name" autoComplete="off" maxLength={100} value={name}
          onChange={(event) => edit("name", { kind: "name", name: event.target.value })} />
        <FieldDescription>Leave blank to use The Nameless One.</FieldDescription>
      </Field>
      {fields.map(([key, label]) => {
        const id = `character-detail-${key}`;
        return <Field key={key}>
          <FieldLabel htmlFor={id}>{label}</FieldLabel>
          <Textarea id={id} maxLength={4000} value={details[key] ?? ""}
            onChange={(event) => {
              edit("details", { kind: "details", ...updateCharacterDetails(details, key, event.target.value) });
            }} />
          <FieldDescription>Optional · up to 4,000 characters</FieldDescription>
        </Field>;
      })}
    </FieldGroup></CardContent>
  </Card>;
}

function buildAnswers(selection: CharacterBuild["selections"][number], local: Props["local"]) {
  const pending = local(`choice:${selection.id}`);
  return pending?.kind === "choice" ? pending.answers : selection.answers;
}

function CandidateList({ section, saved, local, edit, focusedKey, setFocusedKey, visible }: {
  section: ResolvedSection;
  saved: CharacterBuild;
  local: Props["local"];
  edit: Props["edit"];
  focusedKey: string | null;
  setFocusedKey: (key: string) => void;
  visible: BrowseCandidate[];
}) {
  const options = new Map(visible.map((candidate) => [candidate.key, candidate]));
  return <div className="flex flex-col gap-5">
    {section.selections.map((selection) => {
      const answers = buildAnswers(selection, local);
      const records = selection.recordedAnswers ?? [];
      return <div key={selection.id} className="border-t border-border pt-4">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <h3 className="font-medium">{selection.name}</h3>
            <p className="break-all text-xs text-muted-foreground">{selection.id}</p>
          </div>
          <Badge variant="outline">{selection.required === false ? "Optional decision" : `${answers.length} / ${selection.count} active answers`}</Badge>
        </div>
        {records.filter((answer) => answer.state !== "active").map((answer, index) =>
          <Alert key={`${answer.decisionId}:${answer.answerId}:${index}`} className="mt-3">
            <AlertTitle>{answer.state === "dormant" ? "Dormant choice retained" : answer.state === "invalid" ? "Invalid choice retained" : "Choice status unavailable"}</AlertTitle>
            <AlertDescription>
              <p className="break-all">{answer.answerId} · decision {answer.decisionId}</p>
              {reasonList(answer.reasons, "Why it is inactive")}
              <p>It has not been applied. Choose an eligible answer below to resolve an active required decision.</p>
            </AlertDescription>
          </Alert>)}
        <div className="mt-3 flex flex-col gap-2">
          {selection.options.filter((option) => options.has(`${selection.id}\u0000${option.id}`)).map((option) => {
            const key = `${selection.id}\u0000${option.id}`;
            const candidate = options.get(key)!;
            const isChosen = answers.includes(option.id);
            const eligible = option.eligibility?.state === "eligible";
            const support = saved.dnd?.choiceAnnotations.selections.find((item) => item.selectionId === selection.id)
              ?.optionSupports.find((item) => item.optionId === option.id)?.implementationSupport;
            const canChoose = eligible && (!saved.dnd || support?.state === "supported");
            return <div key={key} className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 py-3 last:border-b-0">
              <Button type="button" variant="ghost" className="h-auto min-h-11 min-w-0 flex-1 justify-start whitespace-normal px-2 py-2 text-left"
                aria-pressed={focusedKey === key} onFocus={() => setFocusedKey(key)} onMouseEnter={() => setFocusedKey(key)}
                onClick={() => setFocusedKey(key)}>
                <span className="flex min-w-0 flex-col items-start gap-1">
                  <span>{option.name}{isChosen ? " · recorded" : ""}</span>
                  <span className="text-xs text-muted-foreground">{option.sourceId || "Source unavailable"} · {eligibilityLabel(option.eligibility?.state)}</span>
                  {support && <span className="text-xs text-muted-foreground">Implementation: {support.state}</span>}
                  {option.eligibility?.reasons.map((reason, index) => <span className="text-xs" key={`eligibility:${index}`}>{reason.message}</span>)}
                  {support?.reasons.map((reason, index) => <span className="text-xs" key={`support:${index}`}>{reason.message}</span>)}
                </span>
              </Button>
              {canChoose && <Button type="button" variant="outline" className="min-h-11" disabled={selection.count <= 0}
                aria-label={isChosen ? `Remove ${option.name} from ${selection.name}` : `Choose ${option.name} for ${selection.name}`}
                onClick={() => {
                  const next = isChosen ? answers.filter((answer) => answer !== option.id)
                    : answers.length < selection.count ? [...answers, option.id] : [option.id, ...answers.slice(1)];
                  edit(`choice:${selection.id}`, { kind: "choice", selectionId: selection.id, answers: next });
                }}>{isChosen ? "Remove choice" : answers.length < selection.count ? "Choose" : "Replace first answer"}</Button>}
              {!canChoose && <span className="px-2 text-sm text-muted-foreground">Preview only · not available to select</span>}
              <span className="sr-only">Preview candidate {candidate.option.name}</span>
            </div>;
          })}
          {selection.options.length > 0 && visible.filter((candidate) => candidate.selection.id === selection.id).length === 0
            && <p className="text-sm text-muted-foreground">No candidates match the current search and filters.</p>}
        </div>
        {selection.options.length === 0 && <p className="mt-2 text-sm text-muted-foreground">
          No optional candidates are available under the current Source restrictions. Required automatic Grants remain separate.
        </p>}
      </div>;
    })}
    {section.selections.length === 0 && <p className="text-sm text-muted-foreground">No decision references are available in this section.</p>}
  </div>;
}

function SelectionSection({ section, saved, local, edit, focusedKey, setFocusedKey, visible }: {
  section: ResolvedSection;
  saved: CharacterBuild;
  local: Props["local"];
  edit: Props["edit"];
  focusedKey: string | null;
  setFocusedKey: (key: string) => void;
  visible: BrowseCandidate[];
}) {
  return <div className="flex flex-col gap-5">
    <CandidateList section={section} saved={saved} local={local} edit={edit} focusedKey={focusedKey}
      setFocusedKey={setFocusedKey} visible={visible} />
  </div>;
}

function CharacterOptionsSection({ section, saved, local, edit, focusedKey, setFocusedKey, visible }: {
  section: ResolvedSection;
  saved: CharacterBuild;
  local: Props["local"];
  edit: Props["edit"];
  focusedKey: string | null;
  setFocusedKey: (key: string) => void;
  visible: BrowseCandidate[];
}) {
  return <div className="flex flex-col gap-5">
    {section.offers.map((offer) => {
      const pending = local(`option:${offer.id}`);
      const override = pending?.kind === "character-option" ? pending.override : offer.override;
      const overrideText = override === null ? "Following content default" : override ? "Player enabled" : "Player disabled";
      const decisions = offer.decisions.flatMap((decision) => {
        const found = saved.selections.find((selection) => selection.id === decision.id);
        return found ? [found] : [];
      });
      return <Card key={offer.id}>
        <CardHeader>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <CardTitle>{offer.name}</CardTitle>
              <CardDescription>{offer.sourceId} · offered by {offer.targetElementId}</CardDescription>
            </div>
            <Badge variant="outline">{offer.effectiveEnabled ? "Enabled" : "Disabled"} · default: {offer.defaultSource}</Badge>
          </div>
        </CardHeader>
        <CardContent className="flex flex-col gap-4">
          {offer.description && <CharacterDescription>{offer.description}</CharacterDescription>}
          <p className="text-sm text-muted-foreground">{overrideText}</p>
          <div className="flex flex-wrap gap-2">
            <Button type="button" variant="outline" className="min-h-11" disabled={pending?.kind === "character-option" && pending.override === true}
              onClick={() => edit(`option:${offer.id}`, { kind: "character-option", offerId: offer.id, override: true })}>Enable</Button>
            <Button type="button" variant="outline" className="min-h-11" disabled={pending?.kind === "character-option" && pending.override === false}
              onClick={() => edit(`option:${offer.id}`, { kind: "character-option", offerId: offer.id, override: false })}>Disable</Button>
            <Button type="button" variant="ghost" className="min-h-11" disabled={pending?.kind === "character-option" && pending.override === null}
              onClick={() => edit(`option:${offer.id}`, { kind: "character-option", offerId: offer.id, override: null })}>Clear player override</Button>
          </div>
          {offer.mechanics.length > 0 && <div>
            <h3 className="font-medium">Projected mechanics</h3>
            <ul className="mt-2 flex flex-col gap-2 text-sm">
              {offer.mechanics.map((mechanic) => <li key={mechanic.id}>
                <span className="font-medium">{mechanic.kind}</span> — {mechanic.summary}
              </li>)}
            </ul>
          </div>}
          {decisions.length > 0 && <CandidateList
            section={{ ...section, selections: decisions }} saved={saved} local={local} edit={edit}
            focusedKey={focusedKey} setFocusedKey={setFocusedKey} visible={visible} />}
        </CardContent>
      </Card>;
    })}
    {section.offers.length === 0 && <p className="text-sm text-muted-foreground">No offered Character Options are available in this section.</p>}
  </div>;
}

function DndWield({ saved, edit, unsaved }: { saved: CharacterBuild; edit: Props["edit"]; unsaved: boolean }) {
  const [weapon, setWeapon] = useState("");
  const [hands, setHands] = useState("");
  const partial = saved.dnd!.partialResults;
  const offers = partial.wieldOffers;
  const offer = offers?.find((item) => item.ownedItemId === weapon);
  useEffect(() => { setWeapon(""); setHands(""); }, [saved.revision]);
  if (!offers) return <p className="text-sm">Wield options are unavailable while calculation is {partial.calculationStatus}.</p>;
  const wield = (weaponOwnedItemId: string | null, handIds: string[] | null) =>
    edit("wield", { kind: "wield", expectedContent: saved.content, weaponOwnedItemId, handIds });
  return <div className="space-y-3">
    <p className="text-sm">Currently wielded: {saved.ownedItems.find((item) => item.id === saved.weaponId)?.name ?? "None"}</p>
    <label className="block text-sm" htmlFor="dnd-wield-weapon">Choose an owned weapon</label>
    <NativeSelect id="dnd-wield-weapon" className="min-h-11 w-full" value={weapon} disabled={unsaved}
      onChange={(event) => {
        const id = event.target.value; setWeapon(id); setHands("");
        const selected = offers.find((item) => item.ownedItemId === id);
        if (selected?.state === "available" && selected.automaticHandIds) wield(id, null);
      }}>
      <NativeSelectOption value="">Choose a weapon</NativeSelectOption>
      {offers.map((item) => <NativeSelectOption key={item.ownedItemId} value={item.ownedItemId}>
        {saved.ownedItems.find((owned) => owned.id === item.ownedItemId)?.name ?? item.ownedItemId} · {item.state}
      </NativeSelectOption>)}
    </NativeSelect>
    {offer && reasonList(offer.reasons, "Wield availability")}
    {offer?.state === "available" && offer.choices && offer.choices.length > 1 && <>
      <label className="block text-sm" htmlFor="dnd-wield-hands">Choose a hand allocation</label>
      <NativeSelect id="dnd-wield-hands" className="min-h-11 w-full" value={hands} disabled={unsaved}
        onChange={(event) => setHands(event.target.value)}>
        <NativeSelectOption value="">Choose hands</NativeSelectOption>
        {offer.choices.map((choice, index) => <NativeSelectOption key={JSON.stringify(choice.handIds)} value={String(index)}>
          {choice.hands.map((hand) => hand.label).join(" + ")} · {choice.uses.map((use) => use.label).join(", ")}
        </NativeSelectOption>)}
      </NativeSelect>
      <Button type="button" className="min-h-11" disabled={unsaved || hands === ""}
        onClick={() => { const choice = offer.choices?.[Number(hands)]; if (choice) wield(offer.ownedItemId, choice.handIds); }}>
        Wield with selected hands
      </Button>
    </>}
    {saved.weaponId && <Button type="button" variant="outline" className="min-h-11" disabled={unsaved}
      onClick={() => wield(null, null)}>Unequip weapon</Button>}
    {partial.handIntents?.map((intent) => <div key={intent.ownedItemId} className="border-t border-border pt-3">
      <p className="text-sm">Retained hand intent · {intent.state} · {intent.ownedItemId}</p>
      {reasonList(intent.reasons, "Hand intent")}
      <Button type="button" variant="outline" className="min-h-11" disabled={unsaved}
        onClick={() => edit(`clear-wield:${intent.ownedItemId}`, {
          kind: "clear-wield", expectedContent: saved.content, ownedItemId: intent.ownedItemId,
        })}>Clear retained hand intent</Button>
    </div>)}
  </div>;
}

function EquipmentSection({ saved, local, edit, unsaved }: { saved: CharacterBuild; local: Props["local"]; edit: Props["edit"]; unsaved: boolean }) {
  const equipmentEdit = local("equipment");
  const armorId = equipmentEdit?.kind === "equipment" ? equipmentEdit.armorId : saved.armorId;
  const weaponId = equipmentEdit?.kind === "equipment" ? equipmentEdit.weaponId : saved.weaponId;
  const selectedIds = new Set(saved.selections.filter((selection) => selection.answers.length > 0).map((selection) => selection.id));
  const visibleClaims = saved.equipmentClaims.filter((claim) => claim.claimed || selectedIds.has(claim.selectionId));
  return <Card>
    <CardHeader><CardTitle>Starting equipment</CardTitle>
      <CardDescription>Selecting a package does not claim it. Claim and equipment choices remain separate.</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-5">
      {visibleClaims.map((claim) => <div key={claim.selectionId} className="flex flex-wrap items-center justify-between gap-2 border-b border-border py-3">
        <span>{packageClaimLabel(claim, saved.selections)}</span>
        <div className="flex items-center gap-2">
          {!claim.claimed && <Badge variant="outline">Reminder · does not block completion</Badge>}
          <Button type="button" variant="outline" className="min-h-11" disabled={claim.claimed || Boolean(local(`claim:${claim.selectionId}`))}
            onClick={() => edit(`claim:${claim.selectionId}`, { kind: "claim", selectionId: claim.selectionId })}>
            {claim.claimed ? "Claimed" : local(`claim:${claim.selectionId}`) ? "Claim pending" : "Claim package"}
          </Button>
        </div>
      </div>)}
      {visibleClaims.length === 0 && <p className="text-sm text-muted-foreground">Choose a projected starting package before claiming it. No package is claimed automatically.</p>}
      <ul className="flex flex-col gap-2 text-sm">{saved.ownedItems.map((item) => <li key={item.id}>{item.quantity} × {item.name}</li>)}</ul>
      <FieldGroup>
        <Field><FieldLabel htmlFor="equipped-armor">Wear armor</FieldLabel>
          <NativeSelect className="min-h-11 w-full min-w-0" id="equipped-armor" value={armorId ?? ""}
            onChange={(event) => edit("equipment", { kind: "equipment", armorId: event.target.value || null, weaponId: weaponId ?? null })}>
            <NativeSelectOption value="">No armor worn</NativeSelectOption>
            {saved.ownedItems.filter((item) => item.canWear).map((item) => <NativeSelectOption key={item.id} value={item.id}>{item.name}</NativeSelectOption>)}
          </NativeSelect>
        </Field>
        {saved.dnd && ["1.2.0", "1.3.0"].includes(saved.content.packVersion)
          ? <DndWield key={saved.revision} saved={saved} edit={edit} unsaved={unsaved} />
          : <Field><FieldLabel htmlFor="equipped-weapon">Wield weapon</FieldLabel>
          <NativeSelect className="min-h-11 w-full min-w-0" id="equipped-weapon" value={weaponId ?? ""}
            onChange={(event) => edit("equipment", { kind: "equipment", armorId: armorId ?? null, weaponId: event.target.value || null })}>
            <NativeSelectOption value="">No weapon wielded</NativeSelectOption>
            {saved.ownedItems.filter((item) => item.canWield).map((item) => <NativeSelectOption key={item.id} value={item.id}>{item.name}</NativeSelectOption>)}
          </NativeSelect>
        </Field>}
      </FieldGroup>
    </CardContent>
  </Card>;
}

function ReviewSection({ saved, onNavigate }: { saved: CharacterBuild; onNavigate: Props["onNavigate"] }) {
  const selectionById = new Map(saved.selections.map((selection) => [selection.id, selection]));
  const unclaimed = selectedUnclaimedPackages(saved.equipmentClaims, saved.selections);
  return <div className="flex flex-col gap-5">
    <Card>
      <CardHeader><CardTitle>Build status</CardTitle>
        <CardDescription>Required build choices, sheet calculations and equipment claims are separate.</CardDescription></CardHeader>
      <CardContent className="flex flex-col gap-4">
        <div className="flex flex-wrap gap-2">
          <Badge variant={saved.buildComplete ? "secondary" : "outline"}>Build {saved.buildComplete ? "complete" : "incomplete"}</Badge>
          <Badge variant={saved.sheetReady ? "secondary" : "outline"}>Sheet {saved.sheetReady ? "ready" : "not ready"}</Badge>
          <Badge variant="outline">Saved revision {saved.revision}</Badge>
        </div>
        {reasonList(saved.completionIssues, "Build completion issues")}
        {reasonList(saved.readinessIssues, "Sheet readiness issues")}
      </CardContent>
    </Card>
    <Card>
      <CardHeader><CardTitle>Unclaimed package reminders</CardTitle>
        <CardDescription>These reminders do not block build completion and do not claim equipment.</CardDescription></CardHeader>
      <CardContent>
        {unclaimed.length === 0
          ? <p className="text-sm text-muted-foreground">There are no unclaimed starting packages.</p>
          : <ul className="flex flex-col gap-3">{unclaimed.map((claim) => {
            const stageId = selectionById.get(claim.selectionId)?.stageId;
            return <li key={claim.selectionId} className="flex flex-wrap items-center justify-between gap-2">
              <span>{packageClaimLabel(claim, saved.selections)} · not claimed</span>
              {stageId && <Button type="button" variant="outline" className="min-h-11" onClick={() => onNavigate(stageId)}>Review package</Button>}
            </li>;
          })}</ul>}
      </CardContent>
    </Card>
    <Card>
      <CardHeader><CardTitle>Review projected stages</CardTitle></CardHeader>
      <CardContent><ol className="flex flex-col gap-2">
        {saved.stages.map((stage) => <li key={stage.id}>
          <Button type="button" variant="ghost" className="h-auto min-h-11 justify-start whitespace-normal px-2 py-2 text-left"
            onClick={() => onNavigate(stage.id)}>{stage.label} · {stageStateLabel(stage.state)}</Button>
        </li>)}
      </ol></CardContent>
    </Card>
  </div>;
}

function DescriptionPanel({ candidate }: { candidate: BrowseCandidate | undefined }) {
  return <section aria-label="Candidate description" aria-live="polite" className="flex min-h-64 flex-col gap-4 border border-border p-4">
    <p className="text-xs font-medium uppercase tracking-wide text-muted-foreground">Description</p>
    {!candidate ? <div className="flex flex-1 items-center">
      <p className="text-sm text-muted-foreground">Focus or preview a candidate to read its full description. Previewing never changes your choices.</p>
    </div> : <>
      <div className="flex flex-col gap-2">
        <h2 className="text-xl font-semibold">{candidate.option.name}</h2>
        <p className="break-all text-xs text-muted-foreground">{candidate.option.sourceId || "Source unavailable"} · {eligibilityLabel(candidate.option.eligibility?.state)}</p>
      </div>
      {candidate.option.description
        ? <CharacterDescription>{candidate.option.description}</CharacterDescription>
        : <p className="text-sm text-muted-foreground">No full description was supplied by this pinned content.</p>}
      {candidate.option.eligibility && reasonList(candidate.option.eligibility.reasons, "Prerequisite status")}
      {candidate.option.decisions && candidate.option.decisions.length > 0 && <div>
        <h3 className="font-medium">Offered decisions</h3>
        <ul className="mt-2 flex flex-col gap-1 text-sm">
          {candidate.option.decisions.map((decision) => <li key={decision.id}>{decision.name} · {decision.count} choice(s)</li>)}
        </ul>
      </div>}
      {candidate.option.mechanics && candidate.option.mechanics.length > 0 && <div>
        <h3 className="font-medium">Mechanics</h3>
        <ul className="mt-2 flex flex-col gap-2 text-sm">
          {candidate.option.mechanics.map((mechanic) => <li key={mechanic.id}>{mechanic.kind}: {mechanic.summary}</li>)}
        </ul>
      </div>}
    </>}
  </section>;
}

function SavedSheet({ saved, unsaved, latestSnapshotUnavailable }: {
  saved: CharacterBuild;
  unsaved: boolean;
  latestSnapshotUnavailable: boolean;
}) {
  if (latestSnapshotUnavailable) return <Card>
    <CardHeader><CardTitle>Saved sheet unavailable</CardTitle>
      <CardDescription>The latest saved build snapshot could not be read.</CardDescription></CardHeader>
    <CardContent><Alert role="status">
      <AlertTitle>Previous calculation hidden</AlertTitle>
      <AlertDescription>
        No earlier sheet is shown as current. Refresh the saved build to verify its latest calculation. Your unsaved input remains preserved.
      </AlertDescription>
    </Alert></CardContent>
  </Card>;

  return <Card>
    <CardHeader><CardTitle>Saved sheet</CardTitle>
      <CardDescription>{unsaved ? `Saved revision ${saved.revision}; local edits are not reflected.` : `Calculation for saved revision ${saved.revision}.`}</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-4">
      {!saved.sheetReady || !saved.sheet ? <Alert>
        <AlertTitle>{saved.status === "failed" ? "Calculation failed" : "Sheet not ready"}</AlertTitle>
        <AlertDescription>
          {saved.failure ?? "No unresolved or stale result is presented as a current statistic."}
          {reasonList(saved.readinessIssues, "Readiness details")}
        </AlertDescription>
      </Alert> : <>
        <dl className="grid gap-3 sm:grid-cols-2">
          {saved.sheet.statistics.map((statistic) => <div key={statistic.id} className="flex flex-col gap-1">
            <dt className="text-sm text-muted-foreground">{statistic.name}</dt>
            <dd className="font-semibold">{statistic.value ?? "Unavailable"}</dd>
            <dd className="break-all text-xs text-muted-foreground">{statistic.sources.join(" · ")}</dd>
            {statistic.issues && reasonList(statistic.issues, "Calculation issues")}
          </div>)}
        </dl>
        {saved.dnd?.partialResults.weaponAttacks == null && saved.sheet.attacks.length > 0 && <div className="flex flex-col gap-2">
          <h3 className="font-medium">Attacks</h3>
          {saved.sheet.attacks.map((attack, index) => <p key={`${attack.name}:${index}`} className="text-sm">
            {attack.name}: {attack.toHit >= 0 ? "+" : ""}{attack.toHit} to hit / {attack.damage}{attack.mastery ? ` / ${attack.mastery}` : ""}
          </p>)}
        </div>}
        {saved.sheet.entries.length > 0 && <div className="flex flex-col gap-2">
          <h3 className="font-medium">Features and reminders</h3>
          {saved.sheet.entries.map((entry) => <div key={entry.id}>
            <h4 className="text-sm font-medium">{entry.name}</h4>
            {entry.description && <CharacterDescription>{entry.description}</CharacterDescription>}
            {entry.usage && <p className="text-xs text-muted-foreground">{entry.usage}</p>}
          </div>)}
        </div>}
        <p className="font-medium">{saved.sheet.gold} GP</p>
      </>}
    </CardContent>
  </Card>;
}

export function GuidedBuildStage({ saved, stageId, onNavigate, onRefresh, local, edit, unsaved, latestSnapshotUnavailable }: Props) {
  const resolution = useMemo(() => resolveBuildStage(saved, stageId), [saved, stageId]);
  const [query, setQuery] = useState("");
  const [browseSource, setBrowseSource] = useState("");
  const [eligibility, setEligibility] = useState("");
  const [focusedKey, setFocusedKey] = useState<string | null>(null);

  const allCandidates = useMemo(() => resolution.state === "resolved"
    ? candidatesForSections(resolution.sections) : [], [resolution]);
  const visibleCandidates = useMemo(() => filterBrowseCandidates(allCandidates, {
    query, sourceId: browseSource, eligibility,
  }), [allCandidates, query, browseSource, eligibility]);
  useEffect(() => {
    setFocusedKey((current) => retainVisibleFocus(current, visibleCandidates));
  }, [visibleCandidates]);

  if (resolution.state !== "resolved") return <Alert role="status">
    <AlertTitle>{resolution.state === "stale" ? "Saved stage unavailable" : "Build stages unavailable"}</AlertTitle>
    <AlertDescription>
      {resolution.message} Refresh saved state before relying on this projection.
      <Button type="button" variant="outline" className="mt-3 min-h-11" onClick={() => { void onRefresh().catch(() => undefined); }}>
        Refresh saved build
      </Button>
    </AlertDescription>
  </Alert>;

  const focusedCandidate = visibleCandidates.find((candidate) => candidate.key === focusedKey);
  const sectionName = new Map(resolution.sections.flatMap((item) =>
    typeof item.section?.id === "string" ? [[item.section.id, item.section.id] as const] : []));
  const pendingAbilityEdit = local("abilities");
  const inputs = pendingAbilityEdit?.kind === "abilities" ? pendingAbilityEdit.inputs
    : Object.fromEntries(saved.abilities.flatMap((ability) => ability.input == null ? [] : [[ability.id, ability.input]]));
  const pendingSources = local("sources");
  const selectedSourceIds = pendingSources?.kind === "sources" ? pendingSources.sourceIds
    : saved.sources.filter((source) => source.selected).map((source) => source.id);

  return <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1.35fr)_minmax(18rem,0.8fr)]">
    <section aria-labelledby="projected-stage-title" className="flex min-w-0 flex-col gap-6">
      <header className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="text-sm font-medium text-muted-foreground">Projected stage</p>
          <h1 id="projected-stage-title" className="text-3xl font-semibold tracking-tight">{resolution.stage.label}</h1>
        </div>
        <Badge variant="outline">{stageStateLabel(resolution.stage.state)}</Badge>
      </header>
      {reasonList(resolution.stage.reasons, "Stage status")}
      {(resolution.sections.some((section) => section.kind === "selections" || section.kind === "character-options")) && <>
        <Card>
          <CardHeader><CardTitle>Explore options</CardTitle>
            <CardDescription>Search and browse only candidates returned for this pinned Character. Preview does not apply an option.</CardDescription></CardHeader>
          <CardContent className="grid gap-4 sm:grid-cols-3">
            <Field>
              <FieldLabel htmlFor="candidate-search">Search name or description</FieldLabel>
              <Input className="min-h-11" id="candidate-search" type="search" value={query} onChange={(event) => setQuery(event.target.value)} />
            </Field>
            <Field>
              <FieldLabel htmlFor="candidate-source-filter">Browse Source</FieldLabel>
              <NativeSelect className="min-h-11 w-full min-w-0" id="candidate-source-filter" value={browseSource}
                onChange={(event) => setBrowseSource(event.target.value)}>
                <NativeSelectOption value="">All available Sources</NativeSelectOption>
                {saved.sources.map((source) => <NativeSelectOption key={source.id} value={source.id}>{source.name}</NativeSelectOption>)}
              </NativeSelect>
            </Field>
            <Field>
              <FieldLabel htmlFor="candidate-eligibility-filter">Prerequisite status</FieldLabel>
              <NativeSelect className="min-h-11 w-full min-w-0" id="candidate-eligibility-filter" value={eligibility}
                onChange={(event) => setEligibility(event.target.value)}>
                <NativeSelectOption value="">All statuses</NativeSelectOption>
                <NativeSelectOption value="eligible">Eligible</NativeSelectOption>
                <NativeSelectOption value="unmet">Unmet</NativeSelectOption>
                <NativeSelectOption value="unresolved">Unresolved</NativeSelectOption>
              </NativeSelect>
            </Field>
            <fieldset className="flex flex-col gap-2 sm:col-span-3">
              <legend className="text-sm font-medium">Included Sources · saved restriction</legend>
              <p className="text-xs text-muted-foreground">This limits optional candidates only; it does not grant access or suppress required Grants.</p>
              <div className="flex flex-wrap gap-x-5 gap-y-3">
                {saved.sources.map((source) => {
                  const checked = selectedSourceIds.includes(source.id);
                  const id = `source-restriction-${encodeURIComponent(source.id)}`;
                  return                   <div className="flex min-h-11 items-center gap-3" key={source.id}>
                    <Checkbox id={id} checked={checked} onCheckedChange={(value) => {
                      const next = value === true ? [...selectedSourceIds, source.id] : selectedSourceIds.filter((item) => item !== source.id);
                      edit("sources", { kind: "sources", sourceIds: [...new Set(next)] });
                    }} />
                    <FieldLabel htmlFor={id}>{source.name}</FieldLabel>
                  </div>;
                })}
                {saved.sources.length === 0 && <p className="text-sm text-muted-foreground">No Sources are projected for this pinned build.</p>}
              </div>
            </fieldset>
            {(query || browseSource || eligibility) && <Button type="button" variant="ghost" className="min-h-11 sm:col-span-3 sm:justify-self-start"
              onClick={() => { setQuery(""); setBrowseSource(""); setEligibility(""); }}>Clear all browse filters</Button>}
          </CardContent>
        </Card>
      </>}
      {resolution.sections.map((section, index) => {
        const projectedId = section.section?.id;
        const id = typeof projectedId === "string" && projectedId ? projectedId : `projected-section-${index}`;
        const heading = typeof projectedId === "string" ? sectionName.get(projectedId) ?? "Projected section" : "Projected section unavailable";
        return <section key={`${id}:${index}`} aria-labelledby={`section-${index}`} className="flex min-w-0 flex-col gap-4">
          {section.issue && <Alert>
            <AlertTitle>Some projected content is unavailable</AlertTitle>
            <AlertDescription>{section.issue} Other valid sections and saved input remain available.</AlertDescription>
          </Alert>}
          {section.kind === "unsupported" ? <Alert>
            <AlertTitle>Section unavailable</AlertTitle>
          <AlertDescription>
            {section.issue ?? "This section kind is not supported by this client. Refresh to check for a supported projection."}
            <Button type="button" variant="outline" className="mt-3 min-h-11" onClick={() => { void onRefresh().catch(() => undefined); }}>
              Refresh saved build
            </Button>
          </AlertDescription>
          </Alert> : <>
            <h2 id={`section-${index}`} className="text-xl font-semibold">{heading}</h2>
            {section.kind === "details" && detailsFor(saved, edit, local)}
            {section.kind === "selections" && <SelectionSection section={section} saved={saved} local={local} edit={edit}
              focusedKey={focusedKey} setFocusedKey={setFocusedKey}
              visible={visibleCandidates.filter((candidate) => section.selections.some((item) => item.id === candidate.selection.id))} />}
            {section.kind === "character-options" && <CharacterOptionsSection section={section} saved={saved} local={local} edit={edit}
              focusedKey={focusedKey} setFocusedKey={setFocusedKey} visible={visibleCandidates} />}
            {section.kind === "abilities" && <CharacterAbilities saved={saved} inputs={inputs}
              edit={edit} unsaved={unsaved} generationPending={local("ability-generation")?.kind === "ability-generation"} />}
            {section.kind === "equipment" && <EquipmentSection saved={saved} local={local} edit={edit} unsaved={unsaved || latestSnapshotUnavailable} />}
            {section.kind === "review" && <ReviewSection saved={saved} onNavigate={onNavigate} />}
          </>}
        </section>;
      })}
      {resolution.sections.length === 0 && <Alert>
        <AlertTitle>No sections projected</AlertTitle>
        <AlertDescription>This stage has no mapped sections. Other projected stages remain available.</AlertDescription>
      </Alert>}
    </section>
    <aside className="flex min-w-0 flex-col gap-5 lg:sticky lg:top-4">
      <ScrollArea className="max-h-[70vh] border border-border p-4">
        <DescriptionPanel candidate={focusedCandidate} />
      </ScrollArea>
      <SavedSheet saved={saved} unsaved={unsaved} latestSnapshotUnavailable={latestSnapshotUnavailable} />
    </aside>
  </div>;
}

