#!/usr/bin/env node
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { lstatSync, readFileSync, readlinkSync } from 'node:fs';
import path from 'node:path';
import { TextDecoder } from 'node:util';
import { pathToFileURL } from 'node:url';

const algorithm = 'starlights-repository-snapshot-sha256-v2';
const decoder = new TextDecoder('utf-8', { fatal: true });
const hash = (bytes) => createHash('sha256').update(bytes).digest('hex');
const encoded = (bytes) => bytes.toString('base64');
const order = (a, b) => Buffer.compare(Buffer.from(a, 'base64'), Buffer.from(b, 'base64'));

function git(root, args, allowed = [0]) {
  const result = spawnSync('git', ['-c', 'core.fsmonitor=false', '--no-optional-locks', '-C', root, ...args], {
    encoding: 'buffer', maxBuffer: 128 * 1024 * 1024,
    env: { ...process.env, GIT_OPTIONAL_LOCKS: '0', GIT_NO_LAZY_FETCH: '1' },
  });
  if (result.error) throw result.error;
  if (!allowed.includes(result.status)) {
    throw new Error(`git ${args.join(' ')} failed (${result.status}): ${result.stderr.toString('utf8')}`);
  }
  return result;
}

function lines0(buffer) {
  if (!buffer.length) return [];
  if (buffer.at(-1) !== 0) throw new Error('Git output is not NUL terminated');
  const parts = [];
  let start = 0;
  for (let i = 0; i < buffer.length; i++) {
    if (buffer[i] === 0) { parts.push(buffer.subarray(start, i)); start = i + 1; }
  }
  return parts;
}

export function parseStatus(output) {
  const records = lines0(output);
  const statuses = [];
  for (let i = 0; i < records.length; i++) {
    const record = records[i];
    if (record.length < 4 || record[2] !== 32) throw new Error('Malformed Git status record');
    const code = record.subarray(0, 2).toString('ascii');
    const target = record.subarray(3);
    let source = null;
    if (/[RC]/.test(code)) {
      if (++i >= records.length) throw new Error('Missing Git rename source');
      source = records[i];
    }
    statuses.push({ code, target, source });
  }
  return statuses;
}

function working(root, raw) {
  const windows = process.platform === 'win32';
  let parts;
  let label = `base64:${encoded(raw)}`;
  if (windows) {
    let name;
    try { name = decoder.decode(raw); } catch {
      throw new Error(`Non-UTF-8 path unsupported on Windows: base64:${encoded(raw)}`);
    }
    if (!Buffer.from(name).equals(raw)) throw new Error(`Unrepresentable path: base64:${encoded(raw)}`);
    label = JSON.stringify(name);
    parts = name.split('/');
    if (parts.some((part) => !part || part === '.' || part === '..' || part.includes('\\'))) {
      throw new Error(`Unsafe Git path: ${label}`);
    }
  } else {
    parts = [];
    let start = 0;
    for (let i = 0; i <= raw.length; i++) {
      if (i === raw.length || raw[i] === 47) {
        parts.push(raw.subarray(start, i));
        start = i + 1;
      }
    }
    if (parts.some((part) => !part.length || part.equals(Buffer.from('.')) || part.equals(Buffer.from('..')))) {
      throw new Error(`Unsafe Git path: ${label}`);
    }
  }
  let current = windows ? root : Buffer.from(root);
  for (let i = 0; i < parts.length; i++) {
    if (windows) current = path.join(current, parts[i]);
    else {
      if (current.at(-1) !== 47) current = Buffer.concat([current, Buffer.from('/')]);
      current = Buffer.concat([current, parts[i]]);
    }
    let stat;
    try { stat = lstatSync(current); } catch (error) {
      if (error.code === 'ENOENT' || error.code === 'ENOTDIR') return { type: 'missing' };
      throw error;
    }
    if (i < parts.length - 1) {
      if (stat.isSymbolicLink()) throw new Error(`Symlink parent unsupported: ${label}`);
      if (!stat.isDirectory()) return { type: 'missing' };
      continue;
    }
    const mode = stat.mode & 0o7777;
    if (stat.isSymbolicLink()) return { type: 'symlink', mode, sha256: hash(readlinkSync(current, { encoding: 'buffer' })) };
    if (stat.isFile()) return { type: 'file', mode, sha256: hash(readFileSync(current)) };
    throw new Error(`Unsupported working tree file type (including submodules): ${label}`);
  }
}

