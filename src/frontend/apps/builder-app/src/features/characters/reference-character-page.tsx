import { useCallback, useEffect, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { Alert, AlertDescription, AlertTitle } from "@starlights/ui-framework/alert";
import { Badge } from "@starlights/ui-framework/badge";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { CharacterBuildApiError, characterBuildKey, getCharacterBuild, submitCharacterEdit, type CharacterBuild, type CharacterEdit } from "./character-build-api";
import { CharacterDetailsApiError, charactersKey, type CharacterSummary } from "./characters-api";
import { CharacterError, CharacterLoading } from "./character-feedback";
import {
  canReapplyFailure, characterConflictDescription, conflictKindFromFailure,
  type AuthoritativeReadConflict,
} from "./reliable-edit-state";
import { useCharacterNotifications } from "./use-character-notifications";
import { useReliableEdits } from "./use-reliable-edits";
import { isLatestSnapshotUnavailable, resolveBuildStage, stageStateLabel } from "./character-build-projection";
import { GuidedBuildStage } from "./guided-build-stage";
import { DndAdvancement } from "./dnd-advancement";

function isCharacterReadConflict(error: unknown): boolean {
  if (error instanceof CharacterDetailsApiError || error instanceof CharacterBuildApiError)
    return conflictKindFromFailure(error.failure) !== null;
  return false;
}

export function ReferenceCharacterPage({ id, initialSnapshot, onPendingChange, ownerDetailsRefreshFailed = false,
  ownerDetailsReadConflict = null, buildReadConflict = null, ownerDetailsRefetch }: {
  id: string;
  initialSnapshot?: CharacterBuild;
  onPendingChange?: (state: { pending: boolean; snapshot: CharacterBuild }) => void;
  ownerDetailsRefreshFailed?: boolean;
  ownerDetailsReadConflict?: AuthoritativeReadConflict | null;
  buildReadConflict?: AuthoritativeReadConflict | null;
  ownerDetailsRefetch?: () => Promise<CharacterSummary>;
}) {
  const query = useQuery({
    queryKey: characterBuildKey(id), queryFn: ({ signal }) => getCharacterBuild(id, signal),
    initialData: initialSnapshot,
    retry: false,
    refetchInterval: (current) => isCharacterReadConflict(current.state.error) ? false : 5_000,
    refetchOnWindowFocus: (current) => !isCharacterReadConflict(current.state.error),
    refetchOnReconnect: (current) => !isCharacterReadConflict(current.state.error),
    refetchOnMount: (current) => !isCharacterReadConflict(current.state.error),
  });
  const queryConflictKind = query.error instanceof CharacterBuildApiError
    ? conflictKindFromFailure(query.error.failure) : null;
  const currentBuildReadConflict = queryConflictKind
    ? { source: "build-query" as const, kind: queryConflictKind } : buildReadConflict;
  return <>
    <Button variant="ghost" nativeButton={false} render={<Link to="/characters" />} className="self-start">Your characters</Button>
    {query.data ? <ReferenceEditor key={id} snapshot={query.data} queryFailed={query.isError}
      ownerDetailsRefreshFailed={ownerDetailsRefreshFailed} ownerDetailsReadConflict={ownerDetailsReadConflict}
      buildReadConflict={currentBuildReadConflict} ownerDetailsRefetch={ownerDetailsRefetch}
      id={id} onPendingChange={onPendingChange} />
      : query.isPending ? <CharacterLoading />
      : <CharacterError title="This build could not be loaded" retry={() => void query.refetch()}>
        No replacement build has been created. Check your connection and try again.
      </CharacterError>}
  </>;
}
export function CharacterBuildEditorRoute() {
  const { id = "" } = useParams();
  return id ? <ReferenceCharacterPage id={id} />
    : <CharacterError title="Character unavailable">A Character ID is required to open this build.</CharacterError>;
}
function RetainedChoiceSummary({ saved, navigate }: { saved: CharacterBuild; navigate: (id: string) => void }) {
  const inactive = saved.retainedAnswers.filter((answer) => answer.state !== "active");
  if (inactive.length === 0) return null;
  return <Card>
    <CardHeader><CardTitle>Retained choices</CardTitle>
      <CardDescription>Dormant and invalid answers are preserved, inactive, and never silently reassigned.</CardDescription></CardHeader>
    <CardContent className="flex flex-col gap-3">
      {inactive.map((answer, index) => {
        const selection = saved.selections.find((item) => item.id === answer.decisionId);
        const stageId = selection?.stageId;
        const status = answer.state === "dormant" ? "Dormant" : answer.state === "invalid" ? "Invalid" : "Status unavailable";
        return <div key={`${answer.decisionId}:${answer.answerId}:${index}`} className="border-t border-border pt-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="break-all text-sm"><strong>{status}:</strong> {answer.answerId} · {answer.decisionId}</p>
            {stageId && <Button type="button" variant="outline" className="min-h-11" onClick={() => navigate(stageId)}>Review decision</Button>}
          </div>
          {answer.reasons.length > 0 && <ul className="mt-2 flex flex-col gap-2 text-sm text-muted-foreground">
            {answer.reasons.map((reason, reasonIndex) => <li key={`${reason.code}:${reasonIndex}`}>
              {reason.message} <span className="break-all text-xs">({reason.code} · {reason.subject.kind}:{reason.subject.id})</span>
            </li>)}
          </ul>}
        </div>;
      })}
    </CardContent>
  </Card>;
}
function ReferenceEditor({ id, snapshot, queryFailed, ownerDetailsRefreshFailed, ownerDetailsReadConflict,
  buildReadConflict, ownerDetailsRefetch, onPendingChange }: {
  id: string;
  snapshot: CharacterBuild;
  queryFailed: boolean;
  ownerDetailsRefreshFailed: boolean;
  ownerDetailsReadConflict: AuthoritativeReadConflict | null;
  buildReadConflict: AuthoritativeReadConflict | null;
  ownerDetailsRefetch?: () => Promise<CharacterSummary>;
  onPendingChange?: (state: { pending: boolean; snapshot: CharacterBuild }) => void;
}) {
  const client = useQueryClient();
  const readConflict = ownerDetailsReadConflict ?? buildReadConflict;
  const readConflictRef = useRef(readConflict);
  readConflictRef.current = readConflict;
  const refresh = useCallback(async () => {
    if (readConflictRef.current?.source === "owner-details" && ownerDetailsRefetch) {
      const ownerDetails = await ownerDetailsRefetch();
      if (!ownerDetails.buildSupported)
        throw new Error("This Character no longer supports the guided build; queued edits remain paused.");
    }
    return client.fetchQuery({
      queryKey: characterBuildKey(id), queryFn: () => getCharacterBuild(id), staleTime: 0,
    });
  }, [client, id, ownerDetailsRefetch]);
  const submit = useCallback((edit: { expectedRevision: number; operationId: string; action: CharacterEdit }) => submitCharacterEdit(id, edit), [id]);
  const accepted = useCallback(() => {
    void client.invalidateQueries({
      predicate: (query) => query.queryKey[0] === charactersKey[0]
        && (query.queryKey.length === 1
          || (query.queryKey.length === 2 && typeof query.queryKey[1] === "object" && query.queryKey[1] !== null)),
    });
  }, [client]);
  const editor = useReliableEdits(snapshot, submit, refresh, accepted, readConflict);
  const writesPaused = useRef(false);
  writesPaused.current = editor.writesPaused || readConflict !== null;
  const { reload } = editor;
  const notificationReload = useCallback(() => writesPaused.current ? Promise.resolve() : reload(), [reload]);
  const notifications = useCharacterNotifications(id, notificationReload, notificationReload);
  const { saved, active, drafts } = editor.state;
  const intent = [...(active ? [active] : []), ...drafts];
  const local = (key: string) => [...intent].reverse().find((item) => item.key === key)?.action;
  const unsaved = Boolean(active || drafts.length);
  const navPending = intent.some((item) => item.key === "navigation");
  const [currentStageId, setCurrentStageId] = useState<string | null>(snapshot.navigation?.lastStageId ?? null);
  const [checkedDependencyOperation, setCheckedDependencyOperation] = useState<string | null>(null);
  const previousServerStage = useRef(snapshot.navigation?.lastStageId ?? null);
  const previouslyHadNavigationEdit = useRef(false);
  const currentResolution = resolveBuildStage(saved, currentStageId);
  const latestSnapshotUnavailable = isLatestSnapshotUnavailable(queryFailed || ownerDetailsRefreshFailed, editor.refreshError);

  useEffect(() => { onPendingChange?.({ pending: unsaved, snapshot: saved }); }, [onPendingChange, saved, unsaved]);

  useEffect(() => {
    const savedStage = saved.navigation?.lastStageId ?? null;
    const serverStageChanged = previousServerStage.current !== savedStage;
    previousServerStage.current = savedStage;
    if (!navPending && (serverStageChanged || previouslyHadNavigationEdit.current))
      setCurrentStageId(savedStage);
    previouslyHadNavigationEdit.current = navPending;
  }, [saved.navigation?.lastStageId, navPending]);

  const navigate = (stageId: string) => {
    if (resolveBuildStage(saved, stageId).state !== "resolved") return;
    setCurrentStageId(stageId);
    if (saved.navigation.lastStageId !== stageId || navPending)
      editor.edit("navigation", { kind: "navigation", lastStageId: stageId });
  };
  const nameEdit = local("name");
  const name = nameEdit?.kind === "name" ? nameEdit.name : saved.name;
  const hasCorrectedDraft = Boolean(active && drafts.some((draft) =>
    draft.key === active.key && draft.operationId !== active.operationId
    && JSON.stringify(draft.action) !== JSON.stringify(active.action)));
  const dndEdit = active && (["level", "numeric", "wield", "clear-wield"].includes(active.action.kind)
    || (saved.dnd !== null && active.action.kind === "choice"));
  const canReapply = !editor.writesPaused && active && !dndEdit ? canReapplyFailure(active.failure, hasCorrectedDraft) : false;
  const status = active?.phase === "sending" ? "Saving changes..."
    : active?.phase === "unconfirmed" ? "Save outcome unconfirmed"
    : active?.phase === "conflict" ? active.failure === "revision-conflict" ? "Unsaved input / revision conflict" : "Unsaved input / conflict"
    : active?.phase === "rejected" ? "Unsaved input / edit rejected"
    : drafts.length ? "Unsaved changes"
    : saved.status === "pending" ? "Changes saved / calculation pending"
    : saved.status === "failed" ? "Changes saved / calculation failed" : "All changes saved";
  const observeFailure = (action: () => Promise<unknown>) => { void action().catch(() => { /* The reload error is rendered below. */ }); };

  return <>
    <div className="flex flex-wrap items-start justify-between gap-4">
      <div className="flex min-w-0 flex-col gap-2">
        <p className="text-sm font-medium text-primary">Guided Character build</p>
        <h1 className="break-words text-4xl font-semibold tracking-tight">{name || "The Nameless One"}</h1>
      </div>
      <div className="flex flex-wrap gap-2">
        <Badge variant={saved.buildComplete ? "secondary" : "outline"}>Build {saved.buildComplete ? "complete" : "incomplete"}</Badge>
        <Badge variant={saved.sheetReady ? "secondary" : "outline"}>Sheet {saved.sheetReady ? "ready" : "not ready"}</Badge>
        <Badge variant="outline">Revision {saved.revision}</Badge>
      </div>
    </div>
    <Alert role="status" aria-live="polite">
      <AlertTitle>{status}</AlertTitle>
      <AlertDescription>
        {unsaved ? "Your local input remains available. The sheet describes saved facts, not unconfirmed changes."
          : saved.status === "failed" ? saved.failure
          : saved.status === "pending" ? "The server accepted your changes. The calculation outcome will be shown separately."
          : "Choices, inputs and navigation are saved on this Character. Required and optional work are distinguished."}
        {editor.lastAcceptedRevision !== null && editor.lastAcceptedRevision !== saved.revision
          && <p>Last edit accepted at revision {editor.lastAcceptedRevision}; the displayed saved state is revision {saved.revision}.</p>}
      </AlertDescription>
    </Alert>
    {editor.readGate && <Alert role="status">
      <AlertTitle>{editor.readGate.recovered ? "Saved state checked / queued edits paused" : "Queued edits paused"}</AlertTitle>
      <AlertDescription>
        {characterConflictDescription(editor.readGate.conflict.kind)} An edit already sent will finish with its original outcome; no queued write or reapplication will start automatically.
        <div className="mt-2">
          {editor.readGate.recovered
            ? <Button variant="outline" className="min-h-11" onClick={editor.resumeQueuedEdits}>Resume queued edits</Button>
            : <Button variant="outline" className="min-h-11" onClick={() => observeFailure(editor.reload)}>Check saved state</Button>}
          {unsaved && (!active || active.phase === "sending" || active.phase === "unconfirmed") && <Button variant="outline" className="min-h-11"
            disabled={active?.phase === "sending" || active?.phase === "unconfirmed"}
            onClick={editor.discard}>Discard my unsaved input</Button>}
        </div>
      </AlertDescription>
    </Alert>}
    {saved.buildComplete && unsaved && <Alert role="status">
      <AlertTitle>The latest saved build is complete</AlertTitle>
      <AlertDescription>
        Your active and queued input remains here. Resolve or explicitly discard it before returning to the completed overview.
      </AlertDescription>
    </Alert>}
    {(queryFailed || editor.refreshError) && <CharacterError title="Latest saved state could not be checked" retry={() => observeFailure(editor.reload)}>
      {editor.refreshError ?? "The last loaded revision is shown. Your local input has not been replaced."}
    </CharacterError>}
    {notifications.connectionError && <Alert>
      <AlertTitle>Live update connection</AlertTitle>
      <AlertDescription>{notifications.connectionError}<Button variant="outline" className="min-h-11" onClick={notifications.reconnect}>Retry live updates</Button></AlertDescription>
    </Alert>}
    {active && active.phase !== "sending" && <Alert variant="destructive">
      <AlertTitle>{active.phase === "unconfirmed" ? "Confirm the save outcome"
        : active.failure === "revision-conflict" ? "Resolve the revision conflict"
        : active.failure === "content-changed" ? "Pinned content changed"
        : active.failure === "content-unavailable" ? "Pinned content unavailable"
        : active.failure === "build-unsupported" ? "Build not supported"
        : active.failure === "saved-state-invalid" ? "Saved Character state is invalid"
        : active.failure === "dependency-unavailable" ? "Required dependency unavailable"
        : active.failure === "unknown-conflict" ? "Unknown save conflict"
        : active.failure === "unauthorized" ? "Sign-in required"
        : active.failure === "not-found" ? "Character unavailable"
        : "Edit not accepted"}</AlertTitle>
      <AlertDescription>
        {active.message}
        {active.action.kind === "level" && <p className="text-sm">Unaccepted target level {active.action.targetClassLevel};
          fixed gains selected for {active.action.newGains.map((gain) => gain.classLevel).join(", ") || "no new levels"}.</p>}
        {active.action.kind === "numeric" && <p className="break-all text-sm">Unaccepted ability increases:
          {" "}{active.action.increases.map((item) => `${item.abilityId} +${item.amount}`).join(", ")}.</p>}
        {saved.dnd && active.action.kind === "choice" && <p className="break-all text-sm">Unaccepted choice:
          {" "}{active.action.selectionId} · {active.action.answers.join(", ") || "no answers"}.</p>}
        {active.action.kind === "wield" && <p className="break-all text-sm">Unaccepted weapon:
          {" "}{active.action.weaponOwnedItemId ?? "none"}; hands: {active.action.handIds?.join(", ") ?? "automatic"}.</p>}
        <div className="flex flex-wrap gap-2">
          {active.phase === "unconfirmed"           ? <Button variant="outline" className="min-h-11" disabled={editor.writesPaused} onClick={() => observeFailure(editor.retry)}>Retry the same operation</Button>
            : <>
              {canReapply
                ? <Button variant="outline" className="min-h-11" onClick={() => observeFailure(editor.reapply)}>
                  {active.failure === "revision-conflict" ? "Reload latest and reapply my input" : "Reload and reapply corrected input"}
                </Button>
                : <Button variant="outline" className="min-h-11" onClick={() => {
                  const operationId = active.operationId;
                  void editor.reload().then(() => setCheckedDependencyOperation(operationId)).catch(() => undefined);
                }}>Reload saved state</Button>}
              {active.failure === "invalid-input" && !hasCorrectedDraft
                && <p className="text-sm">Correct the input above before reapplying it. Your original draft is still retained.</p>}
              {dndEdit && <p className="text-sm">Refresh and discard this unaccepted edit, then review the current options and make a new explicit selection.</p>}
              <Button variant="outline" className="min-h-11"
                disabled={active.failure === "dependency-unavailable" && checkedDependencyOperation !== active.operationId}
                onClick={editor.discard}>Discard my unsaved input</Button>
            </>}
        </div>
      </AlertDescription>
    </Alert>}
    {(currentResolution.state === "resolved" || currentResolution.state === "stale") && <nav aria-label="Build stages" className="overflow-x-auto border-y border-border py-3">
      <ol className="flex min-w-max gap-2">
        {saved.stages.map((stage, index) => <li key={`${stage.id}:${index}`}>
          <Button type="button" variant={currentStageId === stage.id ? "secondary" : "ghost"} className="min-h-11"
            aria-current={currentStageId === stage.id ? "step" : undefined}
            onClick={() => navigate(stage.id)}>
            <span className="flex flex-col items-start">
              <span>{stage.label}</span>
              <span className="text-xs text-muted-foreground">{stageStateLabel(stage.state)}</span>
            </span>
          </Button>
        </li>)}
      </ol>
    </nav>}
    {saved.navigation.lastStageStatus === "unavailable" && !saved.stages.some((stage) => stage.id === saved.navigation.lastStageId)
      && <Alert role="status">
        <AlertTitle>Saved stage unavailable</AlertTitle>
        <AlertDescription>The previously used stage is not in this projection. Choose one of the currently listed stages; the saved position has not been replaced automatically.</AlertDescription>
      </Alert>}
    <RetainedChoiceSummary saved={saved} navigate={navigate} />
    {saved.dnd && <DndAdvancement id={id} saved={saved} edit={editor.edit} onRefresh={editor.reload}
      unsaved={unsaved || editor.writesPaused || latestSnapshotUnavailable} />}
    <GuidedBuildStage saved={saved} stageId={currentStageId} onNavigate={navigate} onRefresh={editor.reload} local={local}
      latestSnapshotUnavailable={latestSnapshotUnavailable}
      edit={editor.edit} unsaved={unsaved || editor.writesPaused || latestSnapshotUnavailable} />
    {currentResolution.state === "resolved" && <div className="flex flex-wrap justify-between gap-3">
      <Button type="button" variant="outline" disabled={saved.stages.findIndex((stage) => stage.id === currentStageId) <= 0}
        className="min-h-11"
        onClick={() => {
          const index = saved.stages.findIndex((stage) => stage.id === currentStageId);
          if (index > 0) navigate(saved.stages[index - 1].id);
        }}>Previous stage</Button>
      <Button type="button" variant="outline" disabled={saved.stages.findIndex((stage) => stage.id === currentStageId) < 0
        || saved.stages.findIndex((stage) => stage.id === currentStageId) >= saved.stages.length - 1}
        className="min-h-11"
        onClick={() => {
          const index = saved.stages.findIndex((stage) => stage.id === currentStageId);
          if (index >= 0 && index < saved.stages.length - 1) navigate(saved.stages[index + 1].id);
        }}>Next stage</Button>
    </div>}
  </>;
}
