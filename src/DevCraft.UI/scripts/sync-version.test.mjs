// Tests for sync-version.mjs (WI-136). Run with: node --test scripts/sync-version.test.mjs
// Every fixture uses made-up versions, so these tests never name the real product version.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const script = path.join(path.dirname(fileURLToPath(import.meta.url)), 'sync-version.mjs');
const OLD = '1.0.0-old.1';

function propsXml(version) {
  return `<Project>\n  <PropertyGroup>\n    <Version>${version}</Version>\n  </PropertyGroup>\n</Project>\n`;
}

function packageJson(version, eol = '\n') {
  return [
    '{',
    '  "name": "fixture-ui",',
    `  "version": "${version}",`,
    '  "scripts": {',
    '    "build": "ng build"',
    '  },',
    '  "dependencies": {',
    `    "some-dep": "${OLD}"`,
    '  }',
    '}',
    '',
  ].join(eol);
}

function packageLock(rootVersion, packageVersion = rootVersion, eol = '\n') {
  return [
    '{',
    '  "name": "fixture-ui",',
    `  "version": "${rootVersion}",`,
    '  "lockfileVersion": 3,',
    '  "requires": true,',
    '  "packages": {',
    '    "": {',
    '      "name": "fixture-ui",',
    '      "dependencies": {',
    `        "some-dep": "${OLD}"`,
    '      },',
    `      "version": "${packageVersion}"`,
    '    },',
    '    "node_modules/some-dep": {',
    `      "version": "${OLD}",`,
    `      "resolved": "https://registry.npmjs.org/some-dep/-/some-dep-${OLD}.tgz",`,
    '      "integrity": "sha512-AAAABBBBCCCC=="',
    '    }',
    '  }',
    '}',
    '',
  ].join(eol);
}

/** A temp folder with Directory.Build.props and a package folder holding package.json and package-lock.json. */
function fixture({ props = propsXml('9.8.7-rc.1'), pkg = packageJson(OLD), lock = packageLock(OLD) } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'devcraft-sync-'));
  const dir = path.join(root, 'ui');
  fs.mkdirSync(dir);
  const propsPath = path.join(root, 'Directory.Build.props');
  if (props !== null) fs.writeFileSync(propsPath, props);
  fs.writeFileSync(path.join(dir, 'package.json'), pkg);
  fs.writeFileSync(path.join(dir, 'package-lock.json'), lock);
  return {
    root,
    dir,
    propsPath,
    read: (name) => fs.readFileSync(path.join(dir, name), 'utf8'),
    stat: (name) => fs.statSync(path.join(dir, name)),
    run: (...args) => spawnSync(process.execPath, [script, '--props', propsPath, '--dir', dir, ...args], { encoding: 'utf8' }),
    dispose: () => fs.rmSync(root, { recursive: true, force: true }),
  };
}

function versions(f) {
  const pkg = JSON.parse(f.read('package.json'));
  const lock = JSON.parse(f.read('package-lock.json'));
  return [pkg.version, lock.version, lock.packages[''].version];
}

test('writes props version to all three fields', () => {
  const f = fixture();
  try {
    const result = f.run();
    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(versions(f), ['9.8.7-rc.1', '9.8.7-rc.1', '9.8.7-rc.1']);
  } finally {
    f.dispose();
  }
});

test('second run changes nothing', () => {
  const f = fixture();
  try {
    assert.equal(f.run().status, 0);
    const before = { pkg: f.read('package.json'), lock: f.read('package-lock.json'), pkgTime: f.stat('package.json').mtimeMs, lockTime: f.stat('package-lock.json').mtimeMs };
    const second = f.run();
    assert.equal(second.status, 0, second.stderr);
    assert.equal(f.read('package.json'), before.pkg);
    assert.equal(f.read('package-lock.json'), before.lock);
    assert.equal(f.stat('package.json').mtimeMs, before.pkgTime);
    assert.equal(f.stat('package-lock.json').mtimeMs, before.lockTime);
  } finally {
    f.dispose();
  }
});

for (const eol of ['\n', '\r\n']) {
  test(`preserves ${eol === '\n' ? 'LF' : 'CRLF'}, indentation, final newline and dependency entries`, () => {
    const f = fixture({ pkg: packageJson(OLD, eol), lock: packageLock(OLD, OLD, eol) });
    try {
      assert.equal(f.run().status, 0);
      // Only the three version values differ, byte for byte.
      assert.equal(f.read('package.json'), packageJson('9.8.7-rc.1', eol).replace(`"some-dep": "9.8.7-rc.1"`, `"some-dep": "${OLD}"`));
      const expectedLock = packageLock(OLD, OLD, eol)
        .replace(`  "version": "${OLD}",`, '  "version": "9.8.7-rc.1",')
        .replace(`      "version": "${OLD}"${eol}    },`, `      "version": "9.8.7-rc.1"${eol}    },`);
      assert.equal(f.read('package-lock.json'), expectedLock);
      assert.match(f.read('package-lock.json'), new RegExp(`"node_modules/some-dep": \\{${eol}      "version": "${OLD.replace(/\./g, '\\.')}"`));
      assert.match(f.read('package-lock.json'), /"integrity": "sha512-AAAABBBBCCCC=="/);
    } finally {
      f.dispose();
    }
  });
}

