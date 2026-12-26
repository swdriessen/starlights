import { useState, useSyncExternalStore } from "react";
import { useQuery } from "@tanstack/react-query";
import type { components } from "@starlights/api-client";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { NativeSelect, NativeSelectOption } from "@starlights/ui-framework/native-select";
import { generatedApi } from "@/lib/api-client";
import { getCharacterBuild, type CharacterBuild } from "./character-build-api";
import { readRevision } from "./reliable-edit-state";

type Request = components["schemas"]["AuthoredWeaponRequest"];
type Allocation = components["schemas"]["AuthoredWeaponAllocationRequest"];
type Reasons = components["schemas"]["CharacterReasonResponse"][];
const changed = "starlights:authored-weapons-pending-changed";

function subscribe(notify: () => void) {
  window.addEventListener(changed, notify);
  window.addEventListener("storage", notify);
  return () => { window.removeEventListener(changed, notify); window.removeEventListener("storage", notify); };
}

function sameContent(left: CharacterBuild["content"], right: CharacterBuild["content"]) {
  return left.packId === right.packId && left.packVersion === right.packVersion
    && left.characterElementId === right.characterElementId;
}

function ReasonList({ reasons }: { reasons: Reasons }) {
  return <>{reasons.map((reason, index) => <p key={`${reason.code}:${index}`} className="text-sm">
    {reason.message} ({reason.code})
  </p>)}</>;
}

