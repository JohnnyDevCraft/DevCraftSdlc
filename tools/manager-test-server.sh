#!/usr/bin/env bash
# Disposable local DevCraft Manager for WI-128 integration testing. Not used by CI.
#
# Runs the Manager from a devcraftmanager checkout against a scratch folder that holds its own .env,
# SQLite database, storage path (fresh passport:keys) and bootstrap caches. The checkout's real .env,
# database, storage keys and bootstrap/cache are never read or written: small PHP wrappers in the scratch
# folder boot the checkout's bootstrap/app.php and point its environment, storage and cache paths at the
# scratch folder, and every PHP process starts from an empty environment (env -i).
#
# Usage: tools/manager-test-server.sh <command>
#   start    Set up the scratch Manager if needed, then serve it in the background on a free port.
#   stop     Stop the server started by "start".
#   status   Show whether the server runs, its URL and the desktop client id.
#   env      Print shell exports for tests: eval "$(tools/manager-test-server.sh env)".
#   probe    Run one real PKCE authorization-code sign-in and refresh, and print token lengths and character
#            sets (never token values). Optional argument: the scope string (default "sync").
#            The server must be running.
#   artisan  Run an artisan command against the scratch Manager: tools/manager-test-server.sh artisan route:list
#   reset    Stop the server and delete the scratch folder.
#
# Settings (environment variables):
#   MANAGER_REPO       devcraftmanager checkout (default: $HOME/Source/repos/devcraftmanager). It must contain
#                      GET /api/v1/oauth/desktop-client (WI-128 Phase 1) for discovery to answer.
#   MANAGER_TEST_HOME  scratch folder (default: ${TMPDIR:-/tmp}/devcraft-manager-test).
#   MANAGER_TEST_PORT  port to serve on (default: a free port chosen at each start).
#   MANAGER_PHP        PHP binary (default: php on PATH).
#
# HTTPS: the server is plain HTTP on 127.0.0.1. Production Manager is HTTPS-only, and the DevCraft client
# accepts discovery URLs only over HTTPS (R4). Integration tests against this server must enable an explicit
# test seam that also allows http://127.0.0.1 / http://localhost origins; the seam must never be on by default.

set -euo pipefail

MANAGER_REPO="${MANAGER_REPO:-$HOME/Source/repos/devcraftmanager}"
SCRATCH_TMP="${TMPDIR:-/tmp}"
MANAGER_TEST_HOME="${MANAGER_TEST_HOME:-${SCRATCH_TMP%/}/devcraft-manager-test}"
MANAGER_TEST_HOME="${MANAGER_TEST_HOME%/}"
MANAGER_PHP="${MANAGER_PHP:-$(command -v php || true)}"

CLIENT_NAME="DevCraft Desktop (test)"
REDIRECT_URI="http://127.0.0.1:53682/callback"
TEST_USER_EMAIL="devcraft-test@example.test"
TEST_USER_PASSWORD="devcraft-test-password"

PID_FILE="$MANAGER_TEST_HOME/server.pid"
PORT_FILE="$MANAGER_TEST_HOME/server.port"
CLIENT_FILE="$MANAGER_TEST_HOME/client-id"
LOG_FILE="$MANAGER_TEST_HOME/server.log"

die() {
    printf 'manager-test-server: %s\n' "$1" >&2
    exit 1
}

# Run PHP with an empty environment so no shell variable (DB_*, APP_*, ...) overrides the scratch .env.
scratch_php() {
    env -i PATH="$PATH" HOME="$HOME" TMPDIR="${TMPDIR:-/tmp}" "$MANAGER_PHP" "$@"
}

scratch_artisan() {
    scratch_php "$MANAGER_TEST_HOME/artisan.php" "$@" --no-interaction
}

free_port() {
    "$MANAGER_PHP" -r '$s = stream_socket_server("tcp://127.0.0.1:0"); $n = stream_socket_get_name($s, false); echo substr($n, strrpos($n, ":") + 1);'
}

is_running() {
    [ -f "$PID_FILE" ] && kill -0 "$(cat "$PID_FILE")" 2>/dev/null
}

