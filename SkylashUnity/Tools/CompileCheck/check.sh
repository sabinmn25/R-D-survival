#!/usr/bin/env bash
# Compile-checks the Unity C# scripts WITHOUT Unity: builds them against UnityEngine module reference
# assemblies (NuGet: UnityEngine.Modules 2021.3.33, Unity3D.SDK 2021.1.14.1) plus hand-written stubs
# for Netcode / Multiplayer Services / Input System (Stubs/). Three variants:
#   GameNewInput (ENABLE_INPUT_SYSTEM), GameLegacy (ENABLE_LEGACY_INPUT_MANAGER), Editor (UnityEditor).
# Passing this means "no C# compile errors against the API surface we stub" — NOT that the game runs.
# Usage: Tools/CompileCheck/check.sh [-q]
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
REF="${UNITY_REF:-$HOME/.cache/skylash-unityref}"
fetch() { # name version dir
  if [ -d "$REF/$3/lib" ]; then return; fi
  mkdir -p "$REF/$3"
  curl -fsSL "https://www.nuget.org/api/v2/package/$1/$2" -o "$REF/$3.nupkg"
  (cd "$REF/$3" && unzip -qo "../$3.nupkg")
}
fetch UnityEngine.Modules 2021.3.33 mods
fetch Unity3D.SDK 2021.1.14.1 sdk
# Each run builds into its own temp dir so several agents/sessions can check at the same time.
BUILD_ROOT="${CHECK_BUILD_DIR:-$(mktemp -d /tmp/skylash-check.XXXXXX)}"
trap '[ -z "${CHECK_BUILD_DIR:-}" ] && rm -rf "$BUILD_ROOT"' EXIT
status=0
for p in GameNewInput GameLegacy Editor; do
  out="$(dotnet build "$HERE/$p/$p.csproj" -nologo -v q -clp:NoSummary -p:UnityRef="$REF" -p:CheckBuildRoot="$BUILD_ROOT" 2>&1)" || status=1
  errs="$(echo "$out" | grep -E ' error ' | sed -E "s#.*/Assets/#Assets/#; s# \[/.*\]$##" | sort -u || true)"
  warns="$(echo "$out" | grep -cE ' warning ' || true)"
  if [ -n "$errs" ]; then echo "== $p: FAILED"; echo "$errs" | head -80; else echo "== $p: OK ($warns warnings)"; fi
done
exit $status
