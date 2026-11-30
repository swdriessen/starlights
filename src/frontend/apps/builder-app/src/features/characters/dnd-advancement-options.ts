import type { components } from "@starlights/api-client";

type Options = components["schemas"]["AdvancementOptionsResponse"];
type Content = components["schemas"]["AdvancementContentResponse"];

/** The context of the read that produced an options response, from one DND snapshot. */
export type AdvancementOptionsContext = {
  revision: number;
  content: Content;
  capabilityId: string;
  capabilityVersion: number;
  entryId: string;
  currentClassLevel: number;
  targetClassLevel: number;
};

/** A rendered review is usable only while its complete request context is current. */
export function optionsMatchContext(options: Options, context: AdvancementOptionsContext): boolean {
  return options.sourceRevision === context.revision
    && options.sourceContent.packId === context.content.packId
    && options.sourceContent.packVersion === context.content.packVersion
    && options.sourceContent.characterElementId === context.content.characterElementId
    && options.capabilityId === context.capabilityId && options.capabilityVersion === context.capabilityVersion
    && options.entryId === context.entryId && options.currentClassLevel === context.currentClassLevel
    && options.targetClassLevel === context.targetClassLevel;
}

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function fail(): never {
  throw new Error("The advancement options response is invalid or does not match the saved Character.");
}

function object(value: unknown, keys: string[]): Record<string, unknown> {
  if (typeof value !== "object" || value === null || Array.isArray(value)) return fail();
  const record = value as Record<string, unknown>;
  if (Object.keys(record).length !== keys.length || keys.some((key) => !Object.hasOwn(record, key))) return fail();
  return record;
}

function integer(value: unknown, minimum: number, maximum: number): number {
  if (typeof value !== "number" || !Number.isSafeInteger(value) || value < minimum || value > maximum) return fail();
  return value;
}

function text(value: unknown): string {
  if (typeof value !== "string" || !value.trim()) return fail();
  return value;
}

function list(value: unknown): unknown[] {
  if (!Array.isArray(value)) return fail();
  return value;
}

/**
 * Validate before presenting or submitting options. The server remains the
 * authority for which levels are new; this does not infer a missing history.
 */
export function validateAdvancementOptions(value: unknown, context: AdvancementOptionsContext): Options {
  const data = object(value, [
    "sourceRevision", "sourceContent", "capabilityId", "capabilityVersion", "entryId",
    "currentClassLevel", "targetClassLevel", "restoredClassLevels", "requiredNewGains",
  ]);
  const content = object(data.sourceContent, ["packId", "packVersion", "characterElementId"]);
  const revision = integer(data.sourceRevision, 0, Number.MAX_SAFE_INTEGER);
  const capabilityVersion = integer(data.capabilityVersion, 1, 2147483647);
  const entryId = text(data.entryId);
  const current = integer(data.currentClassLevel, 1, 20);
  const target = integer(data.targetClassLevel, 1, 20);
  if (!uuid.test(entryId) || entryId === "00000000-0000-0000-0000-000000000000"
    || revision !== context.revision || text(data.capabilityId) !== context.capabilityId
    || capabilityVersion !== context.capabilityVersion || entryId !== context.entryId
    || current !== context.currentClassLevel || target !== context.targetClassLevel
    || text(content.packId) !== context.content.packId
    || text(content.packVersion) !== context.content.packVersion
    || text(content.characterElementId) !== context.content.characterElementId) return fail();

  const levels = new Set<number>();
  const restored = list(data.restoredClassLevels);
  for (const value of restored) {
    const level = integer(value, 2, 20);
    if (level <= current || level > target || levels.has(level)) return fail();
    levels.add(level);
  }
  for (const value of list(data.requiredNewGains)) {
    const gain = object(value, ["classLevel", "methods"]);
    const level = integer(gain.classLevel, 2, 20);
    if (level <= current || level > target || levels.has(level)) return fail();
    levels.add(level);
    const methods = list(gain.methods);
    if (methods.length !== 1) return fail();
    const method = object(methods[0], ["method", "label", "rawInput"]);
    if (method.method !== "fixed") return fail();
    text(method.label);
    integer(method.rawInput, 1, 2147483647);
  }
  return value as Options;
}
