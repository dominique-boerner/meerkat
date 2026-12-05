#!/bin/sh
# Builds Meerkat for Linux (x64) into a folder that runs without an installed .NET runtime.
#
#   linux/publish.sh [folder [plugin.csproj ...]]      default: linux/artifacts/publish/linux-x64
#
# The folder brings install.sh along, so it can be copied to another computer and installed there.
#
# Each plugin named is built against this source tree into user-plugins/ in that folder, from where
# install.sh puts it into the plugins folder of the user. Its project needs a target InstallPlugin that
# builds into the folder $(PluginsDirectory)/<name of the assembly>.
set -eu

here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
output=${1:-"$here/artifacts/publish/linux-x64"}
[ $# -eq 0 ] || shift

for plugin in "$@"; do
    if [ ! -f "$plugin" ]; then
        echo "publish.sh: $plugin is not the project file of a plugin; nothing was changed." >&2
        exit 1
    fi
done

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

# MSBuild reads a relative folder as relative to the project.
absolute=$(CDPATH= cd -- "$output" && pwd)
for plugin in "$@"; do
    dotnet build "$plugin" \
        --configuration Release \
        -t:InstallPlugin \
        -p:MeerkatSource="$here/.." \
        -p:PluginsDirectory="$absolute/user-plugins"
done

echo "Meerkat is in $output. Install it for yourself with: $output/install.sh"
