// Tests for product-version.mjs (WI-138). Run with: node --test scripts/product-version.test.mjs
// Every fixture uses made-up versions, so these tests never read or name the real product version.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { readProductVersion, renderVersionModule, writeVersionModule } from './product-version.mjs';

const script = path.join(path.dirname(fileURLToPath(import.meta.url)), 'product-version.mjs');

function propsXml(version) {
  return `<Project>\n  <PropertyGroup>\n    <Version>${version}</Version>\n  </PropertyGroup>\n</Project>\n`;
}

/** A temp folder; props(xml) writes Directory.Build.props there and returns its path. */
function fixture() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'devcraft-version-'));
  const propsPath = path.join(root, 'Directory.Build.props');
  const outPath = path.join(root, 'version.generated.ts');
  return {
    propsPath,
    outPath,
    props: (xml) => (fs.writeFileSync(propsPath, xml), propsPath),
    run: (...args) => spawnSync(process.execPath, [script, ...args], { encoding: 'utf8' }),
    dispose: () => fs.rmSync(root, { recursive: true, force: true }),
  };
}

function withFixture(body) {
  const f = fixture();
  try {
    body(f);
  } finally {
    f.dispose();
  }
}

for (const version of ['1.2.3', '2.0.0-beta.19', '10.0.0-rc.1.2', '3.0.0-alpha-x.1']) {
  test(`reader accepts ${version}`, () => withFixture((f) => {
    assert.equal(readProductVersion(f.props(propsXml(version))), version);
  }));
}

test('reader trims whitespace around the value', () => withFixture((f) => {
  assert.equal(readProductVersion(f.props(propsXml('  4.0.0 '))), '4.0.0');
}));

test('reader ignores a Version that appears only inside an XML comment next to the real one', () => withFixture((f) => {
  const xml = '<Project>\n  <!-- <Version>0.0.1</Version> -->\n  <PropertyGroup>\n    <Version>5.6.7</Version>\n  </PropertyGroup>\n</Project>\n';
  assert.equal(readProductVersion(f.props(xml)), '5.6.7');
}));

const badProps = [
  ['missing Version', '<Project>\n  <PropertyGroup>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n', /no <Version> found under Project\/PropertyGroup/],
  ['Version only inside a comment', '<Project>\n  <PropertyGroup>\n    <!-- <Version>1.2.3</Version> -->\n  </PropertyGroup>\n</Project>\n', /no <Version> found/],
  ['Version outside Project/PropertyGroup', '<Project>\n  <Version>1.2.3</Version>\n</Project>\n', /no <Version> found under Project\/PropertyGroup/],
  ['two Version elements', '<Project>\n  <PropertyGroup>\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Version>1.2.4</Version>\n  </PropertyGroup>\n</Project>\n', /exactly one <Version> expected, found 2/],
  ['conditional PropertyGroup', '<Project>\n  <PropertyGroup Condition="\'$(Configuration)\' == \'Release\'">\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n</Project>\n', /must not have a Condition/],
  ['conditional Version', '<Project>\n  <PropertyGroup>\n    <Version Condition="\'$(Configuration)\' == \'Release\'">1.2.3</Version>\n  </PropertyGroup>\n</Project>\n', /must not have a Condition/],
  ['empty Version', propsXml(''), /<Version> is empty/],
  ['whitespace Version', propsXml('   '), /<Version> is empty/],
  ...['1.2', '01.2.3', '1.2.3+build.5', 'v2.0.0', '1.2.3-', '1.2.3-beta.01'].map((v) => [
    `invalid '${v}'`,
    propsXml(v),
    new RegExp(`'${v.replace(/[.+]/g, '\\$&')}' is not a valid SemVer version without build metadata`),
  ]),
];
for (const [name, xml, rule] of badProps) {
  test(`reader rejects ${name}, naming the file and the rule`, () => withFixture((f) => {
    const propsPath = f.props(xml);
    assert.throws(() => readProductVersion(propsPath), (error) => {
      assert.ok(error.message.includes(propsPath), error.message);
      assert.match(error.message, rule);
      return true;
    });
  }));
}

test('reader rejects a missing props file, naming the file', () => withFixture((f) => {
  assert.throws(() => readProductVersion(f.propsPath), (error) => error.message.includes(f.propsPath) && /missing/.test(error.message));
}));

test('--print writes the version and a newline to stdout and nothing to disk', () => withFixture((f) => {
  const result = f.run('--print', '--props', f.props(propsXml('4.5.6-rc.2')), '--out', f.outPath);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.stdout, '4.5.6-rc.2\n');
  assert.equal(fs.existsSync(f.outPath), false);
}));