server_url() {
    printf 'http://127.0.0.1:%s' "$(cat "$PORT_FILE")"
}

set_env_value() {
    key="$1"
    value="$2"
    file="$MANAGER_TEST_HOME/.env"
    if grep -q "^$key=" "$file"; then
        sed -i '' "s|^$key=.*|$key=$value|" "$file"
    else
        printf '%s=%s\n' "$key" "$value" >> "$file"
    fi
}

write_wrappers() {
    printf '%s\n' "$MANAGER_REPO" > "$MANAGER_TEST_HOME/repo-path"

    cat > "$MANAGER_TEST_HOME/bootstrap.php" <<'PHP'
<?php

// Boots the devcraftmanager checkout with this scratch folder's .env, storage and caches.
$home = __DIR__;
$repo = trim((string) file_get_contents($home.'/repo-path'));

foreach ([
    'APP_CONFIG_CACHE' => 'config.php',
    'APP_ROUTES_CACHE' => 'routes-v7.php',
    'APP_SERVICES_CACHE' => 'services.php',
    'APP_PACKAGES_CACHE' => 'packages.php',
    'APP_EVENTS_CACHE' => 'events.php',
] as $key => $file) {
    $path = $home.'/cache/'.$file;
    putenv($key.'='.$path);
    $_ENV[$key] = $_SERVER[$key] = $path;
}

require $repo.'/vendor/autoload.php';

/** @var Illuminate\Foundation\Application $app */
$app = require $repo.'/bootstrap/app.php';
$app->useEnvironmentPath($home);
$app->loadEnvironmentFrom('.env');
$app->useStoragePath($home.'/storage');

// Optional test shims (tools/manager-integration.sh writes this file only when asked to); absent by default.
if (is_file($home.'/shims.php')) {
    require $home.'/shims.php';
}

return $app;
PHP

    cat > "$MANAGER_TEST_HOME/artisan.php" <<'PHP'
<?php

define('LARAVEL_START', microtime(true));

$app = require __DIR__.'/bootstrap.php';

exit($app->handleCommand(new Symfony\Component\Console\Input\ArgvInput));
PHP

    cat > "$MANAGER_TEST_HOME/router.php" <<'PHP'
<?php

// Router for the PHP built-in server: static files from the checkout's public folder, everything else to Laravel.
define('LARAVEL_START', microtime(true));

$public = trim((string) file_get_contents(__DIR__.'/repo-path')).'/public';
$uri = urldecode((string) parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH));

if ($uri !== '/' && is_file($public.$uri)) {
    return false;
}

$app = require __DIR__.'/bootstrap.php';
$app->handleRequest(Illuminate\Http\Request::capture());
PHP
}

write_env() {
    port="$1"
    cat > "$MANAGER_TEST_HOME/.env" <<EOF
APP_NAME="DevCraft Manager Test"
APP_ENV=local
APP_KEY=
APP_DEBUG=false
APP_URL=http://127.0.0.1:$port
LOG_CHANNEL=single
LOG_LEVEL=warning
DB_CONNECTION=sqlite
DB_DATABASE=$MANAGER_TEST_HOME/database.sqlite
DB_URL=
SESSION_DRIVER=file
SESSION_SECURE_COOKIE=false
CACHE_STORE=file
QUEUE_CONNECTION=sync
MAIL_MAILER=log
BROADCAST_CONNECTION=log
FILESYSTEM_DISK=local
RESEND_API_KEY=
PASSPORT_PRIVATE_KEY=
PASSPORT_PUBLIC_KEY=
DEVCRAFT_DESKTOP_CLIENT_ID=
DEVCRAFT_SYNC_CAPABILITIES=
EOF
}

