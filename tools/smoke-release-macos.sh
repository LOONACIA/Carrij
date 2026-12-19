#!/bin/sh
set -eu

[ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ] && [ "${RUNNER_OS:-}" = macOS ] || {
  echo "Run this installer smoke test only on a GitHub-hosted macOS runner." >&2
  exit 1
}

version=$1
dist="$GITHUB_WORKSPACE/out/release/dist"
tmp="$(mktemp -d "${RUNNER_TEMP}/carrij-smoke.XXXXXX")"
label="com.carrij.smoke.${GITHUB_RUN_ID}"
cleanup() {
  launchctl bootout "gui/$(id -u)/$label" 2>/dev/null || true
  rm -rf "$tmp"
}
trap cleanup EXIT

cd "$dist"
shasum -a 256 -c carrij-server-macos-arm64.tar.gz.sha256
tar -xzf carrij-server-macos-arm64.tar.gz -C "$tmp"
test -x "$tmp/carrij-server"
test -x "$tmp/install.sh"
node "$GITHUB_WORKSPACE/tools/smoke-release-server.cjs" "$tmp/carrij-server" "$version"

export HOME="$tmp/home" CARRIJ_LABEL="$label" CARRIJ_SERVER_ENV="$tmp/server.env"
mkdir -p "$HOME"
cat > "$CARRIJ_SERVER_ENV" <<EOF
CARRIJ_MODEL=fake
CARRIJ_HOST=127.0.0.1
CARRIJ_PORT=0
CARRIJ_STATE_DIR="$tmp/state"
EOF
sh "$tmp/install.sh"
test -f "$HOME/Library/LaunchAgents/$label.plist"
plutil -lint "$HOME/Library/LaunchAgents/$label.plist"
