#!/bin/sh
# Builds Meerkat for Linux (x64) into a folder that runs without an installed .NET runtime.
#
#   linux/publish.sh [folder]      default: linux/artifacts/publish/linux-x64
#
# The folder brings install.sh along, so it can be copied to another computer and installed there.
set -eu

here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
output=${1:-"$here/artifacts/publish/linux-x64"}

if ! command -v dotnet >/dev/null 2>&1 && [ -x "$HOME/.dotnet/dotnet" ]; then
    PATH="$HOME/.dotnet:$PATH"
fi

# A folder of its own for every build: files of an earlier one must not linger. Only a folder that holds an
# earlier build is cleared; anything else is left alone.
if [ -e "$output" ] && [ -n "$(ls -A -- "$output")" ]; then
    if [ ! -f "$output/Meerkat.dll" ]; then
        echo "publish.sh: $output is neither empty nor an earlier build; nothing was changed." >&2
        exit 1
    fi

    rm -rf -- "$output"
fi

dotnet publish "$here/src/Meerkat.App/Meerkat.App.csproj" \
    --configuration Release \
    --runtime linux-x64 \
    --self-contained true \
    --output "$output" \
    -p:UseAppHost=true

cp -- "$here/install.sh" "$output/install.sh"
cp -- "$here/../LICENSE" "$output/LICENSE"
chmod +x -- "$output/install.sh" "$output/Meerkat"

echo "Meerkat is in $output. Install it for yourself with: $output/install.sh"
