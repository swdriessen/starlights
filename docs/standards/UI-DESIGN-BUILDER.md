# Character builder UI design standard

## Contents

- [The builder shell (v5 mockup)](#the-builder-shell-v5-mockup)
  - [Anatomy](#anatomy)
  - [Stages](#stages)
  - [The description panel](#the-description-panel)
  - [The sheet panel](#the-sheet-panel)
  - [Behaviours the mockup demonstrates](#behaviours-the-mockup-demonstrates)
  - [Controls and states](#controls-and-states)
  - [Responsive](#responsive)
  - [Light theme](#light-theme)
  - [Known limits of the mockup](#known-limits-of-the-mockup)
- [Reference-build editor](#reference-build-editor)
  - [Authored Fighter progression](#authored-fighter-progression)

Read the [shared UI design standard](UI-DESIGN.md) first. This document contains
builder-specific design requirements and distinguishes the v5 prototype from the
reference-build editor; neither should be mistaken for the other. The
[landing page guide](UI-DESIGN-LANDING.md) documents the prototype's visual
tokens and imagery, including their publication limitations.

## The builder shell (v5 mockup)

`/v5` in the landing-page app is a clickable mockup of how the **character builder** should look and behave, built from the same tokens, type and motion rules as the landing page. All data is mock; the build itself is the roadmap's reference character (Human Fighter, Soldier) so its numbers match [the first checkpoint](../specifications/BEHAVIOR.md#first-checkpoint-human-fighter-soldier): armor class 17, hit points 12, initiative +4, greatsword +5 for 2d6 + 3 with Graze, 18 GP. Code: `src/frontend/apps/landing-page/src/variants/v5/`.

![Builder, Origin stage, dark](../images/ui/builder-origin-dark.webp)

### Anatomy

Three columns at `xl` (1280px and up), each scrolling on its own; the page itself never scrolls.

| Region | Width | Contents |
| --- | --- | --- |
| Top bar | full, 56px | Brand, breadcrumb (`Characters / Name`), a `Mockup` tag, autosave status (`Saving…` then `All changes saved`), a `Calculated` pill, theme toggle, account mark |
| Stage navigation | 17.5rem, left | Character card (portrait, name, species and class, AC / HP / Init), the six stages with a status mark and a one-line detail, a "Kept for later" box, mock-data note and the variant switcher |
| Work area | flexible, centre | A dark banner (the eclipse art, always dark) with the stage number, heading and hint, then the stage content, then Back / Next |
| Detail panel | 26rem, right | Tabs: **Description** and **Sheet** |

Below `xl` the stage navigation becomes a horizontal tab strip under the top bar. Below `lg` the detail panel stacks under the work area.

### Stages

The guided flow from the roadmap (F04): **Concept, Origin, Class, Abilities, Equipment, Review.**

| Stage | What it shows |
| --- | --- |
| Concept | Name (required), portrait picker, optional notes, read-only ruleset (game, pinned content, campaign) |
| Origin | Search and size filter; species and background cards; the choices each one asks for (species skill and feat, +2/+1 ability increases, languages); conflicts; "Kept for later" |
| Class | Class roster (Fighter available, the rest marked "Later"); level locked to 1; two skills, a Fighting Style, three weapon masteries |
| Abilities | Standard array, point buy (27 points, 8 to 15, live budget) or saved rolls; table of base, origin increase, score and modifier |
| Equipment | Fighter and background packages: choose A or B, then **claim**; possessions with Wear / Wield; a "Why armor class N?" box |
| Review | Checklist with a jump to each stage, conflict list, `Finish build` (enabled only when complete), `Export PDF` (planned, disabled) |

Ability generation starts with editable assignments: standard array uses its
authored order, application rolls use their displayed roll order, and point buy
starts every ability at 8. Allocation follows the displayed ability order,
without guessing a class-specific priority. Confirmed method changes and rerolls
replace assignments with these starting values; physical dice starts blank.
Confirmation copy explains the replacement. Reopening preserves saved inputs.

### The description panel

Hovering or focusing any option (species, background, style, mastery, ability, class) previews it in the **Description** tab without choosing it; choosing pins it. With nothing in focus the panel explains the current stage. A description is: gold eyebrow (`Species · SRD 5.2.1`), an uppercase Oswald title, a fact grid, paragraphs, a ruled **Grants** list and an optional gold-ruled note. It always ends with "Mock text for the prototype, not shipped content."

### The sheet panel

The **Sheet** tab is the live, recalculated sheet: six ability tiles (modifier large, score and its breakdown beneath, e.g. `17 (15+2)`), stat tiles for armor class, hit points, initiative, speed, proficiency and passive Perception, saving throws, all 18 skills with a proficiency dot, attacks, features and feats, and equipment with currency. Each stat tile shows **where the number came from** (`Chain mail 16 + Defense +1`, `10 + CON +2`, `DEX +2 · Alert +2`). This is the "shows its work" promise applied to the sheet.

![Sheet, light](../images/ui/builder-sheet-light.webp)

### Behaviours the mockup demonstrates

These come straight from the roadmap and must survive the real implementation:

- **Everything recalculates from state.** Change the background, species, scores, style or equipment and the sheet, the nav card and every stage's status update immediately.
- **Choosing is not owning.** A starting-equipment package is chosen, then separately **claimed**; claimed packages cannot be silently re-picked. Owning armor is separate from wearing it (taking the chain mail off drops armor class from 17 to 12).
- **Nothing is lost when you change your mind.** Choices made for a species or background that is no longer selected are kept and listed under **Kept for later**; switching back restores them.
- **Conflicts are explained where they were caused and where they are fixed.** For example, picking Acolyte (Insight) while the Fighter already chose Insight raises a conflict on both Origin and Class, with a "Fix in Class" link; choosing Criminal (Alert) next to the Human's Versatile Alert reports the duplicate feat.
- **Completion is honest.** Four stages are required; Equipment is optional and never blocks the build; the nav shows what is missing in gold.
- **Scores keep their sources.** Base, origin increase and total are always separate columns, and rolled results are saved and never silently rerolled.
- **Unsupported things say so.** Other classes show "Later"; levels 2 to 20 are locked with their roadmap slice; PDF export is disabled and labelled planned.

![Retained choices after switching background](../images/ui/builder-retained-choices.webp)

### Controls and states

- **Option card:** 1px `rule` border; hover `ink` at 35%; selected is a gold border, a 7% gold wash and a small gold star in the corner.
- **Chip:** `rounded-sm`, 13px; selected is a gold border with a 12% gold wash; a dashed gold border marks a conflicting choice; disabled is 45% opacity.
- **Stage status mark:** filled gold star = complete, outlined star = still to do, dashed ring = optional, `!` = conflict.
- **Fields:** `plate` fill, `rule` border, gold border on focus; native `select` with a custom chevron.
- **Notices:** `Conflict` and `Kept for later` boxes share one shape: 1px border (gold at 60% for warnings), a gold uppercase eyebrow, muted body text.
- **Buttons:** `.btn-solid` for the single primary action in view, `.btn-line` for secondary; both uppercase with 0.14em tracking.

### Responsive

![Equipment stage, dark](../images/ui/builder-equipment-dark.webp)

- `xl` and up: three columns as described.
- `lg` to `xl`: stage tabs on top, work area and detail panel side by side (24rem panel).
- Below `lg`: one column: stage tabs, work area, then the detail panel. On touch screens the description appears below the options; hover previews do not exist there, so choosing pins the description.

### Light theme

The shell uses the same tokens, so light mode needs no special cases. The stage banner is a permanent dark island (like the landing hero), and the rest of the app turns to paper.

![Abilities, point buy](../images/ui/builder-abilities-dark.webp)

### Known limits of the mockup

- Only Fighter and the four SRD backgrounds are wired to rules; other species have traits as text, with only Human, Elf and Dwarf affecting numbers.
- Level is fixed at 1; multiclassing, spells and magic items are out of scope.
- Autosave is simulated; nothing is stored or sent anywhere.
- Rules text is paraphrased placeholder copy, not the SRD.

## Reference-build editor

The bounded reference-build editor uses the existing Character workshop shell
and shared UI components. It is not the full six-stage F04 navigation or the v5
mockup. Work and the saved sheet sit side by side on wide screens and stack on
smaller screens. Existing theme tokens, the shared theme toggle and restrained
cards remain unchanged.

- Name and content-provided decisions autosave after a short pause. A later
  keystroke remains visible while an earlier save finishes.
- Ability generation offers standard array, point buy, application rolls and
  physical dice through the shared outline toggle group. Supported values come
  from the server. Method switches and rerolls use an accessible confirmation
  dialog; pending edits must be resolved before replacement.
- Application dice and drop-lowest totals remain visible before allocation.
  Point-buy accounting identifies the saved budget; physical totals explicitly
  identify player-provided results without claiming verified rolls.
- Input, ordinary pre-limit score, maximum, effective score and modifier remain
  separate. Missing required assignments carry explicit fallback and issue
  labels, with expandable source origins. Generation changes unlock assignments
  only after save confirmation. The same cards and tokens stack on mobile.
- Package selection, explicit claiming and wearing/wielding owned items are
  separate controls. Claims are not presented as completed before confirmation.
- Save status, build completion and sheet readiness are separately labelled.
  A sheet beside unsaved input identifies the saved revision it describes.
  Pending or failed calculations do not display an earlier sheet as current.
- Conflict and unconfirmed-save callouts retain the input. Reapplying against
  the latest revision or discarding unsaved input requires an explicit choice;
  an unconfirmed operation is retried with its original identifier.
- Live-update failures are visible, with a reconnect action and HTTP checks of
  saved state. Reconnection reloads authoritative state rather than replaying
  missed notifications.
- Full and concise authored descriptions use Markdown; descriptions do not
  replace missing mechanics or silently supply missing player choices.

### Authored Fighter progression

Fighter progression is authored content discovered against the saved
Character's exact binding; the active browser journey uses the supported
authored Fighter content, not the retired F05 envelope or direct wield API.
Fighter is chosen through the normal Class decision. Level and Hit Point
changes use the authored advancement operations, while ordinary build state
and equipment continue through the shared Character workflow.

The UI must distinguish saved revision, calculation state and sheet
readiness. Rejected or unconfirmed edits retain intent and must not silently
replay stale options. Unsupported saved content fails safely rather than
being rendered as an active legacy Fighter build.

### Authored advancement

The authored advancement card appears only when capability discovery matches
the current saved revision and exact content binding. Discovery failures are
visible and do not imply absence; retry reloads discovery after a stale saved
revision. A native level dropdown and labelled gain
controls use server-provided levels, die bounds and fixed values. Retained
inactive and pending gains remain visible; unresolved Hit Points are never
shown as zero.
An advertised numeric feat decision appears in a separate labelled card.
Each occurrence shows its origin and requested, applied and suppressed
increases; labelled controls select an offered increase and abilities.
An unconfirmed operation retains its identity for retry and pauses further
numeric edits. After confirmation and authoritative read-back, a failed build
refresh offers a reload action before editing resumes.
Application rolls are previewed before confirmation. The
owner-scoped tab retains the exact operation identity and intent across reloads
so an unknown outcome is retried rather than silently rolled again.
An exact stale-revision rejection of a direct fixed or physical change offers
an explicit reload and review action; it clears that rejected request only
after a successful refresh. Unconfirmed or unrecognized outcomes remain retained.
An applied active later-level gain, accepted or pending, can be corrected without changing its stable identity:
choose fixed, report a physical result, or explicitly preview and confirm a
generated roll. Corrections are owner-, pin-, gain- and revision-bound; unresolved
correction intents are retained separately in the browser profile and block a
new correction until resolved. Dormant or unapplied gains are not correctable.
If the declared modifier is unavailable, the corrected gain remains pending
and its base remains unavailable until a later qualified edit supplies it.
Correcting one gain preserves other gains and original preview evidence; the
displayed calculation is reloaded from saved state before the correction is
reported as complete.
If an unresolved correction already observed by a live tab disappears through
storage clearing or removal, an unknown-outcome alert continues to block new
corrections; it does not offer a replacement key or claim reconstruction.
Each live tab releases its guard only after its own terminal operation response
and saved-build read-back. Another tab's deletion or message is not proof of
resolution; an observing tab without that evidence remains safely blocked.
An accepted historical receipt may precede the current saved revision.
Denied or malformed correction storage also pauses correction submission.
A profile cleared before any app/tab observes the identity is indistinguishable
from fresh storage. Tab memory is not global recovery, and cannot survive losing
both the retained identity and the observing document.

