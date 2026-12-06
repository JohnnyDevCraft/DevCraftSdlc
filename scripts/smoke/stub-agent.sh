#!/bin/sh
# Stub agent for the terminal smoke runs (beta.13 TASK-070). It stands in for a real interactive agent CLI: it reports
# to the smoke instance like an agent would, then stays at a prompt and never exits by itself.
#
#   stub-agent.sh --data <smoke data folder> [--sleep <seconds>] [anything else is ignored]
#
# The behaviour for Feature step runs is read at call time from <data>/stub-mode, so the smoke script can change it per
# case without touching the agent system:
#   report       report "complete", then wait at the prompt (default)
#   ignore-stop  report "complete", then ignore SIGTERM so DevCraft has to force the stop
#   noreport     never report; wait at the prompt until stopped
# WorkItem Init runs always report a plan with <data>/stub-features Features (default 1) for the Work Item's Project.
# Without DEVCRAFT_RUN_ID (an AI Assistance window) it only waits at the prompt.
# The API token is read from <data>/api-token at call time and never printed.

set -u
data=""
pause=1
while [ $# -gt 0 ]; do
  case "$1" in
    --data) data="$2"; shift 2 ;;
    --sleep) pause="$2"; shift 2 ;;
    *) shift ;;
  esac
done

if [ -z "$data" ] || [ ! -f "$data/smoke-port" ]; then
  echo "stub-agent: --data must name the smoke data folder" >&2
  exit 2
fi

port=$(cat "$data/smoke-port")
base="http://127.0.0.1:$port"

api() { # method path [json body]
  token=$(cat "$data/api-token")
  if [ $# -ge 3 ]; then
    curl -fsS -X "$1" -H "Authorization: Bearer $token" -H "Content-Type: application/json" --data "$3" "$base$2"
  else
    curl -fsS -X "$1" -H "Authorization: Bearer $token" "$base$2"
  fi
}

json() { # python expression over d, reading JSON on stdin
  python3 -c "import json,sys; d=json.load(sys.stdin); print($1)"
}

wait_at_prompt() {
  while :; do
    printf 'stub> '
    if ! read -r line; then
      sleep 3600
    fi
  done
}

run_id="${DEVCRAFT_RUN_ID:-}"
echo "DevCraft smoke stub agent. Run: ${run_id:-none (AI Assistance)}"
if [ -z "$run_id" ]; then
  wait_at_prompt
fi

mode=$(cat "$data/stub-mode" 2>/dev/null || echo report)
sleep "$pause"
run=$(api GET "/api/runs/$run_id")
kind=$(printf '%s' "$run" | json "d['kind']")

case "$kind" in
  WorkInit)
    item=$(printf '%s' "$run" | json "d['workItemId']")
    project=$(api GET "/api/workitems/$item" | json "d['projects'][0]['projectId']")
    count=$(cat "$data/stub-features" 2>/dev/null || echo 1)
    features=$(python3 -c "import json,sys; print(json.dumps([{'projectId': sys.argv[1], 'name': 'Smoke feature %d' % (i + 1), 'description': 'smoke'} for i in range(int(sys.argv[2]))]))" "$project" "$count")
    api POST "/api/runs/$run_id/work-init" "{\"dossier\":\"smoke\",\"projects\":[{\"projectId\":\"$project\",\"writes\":true}],\"features\":$features}" >/dev/null
    echo "Reported the Work Init plan ($count Feature(s))."
    ;;
  StepAgent)
    if [ "$mode" = "noreport" ]; then
      echo "Not reporting (mode noreport)."
    else
      if [ "$mode" = "ignore-stop" ]; then
        trap '' TERM
        echo "Ignoring SIGTERM (mode ignore-stop)."
      fi
      api POST "/api/runs/$run_id/complete" '{"comment":"smoke stub done"}' >/dev/null
      echo "Reported complete."
    fi
    ;;
  *)
    echo "No smoke report for $kind runs."
    ;;
esac

wait_at_prompt
