// Exposes a narrow bridge to the renderer (contextIsolation on, nodeIntegration off).
'use strict';

const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('devcraft', {
  getConnection: () => ipcRenderer.invoke('devcraft:getConnection'),
  serviceControl: (verb) => ipcRenderer.invoke('devcraft:serviceControl', verb),
  writeClipboard: (text) => ipcRenderer.invoke('devcraft:writeClipboard', String(text ?? '')),
  chooseFolder: (defaultPath) => ipcRenderer.invoke('devcraft:chooseFolder', typeof defaultPath === 'string' ? defaultPath : undefined),
});
