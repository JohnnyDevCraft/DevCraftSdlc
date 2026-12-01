# DevCraft UI (Version 2 desktop app)

Angular 22 + Electron 45 front end for the Local DevCraft API (`src/DevCraft.Service`).

## Prerequisites

- Node 24, npm 11
- `npm install` in this folder
- A running DevCraft service (`devcraft service start`, or `dotnet run --project ../DevCraft.Service`).
  It listens on `http://127.0.0.1:<Api.Port>` (default 5517) and writes its token to `<data folder>/api-token`.

## Run in a browser (development)

```sh
npm run serve        # ng serve, http://localhost:4200
```

The browser build talks to `http://127.0.0.1:5517`. Open **Settings**, paste the contents of
`~/.DevCraft/data/api-token` (or `<DataFolder>/api-token`) into **API token**, and save. The token is kept in
`localStorage['devcraft.token']`. Service control (install/start/stop) is only available in the desktop app.

## Run the desktop app

```sh
npm start            # ng build, then electron .
```

The Electron main process (`electron/main.cjs`) finds the install folder from `DEVCRAFT_HOME` or `~/.DevCraft`,
reads `AppConfig.json` there for `Api.Port` and `DataFolder` (empty means `~/.DevCraft/data`), and reads the token
from `<DataFolder>/api-token`. The preload (`electron/preload.cjs`) exposes `window.devcraft.getConnection()` and
`window.devcraft.serviceControl(verb)`, which runs `<install>/devcraft service <verb> --json`.
Packaging installers is not set up.

## Test and build

```sh
npm test             # Vitest via ng test, headless, exits when done
npm run build        # production build to dist/DevCraft.UI/browser
```

## Layout

- `src/app/core` – API service, connection, server-sent events, dialogs, API models
- `src/app/shared` – markdown renderer (marked + DOMPurify), dialogs, image upload, generic CRUD and field forms
- `src/app/features/<screen>` – board, feature detail, work items, projects, repo groups, agents, library,
  situational awareness, settings
- `src/styles.css` – the dark theme (tokens on `:root`)
- `electron/` – main process, preload and config resolution

## Installers

`npm run dist:mac` (macOS Arm64 DMG), `npm run dist:win` (Windows x64 and Arm64, per-user NSIS) and
`npm run dist:linux` (Ubuntu/Debian `.deb`, x64 and Arm64) write to `release/`. Configuration is in
`electron-builder.yml`; the icon is `build/icon.png` (rendered from `build/icon.svg`). Build each on its own platform:
the Windows and Linux packaging tools that electron-builder downloads for macOS are Intel binaries. CI builds all
three on native runners, and the release workflow attaches them to the GitHub Release. The app needs the DevCraft
service; install it with the DevCraft install script (or `devcraft service install`).
