import { execFileSync } from "node:child_process";

const source = new URL(process.argv[2] ?? "http://localhost:5240/openapi/v1.json");
const generator = process.env.STARLIGHTS_OPENAPI_TYPESCRIPT;
if (!generator) throw new Error("Set STARLIGHTS_OPENAPI_TYPESCRIPT to an installed openapi-typescript CLI.");
execFileSync(process.execPath, [
  generator, source.href, "--output", "src/generated/schema.d.ts",
], { stdio: "inherit" });
