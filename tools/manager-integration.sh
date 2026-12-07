#!/usr/bin/env bash
# WI-128 TASK-162 / TEST-162: integration run of the branch's DevCraft service against a disposable local DevCraft
# Manager (tools/manager-test-server.sh). Not used by CI. TASK-167 (secret leak scan) runs on the artefacts at the end.
#
# Usage: tools/manager-integration.sh
#
# What it touches:
#   - A fresh scratch folder ($MI_RUN, default ${TMPDIR}/devcraft-manager-integration) holding the build output, two scratch
#     DevCraft services (own AppConfig.json, data folder, database, API token, profile folder, port and installation key),
#     the captured API responses and logs, and a fresh scratch Manager (MANAGER_TEST_HOME=$MI_RUN/manager). The folder is
#     deleted and recreated at each start, so every run starts from a fresh local Manager.
#   - The login keychain: only the entries "DevCraft" / manager.refresh-token.<scratch installation key>, which the scratch
#     services create; they are deleted at the end and the other "DevCraft" entries are compared before and after.
#   - Never: the live service (port 5517), ~/.DevCraft, its database or its keychain entries, or https://manage.xelseor.com.
#     Every scratch service runs with DEVCRAFT_APPCONFIG and DEVCRAFT_PROFILE_HOME pointing into the scratch folder, and its
#     Manager origin is set to the local Manager before anything else.
#
# No token, authorization code or PKCE verifier value is printed or written: the headless sign-in helper prints only
# SHA-256 digests, which stay in shell memory for the TASK-167 scan.
#
# Settings (environment variables):
#   MI_RUN      scratch folder (default ${TMPDIR:-/tmp}/devcraft-manager-integration).
#   MI_D1_SHIM  1 = load a test-only shim into the scratch Manager that reloads every model after insert, so 201 responses
#               carry database defaults (works around defect D1, see the report). Default 0: the Manager runs unmodified.
#   MANAGER_REPO, MANAGER_PHP  passed to tools/manager-test-server.sh.
#
# Output: one PASS / FAIL / SKIPPED line per check and a table at the end ($MI_RUN/results.tsv). Exit 1 when any check fails.

set -uo pipefail

REPO="$(cd "$(dirname "$0")/.." && pwd)"
MTS="$REPO/tools/manager-test-server.sh"
SCRATCH_TMP="${TMPDIR:-/tmp}"
MI_RUN="${MI_RUN:-${SCRATCH_TMP%/}/devcraft-manager-integration}"
MI_RUN="${MI_RUN%/}"
MI_D1_SHIM="${MI_D1_SHIM:-0}"
export MANAGER_TEST_HOME="$MI_RUN/manager"
unset MANAGER_TEST_PORT DEVCRAFT_DISABLE_LOOP

LIVE_PORT=5517
USER_EMAIL="devcraft-test@example.test"
USER_PASSWORD="devcraft-test-password"
KC_SERVICE="DevCraft"
MDB="$MANAGER_TEST_HOME/database.sqlite"
RESULTS="$MI_RUN/results.tsv"
RUN_LOG="$MI_RUN/run.log"
RESPONSES="$MI_RUN/responses"

SECRET_DIGESTS=""   # sha256 hex digests of token / code values seen during the run, memory only (TASK-167)
SCRATCH_KEYS=""     # scratch installation keys (not secret), for keychain cleanup
SERVICE_PIDS=""
RESPONSE_SEQ=0
MANAGER_ENV_CHANGED=0

case "$MI_RUN" in
    */devcraft-manager-integration*) ;;
    *) echo "MI_RUN must end in a folder named devcraft-manager-integration*: $MI_RUN" >&2; exit 2 ;;
esac

log() { printf '%s %s\n' "$(date '+%H:%M:%S')" "$*" | tee -a "$RUN_LOG"; }

record() { # id status evidence
    printf '%s\t%s\t%s\n' "$1" "$2" "$3" >> "$RESULTS"
    log "$2 $1: $3"
}
pass() { record "$1" PASS "$2"; }
fail() { # a failure while the service reports defect D1's error is marked as blocked by it
    local note=""
    if [ -n "${D1_SERVICE:-}" ] && status_field "$D1_SERVICE" .lastError 2>/dev/null | grep -q 'response this client cannot read'; then
        note=" [service reports D1 error: blocked by D1]"
    fi
    record "$1" FAIL "$2$note"
}
skip() { record "$1" SKIPPED "$2"; }

remember_digest() { [ -n "${1:-}" ] && SECRET_DIGESTS="$SECRET_DIGESTS $1"; }

free_port() {
    python3 -I -c 'import socket; s = socket.socket(); s.bind(("127.0.0.1", 0)); print(s.getsockname()[1])'
}

mdb() { sqlite3 -cmd '.timeout 5000' "$MDB" "$@"; }

tinker() { "$MTS" artisan tinker --execute "$1" 2>/dev/null | tail -n 1; }

manager_url() { printf 'http://127.0.0.1:%s' "$(cat "$MANAGER_TEST_HOME/server.port")"; }

# ---------------------------------------------------------------------------------------------------------------------
# Scratch DevCraft services

svc_dir() { printf '%s/%s' "$MI_RUN" "$1"; }
svc_port() { cat "$(svc_dir "$1")/port"; }

start_service() { # name
    local name="$1" dir port
    dir="$(svc_dir "$name")"
    port="$(free_port)"
    [ "$port" != "$LIVE_PORT" ] || port="$(free_port)"
    mkdir -p "$dir/data" "$dir/home/.DevCraft" "$dir/repos"
    printf '%s\n' "$port" > "$dir/port"
    jq -n --arg data "$dir/data" --argjson port "$port" '{
        DataFolder: $data,
        Api: {Port: $port},
        Automation: {MaxConcurrentAgents: 1, LoopIntervalSeconds: 3600},
        Shell: {Executable: "/usr/bin/false"},
        Terminal: {Default: "none"}
    }' > "$dir/AppConfig.json"
    (
        cd "$dir" || exit 1
        exec env -u DEVCRAFT_DISABLE_LOOP \
            DEVCRAFT_APPCONFIG="$dir/AppConfig.json" \
            DEVCRAFT_PROFILE_HOME="$dir/home" \
            DEVCRAFT_MANAGER_ALLOW_LOOPBACK_HTTP=1 \
            DOTNET_NOLOGO=1 \
            dotnet "$MI_RUN/bin/DevCraft.Service.dll" > "$dir/stdout.log" 2>&1
    ) &
    local pid=$!
    printf '%s\n' "$pid" > "$dir/pid"
    SERVICE_PIDS="$SERVICE_PIDS $pid"
    for _ in $(seq 1 120); do
        if curl -fsS -o /dev/null "http://127.0.0.1:$port/api/health" 2>/dev/null; then
            printf 'Authorization: Bearer %s\n' "$(cat "$dir/data/api-token")" > "$dir/auth-header"
            chmod 600 "$dir/auth-header"
            local key
            key="$(api "$name" GET /api/manager/settings | jq -r .installationKey)"
            printf '%s\n' "$key" > "$dir/installation-key"
            SCRATCH_KEYS="$SCRATCH_KEYS $key"
            log "service $name: pid $pid, port $port, data $dir/data, installation key $key"
            return 0
        fi
        sleep 0.5
    done
    log "service $name did not start; see $dir/stdout.log"
    return 1
}

