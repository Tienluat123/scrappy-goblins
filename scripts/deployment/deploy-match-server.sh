#!/usr/bin/env bash
# Upload builds/server/linux-x64 to the Azure VM and (re)start scrappy-match.service.
# Usage: ./scripts/deployment/deploy-match-server.sh [ssh-host]   (default: scrappy-azure from ~/.ssh/config)
set -euo pipefail

unset CDPATH
HOST="${1:-scrappy-azure}"
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
BUILD_DIR="$REPO_ROOT/builds/server/linux-x64"
BINARY="scrappy-goblins-server.x86_64"

[[ -x "$BUILD_DIR/$BINARY" || -f "$BUILD_DIR/$BINARY" ]] || { echo "[deploy] Missing $BUILD_DIR/$BINARY. Run scripts/build/build-dedicated-server first." >&2; exit 1; }

COMMIT="$(git -C "$REPO_ROOT" rev-parse --short HEAD)"
[[ -z "$(git -C "$REPO_ROOT" status --porcelain -- ScrappyGoblins/Assets)" ]] || COMMIT="$COMMIT-dirty"
RELEASE="$(date -u +%Y%m%d%H%M%S)-$COMMIT"
ARCHIVE="$(mktemp -t scrappy-server-XXXXXX).tar.gz"
trap 'rm -f "$ARCHIVE"' EXIT

echo "$COMMIT" > "$BUILD_DIR/BUILD_COMMIT"
tar -czf "$ARCHIVE" -C "$BUILD_DIR" --exclude='unity-server-build.log' --exclude='*_BurstDebugInformation_DoNotShip' .
echo "[deploy] Uploading release $RELEASE to $HOST"
scp -q "$ARCHIVE" "$REPO_ROOT/scripts/deployment/scrappy-match.service" "$HOST:/tmp/"

ssh "$HOST" "sudo bash -s" -- "$RELEASE" "$(basename "$ARCHIVE")" <<'REMOTE'
set -euo pipefail
RELEASE="$1"; ARCHIVE="/tmp/$2"; ROOT=/opt/scrappy-goblins/server
id scrappy >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin scrappy
mkdir -p "$ROOT/releases/$RELEASE" /etc/scrappy-goblins
tar -xzf "$ARCHIVE" -C "$ROOT/releases/$RELEASE"
chmod +x "$ROOT/releases/$RELEASE/scrappy-goblins-server.x86_64"
chown -R root:root "$ROOT/releases/$RELEASE"
PREV_RELEASE="$(readlink -f "$ROOT/current" 2>/dev/null || true)"
ln -sfn "$ROOT/releases/$RELEASE" "$ROOT/current"
UNIT=/etc/systemd/system/scrappy-match.service
# Keep the first pre-existing unit (prototype server in /opt/scrappy) so it can be restored.
[[ -f "$UNIT" && ! -f "$UNIT.pre-net002.bak" ]] && ! grep -q /opt/scrappy-goblins "$UNIT" && cp "$UNIT" "$UNIT.pre-net002.bak"
install -m 0644 /tmp/scrappy-match.service "$UNIT"
[[ -f /etc/scrappy-goblins/match-server.env ]] || printf 'SG_SERVER_MATCH_FORMAT=1v1\nSG_SERVER_MAX_CLIENTS=4\n' > /etc/scrappy-goblins/match-server.env
rm -f "$ARCHIVE" /tmp/scrappy-match.service
command -v ufw >/dev/null && ufw status | grep -q active && ufw allow 7777/udp >/dev/null || true
systemctl daemon-reload
systemctl enable scrappy-match.service >/dev/null
systemctl restart scrappy-match.service
READY=0
for _ in $(seq 1 30); do
  if grep -q '"ready"' /run/scrappy-match/health.json 2>/dev/null; then
    READY=1
    break
  fi
  sleep 1
done
if [[ "$READY" -ne 1 ]]; then
  echo "[deploy] ERROR: scrappy-match did not reach ready state within 30s." >&2
  systemctl --no-pager --lines=0 status scrappy-match.service | head -5 || true
  cat /run/scrappy-match/health.json 2>/dev/null || true
  journalctl -u scrappy-match --no-pager -n 40 || true
  if [[ -n "$PREV_RELEASE" && -d "$PREV_RELEASE" && "$PREV_RELEASE" != "$ROOT/releases/$RELEASE" ]]; then
    echo "[deploy] Rolling back current symlink to $PREV_RELEASE." >&2
    ln -sfn "$PREV_RELEASE" "$ROOT/current"
    systemctl restart scrappy-match.service || true
  fi
  exit 1
fi
# Keep the five newest releases.
ls -1dt "$ROOT"/releases/* | tail -n +6 | xargs -r rm -rf
systemctl --no-pager --lines=0 status scrappy-match.service | head -5
cat /run/scrappy-match/health.json
journalctl -u scrappy-match --no-pager -n 200 | grep '\[READY\]' | tail -n 1 || true
REMOTE
echo "[deploy] Release $RELEASE is live on $HOST (udp/7777)."
