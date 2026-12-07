#!/bin/sh
# Builds Meerkat.app for macOS and packs it as a zip.
#
# The app is self-contained: it brings the .NET runtime along and needs nothing installed on the Mac. It is
# signed ad hoc, which is what a Mac with Apple silicon asks of every program; it is not notarized, so a copy
# that was downloaded has to be opened once with a right click → Open, or with
#   xattr -dr com.apple.quarantine /Applications/Meerkat.app
#
# Usage, on a Mac:
#   ./build/Publish-MacOS.sh [version] [arm64|x64]
# The version defaults to the one in Directory.Build.props, the architecture to that of this Mac.
# The result is artifacts-macos/Meerkat.app and artifacts-macos/Meerkat-<version>-osx-<arch>.zip.
set -eu

if [ "$(uname -s)" != "Darwin" ]; then
    echo "Meerkat.app is built on macOS, where it can be signed." >&2
    exit 1
fi

root=$(cd "$(dirname "$0")/.." && pwd)
version=${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props" | head -n 1)}
architecture=${2:-$(uname -m)}
case "$architecture" in
    arm64 | aarch64) runtime=osx-arm64 ;;
    x64 | x86_64) runtime=osx-x64 ;;
    *) echo "Unknown architecture: $architecture" >&2; exit 1 ;;
esac

output="$root/artifacts-macos"
publish="$output/publish-$runtime"
app="$output/Meerkat.app"
rm -rf "$publish" "$app"
mkdir -p "$output"

# Run from outside the repository: its global.json names the SDK of the release builds exactly, and any
# SDK of .NET 10 builds Meerkat as well.
(cd "${TMPDIR:-/tmp}" && dotnet publish "$root/src/Meerkat.App/Meerkat.App.csproj" \
    --configuration Release \
    --runtime "$runtime" \
    --self-contained true \
    --output "$publish" \
    -p:Version="$version" \
    -p:UseAppHost=true \
    -p:DebugType=none)

# The bundle: the program and everything it loads in Contents/MacOS, the icon in Contents/Resources.
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$publish/." "$app/Contents/MacOS/"
rm -f "$app/Contents/MacOS/"*.pdb
cp "$root/build/macos/Meerkat.icns" "$app/Contents/Resources/Meerkat.icns"
cp "$root/LICENSE" "$app/Contents/Resources/LICENSE"
sed "s/@VERSION@/$version/g" "$root/build/macos/Info.plist" > "$app/Contents/Info.plist"
chmod 755 "$app/Contents/MacOS/Meerkat"

# Signed as a whole, after everything is in place: a change to any file afterwards breaks the signature.
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"

archive="$output/Meerkat-$version-$runtime.zip"
rm -f "$archive"
(cd "$output" && ditto -c -k --keepParent Meerkat.app "$archive")

echo "Built $app"
echo "Packed $archive"