/** Explicit, revision-qualified wielding choices for the discovered D&D capability. */
export function AuthoredWeapons({ id, owner, saved, unsaved, onRefresh }: {
  id: string; owner: string; saved: CharacterBuild; unsaved: boolean; onRefresh: () => Promise<unknown>;
}) {
  const key = `starlights:authored-weapons:${owner}:${id}`;
  const query = useQuery({
    queryKey: ["authored-weapons", id, saved.revision, saved.content.packId, saved.content.packVersion,
      saved.content.characterElementId],
    queryFn: async ({ signal }) => {
      const { data, response } = await generatedApi.GET("/api/characters/{characterId}/authored-wield",
        { params: { path: { characterId: id } }, signal });
      if (!response.ok || !data || !Array.isArray(data.offers) || !Array.isArray(data.allocations)
        || !Array.isArray(data.attacks) || !Array.isArray(data.issues)) throw new Error("Weapon view unavailable.");
      return { ...data, revision: readRevision(data.revision) };
    }, retry: false,
  });
  const rawPending = useSyncExternalStore(subscribe, () => {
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
        && Array.isArray(value.allocations) && value.allocations.every((item) =>
          item && typeof item.ownedItemId === "string" && typeof item.useId === "string"
          && Array.isArray(item.handIds) && item.handIds.every((hand) => typeof hand === "string"))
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
      const { data, response } = await generatedApi.POST("/api/characters/{characterId}/authored-wield",
        { params: { path: { characterId: id } }, body: request });
      if (!response.ok || !data || data.operationId !== request.operationId
        || !sameContent(data.build.content, request.expectedContent))
        throw new Error("Weapon operation response was not verified.");
      const accepted = readRevision(data.acceptedRevision);
      const current = await getCharacterBuild(id);
      if (!sameContent(current.content, request.expectedContent) || current.revision < accepted)
        throw new Error("The accepted operation is not visible.");
      const stored = sessionStorage.getItem(key);
      if (stored && JSON.parse(stored)?.operationId === request.operationId) {
        sessionStorage.removeItem(key);
        window.dispatchEvent(new Event(changed));
      }
    } catch {
      setError("The operation could not be confirmed. Retry the same operation before another edit.");
      setBusy(false);
      return;
    }
    try { await onRefresh(); }
    catch {
      setRefreshRequired(true);
      setError("The operation was confirmed, but the saved build could not be refreshed.");
    } finally { setBusy(false); }
  }

  function submit(allocations: Allocation[]) {
    const request: Request = { operationId: crypto.randomUUID(), expectedRevision: saved.revision,
      expectedContent: saved.content, allocations };
    try {
      sessionStorage.setItem(key, JSON.stringify(request));
      window.dispatchEvent(new Event(changed));
      void send(request);
    } catch { setError("This tab cannot retain an operation for safe retry; nothing was sent."); }
  }

  if (query.isError) return <Alert role="alert"><AlertTitle>Weapons unavailable</AlertTitle>
    <AlertDescription>Reload the saved build and try again.</AlertDescription></Alert>;
  if (!query.data) return null;
  if (!sameContent(query.data.content, saved.content) || query.data.revision !== saved.revision)
    return <Alert role="alert"><AlertTitle>Weapons are out of date</AlertTitle>
      <AlertDescription>Reload the saved build before editing.</AlertDescription></Alert>;
  return <Card><CardHeader><CardTitle><h2>Wielded weapons</h2></CardTitle>
    <CardDescription>Assign owned weapons to available hands explicitly.</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-3">
      {error && <Alert role="alert"><AlertTitle>Weapon operation</AlertTitle><AlertDescription>{error}</AlertDescription></Alert>}
      {refreshRequired && <Button type="button" disabled={busy} onClick={() => {
        setBusy(true);
        void onRefresh().then(() => { setRefreshRequired(false); setError(""); })
          .catch(() => undefined).finally(() => setBusy(false));
      }}>Reload saved build</Button>}
      {pending === "invalid" && <Alert role="alert"><AlertTitle>Saved operation unavailable</AlertTitle>
        <AlertDescription>Edits are paused because this tab's saved operation cannot be verified.</AlertDescription></Alert>}
      {pending && pending !== "invalid" && <Button type="button" disabled={busy || unsaved}
        onClick={() => void send(pending)}>Retry pending weapon operation</Button>}
      <ReasonList reasons={query.data.issues} />
      <WeaponEditor key={`${saved.revision}`} view={query.data} saved={saved}
        disabled={unsaved || busy || refreshRequired || pending !== null} onSubmit={submit} />
      {query.data.attacks.map((attack) => <section key={`${attack.ownedItemId}:${attack.useId}`} className="border-t border-border pt-3">
        <p><strong>{attack.name}</strong> · {attack.state}</p>
        {attack.state === "resolved" && <p>Attack {attack.toHit} · {attack.damage}</p>}
        <ReasonList reasons={attack.issues} />
        {attack.alternatives.map((alternative, index) => <p key={`${alternative.kind}:${index}`} className="text-sm">
          {alternative.condition}: {alternative.description} ({alternative.source})
        </p>)}
      </section>)}
    </CardContent></Card>;
}

function WeaponEditor({ view, saved, disabled, onSubmit }: {
  view: components["schemas"]["AuthoredWeaponsResponse"]; saved: CharacterBuild; disabled: boolean;
  onSubmit: (allocations: Allocation[]) => void;
}) {
  const [draft, setDraft] = useState<Allocation[]>(() => view.allocations.map(({ ownedItemId, useId, handIds }) =>
    ({ ownedItemId, useId, handIds })));
  const hands = draft.flatMap((item) => item.handIds);
  const canSubmit = draft.length <= 2 && new Set(hands).size === hands.length
    && draft.every((item) => view.offers.some((offer) => offer.ownedItemId === item.ownedItemId
      && offer.uses.some((use) => use.useId === item.useId && use.handSets.some((set) =>
        set.length === item.handIds.length && set.every((hand) => item.handIds.includes(hand))))));
  return <>
    {draft.filter((item) => !view.offers.some((offer) => offer.ownedItemId === item.ownedItemId)).map((item) =>
      <section key={item.ownedItemId}>
        <p>Unavailable retained item: {item.ownedItemId}</p>
        <ReasonList reasons={view.allocations.find((allocation) => allocation.ownedItemId === item.ownedItemId)?.reasons ?? []} />
        <Button type="button" disabled={disabled}
          onClick={() => setDraft((old) => old.filter((entry) => entry.ownedItemId !== item.ownedItemId))}>
          Remove unavailable allocation
        </Button>
      </section>)}
    {view.offers.map((offer) => {
      const options = offer.uses.flatMap((use) => use.handSets.map((handIds) =>
        ({ ownedItemId: offer.ownedItemId, useId: use.useId, handIds, label: `${use.label} · ${handIds.join(", ")}` })));
      const current = draft.find((item) => item.ownedItemId === offer.ownedItemId);
      const index = current ? options.findIndex((item) => item.useId === current.useId
        && item.handIds.length === current.handIds.length
        && item.handIds.every((hand) => current.handIds.includes(hand))) : -1;
      const name = saved.ownedItems.find((item) => item.id === offer.ownedItemId)?.name ?? offer.ownedItemId;
      const retained = view.allocations.find((item) => item.ownedItemId === offer.ownedItemId);
      return <section key={offer.ownedItemId} className="flex flex-col gap-1">
        <label htmlFor={`weapon-${offer.ownedItemId}`}>{name}</label>
        <NativeSelect id={`weapon-${offer.ownedItemId}`} disabled={disabled}
          value={current ? index < 0 ? "retained" : String(index) : ""}
          onChange={(event) => {
            const option = options[Number(event.target.value)];
            setDraft((old) => [...old.filter((item) => item.ownedItemId !== offer.ownedItemId),
              ...(event.target.value === "" || !option ? [] :
                [{ ownedItemId: option.ownedItemId, useId: option.useId, handIds: option.handIds }])]);
          }}>
          <NativeSelectOption value="">Not wielded</NativeSelectOption>
          {current && index < 0 && <NativeSelectOption value="retained">Unavailable retained allocation</NativeSelectOption>}
          {options.map((option, optionIndex) => <NativeSelectOption key={optionIndex} value={String(optionIndex)}>
            {option.label}
          </NativeSelectOption>)}
        </NativeSelect>
        <ReasonList reasons={offer.reasons} />
        {retained && <ReasonList reasons={retained.reasons} />}
      </section>;
    })}
    {!canSubmit && <p role="alert">Remove unavailable allocations and choose no more than two weapons with no overlapping hands.</p>}
    <Button type="button" disabled={disabled || !canSubmit} onClick={() => onSubmit(draft)}>Save wielded weapons</Button>
  </>;
}
