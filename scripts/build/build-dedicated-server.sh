#!/usr/bin/env bash
set -euo pipefail

OUTPUT_DIR=""
DEVELOPMENT=0
UNITY_BIN="${UNITY_EDITOR_PATH:-}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --development|-d)
      DEVELOPMENT=1
      shift
      ;;
    --output|-o)
      if [[ $# -lt 2 ]]; then
        echo "[NET-002][FATAL] Missing path after $1." >&2
        exit 1
      fi
      OUTPUT_DIR="$2"
      shift 2
      ;;
    *)
      echo "[NET-002][FATAL] Unknown option '$1' (supported: --development, --output <dir>)." >&2
      exit 1
      ;;
  esac
done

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
  shopt -s nullglob
  candidates=(
    /Applications/Unity/Hub/Editor/6000.3.*/Unity.app/Contents/MacOS/Unity
    "${HOME}"/Unity/Hub/Editor/6000.3.*/Editor/Unity
  )
  shopt -u nullglob
  if [[ ${#candidates[@]} -gt 0 ]]; then
    # Pick the highest numeric patch (6000.3.30f1 > 6000.3.9f1), not the last string match.
    UNITY_BIN="$(printf '%s\n' "${candidates[@]}" | sed -E 's|.*/6000\.3\.([0-9]+)[^/]*/.*|\1 &|' | sort -n -k1,1 | tail -n 1 | cut -d' ' -f2-)"
  fi
fi

if [[ -z "${UNITY_BIN}" || ! -x "${UNITY_BIN}" ]]; then
  echo "[NET-002][FATAL] Unity 6.3 Editor binary not found. Set UNITY_EDITOR_PATH=/path/to/Unity." >&2
  exit 1
fi

PINNED_VERSION="6000.3.30f1"  # Repository baseline; keep in sync with ProjectSettings/ProjectVersion.txt on develop.
if [[ "${UNITY_BIN}" != *"${PINNED_VERSION}"* ]]; then
  echo "[NET-002][WARN] Using '${UNITY_BIN}', not the pinned Unity ${PINNED_VERSION}. The build may rewrite ProjectVersion.txt and other ProjectSettings files; do not commit those changes." >&2
fi

if [[ -z "${OUTPUT_DIR}" ]]; then
  OUTPUT_DIR="${REPO_ROOT}/builds/server/linux-x64"
fi

# Resolve relative paths against the caller's directory so Unity (which runs from the project folder) and this script agree.
mkdir -p "${OUTPUT_DIR}"
OUTPUT_DIR="$(CDPATH= cd -- "${OUTPUT_DIR}" && pwd -P)"
LOG_FILE="${OUTPUT_DIR}/unity-server-build.log"

UNITY_ARGS=(
  -batchmode
  -nographics
  -quit
  -disableDedicatedServerBootstrap
  -projectPath "${PROJECT_PATH}"
  -executeMethod ScrappyGoblins.Online.MatchServer.Editor.DedicatedServerBuildRunner.BuildFromCommandLine
  -serverOutput "${OUTPUT_DIR}"
  -logFile "${LOG_FILE}"
)

if [[ "${DEVELOPMENT}" -eq 1 ]]; then
  UNITY_ARGS+=(-developmentServerBuild)
fi

echo "[NET-002] Building Server_Linux Dedicated Server using '${UNITY_BIN}'..."
echo "[NET-002] Build log: ${LOG_FILE}"

"${UNITY_BIN}" "${UNITY_ARGS[@]}"

echo "[NET-002] Dedicated Server build succeeded in '${OUTPUT_DIR}'."
