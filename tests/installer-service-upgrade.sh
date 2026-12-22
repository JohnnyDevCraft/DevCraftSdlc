#!/usr/bin/env sh
# How install.sh stops, installs and checks the service (WI-160 TEST-070 to TEST-079). The CLIs are stubs that write
# down their calls; no real service, service manager or home folder is touched.
set -eu

ROOT_DIR="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT HUP INT TERM

FAILED=0
CASE=""
REAL_PATH="$PATH"

not_ok() {
    printf 'not ok - %s: %s\n' "$CASE" "$1" >&2
    [ ! -f "$OUTPUT" ] || sed 's/^/    /' "$OUTPUT" >&2
    FAILED=1
}

assert_code() {
    if [ "$1" = "zero" ]; then
        [ "$CODE" -eq 0 ] || not_ok "exit code $CODE instead of 0"
    else
        [ "$CODE" -ne 0 ] || not_ok "exit code 0 instead of a failure"
    fi
}

assert_output() {
    grep -F -- "$1" "$OUTPUT" >/dev/null || not_ok "the output does not contain '$1'"
}

refute_output() {
    if grep -i -F -- "$1" "$OUTPUT" >/dev/null; then
        not_ok "the output contains '$1'"
    fi
}

# The calls, one per line: which CLI, then its arguments.
assert_calls() {
    printf '%s' "$1" > "$SANDBOX/expected"
    cmp -s "$SANDBOX/expected" "$CALLS" || not_ok "calls were: $(tr '\n' ';' < "$CALLS")"
}

checksum() {
    (cd "$INSTALL" && find . -type f -exec cksum {} + | sort)
}

# A stub CLI in $1, named $2 in the call log. Its exit codes are in the files prepare, install, verify and stop in $SANDBOX.
stub_cli() {
    cat > "$1" <<STUB
#!/usr/bin/env sh
printf '%s\n' "$2 \$*" >> "$CALLS"
[ -z "\${DEVCRAFT_APPCONFIG:-}" ] || printf '%s\n' "$2 saw DEVCRAFT_APPCONFIG" >> "$CALLS"
code() { cat "$SANDBOX/\$1" 2>/dev/null || printf 0; }
case "\${2:-}" in
    prepare-upgrade)
        [ ! -f "$INSTALL/README.md" ] || cp "$INSTALL/README.md" "$SANDBOX/profile-seen"
        [ "\$(code prepare)" != 2 ] || echo "Usage: devcraft service install|uninstall"
        [ "\$(code prepare)" = 2 ] || echo "prepare says PID 62409"
        exit "\$(code prepare)" ;;
    install) echo "install says log /data/logs"; exit "\$(code install)" ;;
    verify) echo "verify says log /data/logs"; exit "\$(code verify)" ;;
    stop) exit "\$(code stop)" ;;
esac
STUB
    chmod +x "$1"
}

setup() {
    CASE="$1"
    SANDBOX="$WORK_DIR/$(printf '%s' "$1" | tr -c 'A-Za-z0-9\n' '-')"
    PACKAGE="$SANDBOX/package"
    INSTALL="$SANDBOX/install dir"
    CALLS="$SANDBOX/calls"
    OUTPUT="$SANDBOX/output"
    mkdir -p "$PACKAGE/profile" "$INSTALL" "$SANDBOX/home" "$SANDBOX/bin"
    : > "$CALLS"
    echo "new profile" > "$PACKAGE/profile/README.md"
    echo "old profile" > "$INSTALL/README.md"
    stub_cli "$PACKAGE/devcraft" package
    echo "new service" > "$PACKAGE/devcraft-service"
    stub_cli "$INSTALL/devcraft" installed
    echo "old service" > "$INSTALL/devcraft-service"
    chmod +x "$INSTALL/devcraft-service"
}

# Runs a function of install.sh in its own shell. The first argument is what DEVCRAFT_NO_SERVICE holds.
run() {
    no_service="$1"
    shift
    # Not "( ... ) || CODE=$?": that would turn off "set -e" inside, which the real installer runs with.
    set +e
    (
        set -e
        PATH="$SANDBOX/bin:$REAL_PATH"
        HOME="$SANDBOX/home"
        SHELL=/bin/zsh
        DEVCRAFT_HOME="$INSTALL"
        DEVCRAFT_APPCONFIG="$SANDBOX/elsewhere.json"
        DEVCRAFT_INSTALLER_TEST_MODE=1
        export PATH HOME SHELL DEVCRAFT_HOME DEVCRAFT_APPCONFIG DEVCRAFT_INSTALLER_TEST_MODE
        unset DEVCRAFT_NO_SERVICE
        [ -z "$no_service" ] || export DEVCRAFT_NO_SERVICE="$no_service"
        . "$ROOT_DIR/install.sh"
        TMP_DIR="$SANDBOX/tmp"
        validate_binary_for_platform() { :; }
        [ -n "${KEEP_SIGNING:-}" ] || sign_macos_binary_if_needed() { :; }
        [ -n "${KEEP_SIGNING:-}" ] || sign_package_cli_if_needed() { :; }
        install_from_release() { install_from_directory "$PACKAGE"; }
        "$@"
    ) > "$OUTPUT" 2>&1
    CODE=$?
    set -e
}