function capture(root) {
  const headResult = git(root, ['rev-parse', '--verify', '--quiet', 'HEAD'], [0, 1]);
  const head = headResult.status === 0 ? headResult.stdout.toString('ascii').trim() :
    `unborn:${git(root, ['symbolic-ref', 'HEAD']).stdout.toString('utf8').trim()}`;
  const objectFormat = git(root, ['rev-parse', '--show-object-format']).stdout.toString('ascii').trim();
  const entries = new Map();
  function entry(raw) {
    const key = encoded(raw);
    if (!entries.has(key)) entries.set(key, { path: key, index: [], status: [] });
    return entries.get(key);
  }
  for (const record of lines0(git(root, ['ls-files', '--stage', '-z', '--full-name']).stdout)) {
    const tab = record.indexOf(9);
    if (tab < 0) throw new Error('Malformed Git index record');
    const meta = record.subarray(0, tab).toString('ascii').match(/^([0-7]{6}) ([0-9a-f]+) ([0-3])$/);
    if (!meta) throw new Error('Malformed Git index metadata');
    if (!['100644', '100755', '120000'].includes(meta[1])) throw new Error(`Unsupported index mode ${meta[1]}: base64:${encoded(record.subarray(tab + 1))}`);
    entry(record.subarray(tab + 1)).index.push({ mode: meta[1], oid: meta[2], stage: Number(meta[3]) });
  }
  const records = parseStatus(git(root, ['status', '--porcelain=v1', '-z', '--untracked-files=all', '--ignore-submodules=none', '--renames']).stdout);
  for (const { code, target, source } of records) {
    const status = { code, target: encoded(target), source: source && encoded(source) };
    entry(target).status.push(status);
    if (source) entry(source).status.push(status);
  }
  const paths = [...entries.values()].sort((a, b) => order(a.path, b.path));
  for (const item of paths) {
    item.index.sort((a, b) => a.stage - b.stage);
    item.status.sort((a, b) => {
      const x = JSON.stringify(a), y = JSON.stringify(b);
      return x < y ? -1 : x > y ? 1 : 0;
    });
    item.working = working(root, Buffer.from(item.path, 'base64'));
  }
  return { head, objectFormat, platform: process.platform, paths };
}

function snapshot(root) {
  const first = capture(root);
  const second = capture(root);
  if (JSON.stringify(first) !== JSON.stringify(second)) throw new Error('Repository changed during capture; pause writers and retry');
  return { algorithm, fingerprint: hash(JSON.stringify(first)), manifest: first };
}

function readSnapshot(file) {
  const text = readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
  let value;
  try { value = JSON.parse(text); } catch {
    if (/^\s*[0-9a-f]{64}\s*$/i.test(text)) return { algorithm: 'legacy-unversioned' };
    throw new Error(`Invalid snapshot JSON: ${file}`);
  }
  if (!value || typeof value !== 'object' || value.algorithm !== algorithm) {
    return { algorithm: value?.algorithm ?? 'legacy-unversioned' };
  }
  const m = value.manifest;
  if (!m || typeof m.head !== 'string' || typeof m.objectFormat !== 'string' ||
      typeof m.platform !== 'string' || !Array.isArray(m.paths) ||
      !m.paths.every((p) => p && typeof p.path === 'string' && Array.isArray(p.index) &&
        Array.isArray(p.status) && p.working && typeof p.working.type === 'string') ||
      !/^[0-9a-f]{64}$/.test(value.fingerprint) || hash(JSON.stringify(m)) !== value.fingerprint) {
    throw new Error(`Invalid or corrupted snapshot: ${file}`);
  }
  return value;
}

function display(key) {
  const raw = Buffer.from(key, 'base64');
  try { return `${JSON.stringify(decoder.decode(raw))} (base64:${key})`; }
  catch { return `base64:${key}`; }
}

function compare(left, right) {
  if (left.algorithm !== algorithm || right.algorithm !== algorithm) {
    console.error(`Incompatible snapshot algorithms: ${left.algorithm} vs ${right.algorithm}; recapture both with ${algorithm}. No content conclusion.`);
    return 2;
  }
  if (left.fingerprint === right.fingerprint) { console.log(`MATCH ${algorithm} ${left.fingerprint}`); return 0; }
  console.log(`CHANGED ${algorithm}: ${left.fingerprint} -> ${right.fingerprint}`);
  for (const key of ['head', 'objectFormat', 'platform']) {
    if (left.manifest[key] !== right.manifest[key]) console.log(`${key}: ${left.manifest[key]} -> ${right.manifest[key]}`);
  }
  const a = new Map(left.manifest.paths.map((p) => [p.path, p]));
  const b = new Map(right.manifest.paths.map((p) => [p.path, p]));
  for (const key of [...new Set([...a.keys(), ...b.keys()])].sort(order)) {
    const before = a.get(key), after = b.get(key);
    if (JSON.stringify(before) === JSON.stringify(after)) continue;
    const changed = !before ? 'added' : !after ? 'removed' :
      ['index', 'status', 'working'].filter((field) => JSON.stringify(before[field]) !== JSON.stringify(after[field])).join(', ');
    console.log(`${display(key)}: ${changed}`);
  }
  return 1;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) try {
  const [command, ...args] = process.argv.slice(2);
  if (command === 'capture' && args.length <= 1) {
    const rawRoot = git(args[0] ?? '.', ['rev-parse', '--show-toplevel']).stdout;
    if (rawRoot.at(-1) !== 10) throw new Error('Malformed Git repository root');
    const root = decoder.decode(rawRoot.subarray(0, -1));
    console.log(JSON.stringify(snapshot(root), null, 2));
  } else if (command === 'compare' && args.length === 2) {
    process.exitCode = compare(readSnapshot(args[0]), readSnapshot(args[1]));
  } else {
    throw new Error('Usage: node tools/repository-snapshot.mjs capture [repository] | compare <before.json> <after.json>');
  }
} catch (error) {
  console.error(`snapshot error: ${error.message}`);
  process.exitCode = 2;
}
