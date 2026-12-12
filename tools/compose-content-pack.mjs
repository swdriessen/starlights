import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";

const [manifestPath, outputPath] = process.argv.slice(2);

if (!manifestPath || !outputPath) {
  throw new Error("Usage: node compose-content-pack.mjs <manifest.json> <output.json>");
}

const manifest = JSON.parse(await readFile(manifestPath, "utf8"));
if (!Array.isArray(manifest.fragments) || manifest.fragments.length === 0) {
  throw new Error("The content manifest must list its source fragments.");
}

const { fragments, ...envelope } = manifest;
const elements = [];
const elementIds = new Set();
for (const file of fragments) {
  if (typeof file !== "string"
      || file.includes("\0")
      || file.split(/[/\\]/).some((segment) => segment === "" || segment === "." || segment === "..")
      || !/^(?:[A-Za-z0-9._-]+\/)*[A-Za-z0-9._-]+\.json$/.test(file)) {
    throw new Error(`Invalid content fragment path: ${file}`);
  }

  const fragment = JSON.parse(await readFile(path.join(path.dirname(manifestPath), file), "utf8"));
  if (Object.keys(fragment).length !== 1 || !Array.isArray(fragment.elements)) {
    throw new Error(`Content fragment must contain only an elements array: ${file}`);
  }

  for (const element of fragment.elements) {
    if (typeof element.id !== "string" || !element.id || elementIds.has(element.id)) {
      throw new Error(`Missing or duplicate element ID in content fragment: ${file}`);
    }

    elementIds.add(element.id);
    elements.push(element);
  }
}

if (elements.length === 0) {
  throw new Error("The content fragments contain no Elements.");
}

await mkdir(path.dirname(outputPath), { recursive: true });
await writeFile(outputPath, `${JSON.stringify({ ...envelope, elements }, null, 2)}\n`, "utf8");
