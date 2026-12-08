#!/usr/bin/env node
// Copies the product version from Directory.Build.props (the only authored version) into package.json "version",
// package-lock.json "version" and package-lock.json packages[""].version. Offline, Node built-ins only, idempotent.
//
//   node scripts/sync-version.mjs            write the props version (only files whose bytes change are written)
//   node scripts/sync-version.mjs --check    write nothing; exit 1 and list every field that differs from props
//   --props <file>  props file (default: ../../../Directory.Build.props from this script)
//   --dir <folder>  folder holding package.json and package-lock.json (default: .. from this script)
//
// Only the value text of the three fields is replaced, so line endings, indentation, dependency entries and lock
// integrity stay byte-for-byte the same. Mirrors the rules of tests/DevCraft.Cli.Tests/Versioning/ProductVersionFile.cs.
import fs from 'node:fs';
import path from 'node:path';
import process from 'node:process';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';

const SEMVER =
  /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(\.(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*)?$/;

class SyncError extends Error {}

function parseArgs(argv) {
  const here = path.dirname(fileURLToPath(import.meta.url));
  const options = { check: false, props: path.resolve(here, '../../../Directory.Build.props'), dir: path.resolve(here, '..') };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === '--check') options.check = true;
    else if (arg === '--props' && argv[i + 1]) options.props = path.resolve(argv[++i]);
    else if (arg === '--dir' && argv[i + 1]) options.dir = path.resolve(argv[++i]);
    else throw new SyncError(`Unknown argument '${arg}'. Use --check, --props <file> or --dir <folder>.`);
  }
  return options;
}

/** The one unconditional Project/PropertyGroup/Version of the props file, validated; throws naming the file and rule. */
function readProps(propsPath) {
  const fail = (rule) => new SyncError(`Product version file ${propsPath}: ${rule}.`);
  if (!fs.existsSync(propsPath)) throw fail('the file is missing');

  const xml = fs.readFileSync(propsPath, 'utf8').replace(/<!--[\s\S]*?-->/g, '');
  const found = [];
  for (const group of xml.matchAll(/<PropertyGroup\b([^>]*?)(\/>|>([\s\S]*?)<\/PropertyGroup\s*>)/g)) {
    const body = group[3] ?? '';
    for (const element of body.matchAll(/<Version\b([^>]*?)(?:\/>|>([\s\S]*?)<\/Version\s*>)/g)) {
      found.push({ conditional: /\bCondition\s*=/.test(group[1]) || /\bCondition\s*=/.test(element[1]), value: element[2] ?? '' });
    }
  }

  if (found.length === 0) throw fail('no <Version> found under Project/PropertyGroup');
  if (found.length > 1) throw fail(`exactly one <Version> expected, found ${found.length}`);
  if (found[0].conditional) throw fail('<Version> and its PropertyGroup must not have a Condition');
  const value = found[0].value.trim();
  if (value.length === 0) throw fail('<Version> is empty');
  if (!SEMVER.test(value)) throw fail(`'${value}' is not a valid SemVer version without build metadata (X.Y.Z or X.Y.Z-prerelease)`);
  return value;
}

/**
 * Finds the source span of a member value inside the JSON text: keys is the path (for example ['packages', '', 'version']).
 * A small position-tracking JSON scanner, so the edit touches only that value and never re-serializes the file.
 */
function findValueSpan(text, keys) {
  let i = 0;
  const ws = () => { while (/\s/.test(text[i] ?? '')) i++; };
  const string = () => {
    const start = i++;
    while (text[i] !== '"') { if (text[i] === '\\') i++; i++; if (i >= text.length) throw new SyncError('unterminated string'); }
    i++;
    return JSON.parse(text.slice(start, i));
  };
  const skipValue = () => {
    ws();
    const c = text[i];
    if (c === '"') return void string();
    if (c === '{' || c === '[') {
      const close = c === '{' ? '}' : ']';
      i++;
      ws();
      if (text[i] === close) return void i++;
      for (;;) {
        if (c === '{') { ws(); string(); ws(); i++; }
        skipValue();
        ws();
        if (text[i] === ',') { i++; continue; }
        if (text[i] === close) return void i++;
        throw new SyncError(`unexpected '${text[i]}' at ${i}`);
      }
    }
    while (i < text.length && !/[\s,}\]]/.test(text[i])) i++;
  };
  const member = (key) => {
    ws();
    if (text[i] !== '{') return null;
    i++;
    ws();
    if (text[i] === '}') return null;
    for (;;) {
      ws();
      const name = string();
      ws();
      i++; // colon
      ws();
      if (name === key) return true;
      skipValue();
      ws();
      if (text[i] === ',') { i++; continue; }
      return null;
    }
  };

  for (const key of keys) {
    if (member(key) === null) return null;
  }
  ws();
  const start = i;
  skipValue();
  return { start, end: i };
}

