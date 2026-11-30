import Ajv2020 from "ajv/dist/2020.js";
import addFormats from "ajv-formats";
import { dndEnvelopeSchema, type components } from "@starlights/api-client";
import { readRevision } from "./reliable-edit-state.ts";

type Envelope = components["schemas"]["DndF05BuildResponse"];
type Origin = components["schemas"]["ClassOriginValue"];

const ajv = new Ajv2020({ strict: false });
addFormats(ajv);
const schema = ajv.compile<Envelope>(dndEnvelopeSchema);

function check(condition: unknown): asserts condition {
  if (!condition) throw new Error("The DND advancement response has an invalid or inconsistent contract.");
}
function unique(values: string[]) {
  return new Set(values).size === values.length;
}
function nonempty(value: string) {
  return value.trim().length > 0;
}
function sameOrigin(a: Origin | null, b: Origin | null) {
  return a === null || b === null ? a === b
    : a.entryId === b.entryId && a.decisionId === b.decisionId
      && JSON.stringify(a.grantPath) === JSON.stringify(b.grantPath);
}
function reasons(state: string, success: string, items: unknown[]) {
  check((state === success) === (items.length === 0));
}
function origin(value: Origin | null, kind: string, entries: Envelope["advancement"]["entries"]) {
  if (kind === "other") return check(value === null);
  check(kind === "class" && value !== null && nonempty(value.decisionId)
    && value.grantPath.length > 0 && value.grantPath.every(nonempty)
    && entries.filter((entry) => entry.entryId === value.entryId).length === 1);
}
function key(a: string, b: string) { return JSON.stringify([a, b]); }

function fighterIdentity(origin: NonNullable<Origin>, answerId?: string) {
  const encoder = new TextEncoder();
  const bytes: number[] = [];
  const writeInt = (value: number) => bytes.push((value >>> 24) & 255, (value >>> 16) & 255, (value >>> 8) & 255, value & 255);
  const writeField = (value: string) => {
    const encoded = encoder.encode(value);
    writeInt(encoded.length);
    for (const byte of encoded) bytes.push(byte);
  };
  writeField(origin.entryId);
  writeInt(origin.grantPath.length);
  origin.grantPath.forEach(writeField);
  writeField(origin.decisionId);
  if (answerId !== undefined) writeField(answerId);
  return `dnd5e5-${answerId === undefined ? "s1" : "a1"}.${btoa(bytes.map((byte) => String.fromCharCode(byte)).join(""))
    .replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/, "")}`;
}