stop_service() { # name
    local pidfile
    pidfile="$(svc_dir "$1")/pid"
    [ -f "$pidfile" ] || return 0
    kill "$(cat "$pidfile")" 2>/dev/null
    for _ in $(seq 1 40); do kill -0 "$(cat "$pidfile")" 2>/dev/null || break; sleep 0.25; done
    kill -9 "$(cat "$pidfile")" 2>/dev/null
    rm -f "$pidfile"
}

# api name method path [json-body]: prints the body; saves a copy under responses/ for the TASK-167 scan.
api() {
    local name="$1" method="$2" path="$3" body="${4:-}" dir out
    dir="$(svc_dir "$name")"
    RESPONSE_SEQ=$((RESPONSE_SEQ + 1))
    out="$RESPONSES/$(printf '%04d' "$RESPONSE_SEQ")-$name-$method-$(printf '%s' "$path" | tr '/?=&' '____').json"
    if [ -n "$body" ]; then
        curl -sS -H @"$dir/auth-header" -H 'Content-Type: application/json' -X "$method" \
            "http://127.0.0.1:$(svc_port "$name")$path" --data-binary "$body" -o "$out" -w '' 2>>"$RUN_LOG"
    else
        curl -sS -H @"$dir/auth-header" -X "$method" "http://127.0.0.1:$(svc_port "$name")$path" -o "$out" 2>>"$RUN_LOG"
    fi
    cat "$out"
}

api_status() { # name method path [body]: prints the HTTP status only
    local name="$1" method="$2" path="$3" body="${4:-}" dir
    dir="$(svc_dir "$name")"
    curl -sS -o /dev/null -w '%{http_code}' -H @"$dir/auth-header" -H 'Content-Type: application/json' -X "$method" \
        "http://127.0.0.1:$(svc_port "$name")$path" ${body:+--data-binary "$body"} 2>>"$RUN_LOG"
}

status_field() { api "$1" GET /api/manager/status | jq -r "$2"; }

sync_now() { api "$1" POST /api/manager/sync > /dev/null; }

wait_for() { # seconds command...: true once the command succeeds
    local seconds="$1"
    shift
    local end=$((SECONDS + seconds))
    while [ "$SECONDS" -lt "$end" ]; do
        "$@" && return 0
        sleep 1
    done
    "$@"
}

status_is() { [ "$(status_field "$1" .status)" = "$2" ]; }
status_settled() { case "$(status_field "$1" .status)" in Connecting) return 1 ;; *) return 0 ;; esac; }

# Starts Connect on the service and plays the browser: sign in, approve, follow the redirect to the loopback callback.
# The authorize URL goes to the helper on stdin and is never written; the helper prints a digest of the code only.
connect() { # name -> prints "ok" or the refusal / failure text
    local name="$1" response url helper_out
    RESPONSE_SEQ=$((RESPONSE_SEQ + 1))
    response="$(curl -sS -H @"$(svc_dir "$name")/auth-header" -X POST "http://127.0.0.1:$(svc_port "$name")/api/manager/connect")"
    # Saved without the authorize URL (it carries the single-use state and the PKCE challenge).
    printf '%s' "$response" | jq 'if type == "object" and has("authorizeUrl") then .authorizeUrl = "<authorize url, not saved>" else . end' \
        > "$RESPONSES/$(printf '%04d' "$RESPONSE_SEQ")-$name-POST-connect.json" 2>/dev/null
    url="$(printf '%s' "$response" | jq -r '.authorizeUrl // empty' 2>/dev/null)"
    if [ -z "$url" ]; then
        printf 'refused: %s' "$(printf '%s' "$response" | jq -r '.error // .message // .' 2>/dev/null)"
        return 1
    fi
    helper_out="$(printf '%s' "$url" | php "$MI_RUN/browser.php" approve "$(manager_url)" "$USER_EMAIL" "$USER_PASSWORD" 2>>"$RUN_LOG")"
    url=""
    remember_digest "$(printf '%s\n' "$helper_out" | awk '$1 == "code-sha256" {print $2}')"
    if ! printf '%s\n' "$helper_out" | grep -q '^callback 200$'; then
        printf 'browser step failed (%s)' "$(printf '%s\n' "$helper_out" | grep '^callback' || echo 'no callback')"
        return 1
    fi
    wait_for 30 status_settled "$name"
    if status_is "$name" Connected; then
        printf 'ok'
        return 0
    fi
    printf 'status %s: %s' "$(status_field "$name" .status)" "$(status_field "$name" .lastError)"
    return 1
}

# Keychain: only this run's scratch entries are read (as digests) or deleted.
kc_account() { printf 'manager.refresh-token.%s' "$1"; }
kc_has() { security find-generic-password -s "$KC_SERVICE" -a "$(kc_account "$1")" > /dev/null 2>&1; }
kc_digest() { security find-generic-password -s "$KC_SERVICE" -a "$(kc_account "$1")" -w 2>/dev/null | tr -d '\n' | shasum -a 256 | cut -c1-64; }
kc_remember() { kc_has "$1" && remember_digest "$(kc_digest "$1")"; }
# Attributes (account and modification date) of every "DevCraft" item, never secret values.
kc_snapshot() {
    security dump-keychain 2>/dev/null | awk '
        /^keychain: / { if (svc) print acct " " mdat; svc = 0; acct = ""; mdat = "" }
        /"svce"<blob>="DevCraft"/ { svc = 1 }
        /"acct"<blob>=/ { acct = $0 }
        /"mdat"<timedate>=/ { mdat = $0 }
        END { if (svc) print acct " " mdat }' | sed 's/^ *//' | sort
}

live_pid() { lsof -nP -iTCP:"$LIVE_PORT" -sTCP:LISTEN -t 2>/dev/null | head -n 1; }

manager_installation_id() { mdb "select id from installations where installation_key = '$1';"; }

lower() { tr '[:upper:]' '[:lower:]'; }

# ---------------------------------------------------------------------------------------------------------------------
# Cleanup