PREPARE="package service prepare-upgrade --install-dir"

setup "prepare uses the package CLI when the installed one is missing"
rm "$INSTALL/devcraft"
run "" install_from_directory "$PACKAGE"
assert_code zero
[ "$(head -n 1 "$CALLS")" = "$PREPARE $INSTALL" ] || not_ok "first call: $(head -n 1 "$CALLS")"

setup "prepare uses the package CLI when the installed one is broken"
printf 'broken' > "$INSTALL/devcraft"
run "" install_from_directory "$PACKAGE"
assert_code zero
[ "$(head -n 1 "$CALLS")" = "$PREPARE $INSTALL" ] || not_ok "first call: $(head -n 1 "$CALLS")"

setup "a package CLI that lost its executable bit is still used"
chmod -x "$PACKAGE/devcraft"
run "" install_from_directory "$PACKAGE"
assert_code zero

setup "failed prepare changes nothing"
echo 1 > "$SANDBOX/prepare"
before="$(checksum)"
run "" install_from_directory "$PACKAGE"
assert_code failure
assert_output "62409"
assert_output "service start"
[ "$before" = "$(checksum)" ] || not_ok "the install folder changed"

setup "prepare runs before the profile copy"
run "" install_from_directory "$PACKAGE"
grep "old profile" "$SANDBOX/profile-seen" >/dev/null || not_ok "the profile was copied first"
grep "new profile" "$INSTALL/README.md" >/dev/null || not_ok "the profile was not copied"

setup "successful upgrade prepares, installs and verifies in that order"
run "" install_from_directory "$PACKAGE"
assert_code zero
# The installed CLI is the package's by then.
assert_calls "$PREPARE $INSTALL
package service install
package service verify --install-dir $INSTALL
"
assert_output "Stopping the DevCraft service..."
assert_output "installed and running"

for step in install verify; do
    setup "failed service $step"
    echo 1 > "$SANDBOX/$step"
    run "" main
    assert_code failure
    assert_output "$step says log /data/logs"
    refute_output "installed and running"
    grep -F '.DevCraft' "$SANDBOX/home/.zshrc" >/dev/null || not_ok "PATH was not set"
    tail -n 1 "$OUTPUT" | grep "DevCraft install failed" >/dev/null || not_ok "the failure is not the last message"
done

setup "successful main ends well"
run "" main
assert_code zero

setup "no service prepares only"
run 1 install_from_directory "$PACKAGE"
assert_code zero
assert_calls "$PREPARE $INSTALL
"
assert_output "service start"
refute_output "installed and running"

setup "no service set to 0 does not skip"
run 0 install_from_directory "$PACKAGE"
assert_code zero
grep "service verify" "$CALLS" >/dev/null || not_ok "verify was skipped"

setup "older package uses the old stop"
echo 2 > "$SANDBOX/prepare"
run "" install_from_directory "$PACKAGE"
assert_code zero
assert_calls "$PREPARE $INSTALL
installed service stop
package service install
"
assert_output "DevCraft service installed and running."
for word in Usage leftover sweep check; do
    refute_output "$word"
done

setup "older package keeps its result when the service does not start"
echo 2 > "$SANDBOX/prepare"
echo 1 > "$SANDBOX/install"
run "" install_from_directory "$PACKAGE"
assert_code zero
assert_output "could not be started"

setup "Version 1 package never gets a service call"
rm "$PACKAGE/devcraft-service"
run "" install_from_directory "$PACKAGE"
assert_code zero
assert_calls "installed service stop
"

for code in 126 127; do
    setup "package CLI that cannot run ($code) changes nothing"
    echo "$code" > "$SANDBOX/prepare"
    before="$(checksum)"
    run "" install_from_directory "$PACKAGE"
    assert_code failure
    assert_output "TMPDIR"
    [ "$before" = "$(checksum)" ] || not_ok "the install folder changed"
done

# codesign --verify answers with the code in $SANDBOX/signature until the binary is signed.
stub_macos() {
    printf '#!/usr/bin/env sh\necho Darwin\n' > "$SANDBOX/bin/uname"
    cat > "$SANDBOX/bin/codesign" <<STUB
#!/usr/bin/env sh
case "\$*" in
    *"--sign"*) echo signed >> "$SANDBOX/signings"; echo 0 > "$SANDBOX/signature" ;;
    *) exit "\$(cat "$SANDBOX/signature")" ;;
esac
STUB
    chmod +x "$SANDBOX/bin/uname" "$SANDBOX/bin/codesign"
    : > "$SANDBOX/signings"
}

for signature in 0 1; do
    setup "package CLI is signed only when verification fails ($signature)"
    stub_macos
    echo "$signature" > "$SANDBOX/signature"
    KEEP_SIGNING=1
    run 1 prepare_upgrade "$PACKAGE"
    KEEP_SIGNING=""
    assert_code zero
    [ "$(wc -l < "$SANDBOX/signings" | tr -d ' ')" = "$signature" ] || not_ok "signed $(wc -l < "$SANDBOX/signings") times"
done

[ "$FAILED" -eq 0 ] || exit 1
printf 'ok - installer service upgrade\n'
