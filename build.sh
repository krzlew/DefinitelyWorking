#!/usr/bin/env bash
# Build AntiIdle.exe from WSL using the C# compiler that ships with Windows.
#
# csc.exe is a Windows binary and does not understand WSL paths, so we stage the
# build in a directory on the Windows filesystem and copy the result back.

set -euo pipefail

SRC_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CSC="/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe"

if [[ ! -x "$CSC" ]]; then
    echo "error: C# compiler not found at $CSC" >&2
    echo "       .NET Framework 4.x should be present on any modern Windows install." >&2
    exit 1
fi

WORK="$(mktemp -d "${TEMP:-/mnt/c/Windows/Temp}/antiidle.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT

cp "$SRC_DIR/AntiIdle.cs" "$WORK/"

WORK_WIN="$(wslpath -w "$WORK")"

# /target:winexe is what suppresses the console window; plain /target:exe would
# flash a black box on every launch.
"$CSC" \
    /nologo \
    /target:winexe \
    /optimize+ \
    /platform:anycpu \
    /r:System.dll \
    /r:System.Drawing.dll \
    /r:System.Windows.Forms.dll \
    "/out:${WORK_WIN}\\AntiIdle.exe" \
    "${WORK_WIN}\\AntiIdle.cs"

cp "$WORK/AntiIdle.exe" "$SRC_DIR/AntiIdle.exe"

echo "built: $SRC_DIR/AntiIdle.exe"
