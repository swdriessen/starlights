# Preview server ownership and completion visibility

## What happened and impact

During landing-page verification on 2026-12-20, the agent started an attached
Vite development server and used it for browser checks. The requester reported
that the agent appeared not to finish while the server was running, leaving
them unaware that the work was done.

The agent left the server running and reported its URL in the final response.
It had not been asked to keep the preview available. The UI's actual
completion-indicator state, the duration of any apparent wait, and the reason
for it are unknown.

## Evidence and analysis

- The local session event log (nonportable) records the server launch at
  12:37:59 UTC with `mode=async` and no detach option. The tool returned
  background shell ID 795. Browser verification followed, and a final response
  was recorded at 12:42:45 UTC.
- No stop or lifecycle inspection of that shell was recorded between launch
  and the final response. At approximately 13:34 UTC, the Vite process was
  still listening on the preview port. Its command and process creation time
  matched the recorded launch; its original shell parent was no longer
  available. Shell ID 795 was absent from the active shell listing.
- The [local workflow](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#verification-resources)
  already calls for verification resource ownership and cleanup. The agent's
  failure to stop its temporary server is an execution gap, not evidence that
  another general cleanup instruction is needed.
- The continued process is verified; whether it caused the reported UI state,
  why the shell handle disappeared, and whether the final response was visible
  promptly are unverified. No runtime diagnostic trace establishing those
  causal links was available.

## Candidate improvements

### 1. Reconcile temporary services before handoff

- **Proposal:** In the frontend browser-verification workflow, track each
  temporary server's launch handle and ownership. After its last dependent
  check, stop and verify termination before final handoff; preserve services
  explicitly requested for continued use and do not stop processes of
  uncertain ownership. Report cleanup failures or retained services.
- **Rationale:** The existing ownership policy was not applied to this server.
  A check at the specific browser-verification boundary targets that gap
  without adding another repository-wide rule.
- **Verification:** Run a browser check with an agent-owned temporary server
  and confirm its process and listening port are gone before handoff. Repeat
  with an explicitly retained server and with an unrelated server to confirm
  neither is stopped.
- **Outcome:** Applied
- **Outcome evidence:** Added scoped server-lifecycle requirements to
  [verification resources](../../docs/agentic-workflow/LOCAL-WORKFLOW.md#verification-resources).
  Stopped the verified agent-owned Vite process (PID 42596); confirmed it
  exited and port 55060 had no listener. Explicit-retention and unrelated
  server scenarios were not exercised.

### 2. Investigate runtime process and completion tracking

- **Proposal:** Reproduce an attached long-running command through the same
  host and examine whether final responses, task completion indicators and
  process-tree cleanup agree. If the runtime loses its handle or leaves child
  processes alive, correct that lifecycle behavior at the owning tool or host.
- **Rationale:** The server survived its launch shell and its handle was absent
  from the shell listing, but the available evidence does not establish a
  runtime defect or a connection to the UI symptom.
- **Verification:** Record process IDs, launch and cleanup events, UI completion
  state and elapsed timestamps in a controlled reproduction. Check both
  attached temporary commands and intentionally retained services, without
  affecting unrelated processes.
- **Outcome:** Pending
- **Outcome evidence:** Unknown.
