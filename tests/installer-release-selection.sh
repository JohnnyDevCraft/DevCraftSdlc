#!/usr/bin/env sh
set -eu

ROOT_DIR="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
TMP_DIR="${TMPDIR:-/tmp}/devcraft-installer-test-$$"
export TMP_DIR
export DEVCRAFT_INSTALLER_TEST_MODE=1

. "$ROOT_DIR/install.sh"

mkdir -p "$TMP_DIR"
metadata="$TMP_DIR/releases.json"

cat > "$metadata" <<'JSON'
[
  { "tag_name": "v1.0.0-alpha.12", "draft": false },
  { "tag_name": "v1.0.0-alpha.9", "draft": false },
  { "tag_name": "v1.0.0-beta.1", "draft": false },
  { "tag_name": "v1.0.0-beta.2", "draft": false },
  { "tag_name": "v1.0.0-beta.5", "draft": false },
  { "tag_name": "v1.0.0-beta.6", "draft": false },
  { "tag_name": "v1.0.0-beta.7", "draft": false },
  { "tag_name": "v1.0.0-beta.8", "draft": false },
  { "tag_name": "v1.0.0-beta.17", "draft": false },
  { "tag_name": "v0.9.0", "draft": false }
]
JSON

assert_equal() {
    expected="$1"
    actual="$2"
    description="$3"

    if [ "$expected" != "$actual" ]; then
        printf 'FAIL: %s\nexpected: %s\nactual:   %s\n' "$description" "$expected" "$actual" >&2
        exit 1
    fi
}

assert_true() {
    description="$1"
    shift

    if ! "$@"; then
        printf 'FAIL: %s\n' "$description" >&2
        exit 1
    fi
}

assert_equal "v1.0.0-beta.17" "$(select_release_tag_from_metadata "$metadata")" "selects newest beta over alpha releases"
assert_true "beta sorts after alpha 12" version_greater "v1.0.0-beta.1" "v1.0.0-alpha.12"
assert_true "beta 2 sorts after beta 1" version_greater "v1.0.0-beta.2" "v1.0.0-beta.1"
assert_true "beta 5 sorts after beta 2" version_greater "v1.0.0-beta.5" "v1.0.0-beta.2"
assert_true "beta 7 sorts after beta 6" version_greater "v1.0.0-beta.7" "v1.0.0-beta.6"
assert_true "beta 8 sorts after beta 7" version_greater "v1.0.0-beta.8" "v1.0.0-beta.7"
assert_true "beta 17 sorts after beta 16" version_greater "v1.0.0-beta.17" "v1.0.0-beta.16"
assert_true "alpha 12 sorts after alpha 9" version_greater "v1.0.0-alpha.12" "v1.0.0-alpha.9"
# TEST-126 (WI-143 R13.1): a release candidate sorts above every beta and below the release.
assert_true "rc 1 sorts after beta 20" version_greater "v2.0.0-rc.1" "v2.0.0-beta.20"
assert_true "rc 2 sorts after rc 1" version_greater "v2.0.0-rc.2" "v2.0.0-rc.1"
assert_true "the release sorts after rc 1" version_greater "v2.0.0" "v2.0.0-rc.1"
rc_metadata="$TMP_DIR/releases-rc.json"
cat > "$rc_metadata" <<'JSON'
[
  { "tag_name": "v2.0.0-beta.20", "draft": false },
  { "tag_name": "v2.0.0-rc.1", "draft": false },
  { "tag_name": "v2.0.0-beta.19", "draft": false }
]
JSON
assert_equal "v2.0.0-rc.1" "$(select_release_tag_from_metadata "$rc_metadata")" "selects rc 1 over beta 20"

# The release list can omit the newest release; the latest-release endpoint fills the gap.
download() {
    case "$1" in
        */releases/latest) printf '{\n  "tag_name": "v2.0.0-beta.6",\n  "draft": false\n}\n' > "$2" ;;
        *) printf '[\n  { "tag_name": "v2.0.0-beta.5", "draft": false },\n  { "tag_name": "v2.0.0-beta.4", "draft": false }\n]\n' > "$2" ;;
    esac
}
assert_equal "v2.0.0-beta.6" "$(resolve_release_tag)" "uses the latest-release tag when the list omits it"

download() {
    case "$1" in
        */releases/latest) return 22 ;;
        *) printf '[\n  { "tag_name": "v2.0.0-beta.5", "draft": false }\n]\n' > "$2" ;;
    esac
}
assert_equal "v2.0.0-beta.5" "$(resolve_release_tag)" "falls back to the list when there is no latest release"

