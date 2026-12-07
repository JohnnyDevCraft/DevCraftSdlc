#!/bin/bash
# Terminal smoke runs for beta.13 (TASK-071). Runs the cases from docs/terminals.md against an ISOLATED smoke instance
# (scripts/smoke/start-instance.sh) with the stub agent, and prints PASS or FAIL with the evidence for each.
#
#   scripts/smoke-terminals.sh --check
#   scripts/smoke-terminals.sh --terminal <id> [--case <n>]... [--keep]
#
# --check     checks prerequisites and arguments and prints the case list; opens no window and starts nothing.
# --terminal  the terminal to test (for example ptyxis or gnome-terminal); a fresh smoke instance is started with it.
# --case      runs only the given case numbers (repeatable); default all.
# --keep      leaves the smoke instance running at the end.
#
# The installed devcraft.service, port 5517 and ~/.DevCraft are never used; --allow-live does not exist. The API token
# is read from the smoke data folder at call time and never printed. Linux; macOS [unverified].

set -u
repo=$(cd "$(dirname "$0")/.." && pwd)
stub="$repo/scripts/smoke/stub-agent.sh"
starter="$repo/scripts/smoke/start-instance.sh"
unit=devcraft-smoke
port=5617
terminal=""
cases=()
check=0
keep=0
data=""
passed=0
failed=0

case_names=(
  ""
  "normal completion: instructions delivered, report, window closes, next stage opens"
  "graceful-ignored: the agent ignores the stop and is forced; the window closes"
  "window closed before the report: run Failed, Feature Blocked, never Completed"
  "two concurrent runs: two windows, each stopped on its own"
  "service stop: both windows close, runs Released, an unrelated terminal window stays open"
  "kill -9 of the service, then restart: leftovers reconciled, runs Released"
  "preferred terminal honoured, and the missing-terminal fallback note"
  "an AI Assistance window survives a service stop"
  "block, the Blocked agent resolves, the step resumes (WI-133)"
  "attempt limit reached: one escalation entry, Feature stays blocked with LimitReached (WI-133)"
  "an attended Feature run reaches the timeout: TimedOut, Feature Blocked (WI-133)"
  "a wait without a signal ends only at the timeout, with no last message saved (WI-133)"
  "voluntary input in a managed terminal: the run stays open and its state does not change (WI-133)"
)

usage() { sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; }

while [ $# -gt 0 ]; do
  case "$1" in
    --check) check=1; shift ;;
    --terminal) terminal="${2:-}"; shift 2 ;;
    --case) cases+=("${2:-}"); shift 2 ;;
    --keep) keep=1; shift ;;
    --allow-live) echo "smoke-terminals: --allow-live is not supported; the smoke runs only against the isolated instance." >&2; exit 2 ;;
    --port) echo "smoke-terminals: the smoke instance always uses port $port." >&2; exit 2 ;;
    -h|--help) usage; exit 0 ;;
    *) echo "smoke-terminals: unknown argument $1" >&2; usage >&2; exit 2 ;;
  esac
done

for n in "${cases[@]+"${cases[@]}"}"; do
  if ! [[ "$n" =~ ^([1-9]|1[0-3])$ ]]; then
    echo "smoke-terminals: --case must be 1 to 13, not '$n'." >&2
    exit 2
  fi