setup() {
    [ -n "$MANAGER_PHP" ] || die "php not found on PATH (set MANAGER_PHP)."
    [ -f "$MANAGER_REPO/bootstrap/app.php" ] || die "no Laravel app at $MANAGER_REPO (set MANAGER_REPO)."
    [ -f "$MANAGER_REPO/vendor/autoload.php" ] || die "run composer install in $MANAGER_REPO first."

    if [ -f "$CLIENT_FILE" ]; then
        write_wrappers
        return
    fi

    echo "Setting up a scratch Manager in $MANAGER_TEST_HOME"
    mkdir -p "$MANAGER_TEST_HOME/cache" \
        "$MANAGER_TEST_HOME/storage/app/public" \
        "$MANAGER_TEST_HOME/storage/framework/cache/data" \
        "$MANAGER_TEST_HOME/storage/framework/sessions" \
        "$MANAGER_TEST_HOME/storage/framework/views" \
        "$MANAGER_TEST_HOME/storage/logs"
    : > "$MANAGER_TEST_HOME/database.sqlite"
    write_wrappers
    write_env "${MANAGER_TEST_PORT:-8000}"

    scratch_artisan key:generate --force > /dev/null
    scratch_artisan migrate --force > /dev/null
    scratch_artisan passport:keys --force > /dev/null
    scratch_artisan passport:client --public --name="$CLIENT_NAME" --redirect_uri="$REDIRECT_URI" > /dev/null

    client_id="$(scratch_artisan tinker --execute \
        'echo Laravel\Passport\Client::query()->where("name", "'"$CLIENT_NAME"'")->latest()->value("id");' | tail -n 1)"
    [ -n "$client_id" ] || die "could not read the public client id."
    set_env_value DEVCRAFT_DESKTOP_CLIENT_ID "$client_id"

    scratch_artisan tinker --execute '
        $user = new App\Models\User();
        $user->forceFill([
            "name" => "DevCraft Test",
            "email" => "'"$TEST_USER_EMAIL"'",
            "password" => Illuminate\Support\Facades\Hash::make("'"$TEST_USER_PASSWORD"'"),
            "email_verified_at" => now(),
        ])->save();' > /dev/null

    printf '%s\n' "$client_id" > "$CLIENT_FILE"
}

start() {
    if is_running; then
        echo "Already running at $(server_url)"
        return
    fi

    setup
    port="${MANAGER_TEST_PORT:-$(free_port)}"
    printf '%s\n' "$port" > "$PORT_FILE"
    set_env_value APP_URL "http://127.0.0.1:$port"
    rm -f "$MANAGER_TEST_HOME/cache/config.php"

    env -i PATH="$PATH" HOME="$HOME" TMPDIR="${TMPDIR:-/tmp}" PHP_CLI_SERVER_WORKERS=4 \
        nohup "$MANAGER_PHP" -S "127.0.0.1:$port" -t "$MANAGER_REPO/public" "$MANAGER_TEST_HOME/router.php" \
        >> "$LOG_FILE" 2>&1 &
    printf '%s\n' "$!" > "$PID_FILE"

    for _ in $(seq 1 50); do
        if curl -fsS -o /dev/null "http://127.0.0.1:$port/up" 2>/dev/null; then
            status
            return
        fi
        sleep 0.2
    done

    stop
    die "server did not answer on port $port; see $LOG_FILE"
}

stop() {
    if is_running; then
        pid="$(cat "$PID_FILE")"
        pkill -P "$pid" 2>/dev/null || true
        kill "$pid" 2>/dev/null || true
        echo "Stopped (pid $pid)"
    else
        echo "Not running"
    fi
    rm -f "$PID_FILE"
}

status() {
    if is_running; then
        url="$(server_url)"
        echo "Running at $url (pid $(cat "$PID_FILE"))"
        echo "Desktop client id: $(cat "$CLIENT_FILE")"
        echo "Test user: $TEST_USER_EMAIL / $TEST_USER_PASSWORD"
        echo "Discovery: $(curl -s -o /dev/null -w '%{http_code}' "$url/api/v1/oauth/desktop-client") GET $url/api/v1/oauth/desktop-client"
    else
        echo "Not running"
    fi
}

