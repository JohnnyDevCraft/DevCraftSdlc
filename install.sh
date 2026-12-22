#!/usr/bin/env sh
set -eu

REPOSITORY="${DEVCRAFT_REPOSITORY:-JohnnyDevCraft/DevCraftSdlc}"
INSTALL_DIR="${DEVCRAFT_HOME:-$HOME/.DevCraft}"
TMP_DIR="${TMPDIR:-/tmp}/devcraft-install-$$"
# Set when the files were installed but the service does not run; main reports it after the PATH step.
SERVICE_FAILURE=""

info() {
    printf '%s\n' "$1"
}

fail() {
    printf 'DevCraft install failed: %s\n' "$1" >&2
    exit 1
}

has_command() {
    command -v "$1" >/dev/null 2>&1
}

detect_rid() {
    os="$(uname -s)"
    arch="$(uname -m)"

    case "$os" in
        Darwin) platform="osx" ;;
        Linux) platform="linux" ;;
        *) fail "unsupported operating system: $os" ;;
    esac

    case "$arch" in
        arm64|aarch64) cpu="arm64" ;;
        x86_64|amd64) cpu="x64" ;;
        *) fail "unsupported CPU architecture: $arch" ;;
    esac

    printf '%s-%s' "$platform" "$cpu"
}

download() {
    url="$1"
    output="$2"

    if has_command curl; then
        curl -fsSL "$url" -o "$output"
        return
    fi

    if has_command wget; then
        wget -q "$url" -O "$output"
        return
    fi

    fail "curl or wget is required"
}

normalize_version_tag() {
    version="$1"

    case "$version" in
        v*) printf '%s' "$version" ;;
        *) printf 'v%s' "$version" ;;
    esac
}

version_core() {
    tag="$(normalize_version_tag "$1")"
    tag="${tag#v}"
    printf '%s' "${tag%%-*}"
}

version_prerelease() {
    tag="$(normalize_version_tag "$1")"
    tag="${tag#v}"

    case "$tag" in
        *-*) printf '%s' "${tag#*-}" ;;
        *) printf '' ;;
    esac
}

prerelease_rank() {
    prerelease="$1"
    label="${prerelease%%.*}"

    case "$label" in
        '') printf '9' ;;
        alpha) printf '1' ;;
        beta) printf '2' ;;
        rc) printf '3' ;;
        *) printf '0' ;;
    esac
}

prerelease_number() {
    prerelease="$1"

    case "$prerelease" in
        *.*) number="${prerelease#*.}" ;;
        *) number="0" ;;
    esac

    case "$number" in
        ''|*[!0-9]*) printf '0' ;;
        *) printf '%s' "$number" ;;
    esac
}

version_greater() {
    left="$(normalize_version_tag "$1")"
    right="$(normalize_version_tag "$2")"
    left_core="$(version_core "$left")"
    right_core="$(version_core "$right")"

    left_major="${left_core%%.*}"
    left_rest="${left_core#*.}"
    left_minor="${left_rest%%.*}"
    left_patch="${left_rest#*.}"

    right_major="${right_core%%.*}"
    right_rest="${right_core#*.}"
    right_minor="${right_rest%%.*}"
    right_patch="${right_rest#*.}"

    for part in major minor patch; do
        eval "left_value=\$left_$part"
        eval "right_value=\$right_$part"

        if [ "$left_value" -gt "$right_value" ]; then
            return 0
        fi

        if [ "$left_value" -lt "$right_value" ]; then
            return 1
        fi
    done

    left_pre="$(version_prerelease "$left")"
    right_pre="$(version_prerelease "$right")"
    left_rank="$(prerelease_rank "$left_pre")"
    right_rank="$(prerelease_rank "$right_pre")"

    if [ "$left_rank" -gt "$right_rank" ]; then
        return 0
    fi

    if [ "$left_rank" -lt "$right_rank" ]; then
        return 1
    fi

    left_number="$(prerelease_number "$left_pre")"
    right_number="$(prerelease_number "$right_pre")"

    [ "$left_number" -gt "$right_number" ]
}