test('check passes when in sync and writes nothing', () => {
  const f = fixture({ pkg: packageJson('9.8.7-rc.1'), lock: packageLock('9.8.7-rc.1') });
  try {
    const before = f.stat('package.json').mtimeMs;
    const result = f.run('--check');
    assert.equal(result.status, 0, result.stderr);
    assert.match(result.stdout, /in sync/);
    assert.equal(f.stat('package.json').mtimeMs, before);
  } finally {
    f.dispose();
  }
});

const drifts = [
  ['package.json', 'version', { pkg: packageJson('5.5.5'), lock: packageLock('9.8.7-rc.1') }],
  ['package-lock.json', 'version', { pkg: packageJson('9.8.7-rc.1'), lock: packageLock('5.5.5', '9.8.7-rc.1') }],
  ['package-lock.json', 'packages[""].version', { pkg: packageJson('9.8.7-rc.1'), lock: packageLock('9.8.7-rc.1', '5.5.5') }],
];
for (const [file, field, files] of drifts) {
  test(`check fails on drift in ${file} ${field} and shows expected and actual`, () => {
    const f = fixture(files);
    try {
      const pkg = f.read('package.json');
      const lock = f.read('package-lock.json');
      const result = f.run('--check');
      assert.notEqual(result.status, 0);
      assert.ok(result.stderr.includes(`${file} ${field}: expected '9.8.7-rc.1'`), result.stderr);
      assert.ok(result.stderr.includes("actual '5.5.5'"), result.stderr);
      assert.equal(f.read('package.json'), pkg);
      assert.equal(f.read('package-lock.json'), lock);
    } finally {
      f.dispose();
    }
  });
}

for (const mode of [[], ['--check']]) {
  test(`fails on missing props (${mode.length ? 'check' : 'write'} mode)`, () => {
    const f = fixture({ props: null });
    try {
      const pkg = f.read('package.json');
      const result = f.run(...mode);
      assert.notEqual(result.status, 0);
      assert.ok(result.stderr.includes(f.propsPath), result.stderr);
      assert.match(result.stderr, /missing/);
      assert.equal(f.read('package.json'), pkg);
    } finally {
      f.dispose();
    }
  });
}

const badProps = [
  ['missing Version', '<Project>\n  <PropertyGroup>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n', /no <Version>/],
  ['empty Version', propsXml(''), /empty/],
  ['whitespace Version', propsXml('   '), /empty/],
  ['duplicated Version', '<Project>\n  <PropertyGroup>\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Version>1.2.4</Version>\n  </PropertyGroup>\n</Project>\n', /exactly one <Version> expected, found 2/],
  ['conditional PropertyGroup', '<Project>\n  <PropertyGroup Condition="\'$(Configuration)\' == \'Release\'">\n    <Version>1.2.3</Version>\n  </PropertyGroup>\n</Project>\n', /Condition/],
  ['conditional Version', '<Project>\n  <PropertyGroup>\n    <Version Condition="\'$(Configuration)\' == \'Release\'">1.2.3</Version>\n  </PropertyGroup>\n</Project>\n', /Condition/],
  ...['2.0.x-beta', '2.0', 'v2.0.0', '01.2.3', '1.2.3+abc', '1.2.3-', '1.2.3-beta.01'].map((v) => [`invalid '${v}'`, propsXml(v), new RegExp(`'${v.replace(/[.+]/g, '\\$&')}' is not a valid SemVer version without build metadata`)]),
];
for (const [name, props, message] of badProps) {
  for (const mode of [[], ['--check']]) {
    test(`fails on ${name} (${mode.length ? 'check' : 'write'} mode)`, () => {
      const f = fixture({ props });
      try {
        const pkg = f.read('package.json');
        const lock = f.read('package-lock.json');
        const result = f.run(...mode);
        assert.notEqual(result.status, 0);
        assert.ok(result.stderr.includes(f.propsPath), result.stderr);
        assert.match(result.stderr, message);
        assert.equal(f.read('package.json'), pkg);
        assert.equal(f.read('package-lock.json'), lock);
      } finally {
        f.dispose();
      }
    });
  }
}

test('ignores a Version that appears only inside an XML comment', () => {
  const f = fixture({ props: '<Project>\n  <!-- <Version>0.0.1</Version> -->\n  <PropertyGroup>\n    <Version>5.6.7</Version>\n  </PropertyGroup>\n</Project>\n' });
  try {
    const result = f.run();
    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(versions(f), ['5.6.7', '5.6.7', '5.6.7']);
  } finally {
    f.dispose();
  }
});

test('stable version X.Y.Z is written', () => {
  const f = fixture({ props: propsXml('3.0.0') });
  try {
    assert.equal(f.run().status, 0);
    assert.deepEqual(versions(f), ['3.0.0', '3.0.0', '3.0.0']);
  } finally {
    f.dispose();
  }
});

test('fails without writing when a version field is missing', () => {
  const f = fixture({ pkg: packageJson(OLD).replace(`  "version": "${OLD}",\n`, '') });
  try {
    const lock = f.read('package-lock.json');
    const result = f.run();
    assert.notEqual(result.status, 0);
    assert.match(result.stderr, /package\.json version: not found/);
    assert.equal(f.read('package-lock.json'), lock);
  } finally {
    f.dispose();
  }
});
