// Electron main process: one window that loads the built Angular app, plus the connection and service bridge.
'use strict';

const { app, BrowserWindow, clipboard, dialog, ipcMain, shell } = require('electron');
const { execFile } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const { cliPath, parseCliOutput, resolveConnection } = require('./config.cjs');

const VERBS = new Set(['install', 'uninstall', 'start', 'stop', 'status']);
const INDEX = path.join(__dirname, '..', 'dist', 'DevCraft.UI', 'browser', 'index.html');

function serviceControl(verb) {
  return new Promise((resolve) => {
    if (!VERBS.has(verb)) {
      resolve({ ok: false, error: `Unknown service command '${verb}'.` });
      return;
    }
    const { install } = resolveConnection();
    const cli = cliPath(install);
    if (!fs.existsSync(cli)) {
      resolve({ ok: false, error: `The DevCraft CLI was not found at ${cli}. Set DEVCRAFT_HOME or install DevCraft.` });
      return;
    }
    execFile(cli, ['service', verb, '--json'], { cwd: install, timeout: 120000, windowsHide: true }, (error, stdout, stderr) => {
      const parsed = parseCliOutput(stdout);
      if (parsed) {
        resolve(parsed);
      } else {
        resolve({ ok: false, error: (stderr && stderr.trim()) || (error && error.message) || 'The CLI returned no result.' });
      }
    });
  });
}

function createWindow() {
  const window = new BrowserWindow({
    width: 1440,
    height: 900,
    minWidth: 960,
    minHeight: 600,
    title: 'DevCraft',
    backgroundColor: '#05050A',
    autoHideMenuBar: true,
    webPreferences: {
      preload: path.join(__dirname, 'preload.cjs'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
    },
  });

  // External links (PRs, trackers) open in the default browser, never inside the app.
  window.webContents.setWindowOpenHandler(({ url }) => {
    if (/^https?:\/\//i.test(url)) void shell.openExternal(url);
    return { action: 'deny' };
  });
  window.webContents.on('will-navigate', (event, url) => {
    if (!url.startsWith('file://')) {
      event.preventDefault();
      if (/^https?:\/\//i.test(url)) void shell.openExternal(url);
    }
  });

  if (!fs.existsSync(INDEX)) {
    void window.loadURL(
      'data:text/html,' +
        encodeURIComponent('<body style="background:#05050A;color:#E2EEF1;font-family:sans-serif;padding:2em">Run <code>npm run build</code> first (or <code>npm start</code>).</body>'),
    );
    return;
  }
  void window.loadFile(INDEX);
}

ipcMain.handle('devcraft:getConnection', () => {
  const { baseUrl, token } = resolveConnection();
  return { baseUrl, token };
});
ipcMain.handle('devcraft:serviceControl', (_event, verb) => serviceControl(String(verb)));
ipcMain.handle('devcraft:writeClipboard', (_event, text) => {
  if (typeof text !== 'string') throw new TypeError('text must be a string.');
  clipboard.writeText(text);
});
ipcMain.handle('devcraft:chooseFolder', async (event, defaultPath) => {
  if (defaultPath !== undefined && defaultPath !== null && typeof defaultPath !== 'string') {
    throw new TypeError('defaultPath must be a string.');
  }
  const options = { properties: ['openDirectory', 'createDirectory'] };
  if (defaultPath) options.defaultPath = defaultPath;
  const window = BrowserWindow.fromWebContents(event.sender);
  const result = window ? await dialog.showOpenDialog(window, options) : await dialog.showOpenDialog(options);
  return result.canceled || result.filePaths.length === 0 ? null : result.filePaths[0];
});

app.whenReady().then(() => {
  createWindow();
  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow();
  });
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit();
});
