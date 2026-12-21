# Unreleased: an upgrade survives a leftover service process (WI-160)

## The problem

An upgrade could end with a DevCraft service that did not run, while the installer reported success. A `devcraft-service`
process that launchd no longer knew about still held the API port. The new service met the held port, exited with an error,
and launchd started it again and again.

The leftover was a copy of the service that had been made to start a helper program and never got that far. Such a copy
keeps the service's open port and ignores a normal stop request, so nothing that asks politely removes it.

## What changed

- **`devcraft service stop`, `install` and `uninstall` end leftovers.** After the registered service has stopped, they look
  for other `devcraft-service` processes of the same install folder, ask them to stop, and end the ones that do not within
  10 seconds. Each is reported, for example `Stopped leftover devcraft-service process 62409 (forced).` With `--json` the
  result has `swept` and `note`. A process that cannot be stopped is named, and the command fails.
- **Agents are left alone.** `devcraft-service mcp` processes, which serve open agent sessions, are never ended. Neither are
  other programs, other users' processes or another install folder's service.
- **`devcraft service stop` succeeds when there is nothing to stop.** It used to fail when the service was not installed.
- **One install does not stop another.** `stop` leaves the registered service alone when it belongs to another install
  folder, and says so. `start` refuses in that case. `install` takes the registration over, as before.
- **The installers clear leftovers first and check the result.** Before changing a file, they run the new package's
  `devcraft service prepare-upgrade`. If that fails, nothing is changed. Afterwards they run `devcraft service verify`, which
  waits up to 60 seconds for the new version to answer. A service that does not start is now an installer error; it used to
  be a message at the end of a successful install.
- **A held port is reported in one line.** The service checks its port before it opens the database, so a start that cannot
  work no longer makes a backup or upgrades the database. It exits with code 0, so the service manager does not keep
  restarting it. Free the port, then run `devcraft service start`.
- **The service stops faster.** An open desktop app or browser page used to hold a stop for 55 seconds. It now takes about a
  second when no agent has to be stopped.

## Upgrading

Run the installer as usual. On a computer without a service manager, set `DEVCRAFT_NO_SERVICE=1`: the installer now fails
when the service cannot be registered.

Installing an older version with this installer works as it did before, without the leftover check.