cleanup() {
    local status=$?
    trap - EXIT INT TERM
    log "cleanup: stopping scratch services and the scratch Manager"
    stop_service a
    stop_service b
    for pid in $SERVICE_PIDS; do kill "$pid" 2>/dev/null; done
    if [ "$MANAGER_ENV_CHANGED" = 1 ] && [ -f "$MANAGER_TEST_HOME/client-id" ]; then
        sed -i '' "s|^DEVCRAFT_DESKTOP_CLIENT_ID=.*|DEVCRAFT_DESKTOP_CLIENT_ID=$(cat "$MANAGER_TEST_HOME/client-id")|" "$MANAGER_TEST_HOME/.env"
    fi
    "$MTS" stop >> "$RUN_LOG" 2>&1

    local leftover=""
    for key in $SCRATCH_KEYS; do
        security delete-generic-password -s "$KC_SERVICE" -a "$(kc_account "$key")" > /dev/null 2>&1
        kc_has "$key" && leftover="$leftover $key"
    done
    if [ -n "${KC_BEFORE+x}" ]; then
        local after
        after="$(kc_snapshot)"
        if [ -z "$leftover" ] && [ "$after" = "$KC_BEFORE" ]; then
            pass A16-keychain "scratch entries deleted for keys:$SCRATCH_KEYS; the other $(printf '%s\n' "$KC_BEFORE" | grep -c . ) \"DevCraft\" keychain items have identical account and modification date before and after"
        else
            fail A16-keychain "leftover scratch entries:${leftover:- none}; other DevCraft items changed: $([ "$after" = "$KC_BEFORE" ] && echo no || echo yes)"
        fi
    fi
    if [ -n "${LIVE_PID_BEFORE:-}" ]; then
        local now
        now="$(live_pid)"
        if [ "$now" = "$LIVE_PID_BEFORE" ] && curl -fsS -o /dev/null "http://127.0.0.1:$LIVE_PORT/api/health"; then
            pass LIVE-5517 "live service pid $now unchanged and healthy; no scratch process used port $LIVE_PORT or ~/.DevCraft"
        elif [ -z "$LIVE_PID_BEFORE" ] && [ -z "$now" ]; then
            pass LIVE-5517 "no live service was listening on $LIVE_PORT before or after"
        else
            fail LIVE-5517 "live pid before ${LIVE_PID_BEFORE:-none}, after ${now:-none}"
        fi
    fi
    local stray
    stray="$(pgrep -f "$MI_RUN/bin/DevCraft.Service.dll" || true)"
    [ -z "$stray" ] || { kill $stray 2>/dev/null; log "killed stray scratch services: $stray"; }

    if [ -f "$RESULTS" ]; then
        printf '\n%-22s %-8s %s\n' CHECK RESULT EVIDENCE
        awk -F '\t' '{ printf "%-22s %-8s %s\n", $1, $2, $3 }' "$RESULTS"
        printf '\nTotals: %s PASS, %s FAIL, %s SKIPPED. Artefacts: %s\n' \
            "$(grep -c $'\tPASS\t' "$RESULTS")" "$(grep -c $'\tFAIL\t' "$RESULTS")" "$(grep -c $'\tSKIPPED\t' "$RESULTS")" "$MI_RUN"
        grep -q $'\tFAIL\t' "$RESULTS" && status=1
    fi
    exit "$status"
}

# ---------------------------------------------------------------------------------------------------------------------
# Headless browser helper (PHP, same approach as manager-test-server.sh probe). Prints digests, never secret values.

write_browser_helper() {
    cat > "$MI_RUN/browser.php" <<'PHP'
<?php

// approve <base> <email> <password>: reads an authorize URL on stdin, signs in, approves, follows the redirect to the
//   loopback callback. Prints "callback <status>" and "code-sha256 <digest>".
// mcp <base> <client-id> <email> <password>: reads {"name":..,"arguments":{..}} on stdin, gets an mcp:write token by PKCE
//   (memory only), calls the MCP tool, prints the JSON-RPC result and "secret-sha256 <digest>" lines for the code and tokens.
[$script, $mode, $base] = $argv;
$jar = tempnam(sys_get_temp_dir(), 'dcmi');
register_shutdown_function(fn () => @unlink($jar));
$redirect = 'http://127.0.0.1:53682/callback';

$http = function (string $method, string $url, $body = null, array $extra = [], string $accept = 'text/html') use ($jar): array {
    $curl = curl_init($url);
    $headers = array_merge(['Accept: '.$accept], $extra);
    curl_setopt_array($curl, [
        CURLOPT_RETURNTRANSFER => true, CURLOPT_HEADER => true, CURLOPT_FOLLOWLOCATION => false,
        CURLOPT_COOKIEJAR => $jar, CURLOPT_COOKIEFILE => $jar, CURLOPT_CUSTOMREQUEST => $method, CURLOPT_TIMEOUT => 60,
    ]);
    if (is_array($body)) {
        curl_setopt($curl, CURLOPT_POSTFIELDS, http_build_query($body));
        $headers[] = 'Content-Type: application/x-www-form-urlencoded';
    } elseif (is_string($body)) {
        curl_setopt($curl, CURLOPT_POSTFIELDS, $body);
    }
    curl_setopt($curl, CURLOPT_HTTPHEADER, $headers);
    $raw = (string) curl_exec($curl);
    $status = curl_getinfo($curl, CURLINFO_RESPONSE_CODE);
    $size = curl_getinfo($curl, CURLINFO_HEADER_SIZE);
    preg_match('/^location:\s*(\S+)/mi', substr($raw, 0, $size), $location);

    return [$status, substr($raw, $size), $location[1] ?? null, substr($raw, 0, $size)];
};
$hidden = fn (string $html, string $name): string => preg_match('/name="'.preg_quote($name, '/').'"\s+value="([^"]*)"/', $html, $m)
    ? html_entity_decode($m[1]) : throw new RuntimeException("No $name field in page.");
$fail = function (string $step, int $status): never {
    fwrite(STDERR, "browser.php failed at $step (HTTP $status).\n");
    exit(1);
};
$login = function (string $email, string $password) use ($http, $hidden, $fail, $base): void {
    [$status, $body] = $http('GET', "$base/login");
    $status === 200 || $fail('GET /login', $status);
    [$status, , $location] = $http('POST', "$base/login", ['_token' => $hidden($body, '_token'), 'email' => $email, 'password' => $password]);
    ($status === 302 && ! str_ends_with((string) $location, '/login')) || $fail('POST /login', $status);
};
// Opens the authorize URL signed in and approves; returns the redirect Location, which holds the code (never printed).
$approve = function (string $authorizeUrl) use ($http, $hidden, $fail, $base, $redirect): string {
    [$status, $body, $location] = $http('GET', $authorizeUrl);
    if ($status === 200) {
        parse_str((string) parse_url($authorizeUrl, PHP_URL_QUERY), $query);
        [$status, , $location] = $http('POST', "$base/oauth/authorize", [
            '_token' => $hidden($body, '_token'), 'state' => $query['state'] ?? '', 'client_id' => $query['client_id'] ?? '',
            'auth_token' => $hidden($body, 'auth_token'),
        ]);
    }
    ($status === 302 && str_starts_with((string) $location, $redirect.'?')) || $fail('authorize/approve', $status);

    return $location;
};

if ($mode === 'approve') {
    [, , , $email, $password] = $argv;
    $authorizeUrl = trim((string) stream_get_contents(STDIN));
    $login($email, $password);
    $location = $approve($authorizeUrl);
    parse_str((string) parse_url($location, PHP_URL_QUERY), $callback);
    isset($callback['code']) || $fail('callback without code', 302);
    [$status] = $http('GET', $location);
    echo "callback $status\n";
    echo 'code-sha256 '.hash('sha256', $callback['code'])."\n";
    exit(0);
}

if ($mode === 'mcp') {
    [, , , $clientId, $email, $password] = $argv;
    $call = json_decode((string) stream_get_contents(STDIN), true);
    $login($email, $password);
    $verifier = rtrim(strtr(base64_encode(random_bytes(48)), '+/', '-_'), '=');
    $challenge = rtrim(strtr(base64_encode(hash('sha256', $verifier, true)), '+/', '-_'), '=');
    $state = bin2hex(random_bytes(16));
    $location = $approve("$base/oauth/authorize?".http_build_query([
        'client_id' => $clientId, 'redirect_uri' => $redirect, 'response_type' => 'code', 'scope' => 'mcp:write',
        'state' => $state, 'code_challenge' => $challenge, 'code_challenge_method' => 'S256',
    ]));
    parse_str((string) parse_url($location, PHP_URL_QUERY), $callback);
    (($callback['state'] ?? null) === $state && isset($callback['code'])) || $fail('mcp callback', 302);
    [$status, $body] = $http('POST', "$base/oauth/token", [
        'grant_type' => 'authorization_code', 'client_id' => $clientId, 'redirect_uri' => $redirect,
        'code' => $callback['code'], 'code_verifier' => $verifier,
    ], [], 'application/json');
    $status === 200 || $fail('mcp token', $status);
    $tokens = json_decode($body, true);
    foreach ([$callback['code'], $verifier, $tokens['access_token'] ?? '', $tokens['refresh_token'] ?? ''] as $secret) {
        if ($secret !== '') {
            echo 'secret-sha256 '.hash('sha256', $secret)."\n";
        }
    }
    $headers = ['Authorization: Bearer '.$tokens['access_token'], 'Content-Type: application/json'];
    $rpc = fn (array $message, array $more = []): array => $http('POST', "$base/mcp", json_encode($message), array_merge($headers, $more), 'application/json, text/event-stream');
    [$status, , , $head] = $rpc(['jsonrpc' => '2.0', 'id' => 1, 'method' => 'initialize', 'params' => [
        'protocolVersion' => '2025-06-18', 'capabilities' => new stdClass, 'clientInfo' => ['name' => 'devcraft-integration', 'version' => '1'],
    ]]);
    $status === 200 || $fail('mcp initialize', $status);
    $more = preg_match('/^mcp-session-id:\s*(\S+)/mi', $head, $m) ? ['Mcp-Session-Id: '.$m[1]] : [];
    $rpc(['jsonrpc' => '2.0', 'method' => 'notifications/initialized'], $more);
    [$status, $body] = $rpc(['jsonrpc' => '2.0', 'id' => 2, 'method' => 'tools/call', 'params' => $call], $more);
    $status === 200 || $fail('mcp tools/call', $status);
    if (preg_match('/^data:\s*(\{.*\})\s*$/m', $body, $sse)) {
        $body = $sse[1];
    }
    echo 'result '.$body."\n";
    exit(0);
}

fwrite(STDERR, "unknown mode\n");
exit(2);
PHP
}

