import { ApiError } from "@starlights/api-client";
import { useCallback, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeftIcon, CheckCircle2Icon, CircleDashedIcon } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Badge } from "@starlights/ui-framework/badge";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { CharacterBuildApiError, characterBuildKey, getCharacterBuild, type CharacterBuild } from "./character-build-api";
import { CharacterDetailsApiError, characterKey, getCharacter, type CharacterSummary } from "./characters-api";
import { CharacterError, CharacterLoading } from "./character-feedback";
import { CharacterDescription } from "./character-description";
import { DndWeaponAttacks } from "./dnd-advancement";
import { packageClaimLabel, selectedUnclaimedPackages } from "./character-build-projection";
import { ReferenceCharacterPage } from "./reference-character-page";
import { characterConflictDescription, conflictKindFromFailure, type AuthoritativeReadConflict } from "./reliable-edit-state";

function isCharacterReadConflict(error: unknown): boolean {
  if (error instanceof CharacterDetailsApiError || error instanceof CharacterBuildApiError)
    return conflictKindFromFailure(error.failure) !== null;
  return false;
}

export function CharacterOverviewPage() {
  const { id = "" } = useParams();
  const [editorState, setEditorState] = useState<{ id: string; pending: boolean; snapshot: CharacterBuild } | null>(null);
  const onEditorState = useCallback((state: { pending: boolean; snapshot: CharacterBuild }) =>
    setEditorState({ id, ...state }), [id]);
  const saved = useQuery({
    queryKey: characterKey(id), queryFn: ({ signal }) => getCharacter(id, signal), retry: false,
    refetchOnWindowFocus: (query) => !isCharacterReadConflict(query.state.error),
    refetchOnReconnect: (query) => !isCharacterReadConflict(query.state.error),
    refetchOnMount: (query) => !isCharacterReadConflict(query.state.error),
  });
  const refetchSaved = saved.refetch;
  const recoverOwnerDetails = useCallback(async () => {
    const result = await refetchSaved({ throwOnError: true });
    if (!result.data) throw new Error("The latest Character details were not returned.");
    return result.data;
  }, [refetchSaved]);

  if (saved.isPending && !saved.data) return <CharacterLoading />;
  if (saved.isError && !saved.data) return <>
    <Button variant="ghost" nativeButton={false} render={<Link to="/characters" />} className="self-start">
      <ArrowLeftIcon data-icon="inline-start" /> Your characters
    </Button>
    <CharacterError title={saved.error instanceof ApiError && saved.error.status === 404 ? "Character not found" : "This Character could not be reopened"}
      retry={() => void saved.refetch()}>
      The Character may be unavailable or belong to another account. No replacement or reset has been made.
    </CharacterError>
  </>;

  if (!saved.data) return <CharacterLoading />;
  const detailsRefreshFailed = saved.isError;
  const hasPendingEditor = editorState?.id === id && editorState.pending;
  const ownerConflict = saved.error instanceof CharacterDetailsApiError
    ? conflictKindFromFailure(saved.error.failure) : null;
  const ownerConflictKindForMessage = ownerConflict
    ?? (!saved.data.buildSupported && hasPendingEditor ? "build-unsupported" : null);
  const ownerDetailsReadConflict: AuthoritativeReadConflict | null = ownerConflictKindForMessage
    ? { source: "owner-details", kind: ownerConflictKindForMessage } : null;
  return <>
    {detailsRefreshFailed ? <CharacterError title="Character details could not be refreshed" retry={() => void recoverOwnerDetails()}>
      {ownerConflictKindForMessage
        ? `${characterConflictDescription(ownerConflictKindForMessage)} Queued writes and reapplication are paused.`
        : "The latest owner-scoped details are unavailable. Existing editor input remains in place; no saved sheet is shown as current."}
    </CharacterError> : null}
    {saved.data.buildSupported || hasPendingEditor
      ? <SupportedCharacterOverview key={id} id={id} character={saved.data} detailsRefreshFailed={detailsRefreshFailed}
        ownerDetailsReadConflict={ownerDetailsReadConflict} ownerDetailsRefetch={recoverOwnerDetails}
        retainEditor={hasPendingEditor}
        editorState={editorState?.id === id ? editorState : null} onEditorState={onEditorState} />
      : <LegacyCharacterOverview id={id} character={saved.data} />}
  </>;
}