/** Validate the generated wire schema and cross-field rules before displaying any DND result. */
export function validateDndEnvelope(value: unknown): Envelope {
  check(schema(value));
  const { build, advancement, partialResults: partial, choiceAnnotations: annotations } = value;
  const revision = readRevision(build.revision);
  if (build.acceptedRevision != null) {
    const accepted = readRevision(build.acceptedRevision);
    check(accepted > 0 && accepted <= revision);
  }
  check(Number.isSafeInteger(partial.calculationRevision) && partial.calculationRevision === revision
    && partial.calculationStatus === build.status);
  const ready = build.status === "ready";
  check((ready && Array.isArray(partial.statistics) && Array.isArray(partial.entries))
    || (!ready && partial.statistics === null && partial.entries === null));
  check(build.sheetReady ? ready && build.sheet !== null : build.sheet === null);
  const weaponPin = ["1.2.0", "1.3.0"].includes(build.content.packVersion);
  const sensePin = build.content.packId === "srd-5.2.1-f05" && build.content.packVersion === "1.3.0";
  for (const field of ["weaponAttacks", "handIntents", "wieldOffers"] as const) {
    check(Object.hasOwn(partial, field) === weaponPin);
    if (weaponPin) check(ready ? Array.isArray(partial[field]) : partial[field] === null);
  }
  check(Object.hasOwn(partial, "featSenses") === sensePin);
  if (sensePin) check(ready ? Array.isArray(partial.featSenses) : partial.featSenses === null);
  check(advancement.status === "supported" && advancement.capabilityId === "character-advancement"
    && advancement.capabilityVersion === 1 && advancement.reasons.length === 0);
  check(unique(advancement.entries.map((entry) => entry.entryId))
    && unique(advancement.entries.map((entry) => String(entry.order)))
    && unique(advancement.gains.map((gain) => gain.gainId)));
  for (const entry of advancement.entries) {
    check(Number.isInteger(entry.order) && entry.order >= 0 && Number.isInteger(entry.classLevel)
      && entry.classLevel >= 1 && entry.classLevel <= 20);
  }
  for (const gain of advancement.gains) {
    check(advancement.entries.some((entry) => entry.entryId === gain.entryId)
      && Number.isInteger(gain.classLevel) && gain.classLevel >= 1 && gain.classLevel <= 20
      && Number.isSafeInteger(gain.rawInput));
    check((gain.state === "accepted") === (gain.constitutionModifierAtGain !== null)
      && (gain.state === "accepted") === (gain.acceptedBase !== null));
    check((gain.currentAdjustment === null) === (gain.currentContribution === null));
    if (!ready || gain.activity === "dormant")
      check(gain.currentConstitutionModifier === null && gain.currentAdjustment === null && gain.currentContribution === null);
    if (gain.state === "pending") check(gain.currentAdjustment === null && gain.currentContribution === null);
  }

  if (partial.statistics && partial.entries) {
    check(unique(partial.statistics.map((item) => item.id)) && unique(partial.entries.map((item) => item.id)));
    for (const item of partial.statistics)
      check(item.state === "resolved" ? Number.isSafeInteger(item.value) && item.issues.length === 0
        : item.value === null && item.issues.length > 0);
    for (const item of partial.entries)
      check(item.state === "resolved" ? item.issues.length === 0
        : item.description === null && item.usage === null && item.issues.length > 0);
    if (advancement.characterLevel !== null) {
      const levels = partial.statistics.filter((item) => item.semanticRole === "character-level");
      check(levels.length === 1 && levels[0].state === "resolved" && levels[0].value === advancement.characterLevel
        && partial.statistics.filter((item) => item.semanticRole === "maximum-hit-points").length === 1);
    }
  }

  if (partial.wieldOffers && partial.handIntents && partial.weaponAttacks) {
    check(unique(partial.wieldOffers.map((item) => item.ownedItemId))
      && unique(partial.handIntents.map((item) => item.ownedItemId))
      && unique(partial.weaponAttacks.map((item) => key(item.ownedItemId, item.useId))));
    for (const offer of partial.wieldOffers) {
      check(nonempty(offer.ownedItemId) && nonempty(offer.elementId)
        && build.ownedItems.some((item) => item.id === offer.ownedItemId && Number(item.quantity) > 0 && item.canWield));
      reasons(offer.state, "available", offer.reasons);
      if (offer.state === "unresolved") check(offer.choices === null && offer.automaticHandIds === null);
      if (offer.state === "unavailable") check(offer.choices?.length === 0 && offer.automaticHandIds === null);
      if (offer.state === "available") {
        check(offer.choices && offer.choices.length > 0);
        const sets = offer.choices.map((choice) => JSON.stringify([...choice.handIds].sort()));
        check(unique(sets));
        for (const choice of offer.choices)
          check(choice.handIds.length > 0 && choice.handIds.every(nonempty) && unique(choice.handIds)
            && JSON.stringify(choice.hands.map((hand) => hand.id)) === JSON.stringify(choice.handIds)
            && choice.hands.every((hand) => nonempty(hand.id) && nonempty(hand.label))
            && choice.uses.length > 0 && unique(choice.uses.map((use) => use.id))
            && choice.uses.every((use) => nonempty(use.id) && nonempty(use.label)));
        check(offer.choices.length === 1
          ? offer.automaticHandIds !== null
            && JSON.stringify([...offer.automaticHandIds].sort()) === sets[0]
          : offer.automaticHandIds === null);
      }
    }
    for (const intent of partial.handIntents) {
      check(nonempty(intent.ownedItemId) && intent.handIds.length > 0
        && intent.handIds.every(nonempty) && unique(intent.handIds));
      reasons(intent.state, "active", intent.reasons);
      if (intent.state === "active") {
        const offer = partial.wieldOffers.find((item) => item.ownedItemId === intent.ownedItemId);
        check(build.weaponId === intent.ownedItemId && offer?.state === "available"
          && offer.choices?.some((choice) =>
            JSON.stringify([...choice.handIds].sort()) === JSON.stringify([...intent.handIds].sort())));
      }
    }
    for (const attack of partial.weaponAttacks) {
      check(nonempty(attack.ownedItemId) && nonempty(attack.elementId) && nonempty(attack.useId)
        && nonempty(attack.name) && build.weaponId === attack.ownedItemId
        && attack.contributions.every((contribution) => nonempty(contribution.source)));
      const mastery = attack.mastery;
      check(unique(mastery.sources.map((source) => source.answerOccurrenceId)));
      if (mastery.state === "absent")
        check(mastery.effect === null && mastery.sources.length === 0 && mastery.issues.length === 0);
      else if (mastery.state === "resolved")
        check(mastery.effect !== null && mastery.sources.length === 1 && mastery.issues.length === 0);
      else check(mastery.effect === null && mastery.issues.length > 0);
      for (const source of mastery.sources) {
        const answer = annotations.retainedAnswers.find((item) => item.decisionId === source.selectionId
          && item.answerId === source.answerId && item.answerOccurrenceId === source.answerOccurrenceId);
        check(answer?.originKind === "class" && answer.classOrigin !== null
          && nonempty(source.answerId) && source.selectionId === fighterIdentity(answer.classOrigin)
          && source.answerOccurrenceId === fighterIdentity(answer.classOrigin, source.answerId));
        if (mastery.state === "resolved")
          check(answer.classOrigin.decisionId === "masteries"
            && advancement.entries.some((entry) => entry.entryId === answer.classOrigin?.entryId && entry.active)
            && build.selections.some((selection) => selection.id === source.selectionId
              && selection.recordedAnswers.some((item) => item.answerId === source.answerId && item.state === "active"))
            && build.retainedAnswers.some((item) => item.decisionId === source.selectionId
              && item.answerId === source.answerId && item.state === "active"));
      }
      if (attack.state === "resolved") {
        check(attack.toHit !== null && attack.damage !== null && attack.issues.length === 0
          && partial.handIntents.some((intent) => intent.ownedItemId === attack.ownedItemId && intent.state === "active")
          && attack.contributions.filter((item) => item.kind === "item-use"
            && item.source === `${attack.ownedItemId}/${attack.useId}` && item.value === null).length === 1
          && attack.contributions.filter((item) => item.kind === "ability" && item.value !== null).length === 1
          && attack.contributions.filter((item) => item.kind === "proficiency" && item.value !== null).length === 1
          && attack.contributions.every((item) => item.kind === "item-use" ? item.value === null : item.value !== null)
          && attack.contributions.reduce((sum, item) => sum + (item.value ?? 0), 0) === attack.toHit);
      } else check(attack.toHit === null && attack.damage === null && attack.issues.length > 0);
    }
  }

  check(unique(build.selections.map((item) => item.id))
    && unique(annotations.selections.map((item) => item.selectionId))
    && build.selections.length === annotations.selections.length
    && unique(build.retainedAnswers.map((item) => key(item.decisionId, item.answerId)))
    && unique(annotations.retainedAnswers.map((item) => key(item.decisionId, item.answerId)))
    && build.retainedAnswers.length === annotations.retainedAnswers.length);
  for (const selection of build.selections) {
    const annotation = annotations.selections.find((item) => item.selectionId === selection.id);
    check(annotation);
    origin(annotation.classOrigin, annotation.originKind, advancement.entries);
    check(unique(selection.options.map((item) => item.id))
      && unique(annotation.optionSupports.map((item) => item.optionId))
      && selection.options.length === annotation.optionSupports.length);
    for (const option of selection.options) {
      const support = annotation.optionSupports.find((item) => item.optionId === option.id);
      check(support);
      reasons(support.implementationSupport.state, "supported", support.implementationSupport.reasons);
    }
    for (const answer of selection.recordedAnswers)
      check(answer.decisionId === selection.id && build.retainedAnswers.some((item) =>
        item.decisionId === answer.decisionId && item.answerId === answer.answerId
        && item.state === answer.state && JSON.stringify(item.reasons) === JSON.stringify(answer.reasons)));
  }
  for (const answer of build.retainedAnswers) {
    check(["active", "invalid", "dormant"].includes(answer.state));
    const annotation = annotations.retainedAnswers.find((item) =>
      item.decisionId === answer.decisionId && item.answerId === answer.answerId);
    check(annotation);
    origin(annotation.classOrigin, annotation.originKind, advancement.entries);
    const selection = build.selections.find((item) => item.id === answer.decisionId);
    if (selection) {
      const nested = selection.recordedAnswers.find((item) => item.answerId === answer.answerId);
      check(nested && nested.state === answer.state && JSON.stringify(nested.reasons) === JSON.stringify(answer.reasons));
      const selectionAnnotation = annotations.selections.find((item) => item.selectionId === answer.decisionId);
      check(selectionAnnotation && sameOrigin(selectionAnnotation.classOrigin, annotation.classOrigin));
    }
    check(annotation.originKind === "class" ? annotation.answerOccurrenceId !== null && nonempty(annotation.answerOccurrenceId)
      : annotation.answerOccurrenceId === null);
  }
  const occurrences = annotations.retainedAnswers.flatMap((item) => item.answerOccurrenceId === null ? [] : [item.answerOccurrenceId]);
  check(unique(occurrences));

  check(unique(value.numericDecisions.map((item) => JSON.stringify([item.selectionId, item.featId, item.childDecisionId]))));
  for (const item of value.numericDecisions) {
    origin(item.classOrigin, "class", advancement.entries);
    check(nonempty(item.selectionId) && nonempty(item.featId) && nonempty(item.childDecisionId)
      && nonempty(item.answerOccurrenceId) && item.allowedAbilities.length > 0 && item.options.length > 0
      && item.maximum > 0 && unique(item.allowedAbilities.map((ability) => ability.abilityId))
      && item.allowedAbilities.every((ability) => nonempty(ability.abilityId) && nonempty(ability.label))
      && unique(item.options.map((option) => key(String(option.count), String(option.amount))))
      && item.options.every((option) => option.count > 0 && option.amount > 0));
    reasons(item.implementationSupport.state, "supported", item.implementationSupport.reasons);
    reasons(item.availability.state, "available", item.availability.reasons);
    reasons(item.state, "valid", item.reasons);
    if (item.parentEligibility) {
      reasons(item.parentEligibility.state, "eligible", item.parentEligibility.reasons);
      check(ready && item.parentRelationship === "selected");
    }
    const selection = build.selections.find((selection) => selection.id === item.selectionId);
    const annotation = annotations.selections.find((selection) => selection.selectionId === item.selectionId);
    if (annotation) {
      check(sameOrigin(annotation.classOrigin, item.classOrigin));
      const support = annotation.optionSupports.find((option) => option.optionId === item.featId);
      if (support) check(JSON.stringify(support.implementationSupport) === JSON.stringify(item.implementationSupport));
    }
    const answer = annotations.retainedAnswers.find((answer) => answer.decisionId === item.selectionId && answer.answerId === item.featId);
    if (answer) check(sameOrigin(answer.classOrigin, item.classOrigin) && answer.answerOccurrenceId === item.answerOccurrenceId);
    const active = selection?.recordedAnswers.some((answer) => answer.answerId === item.featId && answer.state === "active") === true;
    if (selection) {
      const selected = selection.recordedAnswers.some((answer) => answer.answerId === item.featId);
      check((item.parentRelationship === "selected") === selected);
      if (ready && selected) check(item.parentEligibility !== null);
    }
    if (item.availability.state === "available")
      check(ready && annotation && active && item.parentRelationship === "selected"
        && item.parentEligibility?.state === "eligible" && item.implementationSupport.state === "supported");
    if (item.state === "missing") check(item.intent === null && item.availability.state === "available");
    if (item.state === "valid" || item.state === "inactive") check(item.intent !== null);
    if (item.state === "valid") check(item.availability.state === "available");
    if (item.state === "inactive") check(item.availability.state === "unavailable"
      && (item.parentRelationship !== "selected" || !selection));
    if (item.intent) {
      const increases = item.intent.increases;
      check(increases.length > 0 && unique(increases.map((increase) => increase.abilityId))
        && item.options.some((option) => option.count === increases.length
          && increases.every((increase) => increase.amount === option.amount)));
      for (const increase of increases) {
        check(increase.source === item.answerOccurrenceId && increase.amount > 0
          && item.allowedAbilities.some((ability) => ability.abilityId === increase.abilityId)
          && (increase.applied === null) === (increase.suppressed === null));
        if (increase.applied !== null && increase.suppressed !== null)
          check(increase.applied >= 0 && increase.suppressed >= 0 && increase.applied + increase.suppressed === increase.amount
            && ready && active && item.parentEligibility?.state === "eligible"
            && item.implementationSupport.state === "supported" && ["valid", "unresolved"].includes(item.state));
        else check(item.state !== "valid");
      }
    }
  }
  if (build.content.packVersion !== "1.0.0") check(value.historicalClassChoices.length === 0);
  if (build.content.packVersion === "1.0.0") check(value.numericDecisions.length === 0);
  check(unique(value.historicalClassChoices.map((choice) => choice.selectionId)));
  for (const choice of value.historicalClassChoices) {
    origin(choice.classOrigin, "class", advancement.entries);
    check(["dormant", "invalid", "unresolved"].includes(choice.state) && choice.reasons.length > 0
      && choice.answers.length > 0 && !build.selections.some((selection) => selection.id === choice.selectionId)
      && !build.retainedAnswers.some((answer) => answer.decisionId === choice.selectionId)
      && unique(choice.answers.map((answer) => answer.answerId)));
    for (const answer of choice.answers) {
      check(nonempty(answer.answerId) && nonempty(answer.answerName) && nonempty(answer.answerOccurrenceId)
        && !occurrences.includes(answer.answerOccurrenceId));
      occurrences.push(answer.answerOccurrenceId);
    }
  }
  if (partial.featSenses) {
    check(unique(partial.featSenses.map((sense) => key(sense.effectId, sense.sources[0] ?? ""))));
    for (const sense of partial.featSenses) {
      const source = annotations.retainedAnswers.find((answer) => answer.answerOccurrenceId === sense.sources[0]);
      check(sense.effectId === "truesight" && sense.kind === "truesight" && sense.sources.length === 1
        && source?.answerId === "srd521:epic-boon:truesight");
      check(sense.state === "resolved" ? sense.rangeFeet === 60 && sense.issues.length === 0
        : sense.rangeFeet === null && sense.issues.length > 0);
      if (sense.state === "resolved")
        check(build.retainedAnswers.some((answer) => answer.decisionId === source.decisionId
          && answer.answerId === source.answerId && answer.state === "active"));
    }
    if (partial.featSenses.length > 0)
      check(!build.sheetReady && build.sheet === null
        && build.readinessIssues.some((issue) => issue.code === "sense.sheet-projection-unavailable"));
  }
  return value;
}