# ---------------------------------------------------------------------------------------------------------------------
# TASK-167: scan every captured artefact for the secret values seen during the run and for credential patterns.

leak_scan() {
    local files
    files="$(find "$MI_RUN/a" "$MI_RUN/b" "$RESPONSES" "$MANAGER_TEST_HOME/server.log" "$MANAGER_TEST_HOME/storage/logs" "$RUN_LOG" \
        -type f \( -name '*.log' -o -name '*.jsonl' -o -name '*.json' -o -name '*.txt' \) \
        ! -name 'AppConfig.json*' ! -name '*.deps.json' ! -name '*.runtimeconfig.json' 2>/dev/null)"
    local digests="$SECRET_DIGESTS"
    for name in a b; do
        [ -f "$MI_RUN/$name/data/api-token" ] && digests="$digests $(tr -d '\n' < "$MI_RUN/$name/data/api-token" | shasum -a 256 | cut -c1-64)"
    done
    # Digests go on stdin, file names as arguments; the scanner prints counts and file:line locations only.
    printf '%s\n' $digests | python3 -I -c '
import hashlib, re, sys
digests = {line.strip() for line in sys.stdin if len(line.strip()) == 64}
patterns = {
    "jwt": re.compile(r"eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}"),
    "passport-encrypted-blob": re.compile(r"def50200[0-9a-f]{64,}"),
    "oauth-param-with-value": re.compile(r"(?<![A-Za-z_])(code|code_verifier|access_token|refresh_token|client_secret)=[^&\s\"<>]{8,}"),
    "oauth-json-field": re.compile(r"\"(access_token|refresh_token|code_verifier|client_secret)\"\s*:\s*\"[^\"]+\""),
    "bearer-value": re.compile(r"Bearer\s+[A-Za-z0-9._~+/=-]{20,}"),
    "credential-url": re.compile(r"[a-z][a-z0-9+.-]*://[^/\s\"@:]+:[^/\s\"@]+@"),
}
split = re.compile(r"[^A-Za-z0-9._~-]+")
hits = []
for path in sys.argv[1:]:
    try:
        text = open(path, encoding="utf-8", errors="replace").read()
    except OSError:
        continue
    for number, line in enumerate(text.splitlines(), 1):
        for token in split.split(line):
            if len(token) >= 16 and hashlib.sha256(token.encode()).hexdigest() in digests:
                hits.append((path, number, "secret value"))
        for name, pattern in patterns.items():
            if pattern.search(line):
                hits.append((path, number, name))
print(f"files={len(sys.argv) - 1} digests={len(digests)} hits={len(hits)}")
for path, number, kind in hits[:50]:
    print(f"  {path}:{number}: {kind}")
' $files
}

# =====================================================================================================================