function LegacyCharacterOverview({ id, character }: { id: string; character: CharacterSummary }) {
  return <>
    <Button variant="ghost" nativeButton={false} render={<Link to="/characters" />} className="self-start">
      <ArrowLeftIcon data-icon="inline-start" /> Your characters
    </Button>
    <div className="flex flex-wrap items-start justify-between gap-4">
      <div className="flex min-w-0 flex-col gap-3">
        <p className="text-sm font-medium text-primary">Character overview</p>
        <h1 className="break-words text-4xl font-semibold tracking-tight">{character.name}</h1>
        <p className="text-muted-foreground">{character.rulesetId ?? "Retained legacy Character"}</p>
      </div>
      <Badge variant="outline">{character.rulesetId ? "Guided build unavailable" : "Legacy Character"}</Badge>
    </div>
    {character.rulesetId ? <Card>
      <CardHeader><CardTitle>A foundation for your character</CardTitle>
        <CardDescription>The exact content version selected at creation.</CardDescription></CardHeader>
      <CardContent><dl className="grid gap-4 text-sm">
        <div><dt className="text-muted-foreground">Ruleset</dt><dd>{character.rulesetId}</dd></div>
        <div><dt className="text-muted-foreground">Content pack</dt><dd>{character.content?.packId}</dd></div>
        <div><dt className="text-muted-foreground">Pinned version</dt><dd>{character.content?.packVersion}</dd></div>
        <div><dt className="text-muted-foreground">Character Element</dt><dd className="break-all font-mono text-xs">{character.content?.characterElementId}</dd></div>
      </dl></CardContent>
      <CardFooter><p className="text-xs text-muted-foreground">Newer content will not silently replace this version.</p></CardFooter>
    </Card> : <Alert>
      <CircleDashedIcon aria-hidden="true" />
      <AlertTitle>Original legacy state retained</AlertTitle>
      <AlertDescription>
        This Character has not been assigned a guessed Ruleset or content version.
        <Button variant="outline" nativeButton={false} render={<Link to={`/characters/${id}/builder`} />}>Open legacy builder</Button>
      </AlertDescription>
    </Alert>}
    <p className="break-all text-xs text-muted-foreground">Character ID: {character.characterId}</p>
  </>;
}

function SupportedCharacterOverview({ id, character, detailsRefreshFailed, ownerDetailsReadConflict,
  ownerDetailsRefetch, retainEditor, editorState, onEditorState }: {
  id: string;
  character: CharacterSummary;
  detailsRefreshFailed: boolean;
  ownerDetailsReadConflict: AuthoritativeReadConflict | null;
  ownerDetailsRefetch: () => Promise<CharacterSummary>;
  retainEditor: boolean;
  editorState: { id: string; pending: boolean; snapshot: CharacterBuild } | null;
  onEditorState: (state: { pending: boolean; snapshot: CharacterBuild }) => void;
}) {
  const build = useQuery({
    queryKey: characterBuildKey(id), queryFn: ({ signal }) => getCharacterBuild(id, signal),
    enabled: character.buildSupported === true || retainEditor, retry: false,
    refetchOnWindowFocus: (query) => !isCharacterReadConflict(query.state.error),
    refetchOnReconnect: (query) => !isCharacterReadConflict(query.state.error),
    refetchOnMount: (query) => !isCharacterReadConflict(query.state.error),
  });
  if (!build.data && build.isPending) return <CharacterLoading />;
  if (!build.data) return <>
    <Button variant="ghost" nativeButton={false} render={<Link to="/characters" />} className="self-start">Your characters</Button>
    <CharacterError title="Saved build status could not be checked" retry={() => void build.refetch()}>
      The Character was not opened in an assumed stage. Refresh the authoritative build before continuing.
    </CharacterError>
  </>;

  const latestBuild = reconcileBuildSnapshots(editorState?.snapshot, build.data);
  const buildConflictKind = build.error instanceof CharacterBuildApiError
    ? conflictKindFromFailure(build.error.failure) : null;
  const buildReadConflict: AuthoritativeReadConflict | null = buildConflictKind
    ? { source: "build-query", kind: buildConflictKind } : null;
  if (retainEditor || editorState?.pending || !latestBuild.buildComplete || detailsRefreshFailed || build.isError) return <ReferenceCharacterPage
    id={id}
    initialSnapshot={build.data}
    onPendingChange={onEditorState}
    ownerDetailsRefreshFailed={detailsRefreshFailed}
    ownerDetailsReadConflict={ownerDetailsReadConflict}
    buildReadConflict={buildReadConflict}
    ownerDetailsRefetch={ownerDetailsRefetch}
  />;

  return <CompletedCharacterOverview id={id} character={character} build={latestBuild} />;
}

/**
 * Revisions identify persisted facts; at equal revision a fresh successful GET
 * wins because asynchronous calculation status/readiness can change without
 * another edit revision.
 */