# Prints the newest release tag in the metadata. With an asset name, only releases that carry that asset count, so a
# release published without its archives (its build failed) is skipped in favor of the newest one that has them.
select_release_tag_from_metadata() {
    metadata="$1"
    required_asset="${2:-}"
    selected=""
    rm -f "$TMP_DIR/selected-release-tag"

    sed -n 's/.*"tag_name": "\(v[0-9][^"]*\)".*/\1/p' "$metadata" | while IFS= read -r tag; do
        if [ -n "$required_asset" ] && ! grep -F "/releases/download/$tag/$required_asset\"" "$metadata" > /dev/null; then
            continue
        fi

        case "$tag" in
            v[0-9]*.[0-9]*.[0-9]*)
                if [ -z "$selected" ] || version_greater "$tag" "$selected"; then
                    selected="$tag"
                fi
                printf '%s\n' "$selected" > "$TMP_DIR/selected-release-tag"
                ;;
        esac
    done

    [ -f "$TMP_DIR/selected-release-tag" ] || return 1
    cat "$TMP_DIR/selected-release-tag"
}

# Resolves the release to install: DEVCRAFT_VERSION when set, otherwise the newest release that has the asset in $1.
resolve_release_tag() {
    if [ -n "${DEVCRAFT_VERSION:-}" ]; then
        normalize_version_tag "$DEVCRAFT_VERSION"
        return
    fi

    api_url="https://api.github.com/repos/$REPOSITORY/releases?per_page=100"
    metadata="$TMP_DIR/releases.json"
    download "$api_url" "$metadata"

    # GitHub's release list can omit a release for a while (for example after its tag is re-pushed); the latest
    # release endpoint does not, so its tag is a candidate too. It is 404 when every release is a prerelease.
    latest="$TMP_DIR/release-latest.json"
    if download "https://api.github.com/repos/$REPOSITORY/releases/latest" "$latest" 2>/dev/null; then
        cat "$latest" >> "$metadata"
    fi

    select_release_tag_from_metadata "$metadata" "${1:-}"
}

asset_url_for_release() {
    rid="$1"
    release_tag="$2"

    api_url="https://api.github.com/repos/$REPOSITORY/releases/tags/$release_tag"
    metadata="$TMP_DIR/release-$release_tag.json"
    download "$api_url" "$metadata"

    asset="DevCraft-$rid.tar.gz"
    sed -n 's/.*"browser_download_url": "\(.*'"$asset"'\)".*/\1/p' "$metadata" | head -n 1
}

copy_profile() {
    source_profile="$1"
    mkdir -p "$INSTALL_DIR"

    if [ -d "$source_profile" ]; then
        (
            cd "$source_profile"
            find . -type d | while IFS= read -r directory; do
                mkdir -p "$INSTALL_DIR/$directory"
            done
            find . -type f ! -name 'soul.md' | while IFS= read -r file; do
                target="$INSTALL_DIR/$file"
                # Seeded user data: copy only when missing so reinstalls never reset it.
                case "$file" in
                    ./configure.json | ./features/projects.json)
                        if [ -f "$target" ]; then
                            continue
                        fi
                        ;;
                esac

                mkdir -p "$(dirname "$target")"
                cp "$file" "$target"
            done
        )
    fi

    mkdir -p \
        "$INSTALL_DIR/architectures" \
        "$INSTALL_DIR/feature-storage" \
        "$INSTALL_DIR/features" \
        "$INSTALL_DIR/project-types" \
        "$INSTALL_DIR/skills" \
        "$INSTALL_DIR/standards" \
        "$INSTALL_DIR/templates"
}

sign_macos_binary_if_needed() {
    binary="$1"

    [ "$(uname -s)" = "Darwin" ] || return 0
    has_command codesign || return 0

    codesign --force --sign - "$binary" >/dev/null 2>&1 || fail "failed to ad-hoc sign installed macOS binary"
    codesign --verify --deep --strict --verbose=4 "$binary" >/dev/null 2>&1 || fail "installed macOS binary signature verification failed"
}

validate_binary_for_platform() {
    binary="$1"

    has_command file || return 0

    case "$(uname -s)" in
        Darwin)
            file "$binary" | grep 'Mach-O' >/dev/null 2>&1 || fail "package binary is not a macOS Mach-O executable"
            ;;
        Linux)
            file "$binary" | grep 'ELF' >/dev/null 2>&1 || fail "package binary is not a Linux ELF executable"
            ;;
    esac
}

