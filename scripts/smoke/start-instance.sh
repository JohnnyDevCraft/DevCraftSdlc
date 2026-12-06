#!/bin/sh
# Starts an isolated DevCraft service for the terminal smoke runs (beta.13 TASK-076). Linux only: a transient
# `systemd-run --user` unit named devcraft-smoke, its own data folder, profile folder and AppConfig, on port 5617.
# It never touches the installed devcraft.service, its data folder or ~/.DevCraft.
#
#   start-instance.sh [--data <folder>] [--terminal <id>] [--port <port>] [--binary <path>]
#
# --data reuses an existing smoke folder (a restart keeps its database); without it a new one is made.
# Prints the data folder on the last line. Stop it with: systemctl --user stop devcraft-smoke

set -eu
unit=devcraft-smoke
port=5617
data=""
terminal=""
repo=$(cd "$(dirname "$0")/../.." && pwd)
binary="$repo/src/DevCraft.Service/bin/Release/net10.0/DevCraft.Service"

while [ $# -gt 0 ]; do
  case "$1" in
    --data) data="$2"; shift 2 ;;
    --terminal) terminal="$2"; shift 2 ;;
    --port) port="$2"; shift 2 ;;
    --binary) binary="$2"; shift 2 ;;
    *) echo "start-instance: unknown argument $1" >&2; exit 2 ;;
  esac
done

if [ "$port" = "5517" ]; then
  echo "start-instance: port 5517 is the installed service's port; the smoke instance never uses it." >&2
  exit 2
fi

if [ ! -x "$binary" ]; then
  echo "start-instance: $binary not found; run: dotnet build DevCraft.slnx -c Release" >&2
  exit 2
fi

if systemctl --user is-active --quiet "$unit"; then
  echo "start-instance: $unit is already running; stop it first: systemctl --user stop $unit" >&2
  exit 2
fi
systemctl --user reset-failed "$unit" 2>/dev/null || true

if [ -z "$data" ]; then
  data=$(mktemp -d "${TMPDIR:-/tmp}/devcraft-smoke-XXXXXX")
fi

case "$data" in
  "$HOME/.DevCraft"*) echo "start-instance: $data is inside ~/.DevCraft; use a separate folder." >&2; exit 2 ;;
esac

mkdir -p "$data/profile/.DevCraft" "$data/data"
printf '%s' "$port" > "$data/smoke-port"
python3 - "$data" "$port" "$terminal" <<'EOF'
import json, os, sys
data, port, terminal = sys.argv[1], int(sys.argv[2]), sys.argv[3]
path = os.path.join(data, "AppConfig.json")
config = json.load(open(path)) if os.path.exists(path) else {}
config["DataFolder"] = os.path.join(data, "data")
config.setdefault("Api", {})["Port"] = port
automation = config.setdefault("Automation", {})
automation.update({"LoopIntervalSeconds": 5, "StopGraceSeconds": 5, "MaxConcurrentAgents": 3, "AgentTimeoutMinutes": 30})
config.setdefault("Terminal", {})["Default"] = terminal or config.get("Terminal", {}).get("Default", "")
json.dump(config, open(path, "w"), indent=2)
EOF

systemd-run --user --quiet --unit "$unit" --collect \
  --property KillMode=mixed --property TimeoutStopSec=60 \
  --setenv "DEVCRAFT_APPCONFIG=$data/AppConfig.json" \
  --setenv "DEVCRAFT_PROFILE_HOME=$data/profile" \
  "$binary"

for _ in $(seq 1 60); do
  if curl -fsS "http://127.0.0.1:$port/api/health" >/dev/null 2>&1; then
    ln -sf "$data/data/api-token" "$data/api-token"
    echo "DevCraft smoke instance running on port $port (unit $unit). Stop: systemctl --user stop $unit"
    echo "$data"
    exit 0
  fi
  sleep 1
done

echo "start-instance: the smoke instance did not answer on port $port; see: journalctl --user -u $unit" >&2
exit 1
