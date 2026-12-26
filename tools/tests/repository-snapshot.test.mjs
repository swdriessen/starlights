import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync, execFileSync } from 'node:child_process';
import { createHash, randomUUID } from 'node:crypto';
import { chmodSync, existsSync, mkdirSync, renameSync, writeFileSync, rmSync, unlinkSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseStatus } from '../repository-snapshot.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const cli = path.join(root, 'tools', 'repository-snapshot.mjs');
const gitEnv = { ...process.env, GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: path.join(root, '.agent-work', 'no-global-git-config') };

function run(program, args, cwd, input, env = gitEnv) {
  const result = spawnSync(program, args, { cwd, input, env, encoding: 'utf8', maxBuffer: 128 * 1024 * 1024 });
  if (result.error) throw result.error;
  return result;
}
function git(repo, ...args) {
  const result = run('git', args, repo);
  assert.equal(result.status, 0, result.stderr);
  return result.stdout.trim();
}
function capture(repo) {
  const result = run(process.execPath, [cli, 'capture', repo], root);
  assert.equal(result.status, 0, result.stderr);
  return JSON.parse(result.stdout);
}
function compare(dir, a, b) {
  const left = path.join(dir, 'left.json'), right = path.join(dir, 'right.json');
  writeFileSync(left, typeof a === 'string' ? a : JSON.stringify(a));
  writeFileSync(right, typeof b === 'string' ? b : JSON.stringify(b));
  return run(process.execPath, [cli, 'compare', left, right], root);
}
function find(snapshot, name) {
  return snapshot.manifest.paths.find((p) => Buffer.from(p.path, 'base64').toString('utf8') === name);
}
function findRaw(snapshot, name) {
  return snapshot.manifest.paths.find((p) => p.path === name.toString('base64'));
}
function initializeFixtureRepo(repo) {
  mkdirSync(repo, { recursive: true });
  git(repo, 'init', '-q');
  const objects = execFileSync('git', ['rev-parse', '--git-path', 'objects'], { cwd: root, encoding: 'utf8' }).trim();
  const head = execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim();
  writeFileSync(path.join(repo, '.git', 'objects', 'info', 'alternates'), path.resolve(root, objects).replaceAll('\\', '/') + '\n');
  git(repo, 'update-ref', 'HEAD', head);
  git(repo, 'read-tree', 'HEAD');
  git(repo, 'checkout-index', '--', 'README.md');
}
test('captures and compares isolated index, working tree and Git status', () => {
  // arrange
  const dir = path.join(root, '.agent-work', `snapshot-fixture-${randomUUID()}`);
  const repo = path.join(dir, 'repo');
  try {
    initializeFixtureRepo(repo);

    // act
    const before = capture(repo);
    const repeat = capture(repo);
    // assert
    assert.deepEqual(repeat, before);
    assert.equal(compare(dir, before, repeat).status, 0);
    assert.ok(find(before, 'README.md').index.length);
    assert.deepEqual(find(before, 'README.md').status, []);

    // act - stage a rename, modify its destination and add Unicode content
    git(repo, 'mv', 'README.md', 'renamed.md');
    writeFileSync(path.join(repo, 'renamed.md'), 'unstaged edit\n');
    const unicode = 'é 雪.txt';
    writeFileSync(path.join(repo, unicode), 'untracked\n');
    writeFileSync(path.join(repo, '.gitignore'), 'ignored-output.txt\n');
    writeFileSync(path.join(repo, 'ignored-output.txt'), 'ignored');
    const changed = capture(repo);
    const difference = compare(dir, before, changed);
    // assert
    assert.equal(difference.status, 1);
    assert.match(difference.stdout, /README\.md/);
    assert.match(difference.stdout, /renamed\.md/);
    assert.match(difference.stdout, /é 雪\.txt/);
    const rename = find(changed, 'renamed.md').status.find((s) => s.code.includes('R'));
    assert.equal(Buffer.from(rename.source, 'base64').toString(), 'README.md');
    assert.equal(Buffer.from(rename.target, 'base64').toString(), 'renamed.md');
    assert.notEqual(find(changed, 'renamed.md').working.sha256, find(before, 'README.md').working.sha256);
    assert.equal(find(changed, unicode).status[0].code, '??');
    assert.equal(find(changed, 'ignored-output.txt'), undefined);

    // act - stage and subsequently delete the untracked file
    git(repo, 'add', '--', unicode);
    const staged = capture(repo);
    unlinkSync(path.join(repo, unicode));
    const deleted = capture(repo);
    // assert
    assert.equal(find(staged, unicode).index[0].stage, 0);
    assert.equal(find(deleted, unicode).working.type, 'missing');
    assert.match(find(deleted, unicode).status[0].code, /D/);
    assert.equal(compare(dir, staged, deleted).status, 1);

    // act - change the index mode and install conflict entries
    const oid = find(staged, unicode).index[0].oid;
    git(repo, 'update-index', '--cacheinfo', '100755', oid, unicode);
    const input = `0 ${'0'.repeat(40)}\tconflict.txt\0` +
      [1, 2, 3].map((stage) => `100644 ${oid} ${stage}\tconflict.txt\0`).join('');
    const update = run('git', ['update-index', '-z', '--index-info'], repo, input);
    assert.equal(update.status, 0, update.stderr);
    const conflict = capture(repo);
    // assert
    assert.deepEqual(find(conflict, 'conflict.txt').index.map((s) => s.stage), [1, 2, 3]);
    assert.equal(find(conflict, unicode).index[0].mode, '100755');
    assert.equal(compare(dir, deleted, conflict).status, 1);

    // act - incompatible and corrupted records
    const incompatible = compare(dir, before, { ...before, algorithm: 'other-v2' });
    const previousVersion = compare(dir, before, { ...before, algorithm: 'starlights-repository-snapshot-sha256-v1' });
    const legacy = compare(dir, before, '3D9C8E56DF2A437D47BF8FE9C5DB15C40D688A43CD0FAA66C818C5BE6E5FC5A6');
    const corrupt = compare(dir, before, { ...before, fingerprint: '0'.repeat(64) });
    const missing = run(process.execPath, [cli, 'capture', path.join(dir, 'missing')], root);
    // assert
    assert.equal(incompatible.status, 2);
    assert.match(incompatible.stderr, /Incompatible.*No content conclusion/);
    assert.equal(previousVersion.status, 2);
    assert.match(previousVersion.stderr, /starlights-repository-snapshot-sha256-v2 vs starlights-repository-snapshot-sha256-v1/);
    assert.match(previousVersion.stderr, /No content conclusion/);
    assert.equal(legacy.status, 2);
    assert.match(legacy.stderr, /legacy-unversioned/);
    assert.equal(corrupt.status, 2);
    assert.match(corrupt.stderr, /corrupted/);
    assert.equal(missing.status, 2);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('disables a configured fsmonitor hook for every capture Git invocation', { skip: process.platform === 'win32' && 'POSIX fsmonitor fixture hook is not exercised on Windows' }, () => {
  // arrange
  const dir = path.join(root, '.agent-work', `snapshot-fixture-${randomUUID()}`);
  const repo = path.join(dir, 'repo');
  const hook = path.join(dir, 'fsmonitor-hook');
  const sentinel = path.join(dir, 'fsmonitor-hook-ran');
  try {
    initializeFixtureRepo(repo);
    const quotedSentinel = `'${sentinel.replaceAll("'", "'\\''")}'`;
    writeFileSync(hook, `#!/bin/sh\nprintf executed > ${quotedSentinel}\nprintf 'fixture-token\\0\\0'\n`);
    chmodSync(hook, 0o755);
    git(repo, 'config', '--local', 'core.fsmonitor', hook);

    // act - prove the fixture hook executes, then remove its marker
    const hookRun = run('git', ['status', '--porcelain'], repo);
    assert.equal(hookRun.status, 0, hookRun.stderr);
    assert.equal(existsSync(sentinel), true);
    unlinkSync(sentinel);
    const result = capture(repo);

    // assert
    assert.equal(result.algorithm, 'starlights-repository-snapshot-sha256-v2');
    assert.equal(existsSync(sentinel), false);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('parses NUL-delimited rename paths containing newline and raw bytes', () => {
  // arrange
  const raw = Buffer.concat([Buffer.from('R  new\n雪\0old\n'), Buffer.from([0xff, 0])]);
  // act
  const [record] = parseStatus(raw);
  // assert
  assert.equal(record.code, 'R ');
  assert.deepEqual(record.target, Buffer.from('new\n雪'));
  assert.deepEqual(record.source, Buffer.concat([Buffer.from('old\n'), Buffer.from([0xff])]));
  assert.throws(() => parseStatus(Buffer.from('R  missing\0')), /rename source/);
});

test('captures, renames and diagnoses raw-byte POSIX paths', { skip: process.platform === 'win32' && 'Windows cannot create POSIX non-UTF-8 paths' }, () => {
  // arrange
  const dir = path.join(root, '.agent-work', `snapshot-fixture-${randomUUID()}`);
  const repo = path.join(dir, 'repo');
  const rawName = Buffer.concat([Buffer.from('renamed-'), Buffer.from([0xff]), Buffer.from('.md')]);
  const rawTarget = Buffer.concat([Buffer.from(repo), Buffer.from('/'), rawName]);
  try {
    initializeFixtureRepo(repo);
    const before = capture(repo);

    // act
    renameSync(path.join(repo, 'README.md'), rawTarget);
    git(repo, 'add', '-A');
    const after = capture(repo);
    const difference = compare(dir, before, after);

    // assert
    const entry = findRaw(after, rawName);
    assert.ok(entry);
    assert.equal(entry.working.type, 'file');
    assert.equal(entry.working.sha256, createHash('sha256').update(readFileSync(rawTarget)).digest('hex'));
    const rename = entry.status.find((status) => status.code.includes('R'));
    assert.equal(Buffer.from(rename.source, 'base64').toString(), 'README.md');
    assert.deepEqual(Buffer.from(rename.target, 'base64'), rawName);
    assert.equal(difference.status, 1);
    assert.match(difference.stdout, new RegExp(`base64:${rawName.toString('base64')}`));
    assert.match(difference.stdout, /README\.md/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('newline path is captured without lossy status parsing where filesystem supports it', { skip: process.platform === 'win32' && 'Windows filesystem forbids newline filenames' }, () => {
  // arrange
  const dir = path.join(root, '.agent-work', `snapshot-fixture-${randomUUID()}`);
  mkdirSync(dir, { recursive: true });
  try {
    git(dir, 'init', '-q');
    const name = 'line\n雪.txt';
    writeFileSync(path.join(dir, name), 'content');
    // act
    const result = capture(dir);
    // assert
    assert.equal(find(result, name).status[0].code, '??');
    assert.equal(Buffer.from(find(result, name).path, 'base64').toString(), name);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
