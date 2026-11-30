import { execFileSync } from "node:child_process";
import { writeFile } from "node:fs/promises";

const source = new URL(process.argv[2] ?? "http://localhost:5240/openapi/v1.json");
// The generator's TypeScript 5 peer stays isolated from the application's TypeScript 7.
execFileSync(process.execPath, [
  process.env.npm_execpath,
  "exec", "--yes", "--package=openapi-typescript@7.13.0", "--package=typescript@5.9.3", "--",
  "openapi-typescript", source.href, "--output", "src/generated/schema.d.ts",
], { stdio: "inherit" });

// Keep the runtime validator tied to the same emitted contract as the types.
// Only retain schemas reachable from the DND envelope, not the whole API.
const response = await fetch(source);
if (!response.ok) throw new Error(`OpenAPI read failed: ${response.status}`);
const document = await response.json();
const schemas = document.components.schemas;
const retained = {};
const visit = (value) => {
  if (!value || typeof value !== "object") return;
  if (typeof value.$ref === "string" && value.$ref.startsWith("#/components/schemas/")) {
    const name = value.$ref.slice("#/components/schemas/".length);
    if (!(name in schemas)) throw new Error(`Missing OpenAPI schema ${name}`);
    if (!(name in retained)) {
      retained[name] = schemas[name];
      visit(schemas[name]);
    }
  }
  for (const child of Object.values(value)) visit(child);
};
visit({ $ref: "#/components/schemas/DndF05BuildResponse" });
await writeFile(new URL("../src/generated/dnd-envelope.schema.json", import.meta.url),
  JSON.stringify({ $schema: "https://json-schema.org/draft/2020-12/schema",
    $ref: "#/components/schemas/DndF05BuildResponse", components: { schemas: retained } }, null, 2) + "\n");
