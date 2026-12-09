#!/usr/bin/env node
// The one Node reader of the product version in Directory.Build.props (the only authored version). Offline, Node
// built-ins only. Used by every npm entrypoint (generate the Angular module), by electron-builder.config.mjs
// (packaging metadata) and by the release workflow (--print, for the tag).
//
//   node scripts/product-version.mjs            write src/app/version.generated.ts (only when its text changes)
//   node scripts/product-version.mjs --print    write the version and a newline to stdout; write nothing to disk
//   --props <file>  props file (default: ../../../Directory.Build.props from this script)
//   --out <file>    generated module path (default: ../src/app/version.generated.ts from this script)
import fs from 'node:fs';
import path from 'node:path';
import process from 'node:process';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));

const SEMVER =
  /^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(\.(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*)?$/;

class ProductVersionError extends Error {}

/** Builds the one error shape: it names the props file and the rule that failed. */
function versionError(propsPath, rule) {
  return new ProductVersionError(`Product version file ${propsPath}: ${rule}.`);
}

/** The default props path: the repository's Directory.Build.props. */
export function defaultPropsPath() {
  return path.resolve(here, '../../../Directory.Build.props');
}

/** The one unconditional Project/PropertyGroup/Version of the props file, validated; throws naming the file and rule. */
export function readProductVersion(propsPath) {
  if (!fs.existsSync(propsPath)) throw versionError(propsPath, 'the file is missing');

  const xml = fs.readFileSync(propsPath, 'utf8').replace(/<!--[\s\S]*?-->/g, '');
  const found = [];
  for (const group of xml.matchAll(/<PropertyGroup\b([^>]*?)(\/>|>([\s\S]*?)<\/PropertyGroup\s*>)/g)) {
    const body = group[3] ?? '';
    for (const element of body.matchAll(/<Version\b([^>]*?)(?:\/>|>([\s\S]*?)<\/Version\s*>)/g)) {
      found.push({ conditional: /\bCondition\s*=/.test(group[1]) || /\bCondition\s*=/.test(element[1]), value: element[2] ?? '' });
    }
  }

  if (found.length === 0) throw versionError(propsPath, 'no <Version> found under Project/PropertyGroup');
  if (found.length > 1) throw versionError(propsPath, `exactly one <Version> expected, found ${found.length}`);
  if (found[0].conditional) throw versionError(propsPath, '<Version> and its PropertyGroup must not have a Condition');
  const value = found[0].value.trim();
  if (value.length === 0) throw versionError(propsPath, '<Version> is empty');
  if (!SEMVER.test(value)) {
    throw versionError(propsPath, `'${value}' is not a valid SemVer version without build metadata (X.Y.Z or X.Y.Z-prerelease)`);
  }
  return value;
}

/** The text of src/app/version.generated.ts for a version. */
export function renderVersionModule(version) {
  return `// Generated from Directory.Build.props by scripts/product-version.mjs. Do not edit.\nexport const PRODUCT_VERSION = '${version}';\n`;
}

/** Writes the generated module only when its text differs; returns whether it wrote. */
export function writeVersionModule(version, outPath) {
  const text = renderVersionModule(version);
  if (fs.existsSync(outPath) && fs.readFileSync(outPath, 'utf8') === text) return false;
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, text);
  return true;
}

function parseArgs(argv) {
  const options = { print: false, props: defaultPropsPath(), out: path.resolve(here, '../src/app/version.generated.ts') };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === '--print') options.print = true;
    else if (arg === '--props' || arg === '--out') {
      const value = argv[++i];
      if (!value) throw new ProductVersionError(`${arg} needs a file path.`);
      options[arg.slice(2)] = path.resolve(value);
    } else throw new ProductVersionError(`Unknown argument '${arg}'. Use --print, --props <file> or --out <file>.`);
  }
  return options;
}

function main(argv) {
  const options = parseArgs(argv);
  const version = readProductVersion(options.props);
  if (options.print) {
    process.stdout.write(`${version}\n`);
    return;
  }
  if (writeVersionModule(version, options.out)) console.log(`${path.basename(options.out)}: version ${version}`);
}

/** True when Node ran this file as the main module. Compares real paths: Node resolves symlinks for import.meta.url
 * but process.argv[1] keeps the spelling it was given (a symlinked checkout, or /tmp and /var on macOS). */
function invokedDirectly() {
  if (!process.argv[1]) return false;
  try {
    return fs.realpathSync(process.argv[1]) === fs.realpathSync(fileURLToPath(import.meta.url));
  } catch {
    return false;
  }
}

if (invokedDirectly()) {
  try {
    main(process.argv.slice(2));
  } catch (error) {
    if (!(error instanceof ProductVersionError)) throw error;
    console.error(`product version: ${error.message}`);
    process.exitCode = 1;
  }
}
