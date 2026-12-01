// Locates the DevCraft install, reads AppConfig.json and the API token (pure Node, no Electron imports).
'use strict';

const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const DEFAULT_PORT = 5517;

function expandHome(value, home = os.homedir()) {
  if (!value) return value;
  if (value === '~') return home;
  if (value.startsWith('~/') || value.startsWith('~\\')) return path.join(home, value.slice(2));
  return value;
}

/** DEVCRAFT_HOME or ~/.DevCraft. */
function installFolder(env = process.env, home = os.homedir()) {
  const fromEnv = env.DEVCRAFT_HOME && env.DEVCRAFT_HOME.trim();
  return fromEnv ? path.resolve(expandHome(fromEnv, home)) : path.join(home, '.DevCraft');
}

/** Reads a key case-insensitively (AppConfig.json is written PascalCase but read case-insensitively by .NET). */
function pick(object, key) {
  if (!object || typeof object !== 'object') return undefined;
  const match = Object.keys(object).find((k) => k.toLowerCase() === key.toLowerCase());
  return match === undefined ? undefined : object[match];
}

function readAppConfig(install) {
  try {
    const text = fs.readFileSync(path.join(install, 'AppConfig.json'), 'utf8').replace(/^﻿/, '');
    return JSON.parse(text);
  } catch {
    return {}; // missing or unreadable: defaults
  }
}

/** Port, data folder and token, following the service's own rules. */
function resolveConnection(env = process.env, home = os.homedir()) {
  const install = installFolder(env, home);
  const config = readAppConfig(install);
  const port = Number(pick(pick(config, 'Api'), 'Port')) || DEFAULT_PORT;
  const configuredData = String(pick(config, 'DataFolder') || '').trim();
  const dataFolder = configuredData ? path.resolve(expandHome(configuredData, home)) : path.join(home, '.DevCraft', 'data');
  let token = '';
  try {
    token = fs.readFileSync(path.join(dataFolder, 'api-token'), 'utf8').trim();
  } catch {
    token = '';
  }
  return { install, dataFolder, port, baseUrl: `http://127.0.0.1:${port}`, token };
}

function cliPath(install, platform = process.platform) {
  return path.join(install, platform === 'win32' ? 'devcraft.exe' : 'devcraft');
}

/** The CLI prints one JSON line; take the last line that parses. */
function parseCliOutput(stdout) {
  const lines = String(stdout || '')
    .split(/\r?\n/)
    .map((l) => l.trim())
    .filter(Boolean)
    .reverse();
  for (const line of lines) {
    try {
      const value = JSON.parse(line);
      if (value && typeof value === 'object') return value;
    } catch {
      // not JSON; keep looking
    }
  }
  return null;
}

module.exports = { DEFAULT_PORT, expandHome, installFolder, readAppConfig, resolveConnection, cliPath, parseCliOutput };
