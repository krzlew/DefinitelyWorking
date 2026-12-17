#!/usr/bin/env bash
# Build DefinitelyWorking.exe from WSL using the C# compiler that ships with Windows.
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

WORK="$(mktemp -d "${TEMP:-/mnt/c/Windows/Temp}/definitelyworking.XXXXXX")"
trap 'rm -rf "$WORK"' EXIT

cp "$SRC_DIR/DefinitelyWorking.cs" "$WORK/"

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
    "/out:${WORK_WIN}\\DefinitelyWorking.exe" \
    "${WORK_WIN}\\DefinitelyWorking.cs"

cp "$WORK/DefinitelyWorking.exe" "$SRC_DIR/DefinitelyWorking.exe"

echo "built: $SRC_DIR/DefinitelyWorking.exe"
