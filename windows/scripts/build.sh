#!/usr/bin/env bash
# Build TapChain for Windows x64 with the .NET Framework 4.x C# compiler.
# Usage: bash windows/scripts/build.sh [outDir]
# Default outDir: windows/build/out-win-x64
set -euo pipefail

# Keep /nologo, /r:... and /out:... exactly as written (no MSYS path rewrites).
export MSYS2_ARG_CONV_EXCL='*'

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"   # windows/
ROOTW="$(cygpath -w "$ROOT")"
OUT="${1:-$ROOT/build/out-win-x64}"
OUTW="$(cygpath -w "$OUT")"

FW='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
CSC="$FW\csc.exe"
if [ ! -f "/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe" ]; then
  echo "csc.exe not found at $CSC" >&2
  exit 1
fi

rm -rf "$OUT"
mkdir -p "$OUT"

REFS=(
  "/r:$FW\System.dll"
  "/r:$FW\System.Core.dll"
  "/r:$FW\System.Drawing.dll"
  "/r:$FW\System.Windows.Forms.dll"
  "/r:$FW\WPF\WindowsBase.dll"
  "/r:$FW\WPF\UIAutomationClient.dll"
  "/r:$FW\WPF\UIAutomationTypes.dll"
)

win_src() {
  # Convert each expanded source path to a Windows path for csc.
  local d="$1" out=()
  local f
  for f in "$d"/*.cs; do out+=("$(cygpath -w "$f")"); done
  printf '%s\n' "${out[@]}"
}
mapfile -t CORE_SRC < <(win_src "$ROOT/src/TapChain.Core")
mapfile -t APP_SRC < <(win_src "$ROOT/src/TapChain.App")
mapfile -t TEST_SRC < <(win_src "$ROOT/src/TapChain.Tests")
mapfile -t QA_SRC < <(win_src "$ROOT/src/TapChain.Qa")

echo "== Core =="
"$CSC" /nologo /target:library /platform:x64 /optimize+ /debug- \
  "/out:$OUTW\TapChain.Core.dll" \
  "${CORE_SRC[@]}"

echo "== App =="
"$CSC" /nologo /target:winexe /platform:x64 /optimize+ /debug- \
  "/out:$OUTW\TapChain.exe" \
  "/win32icon:$ROOTW\assets\TapChain.ico" \
  "/win32manifest:$ROOTW\assets\app.manifest" \
  "${REFS[@]}" \
  "/r:$OUTW\TapChain.Core.dll" \
  "${APP_SRC[@]}"

echo "== Tests =="
"$CSC" /nologo /target:exe /platform:x64 /optimize+ /debug- \
  "/out:$OUTW\TapChain.Tests.exe" \
  "${REFS[@]}" \
  "/r:$OUTW\TapChain.Core.dll" \
  "${TEST_SRC[@]}"

echo "== Qa helper =="
"$CSC" /nologo /target:exe /platform:x64 /optimize+ /debug- \
  "/out:$OUTW\TapChain.Qa.exe" \
  "${REFS[@]}" \
  "${QA_SRC[@]}"

echo "== Built =="
ls -l "$OUT"