install_binary() {
    source_binary="$1"
    target_binary="$2"
    target_directory="$(dirname "$target_binary")"
    temp_binary="$target_directory/.devcraft-install-$(basename "$target_binary").$$"

    rm -f "$temp_binary"
    cp "$source_binary" "$temp_binary"
    chmod +x "$temp_binary"
    validate_binary_for_platform "$temp_binary"
    sign_macos_binary_if_needed "$temp_binary"
    mv -f "$temp_binary" "$target_binary"
}

# The package CLI runs before install_binary has signed it. A signed release binary keeps its signature.
sign_package_cli_if_needed() {
    [ "$(uname -s)" = "Darwin" ] || return 0
    has_command codesign || return 0

    if ! codesign --verify "$1" >/dev/null 2>&1; then
        codesign --force --sign - "$1" >/dev/null 2>&1 || fail "failed to ad-hoc sign the package CLI"
    fi
}

# Runs a DevCraft CLI and leaves its output in CLI_OUTPUT and its exit code in CLI_CODE. DEVCRAFT_APPCONFIG is unset, so
# the CLI uses the settings the registered service will use.
run_cli() {
    CLI_CODE=0
    CLI_OUTPUT="$(unset DEVCRAFT_APPCONFIG; "$@" 2>&1)" || CLI_CODE=$?
}

skips_service() {
    [ "${DEVCRAFT_NO_SERVICE:-0}" = "1" ]
}

# Stops the service and every leftover service process of this install folder before a file is changed. The CLI of the
# package does it, because the installed one may be missing, broken or too old to know about leftovers. Sets PREPARED to 0
# when the package is older than this step; then the installed CLI is asked, as before.
prepare_upgrade() {
    package_cli="$1/devcraft"
    PREPARED=0

    # Without devcraft-service this is a Version 1 package, whose CLI would open its interactive menu.
    if [ -f "$1/devcraft-service" ]; then
        validate_binary_for_platform "$package_cli"
        [ -x "$package_cli" ] || chmod +x "$package_cli" || true
        sign_package_cli_if_needed "$package_cli"

        info "Stopping the DevCraft service..."
        run_cli "$package_cli" service prepare-upgrade --install-dir "$INSTALL_DIR"
        case "$CLI_CODE" in
            0)
                info "$CLI_OUTPUT"
                PREPARED=1
                return
                ;;
            2) ;;
            126 | 127)
                info "$CLI_OUTPUT"
                fail "the new DevCraft CLI could not run from $1, so nothing was changed. Set TMPDIR to a folder that allows programs to run, and try again."
                ;;
            *)
                info "$CLI_OUTPUT"
                fail "the DevCraft service could not be stopped, so no file was changed. The service may be stopped now; to start it again, run: devcraft service start"
                ;;
        esac
    fi

    # Only a Version 2 install (one that has devcraft-service) is asked, for the same reason as above.
    if [ -x "$INSTALL_DIR/devcraft-service" ] && [ -x "$INSTALL_DIR/devcraft" ]; then
        run_cli "$INSTALL_DIR/devcraft" service stop
    fi
}

# Registers and starts the service, then waits until the new version answers.
start_service() {
    run_cli "$INSTALL_DIR/devcraft" service install
    info "$CLI_OUTPUT"
    if [ "$CLI_CODE" -ne 0 ]; then
        SERVICE_FAILURE="the files are installed, but the DevCraft service could not be started. After fixing the cause, run: devcraft service install"
        return
    fi

    run_cli "$INSTALL_DIR/devcraft" service verify --install-dir "$INSTALL_DIR"
    if [ "$CLI_CODE" -ne 0 ]; then
        info "$CLI_OUTPUT"
        SERVICE_FAILURE="the files are installed, but the new DevCraft service does not answer"
        return
    fi

    info "DevCraft service installed and running."
}