print_env() {
    is_running || die "not running; run: $0 start"
    printf 'export DEVCRAFT_MANAGER_TEST_URL=%s\n' "$(server_url)"
    printf 'export DEVCRAFT_MANAGER_TEST_CLIENT_ID=%s\n' "$(cat "$CLIENT_FILE")"
    printf 'export DEVCRAFT_MANAGER_TEST_USER=%s\n' "$TEST_USER_EMAIL"
    printf 'export DEVCRAFT_MANAGER_TEST_PASSWORD=%s\n' "$TEST_USER_PASSWORD"
}

probe() {
    is_running || die "not running; run: $0 start"
    cat > "$MANAGER_TEST_HOME/probe.php" <<'PHP'
<?php

// One real PKCE authorization-code sign-in. Prints token lengths and character sets, never token values.
[$script, $base, $clientId, $email, $password, $redirect, $scope] = $argv;
$jar = tempnam(sys_get_temp_dir(), 'dcm-probe');

$http = function (string $method, string $url, ?array $form = null, bool $json = false) use ($jar): array {
    $curl = curl_init($url);
    $headers = ['Accept: '.($json ? 'application/json' : 'text/html')];
    curl_setopt_array($curl, [
        CURLOPT_RETURNTRANSFER => true, CURLOPT_HEADER => true, CURLOPT_FOLLOWLOCATION => false,
        CURLOPT_COOKIEJAR => $jar, CURLOPT_COOKIEFILE => $jar, CURLOPT_CUSTOMREQUEST => $method,
    ]);
    if ($form !== null) {
        curl_setopt($curl, CURLOPT_POSTFIELDS, http_build_query($form));
        $headers[] = 'Content-Type: application/x-www-form-urlencoded';
    }
    curl_setopt($curl, CURLOPT_HTTPHEADER, $headers);
    $raw = (string) curl_exec($curl);
    $status = curl_getinfo($curl, CURLINFO_RESPONSE_CODE);
    $size = curl_getinfo($curl, CURLINFO_HEADER_SIZE);
    preg_match('/^location:\s*(\S+)/mi', substr($raw, 0, $size), $location);

    return [$status, substr($raw, $size), $location[1] ?? null];
};
$hidden = fn (string $html, string $name): string => preg_match('/name="'.preg_quote($name, '/').'"\s+value="([^"]*)"/', $html, $m)
    ? html_entity_decode($m[1]) : throw new RuntimeException("No $name field in page.");
$fail = function (string $step, int $status): never {
    fwrite(STDERR, "Probe failed at $step (HTTP $status).\n");
    exit(1);
};
$describe = function (string $token): string {
    $classes = [];
    foreach (['A-Z' => '/[A-Z]/', 'a-z' => '/[a-z]/', '0-9' => '/[0-9]/'] as $label => $pattern) {
        if (preg_match($pattern, $token)) {
            $classes[] = $label;
        }
    }
    $other = array_unique(str_split(preg_replace('/[A-Za-z0-9]/', '', $token)));
    sort($other);
    $urlSafe = preg_match('/^[A-Za-z0-9._~-]+$/', $token) === 1 ? 'yes' : 'no';

    $hexOnly = ctype_xdigit($token) && strtolower($token) === $token ? 'yes' : 'no';

    return sprintf('length %d; classes %s; other characters [%s]; lowercase hex only: %s; fits A-Za-z0-9._~-: %s; fits 1..1280: %s',
        strlen($token), implode(' ', $classes), implode('', $other), $hexOnly, $urlSafe, strlen($token) <= 1280 ? 'yes' : 'no');
};

[$status, $body] = $http('GET', "$base/api/v1/oauth/desktop-client", null, true);
echo "Discovery: HTTP $status".($status === 200 ? ' client_id matches: '.(json_decode($body, true)['client_id'] === $clientId ? 'yes' : 'no') : '')."\n";

[$status, $body] = $http('GET', "$base/login");
$status === 200 || $fail('GET /login', $status);
[$status, , $location] = $http('POST', "$base/login", ['_token' => $hidden($body, '_token'), 'email' => $email, 'password' => $password]);
($status === 302 && ! str_ends_with((string) $location, '/login')) || $fail('POST /login', $status);

$verifier = rtrim(strtr(base64_encode(random_bytes(48)), '+/', '-_'), '=');
$challenge = rtrim(strtr(base64_encode(hash('sha256', $verifier, true)), '+/', '-_'), '=');
$state = bin2hex(random_bytes(16));
[$status, $body, $location] = $http('GET', "$base/oauth/authorize?".http_build_query([
    'client_id' => $clientId, 'redirect_uri' => $redirect, 'response_type' => 'code', 'scope' => $scope,
    'state' => $state, 'code_challenge' => $challenge, 'code_challenge_method' => 'S256',
]));
if ($status === 200) {
    [$status, , $location] = $http('POST', "$base/oauth/authorize", [
        '_token' => $hidden($body, '_token'), 'state' => $state, 'client_id' => $clientId, 'auth_token' => $hidden($body, 'auth_token'),
    ]);
} elseif ($status === 302 && str_starts_with((string) $location, $redirect.'?')) {
    // Passport skips the prompt when this user already approved this client for these scopes.
    echo "Authorization prompt skipped (already approved)\n";
} else {
    $fail('GET /oauth/authorize', $status);
}
($status === 302 && str_starts_with((string) $location, $redirect.'?')) || $fail('POST /oauth/authorize', $status);
parse_str((string) parse_url($location, PHP_URL_QUERY), $callback);
(($callback['state'] ?? null) === $state && isset($callback['code'])) || $fail('callback state/code', $status);
echo "Authorization code received at the redirect (state matched); scope: $scope\n";

[$status, $body] = $http('POST', "$base/oauth/token", [
    'grant_type' => 'authorization_code', 'client_id' => $clientId, 'redirect_uri' => $redirect,
    'code' => $callback['code'], 'code_verifier' => $verifier,
], true);
$status === 200 || $fail('POST /oauth/token (authorization_code)', $status);
$tokens = json_decode($body, true);
echo 'Access token:  '.$describe($tokens['access_token'])."\n";
echo 'Refresh token: '.$describe($tokens['refresh_token'])."\n";
echo 'expires_in: '.$tokens['expires_in'].'; token_type: '.$tokens['token_type']."\n";

[$status, $body] = $http('POST', "$base/oauth/token", [
    'grant_type' => 'refresh_token', 'client_id' => $clientId, 'refresh_token' => $tokens['refresh_token'], 'scope' => $scope,
], true);
$status === 200 || $fail('POST /oauth/token (refresh_token)', $status);
$refreshed = json_decode($body, true);
echo 'Refreshed access token:  '.$describe($refreshed['access_token'])."\n";
echo 'Refreshed refresh token: '.$describe($refreshed['refresh_token'])."\n";
@unlink($jar);
PHP
    scratch_php "$MANAGER_TEST_HOME/probe.php" "$(server_url)" "$(cat "$CLIENT_FILE")" \
        "$TEST_USER_EMAIL" "$TEST_USER_PASSWORD" "$REDIRECT_URI" "${1:-sync}"
}

reset_all() {
    # Same guard as tools/manager-integration.sh: only a folder named devcraft-manager-test* is ever deleted, so a
    # mistaken MANAGER_TEST_HOME such as ~/.DevCraft is refused (review N10).
    case "$MANAGER_TEST_HOME" in
        */devcraft-manager-test*) ;;
        *) die "MANAGER_TEST_HOME must end in a folder named devcraft-manager-test*; refusing to delete $MANAGER_TEST_HOME" ;;
    esac
    stop
    rm -rf "$MANAGER_TEST_HOME"
    echo "Deleted $MANAGER_TEST_HOME"
}

command="${1:-}"
[ $# -gt 0 ] && shift
case "$command" in
    start) start ;;
    stop) stop ;;
    status) status ;;
    env) print_env ;;
    probe) probe "$@" ;;
    artisan) setup; scratch_artisan "$@" ;;
    reset) reset_all ;;
    *) sed -n '2,/^$/p' "$0" | sed 's/^# \{0,1\}//'; [ -z "$command" ] || exit 2 ;;
esac