test('--print fails with exit code 1 and the error on stderr for bad props', () => withFixture((f) => {
  const propsPath = f.props(propsXml('1.2'));
  const result = f.run('--print', '--props', propsPath);
  assert.equal(result.status, 1);
  assert.equal(result.stdout, '');
  assert.ok(result.stderr.includes(propsPath), result.stderr);
  assert.match(result.stderr, /not a valid SemVer/);
}));

test('generate mode writes the module, and rewrites it only when the version changes', () => withFixture((f) => {
  f.props(propsXml('4.5.6-rc.2'));
  const first = f.run('--props', f.propsPath, '--out', f.outPath);
  assert.equal(first.status, 0, first.stderr);
  assert.equal(fs.readFileSync(f.outPath, 'utf8'), renderVersionModule('4.5.6-rc.2'));

  const past = new Date(Date.now() - 60_000);
  fs.utimesSync(f.outPath, past, past);
  const before = fs.statSync(f.outPath).mtimeMs;
  const second = f.run('--props', f.propsPath, '--out', f.outPath);
  assert.equal(second.status, 0, second.stderr);
  assert.equal(fs.statSync(f.outPath).mtimeMs, before);

  f.props(propsXml('4.5.7'));
  const third = f.run('--props', f.propsPath, '--out', f.outPath);
  assert.equal(third.status, 0, third.stderr);
  assert.equal(fs.readFileSync(f.outPath, 'utf8'), renderVersionModule('4.5.7'));
}));

test('generate mode fails with exit code 1 and writes nothing for bad props', () => withFixture((f) => {
  const result = f.run('--props', f.props(propsXml('')), '--out', f.outPath);
  assert.equal(result.status, 1);
  assert.match(result.stderr, /empty/);
  assert.equal(fs.existsSync(f.outPath), false);
}));

test('unknown arguments fail with exit code 1', () => withFixture((f) => {
  const result = f.run('--nope');
  assert.equal(result.status, 1);
  assert.match(result.stderr, /Unknown argument '--nope'/);
}));

test('renderVersionModule produces the generated header and the constant', () => {
  assert.equal(
    renderVersionModule('7.8.9'),
    "// Generated from Directory.Build.props by scripts/product-version.mjs. Do not edit.\nexport const PRODUCT_VERSION = '7.8.9';\n",
  );
});

test('writeVersionModule reports whether it wrote', () => withFixture((f) => {
  assert.equal(writeVersionModule('1.0.0', f.outPath), true);
  assert.equal(writeVersionModule('1.0.0', f.outPath), false);
  assert.equal(writeVersionModule('1.0.1', f.outPath), true);
}));

test('the CLI runs when invoked through a symlinked path', () => withFixture((f) => {
  const linkDir = fs.mkdtempSync(path.join(os.tmpdir(), 'devcraft-version-link-'));
  try {
    const linked = path.join(linkDir, 'scripts');
    fs.symlinkSync(path.dirname(script), linked, 'dir');
    const result = spawnSync(process.execPath, [path.join(linked, 'product-version.mjs'), '--print', '--props', f.props(propsXml('3.2.1'))], { encoding: 'utf8' });
    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, '3.2.1\n');
  } finally {
    fs.rmSync(linkDir, { recursive: true, force: true });
  }
}));

test('--props and --out without a value fail naming the missing file path', () => withFixture((f) => {
  for (const flag of ['--props', '--out']) {
    const result = f.run(flag);
    assert.equal(result.status, 1);
    assert.match(result.stderr, new RegExp(`${flag} needs a file path`));
  }
}));

// Code review round 2 #1: npm skips pre* hooks under ignore-scripts=true but still runs the named script, so a stale
// version.generated.ts would ship. Each build entry point must run the generator itself.
test('every build npm script runs the version generator first, without relying on pre* hooks', () => {
  const manifest = JSON.parse(fs.readFileSync(path.join(path.dirname(script), '..', 'package.json'), 'utf8'));
  for (const name of ['serve', 'build', 'watch', 'test', 'start', 'dist', 'dist:mac', 'dist:win', 'dist:linux']) {
    assert.match(manifest.scripts[name] ?? '', /^node scripts\/product-version\.mjs && /, `${name} must start with the generator`);
    assert.equal(manifest.scripts[`pre${name}`], undefined, `pre${name} hook should be removed`);
  }
});