start_older_service() {
    run_cli "$INSTALL_DIR/devcraft" service install
    [ -z "$CLI_OUTPUT" ] || info "$CLI_OUTPUT"
    if [ "$CLI_CODE" -eq 0 ]; then
        info "DevCraft service installed and running."
    else
        info "The DevCraft service could not be started. Run: devcraft service install"
    fi
}

install_from_directory() {
    package_dir="$1"

    binary="$package_dir/devcraft"
    [ -f "$binary" ] || fail "package binary not found"

    prepare_upgrade "$package_dir"

    copy_profile "$package_dir/profile"
    install_binary "$binary" "$INSTALL_DIR/devcraft"

    # Version 2 service. AppConfig.json and soul.md in the install folder are never overwritten; the service adds new
    # settings to AppConfig.json with their defaults when it starts. The service is registered as a per-user service
    # and started (set DEVCRAFT_NO_SERVICE=1 to skip). The desktop app is installed separately and needs it running.
    [ -f "$package_dir/devcraft-service" ] || return 0
    install_binary "$package_dir/devcraft-service" "$INSTALL_DIR/devcraft-service"

    if [ "$PREPARED" = "1" ]; then
        if skips_service; then
            info "The DevCraft service is stopped (DEVCRAFT_NO_SERVICE=1). To start it, run: devcraft service start (or devcraft service install the first time)."
        else
            start_service
        fi
    elif ! skips_service; then
        start_older_service
    fi
}

install_from_release() {
    rid="$(detect_rid)"
    mkdir -p "$TMP_DIR"
    release_tag="$(resolve_release_tag "DevCraft-$rid.tar.gz")" || fail "no published DevCraft release has DevCraft-$rid.tar.gz"
    asset_url="$(asset_url_for_release "$rid" "$release_tag")"

    [ -n "$asset_url" ] || fail "no release asset found for $rid in $release_tag"

    archive="$TMP_DIR/DevCraft-$rid.tar.gz"
    package_dir="$TMP_DIR/package"
    mkdir -p "$package_dir"

    info "Downloading DevCraft $release_tag for $rid..."
    download "$asset_url" "$archive"
    tar -xzf "$archive" -C "$package_dir"
    install_from_directory "$package_dir"
}

profile_file() {
    shell_name="$(basename "${SHELL:-}")"

    if [ "$shell_name" = "zsh" ]; then
        printf '%s/.zshrc' "$HOME"
        return
    fi

    if [ "$shell_name" = "bash" ]; then
        if [ -f "$HOME/.bash_profile" ]; then
            printf '%s/.bash_profile' "$HOME"
        else
            printf '%s/.bashrc' "$HOME"
        fi
        return
    fi

    if [ -n "${ZSH_VERSION:-}" ]; then
        printf '%s/.zshrc' "$HOME"
        return
    fi

    if [ -n "${BASH_VERSION:-}" ]; then
        if [ -f "$HOME/.bash_profile" ]; then
            printf '%s/.bash_profile' "$HOME"
        else
            printf '%s/.bashrc' "$HOME"
        fi
        return
    fi

    if [ -f "$HOME/.zshrc" ]; then
        printf '%s/.zshrc' "$HOME"
        return
    fi

    printf '%s/.profile' "$HOME"
}

ensure_path() {
    shell_profile="$(profile_file)"
    path_line="export PATH=\"\$HOME/.DevCraft:\$PATH\""

    touch "$shell_profile"

    if ! grep -F '$HOME/.DevCraft' "$shell_profile" >/dev/null 2>&1; then
        {
            printf '\n'
            printf '# DevCraft CLI\n'
            printf '%s\n' "$path_line"
        } >> "$shell_profile"
    fi

    info "DevCraft installed in $INSTALL_DIR"
    info "Run this to refresh your shell:"
    info ". \"$shell_profile\""
}

main() {
    mkdir -p "$TMP_DIR"
    script_dir="$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"

    if [ -f "$script_dir/devcraft" ] && [ -d "$script_dir/profile" ]; then
        install_from_directory "$script_dir"
    else
        install_from_release
    fi

    ensure_path

    [ -z "$SERVICE_FAILURE" ] || fail "$SERVICE_FAILURE"
}

if [ "${DEVCRAFT_INSTALLER_TEST_MODE:-0}" != "1" ]; then
    main "$@"
fi
