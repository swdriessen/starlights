import type { components } from "@starlights/api-client";
import type { CharacterBuild } from "./character-build-api";

type Stage = CharacterBuild["stages"][number];
type Section = Stage["sections"][number];
type Selection = CharacterBuild["selections"][number];
type Ability = CharacterBuild["abilities"][number];
type Offer = CharacterBuild["characterOptionGroups"][number]["offers"][number];
type Option = Selection["options"][number];
type PackageClaim = CharacterBuild["equipmentClaims"][number];

export type BrowseCandidate = {
  key: string;
  selection: Selection;
  option: Option;
};
export type CharacterDetailField = "concept" | "appearance" | "personality" | "backstory";
export type CharacterDetailValues = CharacterBuild["navigation"]["details"];

export type ResolvedSection = {
  section: Section | null;
  kind: Section["kind"] | "unsupported";
  selections: Selection[];
  offers: Offer[];
  abilities: Ability[];
  issue: string | null;
};

export type StageResolution =
  | { state: "malformed" | "empty"; message: string }
  | { state: "stale"; message: string }
  | { state: "resolved"; stage: Stage; sections: ResolvedSection[] };

const knownSectionKinds = new Set([
  "details", "selections", "character-options", "abilities", "equipment", "review",
]);

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

export function updateCharacterDetails(
  details: CharacterDetailValues,
  field: CharacterDetailField,
  value: string,
): CharacterDetailValues {
  return { ...details, [field]: value === "" ? null : value };
}

export function selectedUnclaimedPackages(
  claims: PackageClaim[],
  selections: Selection[],
): PackageClaim[] {
  const selectedIds = new Set(selections.filter((selection) => selection.answers.length > 0).map((selection) => selection.id));
  return claims.filter((claim) => !claim.claimed && selectedIds.has(claim.selectionId));
}

export function packageClaimLabel(claim: PackageClaim, selections: Selection[]): string {
  const selection = selections.find((item) => item.id === claim.selectionId);
  const answer = selection?.answers[0];
  return selection?.options.find((option) => option.id === answer)?.name ?? claim.name;
}

/**
 * Resolves only the server's ordered projection. IDs are opaque and are never
 * interpreted as stage names or translated into client-owned membership.
 */
