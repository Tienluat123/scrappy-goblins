#!/usr/bin/env bash
set -euo pipefail

TARGET="${1:-linux64}"
OUTPUT_DIR="${2:-}"
UNITY_BIN="${UNITY_EDITOR_PATH:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"
PROJECT_PATH="${REPO_ROOT}/ScrappyGoblins"

if [[ -z "${UNITY_BIN}" ]]; then
  for candidate in \
    "/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity" \
    "${HOME}/Unity/Hub/Editor/6000.3.30f1/Editor/Unity" \
    "/opt/unity/Editor/Unity"; do
    if [[ -x "${candidate}" ]]; then
      UNITY_BIN="${candidate}"
      break
    fi
  done
fi

if [[ -z "${UNITY_BIN}" ]]; then
  # Fallback to any installed 6000.3.x Editor on macOS or Linux
  shopt -s nullglob
  candidates=(
    /Applications/Unity/Hub/Editor/6000.3.*/Unity.app/Contents/MacOS/Unity
    "${HOME}"/Unity/Hub/Editor/6000.3.*/Editor/Unity
  )
  shopt -u nullglob
  if [[ ${#candidates[@]} -gt 0 ]]; then
    UNITY_BIN="${candidates[$((${#candidates[@]} - 1))]}"
  fi
fi

if [[ -z "${UNITY_BIN}" || ! -x "${UNITY_BIN}" ]]; then
  echo "[NET-002][FATAL] Unity 6.3 Editor binary not found. Set UNITY_EDITOR_PATH=/path/to/Unity." >&2
  exit 1
fi

if [[ -z "${OUTPUT_DIR}" ]]; then
  case "${TARGET}" in
    win64) SLUG="win-x64" ;;
    macos) SLUG="macos" ;;
    host)
      if [[ "$(uname -s)" == "Darwin" ]]; then
        SLUG="macos"
      else
        SLUG="linux-x64"
      fi
      ;;
    *) SLUG="linux-x64" ;;
  esac
  OUTPUT_DIR="${REPO_ROOT}/builds/server/${SLUG}"
fi

mkdir -p "${OUTPUT_DIR}"
LOG_FILE="${OUTPUT_DIR}/unity-server-build.log"

echo "[NET-002] Building Dedicated Server (target=${TARGET}) using '${UNITY_BIN}'..."
echo "[NET-002] Build log: ${LOG_FILE}"

"${UNITY_BIN}" \
  -batchmode \
  -nographics \
  -quit \
  -disableDedicatedServerBootstrap \
  -projectPath "${PROJECT_PATH}" \
  -executeMethod ScrappyGoblins.Online.MatchServer.Editor.DedicatedServerBuildRunner.BuildFromCommandLine \
  -serverTarget "${TARGET}" \
  -serverOutput "${OUTPUT_DIR}" \
  -logFile "${LOG_FILE}"

echo "[NET-002] Dedicated Server build succeeded in '${OUTPUT_DIR}'."