# A published release can have no assets (its build failed after the release was created). Only releases that carry
# this platform's archive are candidates, so the installer falls back to the newest one that does.
cat > "$TMP_DIR/releases-assets.json" <<'JSON'
[
  {
    "tag_name": "v2.0.0-beta.18",
    "draft": false,
    "assets": []
  },
  {
    "tag_name": "v2.0.0-beta.17",
    "draft": false,
    "assets": [
      {
        "name": "DevCraft-linux-x64.tar.gz",
        "browser_download_url": "https://github.com/o/r/releases/download/v2.0.0-beta.17/DevCraft-linux-x64.tar.gz"
      }
    ]
  },
  {
    "tag_name": "v2.0.0-beta.16",
    "draft": false,
    "assets": [
      {
        "name": "DevCraft-linux-x64.tar.gz",
        "browser_download_url": "https://github.com/o/r/releases/download/v2.0.0-beta.16/DevCraft-linux-x64.tar.gz"
      },
      {
        "name": "DevCraft-osx-arm64.tar.gz",
        "browser_download_url": "https://github.com/o/r/releases/download/v2.0.0-beta.16/DevCraft-osx-arm64.tar.gz"
      }
    ]
  }
]
JSON
assert_equal "v2.0.0-beta.17" "$(select_release_tag_from_metadata "$TMP_DIR/releases-assets.json" "DevCraft-linux-x64.tar.gz")" "skips a release without this platform's archive"
assert_equal "v2.0.0-beta.16" "$(select_release_tag_from_metadata "$TMP_DIR/releases-assets.json" "DevCraft-osx-arm64.tar.gz")" "picks the newest release that has this platform's archive"
if ( select_release_tag_from_metadata "$TMP_DIR/releases-assets.json" "DevCraft-win-arm64.tar.gz" ) > /dev/null; then
    printf 'FAIL: no release with the archive should select nothing\n' >&2
    exit 1
fi

download() {
    case "$1" in
        */releases/latest) printf '{\n  "tag_name": "v2.0.0-beta.18",\n  "draft": false,\n  "assets": []\n}\n' > "$2" ;;
        *) cat "$TMP_DIR/releases-assets.json" > "$2" ;;
    esac
}
assert_equal "v2.0.0-beta.17" "$(resolve_release_tag "DevCraft-linux-x64.tar.gz")" "an empty latest release does not win"

DEVCRAFT_VERSION="1.0.0-alpha.12"
export DEVCRAFT_VERSION
assert_equal "v1.0.0-alpha.12" "$(resolve_release_tag)" "honors explicit version override"

install_root="$TMP_DIR/install-root"
package_dir="$TMP_DIR/package"
mkdir -p "$install_root" "$package_dir/profile"
cp "/bin/ls" "$install_root/devcraft"
chmod +x "$install_root/devcraft"
cp "/bin/cat" "$package_dir/devcraft"
chmod +x "$package_dir/devcraft"
cat > "$install_root/configure.json" <<'JSON'
{
  "SituationEnabled": true,
  "SituationScale": "sprint",
  "SituationStorage": "database",
  "SituationConnection": "mongodb://localhost:27017/ExistingDevCraft"
}
JSON
cat > "$package_dir/profile/configure.json" <<'JSON'
{
  "SituationEnabled": false,
  "SituationScale": "weeks",
  "SituationStorage": "file",
  "SituationConnection": null
}
JSON
old_inode="$(ls -i "$install_root/devcraft" | awk '{print $1}')"

DEVCRAFT_HOME="$install_root"
INSTALL_DIR="$install_root"
export DEVCRAFT_HOME
install_from_directory "$package_dir"

new_inode="$(ls -i "$install_root/devcraft" | awk '{print $1}')"
file "$install_root/devcraft" | grep -E 'Mach-O|ELF' >/dev/null 2>&1 || {
    printf 'FAIL: installs platform executable binary\n' >&2
    exit 1
}

if [ "$old_inode" = "$new_inode" ]; then
    printf 'FAIL: install should replace devcraft with a new inode\n' >&2
    exit 1
fi

grep '"SituationEnabled": true' "$install_root/configure.json" >/dev/null 2>&1 || {
    printf 'FAIL: install should preserve existing situational awareness enablement\n' >&2
    exit 1
}
grep '"SituationScale": "sprint"' "$install_root/configure.json" >/dev/null 2>&1 || {
    printf 'FAIL: install should preserve existing situational awareness scale\n' >&2
    exit 1
}
grep '"SituationStorage": "database"' "$install_root/configure.json" >/dev/null 2>&1 || {
    printf 'FAIL: install should preserve existing situational awareness storage\n' >&2
    exit 1
}
grep '"SituationConnection": "mongodb://localhost:27017/ExistingDevCraft"' "$install_root/configure.json" >/dev/null 2>&1 || {
    printf 'FAIL: install should preserve existing situational awareness connection\n' >&2
    exit 1
}

invalid_package_dir="$TMP_DIR/invalid-package"
mkdir -p "$invalid_package_dir/profile"
printf 'not a binary\n' > "$invalid_package_dir/devcraft"
chmod +x "$invalid_package_dir/devcraft"

if ( install_from_directory "$invalid_package_dir" ) 2>/dev/null; then
    printf 'FAIL: installer should reject non-platform binary payloads\n' >&2
    exit 1
fi

rm -rf "$TMP_DIR"
printf 'installer-release-selection.sh passed\n'