export function resolveBuildStage(build: unknown, stageId: string | null): StageResolution {
  if (!isRecord(build) || !Array.isArray(build.stages))
    return { state: "malformed", message: "The server did not return a valid stage projection." };

  if (build.stages.length === 0)
    return { state: "empty", message: "No build stages are currently available. Refresh to check the saved Character." };

  const stages = build.stages;
  const ids = new Set<string>();
  for (const value of stages) {
    if (!isRecord(value) || typeof value.id !== "string" || value.id.length === 0
      || typeof value.label !== "string" || value.label.length === 0
      || !Array.isArray(value.sections) || ids.has(value.id)) {
      return { state: "malformed", message: "The server returned an incomplete or ambiguous stage projection." };
    }
    ids.add(value.id);
  }

  if (stageId === null || !ids.has(stageId))
    return { state: "stale", message: "This saved stage is no longer in the current projection. Choose a listed stage; no replacement was saved automatically." };

  const stage = stages.find((item) => item.id === stageId) as Stage;
  const selections = Array.isArray(build.selections) ? build.selections as Selection[] : [];
  const abilities = Array.isArray(build.abilities) ? build.abilities as Ability[] : [];
  const groupValues: unknown[] = Array.isArray(build.characterOptionGroups) ? build.characterOptionGroups : [];
  const groups = groupValues.filter((group) => isRecord(group)) as components["schemas"]["CharacterOptionGroupResponse"][];
  const offers = groups.flatMap((group) => Array.isArray(group.offers) ? group.offers : []);

  const sections = (stage.sections as unknown[]).map((value): ResolvedSection => {
    const section = value as Section;
    if (!isRecord(section) || typeof section.id !== "string" || section.id.length === 0
      || typeof section.kind !== "string"
      || !Array.isArray(section.decisionIds) || !Array.isArray(section.abilityIds) || !Array.isArray(section.offerIds)) {
      return { section: null, kind: "unsupported", selections: [], offers: [], abilities: [], issue: "Section data is unavailable." };
    }
    if (!knownSectionKinds.has(section.kind)) {
      return { section, kind: "unsupported", selections: [], offers: [], abilities: [], issue: `Unsupported section kind: ${section.kind}` };
    }

    const resolveIds = <T extends { id: string }>(source: T[], references: unknown, label: string) => {
      if (!Array.isArray(references)) return { values: [] as T[], issue: `${label} references are unavailable.` };
      const byId = new Map(source.filter((item) => isRecord(item) && typeof item.id === "string")
        .map((item) => [item.id, item]));
      const values = references.flatMap((id) => typeof id === "string" && byId.has(id) ? [byId.get(id)!] : []);
      return {
        values,
        issue: values.length === references.length ? null : `Some projected ${label.toLowerCase()} are unavailable.`,
      };
    };

    const sectionOffers = section.kind === "character-options"
      ? resolveIds(offers, section.offerIds, "offers")
      : { values: [] as Offer[], issue: null };
    const offerDecisionIds = sectionOffers.values.flatMap((offer) =>
      Array.isArray(offer.decisions) ? offer.decisions.map((decision) => decision.id) : []);
    const referencedDecisionIds = section.kind === "character-options"
      ? [...new Set([...(Array.isArray(section.decisionIds) ? section.decisionIds : []), ...offerDecisionIds])]
      : section.decisionIds;
    const decisions = section.kind === "selections" || section.kind === "character-options"
      ? resolveIds(selections, referencedDecisionIds, "decisions")
      : { values: [] as Selection[], issue: null };
    const sectionAbilities = section.kind === "abilities"
      ? resolveIds(abilities, section.abilityIds, "abilities")
      : { values: [] as Ability[], issue: null };

    return {
      section,
      kind: section.kind,
      selections: decisions.values,
      offers: sectionOffers.values,
      abilities: sectionAbilities.values,
      issue: decisions.issue ?? sectionOffers.issue ?? sectionAbilities.issue,
    };
  });

  return { state: "resolved", stage, sections };
}

export function candidatesForSections(sections: ResolvedSection[]): BrowseCandidate[] {
  return sections.flatMap((section) => section.selections.flatMap((selection) =>
    Array.isArray(selection.options) ? selection.options.filter((option) =>
      isRecord(option) && typeof option.id === "string" && typeof option.name === "string")
      .map((option) => ({ key: `${selection.id}\u0000${option.id}`, selection, option })) : []));
}

export function filterBrowseCandidates(
  candidates: BrowseCandidate[],
  filters: { query: string; sourceId: string; eligibility: string },
): BrowseCandidate[] {
  const query = filters.query.trim().toLocaleLowerCase();
  return candidates.filter(({ option }) => {
    const matchesText = query.length === 0
      || `${option.name}\n${option.description ?? ""}`.toLocaleLowerCase().includes(query);
    const matchesSource = filters.sourceId === "" || option.sourceId === filters.sourceId;
    const state = option.eligibility?.state ?? "unavailable";
    const matchesEligibility = filters.eligibility === "" || state === filters.eligibility;
    return matchesText && matchesSource && matchesEligibility;
  });
}

export function retainVisibleFocus(focusedKey: string | null, visible: BrowseCandidate[]): string | null {
  return focusedKey !== null && visible.some((candidate) => candidate.key === focusedKey) ? focusedKey : null;
}

export function eligibilityLabel(state: string | undefined): string {
  switch (state) {
    case "eligible": return "Eligible";
    case "unmet": return "Unmet prerequisite";
    case "unresolved": return "Prerequisite unresolved";
    default: return "Eligibility unavailable";
  }
}

export function stageStateLabel(state: string): string {
  switch (state) {
    case "complete": return "Complete";
    case "incomplete": return "Incomplete";
    case "unavailable": return "Unavailable";
    default: return "Status unavailable";
  }
}

export function isLatestSnapshotUnavailable(queryFailed: boolean, refreshError: string | null): boolean {
  return queryFailed || refreshError !== null;
}