function reconcileBuildSnapshots(editorSnapshot: CharacterBuild | undefined, authoritativeSnapshot: CharacterBuild) {
  if (editorSnapshot && editorSnapshot.revision > authoritativeSnapshot.revision) return editorSnapshot;
  return authoritativeSnapshot;
}
function CompletedCharacterOverview({ id, character, build }: {
  id: string;
  character: CharacterSummary;
  build: CharacterBuild;
}) {
  return <>
    <Button variant="ghost" nativeButton={false} render={<Link to="/characters" />} className="self-start">
      <ArrowLeftIcon data-icon="inline-start" /> Your characters
    </Button>
    <div className="flex flex-wrap items-start justify-between gap-4">
      <div className="flex min-w-0 flex-col gap-3">
        <p className="text-sm font-medium text-primary">Completed Character</p>
        <h1 className="break-words text-4xl font-semibold tracking-tight">{build.name || character.name}</h1>
        <p className="text-sm text-muted-foreground">{build.content.packId} · pinned {build.content.packVersion}</p>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="secondary">Build complete</Badge>
        <Badge variant={build.sheetReady ? "secondary" : "outline"}>Sheet {build.sheetReady ? "ready" : "not ready"}</Badge>
        <Button className="min-h-11" nativeButton={false} render={<Link to={`/characters/${id}/build`} />}>Edit build</Button>
      </div>
    </div>
    <Alert role="status">
      <CheckCircle2Icon aria-hidden="true" />
      <AlertTitle>Your completed build is saved</AlertTitle>
      <AlertDescription>The overview opens first when you return. Choose Edit build to continue in the saved Ruleset stage.</AlertDescription>
    </Alert>
    <div className="grid items-start gap-6 lg:grid-cols-2">
      <Card>
        <CardHeader><CardTitle>Character details</CardTitle>
          <CardDescription>Optional personal details and the exact pinned content binding.</CardDescription></CardHeader>
        <CardContent className="flex flex-col gap-4">
          <p>{build.navigation.details.concept || "No concept written."}</p>
          {build.navigation.details.appearance && <div><h3 className="font-medium">Appearance</h3><p className="text-sm text-muted-foreground">{build.navigation.details.appearance}</p></div>}
          {build.navigation.details.personality && <div><h3 className="font-medium">Personality</h3><p className="text-sm text-muted-foreground">{build.navigation.details.personality}</p></div>}
          {build.navigation.details.backstory && <div><h3 className="font-medium">Backstory</h3><p className="text-sm text-muted-foreground">{build.navigation.details.backstory}</p></div>}
          <dl className="grid gap-2 border-t border-border pt-4 text-sm">
            <div><dt className="text-muted-foreground">Ruleset</dt><dd>{character.rulesetId}</dd></div>
            <div><dt className="text-muted-foreground">Character Element</dt><dd className="break-all font-mono text-xs">{build.content.characterElementId}</dd></div>
            <div><dt className="text-muted-foreground">Saved revision</dt><dd>{build.revision}</dd></div>
          </dl>
        </CardContent>
      </Card>
      <CompletedSheet build={build} />
    </div>
    {selectedUnclaimedPackages(build.equipmentClaims, build.selections).length > 0 && <Card>
      <CardHeader><CardTitle>Unclaimed package reminders</CardTitle>
        <CardDescription>These optional claims do not change build completion.</CardDescription></CardHeader>
      <CardContent><ul className="flex flex-col gap-2">
        {selectedUnclaimedPackages(build.equipmentClaims, build.selections).map((claim) =>
          <li key={claim.selectionId}>{packageClaimLabel(claim, build.selections)} · not claimed</li>)}
      </ul></CardContent>
    </Card>}
  </>;
}
export function CompletedSheet({ build }: { build: CharacterBuild }) {
  if (!build.sheetReady || !build.sheet) return <Card>
    <CardHeader><CardTitle>Character sheet</CardTitle><CardDescription>Saved revision {build.revision}</CardDescription></CardHeader>
    <CardContent>
      <Alert><AlertTitle>Sheet not ready</AlertTitle>
        <AlertDescription>
          {build.failure ?? "The build is complete, but at least one required calculation is unresolved."}
          {build.readinessIssues.length > 0 && <ul className="mt-3 flex flex-col gap-2">
            {build.readinessIssues.map((issue, index) => <li key={`${issue.code}:${index}`}>
              {issue.message} <span className="break-all text-xs">({issue.code} · {issue.subject.kind}:{issue.subject.id})</span>
            </li>)}
          </ul>}
        </AlertDescription>
      </Alert>
      <DndWeaponAttacks attacks={build.dnd?.partialResults.weaponAttacks} />
    </CardContent>
  </Card>;

  return <Card>
    <CardHeader><CardTitle>Character sheet</CardTitle><CardDescription>Calculation for saved revision {build.revision}</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-5">
      <dl className="grid gap-3 sm:grid-cols-2">
        {build.sheet.statistics.map((statistic) => <div key={statistic.id}>
          <dt className="text-sm text-muted-foreground">{statistic.name}</dt>
          <dd className="font-semibold">{statistic.value ?? "Unavailable"}</dd>
          <dd className="break-all text-xs text-muted-foreground">{statistic.sources.join(" · ")}</dd>
        </div>)}
      </dl>
      {build.dnd?.partialResults.weaponAttacks == null && build.sheet.attacks.map((attack, index) => <p key={`${attack.name}:${index}`} className="text-sm">
        {attack.name}: {attack.toHit >= 0 ? "+" : ""}{attack.toHit} to hit / {attack.damage}{attack.mastery ? ` / ${attack.mastery}` : ""}
      </p>)}
      <DndWeaponAttacks attacks={build.dnd?.partialResults.weaponAttacks} />
      {build.sheet.entries.map((entry) => <div key={entry.id}>
        <h3 className="font-medium">{entry.name}</h3>
        {entry.description && <CharacterDescription>{entry.description}</CharacterDescription>}
        {entry.usage && <p className="text-xs text-muted-foreground">{entry.usage}</p>}
      </div>)}
      <p className="font-medium">{build.sheet.gold} GP</p>
    </CardContent>
  </Card>;
}