main() {
    rm -rf "$MI_RUN"
    mkdir -p "$MI_RUN" "$RESPONSES"
    : > "$RESULTS"
    : > "$RUN_LOG"
    trap cleanup EXIT
    trap 'exit 130' INT TERM

    for tool in dotnet php jq sqlite3 python3 curl security lsof shasum; do
        command -v "$tool" > /dev/null || { log "missing tool: $tool"; exit 2; }
    done

    LIVE_PID_BEFORE="$(live_pid)"
    KC_BEFORE="$(kc_snapshot)"
    log "run folder $MI_RUN; live service on $LIVE_PORT: pid ${LIVE_PID_BEFORE:-none} (never touched); D1 shim: $MI_D1_SHIM"

    log "building the branch service into $MI_RUN/bin"
    if ! dotnet build "$REPO/src/DevCraft.Service/DevCraft.Service.csproj" -c Debug -o "$MI_RUN/bin" -nologo -v q > "$MI_RUN/build.log" 2>&1; then
        log "build failed; see $MI_RUN/build.log"
        exit 2
    fi
    write_browser_helper

    mkdir -p "$MANAGER_TEST_HOME"
    if [ "$MI_D1_SHIM" = 1 ]; then
        cat > "$MANAGER_TEST_HOME/shims.php" <<'PHP'
<?php
// Test-only shim for defect D1: reload every model after insert so a 201 body carries the database defaults, like a 200 body.
$app->booted(function () {
    Illuminate\Support\Facades\Event::listen('eloquent.created: *', function (string $event, array $payload): void {
        $payload[0]->refresh();
    });
});
PHP
    fi
    "$MTS" start >> "$RUN_LOG" 2>&1 || { log "scratch Manager did not start"; exit 2; }
    local MPORT CLIENT_ID MURL
    MPORT="$(cat "$MANAGER_TEST_HOME/server.port")"
    CLIENT_ID="$(cat "$MANAGER_TEST_HOME/client-id")"
    MURL="$(manager_url)"
    log "scratch Manager at $MURL"

    start_service a || exit 2
    D1_SERVICE=a
    local KEY_A
    KEY_A="$(cat "$(svc_dir a)/installation-key")"

    # The origin is set to the local Manager before anything else, so nothing can reach the default origin.
    api a PUT /api/manager/settings "$(jq -nc --arg o "$MURL" '{useDefaultOrigin: false, customOrigin: $o, intervalSeconds: 3600, directivesEnabled: false, installationName: "integration-A"}')" > /dev/null
    [ "$(api a GET /api/manager/settings | jq -r .effectiveOrigin)" = "$MURL" ] || { log "could not set the scratch origin"; exit 2; }

    # ---- Seed scratch data through the service API (the Feature row itself has no create endpoint: inserted in the scratch DB)
    local P1 P2 GROUP REPO_ID WI FEATURE
    P1="$(api a POST /api/projects "$(jq -nc '{name: "IT Project One", description: "IT project description", architecture: "IT-architecture-doc", discovery: "IT-discovery-doc", theme: "IT-theme-doc", design: "IT-design-doc", standards: "IT-standards-doc", model: "IT-model-doc", governance: "IT-governance-doc", remoteRepoUrl: "https://example.invalid/it/project-one.git"}')" | jq -r .id)"
    P2="$(api a POST /api/projects "$(jq -nc '{name: "IT Project To Delete", description: "deleted later", architecture: "a", remoteRepoUrl: "https://example.invalid/it/project-two.git"}')" | jq -r .id)"
    GROUP="$(api a POST /api/repo-groups "$(jq -nc --arg p "$(svc_dir a)/repos" '{name: "IT Group", path: $p, forPrs: false, sortOrder: 0}')" | jq -r '.group.id')"
    REPO_ID="$(api a POST /api/repos "$(jq -nc --arg p "$P1" --arg g "$GROUP" '{projectId: $p, repoGroupId: $g, folderName: "it-repo-one"}')" | jq -r .id)"
    WI="$(api a POST /api/workitems "$(jq -nc --arg p "$P1" '{name: "IT Work Item", description: "IT work item description", automationLevel: "None", projects: [{projectId: $p, writes: true}]}')" | jq -r .id)"
    FEATURE="$(uuidgen | lower)"
    local NOW
    NOW="$(date -u '+%Y-%m-%d %H:%M:%S')"
    sqlite3 -cmd '.timeout 5000' "$(svc_dir a)/data/devcraft.db" "insert into Features (Id, Name, Description, StartDate, Status, RepoId, ProjectId, WorkItemId, IsActive, RunRequested, StatusChangedAt)
        values ('$(printf '%s' "$FEATURE" | tr a-z A-Z)', 'IT Feature', 'IT feature description', '$NOW', 'Discovery', '$(printf '%s' "$REPO_ID" | tr a-z A-Z)', '$(printf '%s' "$P1" | tr a-z A-Z)', '$(printf '%s' "$WI" | tr a-z A-Z)', 0, 0, '$NOW');"
    api a PUT "/api/features/$FEATURE/docs/Spec" '{"contents":"IT spec v1"}' > /dev/null
    api a PUT "/api/features/$FEATURE/docs/Research" '{"contents":"IT research unchanged"}' > /dev/null
    api a POST "/api/features/$FEATURE/log" '{"comment":"IT operator comment"}' > /dev/null
    local seeded
    seeded="$(api a GET "/api/features/$FEATURE" | jq -r '"\(.docs | length) docs, \(.logs | length) logs"')"
    log "seeded: projects $P1, $P2; repo group $GROUP; repo $REPO_ID; work item $WI; feature $FEATURE ($seeded)"
    if [ -z "$P1" ] || [ "$P1" = null ] || [ -z "$WI" ] || [ "$WI" = null ] || [ "$seeded" != "2 docs, 1 logs" ]; then
        log "seeding failed"
        exit 2
    fi

    # ---- A1/A13: discovery and PKCE sign-in via Connect against the self-hosted (local) URL
    local discovery result
    discovery="$(curl -s -o /dev/null -w '%{http_code}' "$MURL/api/v1/oauth/desktop-client")"
    result="$(connect a)"
    local CONNECTED_A=0
    if [ "$result" = ok ]; then
        pass A01-connect "discovery HTTP $discovery; Connect returned an authorize URL; approval redirect reached 127.0.0.1:53682; status Connected; Manager installation $(manager_installation_id "$KEY_A") has key $KEY_A"
        CONNECTED_A=1
    else
        fail A01-connect "first Connect on a fresh installation: $result (discovery HTTP $discovery; Manager row created: $([ -n "$(manager_installation_id "$KEY_A")" ] && echo yes || echo no)). See defect D1."
        result="$(connect a)"
        if [ "$result" = ok ]; then
            log "workaround: a second Connect (installation already registered, Manager answers 200) reached Connected; later checks continue"
            CONNECTED_A=1
        else
            log "second Connect also failed: $result"
        fi
    fi
    kc_remember "$KEY_A"
    if [ "$CONNECTED_A" = 1 ] && kc_has "$KEY_A"; then
        pass A13-self-hosted "the local server URL $MURL (custom origin) connected using its discovery document (client_id from discovery, no override); refresh token stored under $(kc_account "$KEY_A")"
    else
        fail A13-self-hosted "not connected via discovery: $result"
    fi
    local IA
    IA="$(manager_installation_id "$KEY_A")"

    # ---- A2: initial snapshot
    snapshot_arrived() {
        [ "$(mdb "select count(*) from feature_logs where installation_id = '$IA';")" -ge 1 ] 2>/dev/null
    }
    wait_for 30 snapshot_arrived
    local docs project_row counts
    project_row="$(mdb "select description, architecture, discovery, theme, design, standards, model, governance, remote_repo_url from projects where installation_id = '$IA' and source_id = '$P1';")"
    counts="$(mdb "select
        (select count(*) from projects where installation_id = '$IA' and deleted_at is null),
        (select count(*) from repo_groups where installation_id = '$IA'),
        (select count(*) from repos where installation_id = '$IA' and folder_name = 'it-repo-one'),
        (select count(*) from work_items where installation_id = '$IA' and source_id = '$WI' and name = 'IT Work Item'),
        (select count(*) from work_item_projects where installation_id = '$IA'),
        (select count(*) from features where installation_id = '$IA' and source_id = '$FEATURE'),
        (select count(*) from feature_docs where installation_id = '$IA'),
        (select count(*) from feature_logs where installation_id = '$IA' and content = 'IT operator comment');" 2>/dev/null)"
    docs="IT project description|IT-architecture-doc|IT-discovery-doc|IT-theme-doc|IT-design-doc|IT-standards-doc|IT-model-doc|IT-governance-doc|https://example.invalid/it/project-one.git"
    if [ "$project_row" = "$docs" ] && [ "$counts" = "2|1|1|1|1|1|2|1" ]; then
        pass A02-snapshot "Manager holds projects=2 (all 8 project documents byte-equal), repo_groups=1, repos=1 (folder it-repo-one), work_items=1, work_item_projects=1, features=1, feature_docs=2, feature_logs=1 (the comment); status $(status_field a .status), held $(status_field a .heldRecordCount)"
    else
        fail A02-snapshot "Manager counts projects|groups|repos|work_items|links|features|docs|logs = '${counts:-none}' (expected 2|1|1|1|1|1|2|1); project docs match: $([ "$project_row" = "$docs" ] && echo yes || echo no); service status $(status_field a .status): $(status_field a .lastError)"
    fi

    # ---- A3: local change and delete arrive (no UI is running at any point of this run)
    local batches_before sessions_before
    batches_before="$(mdb "select count(*) from sync_batches;")"
    sessions_before="$(mdb "select count(*) from sync_sessions;")"
    api a PUT "/api/workitems/$WI" "$(jq -nc '{name: "IT Work Item renamed", description: "IT work item description", automationLevel: "None"}')" > /dev/null
    api a PUT "/api/features/$FEATURE/docs/Spec" '{"contents":"IT spec v2"}' > /dev/null
    local deleted_status
    deleted_status="$(api_status a DELETE "/api/projects/$P2")"
    sync_now a
    change_arrived() {
        [ "$(mdb "select count(*) from work_items where installation_id = '$IA' and name = 'IT Work Item renamed';")" = 1 ] \
            && [ "$(mdb "select count(*) from feature_docs where installation_id = '$IA' and contents = 'IT spec v2';")" = 1 ] \
            && [ "$(mdb "select count(*) from projects where installation_id = '$IA' and source_id = '$P2' and deleted_at is null;")" = 0 ]
    }
    if wait_for 30 change_arrived; then
        pass A03-change-delete "rename of work item and Spec edit arrived; project $P2 deleted locally (HTTP $deleted_status) is gone/soft-deleted in Manager (deleted_at set: $(mdb "select count(*) from projects where source_id = '$P2' and deleted_at is not null;"), tombstones: $(mdb "select count(*) from sync_tombstones where installation_id = '$IA' and source_id = '$P2';"))"
    else
        fail A03-change-delete "after Sync Now: renamed=$(mdb "select count(*) from work_items where installation_id = '$IA' and name = 'IT Work Item renamed';") spec_v2=$(mdb "select count(*) from feature_docs where installation_id = '$IA' and contents = 'IT spec v2';") project_still_live=$(mdb "select count(*) from projects where installation_id = '$IA' and source_id = '$P2' and deleted_at is null;"); status $(status_field a .status): $(status_field a .lastError)"
    fi

    # ---- A4: unchanged documents are not re-sent (Manager's record of every batch it received)
    local sent
    sent="$(mdb "select coalesce(sum(case when entity_type = 'feature_docs' then record_count end), 0) || '|' ||
                        coalesce(sum(case when entity_type = 'projects' then record_count end), 0) || '|' ||
                        coalesce(sum(case when entity_type = 'features' then record_count end), 0) || '|' ||
                        coalesce(sum(case when entity_type = 'feature_logs' then record_count end), 0)
                 from (select * from sync_batches order by rowid limit -1 offset $batches_before);")"
    local batches_mid
    batches_mid="$(mdb "select count(*) from sync_batches;")"
    sync_now a
    sleep 6
    local idle_batches
    idle_batches="$(( $(mdb "select count(*) from sync_batches;") - batches_mid ))"
    if [ "$sent" = "1|1|0|0" ] && [ "$idle_batches" = 0 ]; then
        pass A04-no-resend "batches after the change carried feature_docs=1 (only the edited Spec; Research not re-sent), projects=1 (the delete), features=0, feature_logs=0; an idle Sync Now added $idle_batches batches"
    else
        fail A04-no-resend "records in batches after the change feature_docs|projects|features|feature_logs = '$sent' (expected 1|1|0|0); idle Sync Now added $idle_batches batches (expected 0); sessions before $sessions_before, now $(mdb "select count(*) from sync_sessions;")"
    fi

    # ---- A5: interval change applies without restart
    local pid_a hb0 hb1 hb2
    pid_a="$(cat "$(svc_dir a)/pid")"
    api a PUT /api/manager/settings '{"intervalSeconds":15}' > /dev/null
    sleep 5
    hb0="$(mdb "select last_heartbeat_at from installations where id = '$IA';")"
    heartbeat_after() { [ "$(mdb "select last_heartbeat_at > '$1' from installations where id = '$IA';")" = 1 ]; }
    wait_for 25 heartbeat_after "$hb0"
    hb1="$(mdb "select last_heartbeat_at from installations where id = '$IA';")"
    wait_for 25 heartbeat_after "$hb1"
    hb2="$(mdb "select last_heartbeat_at from installations where id = '$IA';")"
    if [ "$hb1" \> "$hb0" ] && [ "$hb2" \> "$hb1" ] && [ "$(cat "$(svc_dir a)/pid")" = "$pid_a" ] && kill -0 "$pid_a" 2>/dev/null \
        && [ "$(mdb "select sync_interval_seconds from installations where id = '$IA';")" = 15 ]; then
        pass A05-interval "interval 3600 -> 15 via PUT settings; unprompted heartbeats at $hb0, $hb1, $hb2; Manager sync_interval_seconds=15; same service pid $pid_a"
    else
        fail A05-interval "heartbeats $hb0 / $hb1 / $hb2; Manager interval $(mdb "select sync_interval_seconds from installations where id = '$IA';"); pid $pid_a alive: $(kill -0 "$pid_a" 2>/dev/null && echo yes || echo no)"
    fi

    # ---- A10: Manager stopped -> backoff; restarted -> recovery (interval 15 s)
    local e0
    e0="$(status_field a .lastErrorAt)"
    "$MTS" stop >> "$RUN_LOG" 2>&1
    sync_now a
    error_since() { status_is a Error && [ "$(status_field a .lastErrorAt)" != "$1" ]; }
    wait_for 20 error_since "$e0"
    local e1 n1 e2 n2 d1 d2
    e1="$(status_field a .lastErrorAt)"; n1="$(status_field a .nextAttemptAt)"
    sync_now a
    wait_for 20 error_since "$e1"
    e2="$(status_field a .lastErrorAt)"; n2="$(status_field a .nextAttemptAt)"
    seconds_between() { python3 -I -c 'import sys, datetime as d; f = lambda s: d.datetime.strptime(s[:19], "%Y-%m-%dT%H:%M:%S"); print(round((f(sys.argv[2]) - f(sys.argv[1])).total_seconds()))' "$1" "$2" 2>/dev/null; }
    d1="$(seconds_between "$e1" "$n1")"; d2="$(seconds_between "$e2" "$n2")"
    local backoff_error
    backoff_error="$(status_field a .lastError)"
    MANAGER_TEST_PORT="$MPORT" "$MTS" start >> "$RUN_LOG" 2>&1
    sync_now a
    recovered() { status_is a Connected && [ "$(status_field a .lastError)" = null ]; }
    if wait_for 30 recovered && [ -n "$d1" ] && [ -n "$d2" ] && [ "$d1" -ge 15 ] && [ "$d2" -gt "$d1" ]; then
        pass A10-backoff "Manager stopped: status Error \"$backoff_error\", next attempt +${d1}s after failure 1 and +${d2}s after failure 2 (interval 15 s, doubling with jitter); Manager restarted on port $MPORT: status Connected, error cleared"
    else
        fail A10-backoff "waits after failures: ${d1:-?}s, ${d2:-?}s (error \"$backoff_error\"); after restart status $(status_field a .status): $(status_field a .lastError)"
    fi
    api a PUT /api/manager/settings '{"intervalSeconds":3600}' > /dev/null

    # ---- A6/A7: directives (remote opt-in on both sides)
    local MF
    MF="$(mdb "select id from features where installation_id = '$IA' and source_id = '$FEATURE';")"
    api a PUT /api/manager/settings '{"directivesEnabled":true}' > /dev/null
    tinker '$i = App\Models\Installation::where("installation_key", "'"$KEY_A"'")->firstOrFail(); $i->forceFill(["remote_directives_enabled" => true])->save(); echo "ok";' > /dev/null
    sync_now a
    server_directives_on() { [ "$(status_field a .serverDirectivesEnabled)" = true ]; }
    wait_for 20 server_directives_on
    local WEB_D MOVE_D MCP_D mcp_out
    if [ -n "$MF" ]; then
        # The web dashboard queues through DirectiveService with source Web (app/Livewire/Concerns/QueuesDirectives.php).
        WEB_D="$(tinker '$i = App\Models\Installation::where("installation_key", "'"$KEY_A"'")->firstOrFail(); $u = App\Models\User::where("email", "'"$USER_EMAIL"'")->firstOrFail(); $f = App\Models\Feature::findOrFail("'"$MF"'");
            echo app(App\Services\Directives\DirectiveService::class)->queue($i, $u, App\Enums\DirectiveType::AddFeatureComment, App\Enums\DirectiveSource::Web, ["feature" => $f, "instructions" => "IT remote comment from web"])->id;')"
        MOVE_D="$(tinker '$i = App\Models\Installation::where("installation_key", "'"$KEY_A"'")->firstOrFail(); $u = App\Models\User::where("email", "'"$USER_EMAIL"'")->firstOrFail(); $f = App\Models\Feature::findOrFail("'"$MF"'");
            echo app(App\Services\Directives\DirectiveService::class)->queue($i, $u, App\Enums\DirectiveType::MoveFeature, App\Enums\DirectiveSource::Web, ["feature" => $f, "target_status" => "Research"])->id;')"
        mcp_out="$(jq -nc --arg f "$MF" '{name: "add_feature_comment", arguments: {feature_id: $f, comment: "IT remote comment from MCP"}}' \
            | php "$MI_RUN/browser.php" mcp "$MURL" "$CLIENT_ID" "$USER_EMAIL" "$USER_PASSWORD" 2>>"$RUN_LOG")"
        for d in $(printf '%s\n' "$mcp_out" | awk '$1 == "secret-sha256" {print $2}'); do remember_digest "$d"; done
        MCP_D="$(printf '%s\n' "$mcp_out" | sed -n 's/^result //p' | jq -r '.result.structuredContent.directive_id // empty' 2>/dev/null)"
        printf '%s\n' "$mcp_out" | sed -n 's/^result //p' > "$RESPONSES/mcp-tools-call.json"
        log "queued directives: web $WEB_D, move $MOVE_D, MCP ${MCP_D:-none}"
        sync_now a
        directive_status() { mdb "select status from directives where id = '$1';"; }
        directives_done() { [ "$(directive_status "$WEB_D")" = Completed ] && [ "$(directive_status "$MOVE_D")" = Rejected ] && { [ -z "$MCP_D" ] || [ "$(directive_status "$MCP_D")" = Completed ]; }; }
        wait_for 30 directives_done
        sync_now a
        remote_logs_arrived() { [ "$(mdb "select count(*) from feature_logs where installation_id = '$IA' and author_type = 'Manager';")" -ge 2 ]; }
        wait_for 20 remote_logs_arrived
        local local_web local_mcp
        local_web="$(sqlite3 "$(svc_dir a)/data/devcraft.db" "select count(*) from FeatureLogs where Origin = 'Manager' and Content = 'IT remote comment from web';")"
        local_mcp="$(sqlite3 "$(svc_dir a)/data/devcraft.db" "select count(*) from FeatureLogs where Origin = 'Manager' and Content = 'IT remote comment from MCP';")"
        if [ "$(directive_status "$WEB_D")" = Completed ] && [ "$local_web" = 1 ]; then
            pass A06a-directive-web "AddFeatureComment $WEB_D (source Web) -> Completed in Manager; local Feature log entry with Origin=Manager; Manager feature_logs author_type=Manager rows: $(mdb "select count(*) from feature_logs where installation_id = '$IA' and author_type = 'Manager';"); local and server opt-in both on"
        else
            fail A06a-directive-web "directive $WEB_D status $(directive_status "$WEB_D") ($(mdb "select last_error from directives where id = '$WEB_D';")); local entry count $local_web"
        fi
        if [ -n "$MCP_D" ] && [ "$(directive_status "$MCP_D")" = Completed ] && [ "$local_mcp" = 1 ]; then
            pass A06b-directive-mcp "add_feature_comment via HTTP POST /mcp (mcp:write token) queued $MCP_D (source $(mdb "select source from directives where id = '$MCP_D';")) -> Completed; local Feature log entry with Origin=Manager"
        else
            fail A06b-directive-mcp "MCP directive ${MCP_D:-not queued} status $( [ -n "$MCP_D" ] && directive_status "$MCP_D"); local entry count $local_mcp"
        fi
        local move_feature_status
        move_feature_status="$(sqlite3 "$(svc_dir a)/data/devcraft.db" "select Status from Features where lower(Id) = '$FEATURE';")"
        if [ "$(directive_status "$MOVE_D")" = Rejected ] && [ "$move_feature_status" = Discovery ]; then
            pass A07-move-rejected "MoveFeature $MOVE_D to Research -> Rejected: \"$(mdb "select last_error from directives where id = '$MOVE_D';")\"; local Feature still Discovery"
        else
            fail A07-move-rejected "MoveFeature $MOVE_D status $(directive_status "$MOVE_D"); local Feature status $move_feature_status"
        fi
    else
        fail A06a-directive-web "blocked: the Feature never reached Manager (see A02), so no directive can target it"
        fail A06b-directive-mcp "blocked: the Feature never reached Manager (see A02)"
        fail A07-move-rejected "blocked: the Feature never reached Manager (see A02)"
    fi

    # ---- A8: token refresh after forcing expiry (every issued access token is revoked server-side; the JWT itself
    #      cannot be re-dated, so this is how an expired/invalid access token is forced; refresh tokens stay valid)
    local tokens_before r_before r_after
    r_before="$(kc_digest "$KEY_A")"
    remember_digest "$r_before"
    tokens_before="$(mdb "select count(*) from oauth_access_tokens;")"
    mdb "update oauth_access_tokens set revoked = 1;"
    api a PUT "/api/workitems/$WI" "$(jq -nc '{name: "IT Work Item after refresh", description: "IT work item description", automationLevel: "None"}')" > /dev/null
    sync_now a
    refreshed() { [ "$(mdb "select count(*) from work_items where installation_id = '$IA' and name = 'IT Work Item after refresh';")" = 1 ]; }
    wait_for 30 refreshed
    r_after="$(kc_digest "$KEY_A")"
    remember_digest "$r_after"
    if refreshed && status_is a Connected && [ "$(mdb "select count(*) from oauth_access_tokens where revoked = 0;")" -ge 1 ] && [ "$r_before" != "$r_after" ]; then
        pass A08-token-refresh "all $tokens_before access tokens revoked; next cycle got 401, refreshed (new unrevoked access token issued, stored refresh token rotated: digests differ), change arrived, status Connected"
    else
        fail A08-token-refresh "status $(status_field a .status): $(status_field a .lastError); unrevoked tokens $(mdb "select count(*) from oauth_access_tokens where revoked = 0;"); refresh token rotated: $([ "$r_before" != "$r_after" ] && echo yes || echo no)"
    fi

    # ---- A11/A12: a server without the discovery endpoint path, manual client ID; second installation isolated
    sed -i '' 's|^DEVCRAFT_DESKTOP_CLIENT_ID=.*|DEVCRAFT_DESKTOP_CLIENT_ID=|' "$MANAGER_TEST_HOME/.env"
    MANAGER_ENV_CHANGED=1
    "$MTS" stop >> "$RUN_LOG" 2>&1
    MANAGER_TEST_PORT="$MPORT" "$MTS" start >> "$RUN_LOG" 2>&1
    local discovery_off
    discovery_off="$(curl -s -o /dev/null -w '%{http_code}' "$MURL/api/v1/oauth/desktop-client")"
    start_service b || exit 2
    local KEY_B
    KEY_B="$(cat "$(svc_dir b)/installation-key")"
    api b PUT /api/manager/settings "$(jq -nc --arg o "$MURL" '{useDefaultOrigin: false, customOrigin: $o, intervalSeconds: 3600, installationName: "integration-B"}')" > /dev/null
    local PB WIB
    PB="$(api b POST /api/projects "$(jq -nc '{name: "IT B Project", description: "B only", architecture: "B-architecture", remoteRepoUrl: "https://example.invalid/it/b.git"}')" | jq -r .id)"
    WIB="$(api b POST /api/workitems "$(jq -nc --arg p "$PB" '{name: "IT B Work Item", automationLevel: "None", projects: [{projectId: $p, writes: false}]}')" | jq -r .id)"
    local refused connected_b
    refused="$(connect b)"
    api b PUT /api/manager/settings "$(jq -nc --arg c "$CLIENT_ID" '{clientIdOverride: $c}')" > /dev/null
    connected_b="$(connect b)"
    if [ "$connected_b" != ok ]; then
        log "installation B Connect with override: $connected_b; retrying once (defect D1 workaround)"
        connected_b="$(connect b)"
    fi
    kc_remember "$KEY_B"
    if [ "$discovery_off" = 404 ] && printf '%s' "$refused" | grep -q 'does not publish its desktop client' && [ "$connected_b" = ok ]; then
        pass A11-manual-client-id "discovery answered 404 (DEVCRAFT_DESKTOP_CLIENT_ID unset); Connect without override refused: \"${refused#refused: }\"; with clientIdOverride set, Connect used Passport's default routes and reached Connected"
    else
        fail A11-manual-client-id "discovery HTTP $discovery_off; without override: $refused; with override: $connected_b"
    fi
    sed -i '' "s|^DEVCRAFT_DESKTOP_CLIENT_ID=.*|DEVCRAFT_DESKTOP_CLIENT_ID=$CLIENT_ID|" "$MANAGER_TEST_HOME/.env"
    MANAGER_ENV_CHANGED=0
    "$MTS" stop >> "$RUN_LOG" 2>&1
    MANAGER_TEST_PORT="$MPORT" "$MTS" start >> "$RUN_LOG" 2>&1

    local IB a_counts_before a_counts_after
    IB="$(manager_installation_id "$KEY_B")"
    a_counts_before="$(mdb "select (select count(*) from projects where installation_id = '$IA') || '/' || (select count(*) from work_items where installation_id = '$IA') || '/' || (select count(*) from features where installation_id = '$IA');")"
    sync_now b
    b_arrived() { [ "$(mdb "select count(*) from work_items where installation_id = '$IB' and name = 'IT B Work Item';")" = 1 ]; }
    wait_for 30 b_arrived
    a_counts_after="$(mdb "select (select count(*) from projects where installation_id = '$IA') || '/' || (select count(*) from work_items where installation_id = '$IA') || '/' || (select count(*) from features where installation_id = '$IA');")"
    local b_in_a a_has_entry_after_b_disconnect b_entry_after both_entries disconnect_b
    b_in_a="$(mdb "select count(*) from work_items where installation_id = '$IA' and name like 'IT B%';")"
    both_entries="$(kc_has "$KEY_A" && kc_has "$KEY_B" && [ "$(kc_digest "$KEY_A")" != "$(kc_digest "$KEY_B")" ] && echo yes || echo no)"
    disconnect_b="$(api b DELETE /api/manager/connection | jq -c '{ok, managerNotified}')"
    b_entry_after="$(kc_has "$KEY_B" && echo present || echo deleted)"
    a_has_entry_after_b_disconnect="$(kc_has "$KEY_A" && echo present || echo missing)"
    sync_now a
    wait_for 20 status_is a Connected
    if [ -n "$IB" ] && [ "$IB" != "$IA" ] && b_arrived && [ "$b_in_a" = 0 ] && [ "$a_counts_before" = "$a_counts_after" ] \
        && [ "$both_entries" = yes ] && [ "$b_entry_after" = deleted ] && [ "$a_has_entry_after_b_disconnect" = present ] && status_is a Connected; then
        pass A12-isolation "B (own port, data folder, key $KEY_B) is Manager installation $IB != $IA; B's work item only under B; A's projects/work items/features unchanged ($a_counts_after); two distinct keychain entries; B Disconnect $disconnect_b deleted only B's entry; A still Connected"
    else
        fail A12-isolation "IB=$IB IA=$IA b_arrived=$(b_arrived && echo yes || echo no) b_in_a=$b_in_a A counts $a_counts_before -> $a_counts_after; distinct entries=$both_entries; after B disconnect: B entry $b_entry_after, A entry $a_has_entry_after_b_disconnect; A status $(status_field a .status)"
    fi
    stop_service b

    # ---- A9: revoke the grant in Manager -> ReconnectRequired
    kc_remember "$KEY_A"
    mdb "update oauth_access_tokens set revoked = 1; update oauth_refresh_tokens set revoked = 1;"
    sync_now a
    if wait_for 30 status_is a ReconnectRequired; then
        pass A09-revoked "access and refresh tokens revoked in Manager; status ReconnectRequired: \"$(status_field a .lastError)\"; nextAttemptAt $(status_field a .nextAttemptAt)"
    else
        fail A09-revoked "status $(status_field a .status): $(status_field a .lastError)"
    fi

    skip A15-default-origin "no test seam: ManagerSyncDefaults.DefaultOrigin is a const used directly, and contacting https://manage.xelseor.com is out of bounds for this run; pending post-deployment check"

    # ---- TASK-167
    stop_service a
    local scan
    scan="$(leak_scan)"
    printf '%s\n' "$scan" >> "$RUN_LOG"
    local hits
    hits="$(printf '%s\n' "$scan" | sed -n 's/.*hits=\([0-9]*\).*/\1/p' | head -n 1)"
    if [ "${hits:-x}" = 0 ]; then
        pass T167-leak-scan "$(printf '%s\n' "$scan" | head -n 1): no secret value (codes, MCP verifier and tokens, refresh tokens, API tokens) and no credential URL, JWT, Passport blob, Bearer value or OAuth field in service logs, API responses, Manager logs or the run log"
    else
        fail T167-leak-scan "$(printf '%s\n' "$scan" | tr '\n' ' ')"
    fi
}

main "$@"
