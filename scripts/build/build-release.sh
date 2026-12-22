#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"
UNITY_BIN="${UNITY_EDITOR_PATH:-/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity}"
TARGET="${1:-macos}"
OUTPUT_ROOT="${2:-${REPO_ROOT}/builds/release}"

if [[ ! -x "${UNITY_BIN}" ]]; then
  echo "Set UNITY_EDITOR_PATH to the Unity 6000.3.30f1 executable." >&2; exit 1
fi
if [[ "${TARGET}" == "all" ]]; then
  for target in macos windows64 linux64 server-linux64; do
    "${BASH_SOURCE[0]}" "${target}" "${OUTPUT_ROOT}"
  done
  exit 0
fi
case "${TARGET}" in
  macos) PROFILE="Client_macOS" ;;
  windows64) PROFILE="Client_Windows" ;;
  linux64) PROFILE="Client_Linux" ;;
  server-linux64) PROFILE="Server_Linux" ;;
  *) echo "Target must be macos, windows64, linux64, server-linux64 or all." >&2; exit 2 ;;
esac

if [[ -n "$(git -C "${REPO_ROOT}" status --porcelain --untracked-files=all -- ScrappyGoblins/Assets ScrappyGoblins/ProjectSettings/ProjectVersion.txt)" ]]; then
  echo "Commit runtime assets/code first so BUILD_INFO identifies the actual source." >&2; exit 1
fi
COMMIT="$(git -C "${REPO_ROOT}" rev-parse HEAD)"
# Unity serializes derived shader-stripping data and connection settings while building.
# Preserve these exact pre-build bytes; never reset arbitrary user assets or source files.
RESTORE_PATHS=(
  "ScrappyGoblins/Assets/Settings/UniversalRP.asset"
  "ScrappyGoblins/Assets/Settings/UniversalRenderPipelineGlobalSettings.asset"
  "ScrappyGoblins/ProjectSettings/GraphicsSettings.asset"
  "ScrappyGoblins/ProjectSettings/UnityConnectSettings.asset"
)
SNAPSHOT_DIR="$(mktemp -d "${TMPDIR:-/tmp}/scrappy-release-settings.XXXXXX")"
for index in "${!RESTORE_PATHS[@]}"; do
  cp -p "${REPO_ROOT}/${RESTORE_PATHS[$index]}" "${SNAPSHOT_DIR}/${index}"
done
restore_settings() {
  for index in "${!RESTORE_PATHS[@]}"; do
    cp -p "${SNAPSHOT_DIR}/${index}" "${REPO_ROOT}/${RESTORE_PATHS[$index]}"
  done
  rm -rf "${SNAPSHOT_DIR}"
}
trap restore_settings EXIT
mkdir -p "${OUTPUT_ROOT}/${TARGET}"
OUTPUT="$(cd "${OUTPUT_ROOT}/${TARGET}" && pwd)"
"${UNITY_BIN}" -batchmode -nographics -quit -disableDedicatedServerBootstrap \
  -projectPath "${REPO_ROOT}/ScrappyGoblins" \
  -activeBuildProfile "Assets/_Game/Settings/BuildProfiles/${PROFILE}.asset" \
  -executeMethod ScrappyGoblins.Online.MatchServer.Editor.ReleaseBuildRunner.BuildFromCommandLine \
  -releaseTarget "${TARGET}" -releaseOutput "${OUTPUT}" -releaseCommit "${COMMIT}" \
  -logFile "${OUTPUT}/unity-build.log"
echo "Built ${TARGET} at ${COMMIT}: ${OUTPUT}"