done
[ ${#cases[@]} -eq 0 ] && cases=(1 2 3 4 5 6 7 8 9 10 11 12 13)

# ---- helpers ---------------------------------------------------------------------------------------------------------

missing=()
for tool in curl python3 git systemd-run systemctl; do
  command -v "$tool" >/dev/null 2>&1 || missing+=("$tool")
done

if [ "$check" = 1 ]; then
  echo "Prerequisites: ${missing[*]:-all present (curl python3 git systemd-run systemctl)}"
  [ -x "$repo/src/DevCraft.Service/bin/Release/net10.0/DevCraft.Service" ] \
    && echo "Service build: found" || echo "Service build: missing (dotnet build DevCraft.slnx -c Release)"
  [ -x "$stub" ] && echo "Stub agent: $stub" || echo "Stub agent: missing or not executable"
  echo "Cases:"
  for n in "${cases[@]}"; do echo "  $n. ${case_names[$n]}"; done
  [ ${#missing[@]} -eq 0 ]
  exit $?
fi

if [ ${#missing[@]} -gt 0 ]; then
  echo "smoke-terminals: missing tools: ${missing[*]}" >&2
  exit 2
fi
if [ -z "$terminal" ]; then
  echo "smoke-terminals: --terminal is required (for example --terminal ptyxis)." >&2
  exit 2
fi

api() { # method path [json body]; prints the body, fails on HTTP errors
  local token
  token=$(cat "$data/api-token")
  if [ $# -ge 3 ]; then
    curl -fsS -X "$1" -H "Authorization: Bearer $token" -H "Content-Type: application/json" --data "$3" "http://127.0.0.1:$port$2"
  else
    curl -fsS -X "$1" -H "Authorization: Bearer $token" "http://127.0.0.1:$port$2"
  fi
}

json() { python3 -c "import json,sys; d=json.load(sys.stdin); print($1)"; }

wait_for() { # seconds description 'condition'; evaluates the condition every second
  local seconds=$1 what=$2 condition=$3
  for _ in $(seq 1 "$seconds"); do
    if eval "$condition" >/dev/null 2>&1; then return 0; fi
    sleep 1
  done
  echo "    timed out after ${seconds}s waiting for: $what"
  return 1
}

run_processes() { # run id -> PIDs whose environment carries DEVCRAFT_RUN_ID=<run>
  local run=$1 environ pid
  for environ in /proc/[0-9]*/environ; do
    pid=${environ#/proc/}; pid=${pid%/environ}
    # Other users' processes and ones that just exited cannot be read; skip them quietly.
    if { tr '\0' '\n' < "$environ"; } 2>/dev/null | grep -qx "DEVCRAFT_RUN_ID=$run"; then echo "$pid"; fi
  done
}

no_processes() { [ -z "$(run_processes "$1")" ]; }

gone() { # description run: no process with the run's DEVCRAFT_RUN_ID within 15 s, else list what is left
  local what=$1 run=$2 pid
  for _ in $(seq 1 15); do
    if no_processes "$run"; then echo "    ok: $what"; return 0; fi
    sleep 1
  done
  echo "    NOT: $what; left:"
  for pid in $(run_processes "$run"); do echo "      $pid $(tr '\0' ' ' < "/proc/$pid/cmdline" 2>/dev/null | head -c 160)"; done
  case_ok=0
}

field() { api GET "/api/runs/$1" | json "d.get('$2')"; }

run_ended() { [ "$(field "$1" endedAt)" != "None" ]; }

runs_of_feature() { api GET "/api/runs/" | json "' '.join(r['id'] for r in sorted(d, key=lambda r: r['startedAt']) if r.get('featureId') == '$1')"; }

open_run_of_feature() { api GET "/api/runs/" | json "next((r['id'] for r in d if r.get('featureId') == '$1' and not r.get('endedAt')), '')"; }

feature_mentions() { api GET "/api/features/$1" | grep -qF "$2"; }

feature_status() { api GET "/api/features/$1" | json "d['card']['status']"; }

check() { # description command...
  local what=$1
  shift
  if "$@" >/dev/null 2>&1; then echo "    ok: $what"; else echo "    NOT: $what"; case_ok=0; fi
}

expect() { # description actual expected
  if [ "$2" = "$3" ]; then echo "    ok: $1 = $2"; else echo "    NOT: $1 = $2 (expected $3)"; case_ok=0; fi
}

start_instance() { # [--terminal id]
  local out
  out=$("$starter" --data "$data" "$@") || { echo "$out"; return 1; }
  echo "    $(echo "$out" | head -1)"
}

stop_instance() { systemctl --user stop "$unit" 2>/dev/null || true; }

new_work_item() { # name -> starts WorkItem Init (one Feature: one per Writes Project); prints the Work Item id
  local name=$1 item
  item=$(api POST /api/workitems "{\"name\":\"$name\",\"system\":\"AdHoc\",\"automationLevel\":\"Full\",\"projects\":[{\"projectId\":\"$project\",\"writes\":true}],\"confirmProjects\":true}" | json "d['id']")
  api POST "/api/workitems/$item/ready" >/dev/null
  echo "$item"
}

features_of() { api GET "/api/workitems/$1" | json "' '.join(f['id'] for f in d.get('features') or [])"; }

has_features() { [ -n "$(features_of "$1")" ]; }

stub_mode() { printf '%s' "$1" > "$data/stub-mode"; }

resolver_mode() { printf '%s' "$1" > "$data/stub-resolver-mode"; }

set_agent_active() { # status true|false: turns the agent for one stage on or off
  local id
  id=$(api GET /api/agents/ | json "next((a['agent']['id'] for a in d if a['agent'].get('status') == '$1' and not a['agent'].get('projectId')), '')")
  [ -n "$id" ] || return 1
  api PUT "/api/agents/$id" "$(api GET /api/agents/ | python3 -c "import json,sys; a=next(x['agent'] for x in json.load(sys.stdin) if x['agent']['id'] == '$id'); print(json.dumps({'name': a['name'], 'systemId': a['systemId'], 'modelId': a['modelId'], 'thinkingLevelId': a.get('thinkingLevelId'), 'personaPrompt': a.get('personaPrompt'), 'projectId': a.get('projectId'), 'status': a.get('status'), 'gated': a.get('gated', False), 'active': $2}))")" >/dev/null
}

set_automation() { # key value: changes one automation setting and restarts the instance (the settings need a restart)
  local settings
  settings=$(api GET /api/settings | python3 -c "import json,sys; d=json.load(sys.stdin); d['automation']['$1']=$2; print(json.dumps(d))")
  api PUT /api/settings "$settings" >/dev/null
  stop_instance
  start_instance --terminal "$terminal"
}

kinds_of_feature() { api GET "/api/runs/" | json "' '.join(r['kind'] for r in sorted(d, key=lambda r: r['startedAt']) if r.get('featureId') == '$1')"; }

run_open() { [ "$(field "$1" endedAt)" = "None" ]; }

no_last_message() { ! api GET "/api/features/$1" | grep -qF 'last message'; }

blocked_reason() { api GET "/api/features/$1" | json "d['card'].get('blockedReason')"; }

escalations() { api GET "/api/features/$1" | json "sum(1 for l in d['logs'] if (l.get('content') or '').startswith('Automatic resolution stopped'))"; }

reset_case_settings() { # the WI-133 cases change settings and modes; put them back for the next case
  stub_mode report
  resolver_mode unblock
  set_agent_active Blocked False || true
}

setup() {
  data=$(mktemp -d "${TMPDIR:-/tmp}/devcraft-smoke-XXXXXX")
  echo "Smoke data folder: $data"
  start_instance --terminal "$terminal" || return 1
  stub_mode report

  # A new instance scans the agent systems and creates the default agents on its first start; wait for that (or scan).
  wait_for 60 "the first-run agents" 'test "$(api GET /api/agents/ | json "len(d)")" -gt 0' || api POST /api/agent-systems/scan >/dev/null
  # Point every agent system at the stub, so no real agent CLI can start here.
  local id name
  for id in $(api GET /api/agent-systems/ | json "' '.join(s['id'] for s in d)"); do
    name=$(api GET /api/agent-systems/ | json "next(s['name'] for s in d if s['id'] == '$id')")
    api PUT "/api/agent-systems/$id" "{\"name\":\"$name\",\"executable\":\"$stub\",\"arguments\":\"--data $data\",\"interactiveArguments\":\"--data $data\",\"modelArg\":\"\",\"thinkingLevelArg\":\"\",\"active\":true}" >/dev/null
  done
  system=$(api GET /api/agent-systems/ | json "d[0]['id']")
  system_name=$(api GET /api/agent-systems/ | json "d[0]['name']")
  model=$(api GET /api/agent-systems/ | json "next(s for s in d if s['id'] == '$system')['models'][0]['value']")

  # Only the Discovery and Clarification agents stay active. Later stages still run on the built-in agents, so every
  # case cancels its Features at the end (end_case) to free the working copies for the next one.
  for id in $(api GET /api/agents/ | json "' '.join(a['agent']['id'] for a in d if a['agent'].get('status') not in ('Discovery', 'Clarification'))"); do
    api PUT "/api/agents/$id" "$(api GET /api/agents/ | python3 -c "import json,sys; a=next(x['agent'] for x in json.load(sys.stdin) if x['agent']['id'] == '$id'); print(json.dumps({'name': a['name'], 'systemId': a['systemId'], 'modelId': a['modelId'], 'thinkingLevelId': a.get('thinkingLevelId'), 'personaPrompt': a.get('personaPrompt'), 'projectId': a.get('projectId'), 'status': a.get('status'), 'gated': a.get('gated', False), 'active': False}))")" >/dev/null
  done

  local settings
  settings=$(api GET /api/settings | python3 -c "import json,sys; d=json.load(sys.stdin); d['builtInAgents']={'system':'$system_name','model':'$model','thinkingLevel':''}; print(json.dumps(d))")
  api PUT /api/settings "$settings" >/dev/null

  # A Project with one working copy in a Repo Group, cloned from a local bare repository.
  git init -q --bare -b main "$data/origin.git"
  git clone -q "$data/origin.git" "$data/seed" 2>/dev/null
  git -C "$data/seed" -c user.name=smoke -c user.email=smoke@localhost commit -q --allow-empty -m init
  git -C "$data/seed" push -q origin main
  mkdir -p "$data/group"
  # Two working copies, so the two-Feature cases (4 and 5) run side by side; one Feature holds one copy.
  git clone -q "$data/origin.git" "$data/group/app"
  git clone -q "$data/origin.git" "$data/group/app2"
  project=$(api POST /api/projects/ "{\"name\":\"Smoke app\",\"remoteRepoUrl\":\"$data/origin.git\"}" | json "d['id']")
  # Adding the group scans it and links the clone to the Project by its remote URL.
  api POST /api/repo-groups/ "{\"name\":\"Smoke group\",\"path\":\"$data/group\"}" >/dev/null
  echo "    agents: $(api GET /api/agents/ | json "len(d)") (only Discovery and Clarification active), repos linked: $(api GET /api/repos/ | json "len(d)")"
  echo "    stub agent system '$system_name', Project $project, terminal '$terminal'"
}

open_features() { api GET /api/features/ | json "' '.join(f['id'] for f in (d if isinstance(d, list) else d.get('items', [])) if f.get('status') not in ('Canceled', 'Complete', 'Completed'))"; }

open_runs() { api GET /api/runs/ | json "len([r for r in d if not r.get('endedAt')])"; }

end_case() { # cancels every open Feature and waits for their sessions to end, so the next case starts clean
  local id
  for id in $(open_features); do api POST "/api/features/$id/cancel" >/dev/null 2>&1 || true; done
  wait_for 60 "the canceled Features' runs to end" 'test "$(open_runs)" = 0' || true
}

# ---- cases -----------------------------------------------------------------------------------------------------------

case_1() {
  local item feature discovery clarification init
  item=$(new_work_item "Smoke 1")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  init=$(api GET /api/runs/ | json "next(r['id'] for r in d if r.get('workItemId') == '$item')")
  feature=$(features_of "$item")
  wait_for 60 "the Work Init session to end" 'run_ended $init'
  gone "Work Init session gone (no DEVCRAFT_RUN_ID processes)" "$init"
  wait_for 90 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"' || true
  discovery=$(runs_of_feature "$feature" | awk '{print $1}')
  expect "Discovery run terminal" "$(field "$discovery" terminalId)" "$terminal"
  wait_for 90 "the Discovery run to end" 'run_ended $discovery'
  expect "Discovery outcome" "$(field "$discovery" outcome)" "Completed"
  gone "Discovery session gone" "$discovery"
  wait_for 90 "the Clarification run" 'test "$(runs_of_feature $feature | wc -w)" -ge 2'
  clarification=$(runs_of_feature "$feature" | awk '{print $2}')
  check "next stage started after the old session ended" test -n "$clarification"
  wait_for 90 "the Clarification run to end" 'run_ended $clarification'
  gone "Clarification session gone" "$clarification"
}

case_2() {
  local item feature run
  stub_mode ignore-stop
  item=$(new_work_item "Smoke 2")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 90 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"'
  run=$(open_run_of_feature "$feature")
  wait_for 90 "the run to end" 'run_ended $run'
  expect "outcome" "$(field "$run" outcome)" "Completed"
  check "the stop was forced" test "$(field "$run" stopForcedAt)" != "None"
  gone "session gone" "$run"
  stub_mode report
}

case_3() {
  local item feature run leader
  stub_mode noreport
  item=$(new_work_item "Smoke 3")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 90 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"'
  run=$(open_run_of_feature "$feature")
  sleep 3
  leader=$(field "$run" processId)
  echo "    closing the window: SIGHUP to the supervisor (PID $leader), as a window close does"
  kill -HUP "$leader"
  wait_for 60 "the run to end" 'run_ended $run'
  expect "outcome" "$(field "$run" outcome)" "Failed"
  expect "Feature status" "$(feature_status "$feature")" "Blocked"
  gone "session gone" "$run"
  stub_mode report
}

two_features() { # name -> two Work Items with one Feature each, in the two working copies; sets first and second
  local one two
  one=$(new_work_item "$1a")
  two=$(new_work_item "$1b")
  wait_for 120 "both Work Init plans" 'has_features $one && has_features $two' || return 1
  first=$(features_of "$one")
  second=$(features_of "$two")
}

case_4() {
  local first second a b
  stub_mode noreport
  two_features "Smoke 4" || return 1
  wait_for 90 "two Discovery runs" 'test -n "$(open_run_of_feature $first)" -a -n "$(open_run_of_feature $second)"'
  a=$(open_run_of_feature "$first"); b=$(open_run_of_feature "$second")
  check "two sessions alive" test -n "$(run_processes "$a")" -a -n "$(run_processes "$b")"
  api POST "/api/features/$first/cancel" >/dev/null
  wait_for 60 "the first run to end" 'run_ended $a'
  expect "first outcome" "$(field "$a" outcome)" "Canceled"
  gone "first session gone" "$a"
  check "second session still alive" test -n "$(run_processes "$b")"
  api POST "/api/features/$second/cancel" >/dev/null
  wait_for 60 "the second run to end" 'run_ended $b'
  gone "second session gone" "$b"
  stub_mode report
}

case_5() {
  local first second a b unrelated
  stub_mode noreport
  two_features "Smoke 5" || return 1
  wait_for 90 "two Discovery runs" 'test -n "$(open_run_of_feature $first)" -a -n "$(open_run_of_feature $second)"'
  a=$(open_run_of_feature "$first"); b=$(open_run_of_feature "$second")
  sleep 3
  # An operator's own window lives in its own scope, not in this script's cgroup; stopped again at the end of the case.
  systemd-run --user --scope --quiet --collect --unit=devcraft-smoke-unrelated "$terminal" -- sh -c 'exec sleep 607' >/dev/null 2>&1 &
  sleep 3
  unrelated=$(pgrep -n -x -f 'sleep 607')
  echo "    unrelated terminal window: sleep PID ${unrelated:-not found}"
  echo "    stopping the smoke instance (systemctl --user stop $unit)"
  stop_instance
  gone "first session gone after the stop" "$a"
  gone "second session gone after the stop" "$b"
  check "the unrelated window's process still runs" kill -0 "$unrelated"
  start_instance
  expect "first outcome" "$(field "$a" outcome)" "Released"
  expect "second end reason" "$(field "$b" endReason)" "ServiceStop"
  [ -n "$unrelated" ] && kill "$unrelated" 2>/dev/null
  systemctl --user stop devcraft-smoke-unrelated.scope 2>/dev/null || true
  stub_mode report
}

case_6() {
  local item feature run main
  stub_mode noreport
  item=$(new_work_item "Smoke 6")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 90 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"'
  run=$(open_run_of_feature "$feature")
  sleep 3
  main=$(systemctl --user show -p MainPID --value "$unit")
  echo "    kill -9 of the smoke service (PID $main)"
  kill -9 "$main"
  sleep 2
  check "the session outlived the service" test -n "$(run_processes "$run")"
  systemctl --user reset-failed "$unit" 2>/dev/null || true
  start_instance
  wait_for 30 "the startup reconcile" 'run_ended $run'
  expect "outcome after restart" "$(field "$run" outcome)" "Released"
  expect "end reason" "$(field "$run" endReason)" "Restart"
  wait_for 30 "the reconciled session to be gone" 'no_processes $run'
  gone "session gone" "$run"
  stub_mode report
}

case_7() {
  local item feature run missing_terminal
  item=$(new_work_item "Smoke 7a")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 90 "a Discovery run" 'test -n "$(runs_of_feature $feature)"'
  run=$(runs_of_feature "$feature" | awk '{print $1}')
  expect "terminal used" "$(field "$run" terminalId)" "$terminal"
  missing_terminal=$(api GET /api/terminals | json "next((t['id'] for t in d['terminals'] if not t['available']), '')")
  if [ -z "$missing_terminal" ]; then
    echo "    every catalog terminal is installed; the fallback half is skipped"
    return
  fi
  stop_instance
  start_instance --terminal "$missing_terminal"
  item=$(new_work_item "Smoke 7b")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 90 "a Discovery run" 'test -n "$(runs_of_feature $feature)"'
  check "fallback note on the Feature for '$missing_terminal'" feature_mentions "$feature" "preferred terminal '$missing_terminal'"
  stop_instance
  start_instance --terminal "$terminal"
}

case_8() {
  local assist
  api POST /api/assist/launch "{\"targetType\":\"Situation\",\"agentSystem\":\"$system_name\",\"model\":\"$model\",\"question\":\"smoke\"}" >/dev/null
  sleep 5
  assist=$(pgrep -n -f "stub-agent.sh .*assist-")
  check "AI Assistance stub is running" test -n "$assist"
  stop_instance
  check "AI Assistance stub survived the service stop" kill -0 "$assist"
  start_instance
  [ -n "$assist" ] && kill "$assist" 2>/dev/null
}

case_9() {
  local item feature
  stub_mode block-once
  resolver_mode unblock
  set_agent_active Blocked True || { echo "    no global Blocked agent"; return 1; }
  item=$(new_work_item "Smoke 9")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 180 "step, Blocked run and resumed step" 'test "$(kinds_of_feature $feature)" = "StepAgent Blocked StepAgent" -o "$(runs_of_feature $feature | wc -w)" -ge 4'
  expect "run kinds" "$(kinds_of_feature "$feature" | cut -d' ' -f1-3)" "StepAgent Blocked StepAgent"
  check "the resolver answered with evidence" feature_mentions "$feature" "Evidence: smoke stub"
  check "the attempt was counted" feature_mentions "$feature" "Blocked run started (attempt 1 of 2)"
  reset_case_settings
}

case_10() {
  local item feature
  stub_mode block
  resolver_mode unblock
  set_agent_active Blocked True || { echo "    no global Blocked agent"; return 1; }
  item=$(new_work_item "Smoke 10")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 300 "the escalation entry" 'test "$(escalations $feature)" -ge 1' || true
  sleep 10
  expect "escalation entries" "$(escalations "$feature")" "1"
  expect "Blocked runs" "$(kinds_of_feature "$feature" | tr ' ' '\n' | grep -c Blocked)" "2"
  expect "Feature status" "$(feature_status "$feature")" "Blocked"
  expect "blocked reason" "$(blocked_reason "$feature")" "LimitReached"
  reset_case_settings
}

case_11() {
  local item feature run
  stub_mode noreport
  set_automation agentTimeoutMinutes 1
  item=$(api POST /api/workitems "{\"name\":\"Smoke 11\",\"system\":\"AdHoc\",\"automationLevel\":\"None\",\"projects\":[{\"projectId\":\"$project\",\"writes\":true}],\"confirmProjects\":true}" | json "d['id']")
  api POST "/api/workitems/$item/ready" >/dev/null
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  api POST "/api/features/$feature/run" >/dev/null
  wait_for 60 "an attended Discovery run" 'test -n "$(open_run_of_feature $feature)"' || return 1
  run=$(open_run_of_feature "$feature")
  expect "attended" "$(field "$run" attended)" "True"
  wait_for 150 "the timeout" 'run_ended $run'
  expect "outcome" "$(field "$run" outcome)" "TimedOut"
  expect "Feature status" "$(feature_status "$feature")" "Blocked"
  gone "session gone" "$run"
  set_automation agentTimeoutMinutes 60
  reset_case_settings
}

case_12() {
  local item feature run
  stub_mode wait
  set_automation agentTimeoutMinutes 1
  item=$(new_work_item "Smoke 12")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 60 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"' || return 1
  run=$(open_run_of_feature "$feature")
  wait_for 150 "the timeout" 'run_ended $run'
  expect "end reason" "$(field "$run" endReason)" "Timeout"
  check "no last message saved (no wait signal)" no_last_message "$feature"
  set_automation agentTimeoutMinutes 60
  reset_case_settings
}

case_13() {
  local item feature run
  stub_mode noreport
  item=$(new_work_item "Smoke 13")
  wait_for 90 "the Work Init plan" 'has_features $item' || return 1
  feature=$(features_of "$item")
  wait_for 60 "a Discovery run" 'test -n "$(open_run_of_feature $feature)"' || return 1
  run=$(open_run_of_feature "$feature")
  echo "    Manual: type a line into the stub's window (run $run) within 30 s; it must be accepted at the stub> prompt."
  sleep 30
  check "the run is still open after operator input" run_open "$run"
  expect "Feature status" "$(feature_status "$feature")" "Discovery"
  reset_case_settings
}

# ---- main ------------------------------------------------------------------------------------------------------------

echo "DevCraft terminal smoke, terminal '$terminal', $(date -u +%Y-%m-%dT%H:%M:%SZ)"
setup || { echo "FAIL setup"; stop_instance; exit 1; }
for n in "${cases[@]}"; do
  echo "Case $n: ${case_names[$n]}"
  case_ok=1
  "case_$n" || case_ok=0
  end_case
  if [ "$case_ok" = 1 ]; then echo "PASS case $n"; passed=$((passed + 1)); else echo "FAIL case $n"; failed=$((failed + 1)); fi
done
echo "Manual step: type into a running window and confirm the run's state does not change."
echo "Result: $passed passed, $failed failed (terminal '$terminal')."
if [ "$keep" = 1 ]; then echo "Smoke instance left running: $data"; else stop_instance; fi
[ "$failed" = 0 ]