const FIELDS = [
  { file: 'package.json', field: 'version', keys: ['version'] },
  { file: 'package-lock.json', field: 'version', keys: ['version'] },
  { file: 'package-lock.json', field: 'packages[""].version', keys: ['packages', '', 'version'] },
];

const getAt = (object, keys) => keys.reduce((node, key) => (node == null ? undefined : node[key]), object);

/** Reads the package files and works out their new text; throws if a field is missing or the edit would change anything else. */
function plan(dir, version) {
  const files = new Map();
  for (const name of new Set(FIELDS.map((f) => f.file))) {
    const file = path.join(dir, name);
    if (!fs.existsSync(file)) throw new SyncError(`${name}: not found in ${dir}`);
    const text = fs.readFileSync(file, 'utf8');
    files.set(name, { file, text, next: text, object: JSON.parse(text), mismatches: [] });
  }

  for (const { file, field, keys } of FIELDS) {
    const entry = files.get(file);
    const actual = getAt(entry.object, keys);
    if (typeof actual !== 'string') throw new SyncError(`${file} ${field}: not found`);
    if (actual !== version) entry.mismatches.push({ field, actual });
  }

  for (const [name, entry] of files) {
    // Edit from the end of the file backwards so earlier spans stay valid.
    const spans = FIELDS.filter((f) => f.file === name)
      .map((f) => findValueSpan(entry.text, f.keys))
      .sort((a, b) => b.start - a.start);
    for (const span of spans) {
      entry.next = entry.next.slice(0, span.start) + JSON.stringify(version) + entry.next.slice(span.end);
    }

    const expected = structuredClone(entry.object);
    for (const f of FIELDS.filter((x) => x.file === name)) {
      const parent = getAt(expected, f.keys.slice(0, -1));
      parent[f.keys.at(-1)] = version;
    }
    if (!isDeepStrictEqual(JSON.parse(entry.next), expected)) {
      throw new SyncError(`${name}: the version edit would change more than the version fields; nothing written`);
    }
  }
  return files;
}

function main() {
  const options = parseArgs(process.argv.slice(2));
  const version = readProps(options.props);
  const files = plan(options.dir, version);

  if (options.check) {
    const lines = [];
    for (const [name, entry] of files) {
      for (const m of entry.mismatches) lines.push(`${name} ${m.field}: expected '${version}' (Directory.Build.props), actual '${m.actual}'`);
    }
    if (lines.length > 0) {
      console.error(`Desktop app version is out of sync with ${options.props}:`);
      for (const line of lines) console.error(`  ${line}`);
      console.error("Run 'npm run version:sync' in src/DevCraft.UI and commit the result.");
      return 1;
    }
    console.log(`package.json and package-lock.json are in sync with Directory.Build.props (${version}).`);
    return 0;
  }

  let written = 0;
  for (const [name, entry] of files) {
    if (entry.next !== entry.text) {
      fs.writeFileSync(entry.file, entry.next);
      written++;
      console.log(`${name}: version set to ${version}`);
    }
  }
  if (written === 0) console.log(`package.json and package-lock.json already at ${version}.`);
  return 0;
}

try {
  process.exitCode = main();
} catch (error) {
  if (!(error instanceof SyncError) && !(error instanceof SyntaxError)) throw error;
  console.error(`version sync failed: ${error.message}`);
  process.exitCode = 1;
}
