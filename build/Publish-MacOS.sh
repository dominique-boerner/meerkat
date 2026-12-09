#!/bin/sh
# Builds Meerkat.app for macOS and packs it as a disk image.
#
# The app is self-contained: it brings the .NET runtime along and needs nothing installed on the Mac.
#
# Without anything set it is signed ad hoc, which is what a Mac with Apple silicon asks of every
# program. Such a copy starts on the Mac it was built on; one that was downloaded has to be opened once
# with a right click → Open, or with
#   xattr -dr com.apple.quarantine /Applications/Meerkat.app
#
# A release is signed with the Developer ID certificate of the author and notarized by Apple, so that
# macOS opens the download without a warning. That is what these variables are for:
#   MACOS_SIGNING_IDENTITY   the certificate in a keychain, by its SHA-1 or its name
#   MACOS_NOTARY_KEY         the path of the key of the App Store Connect API, a .p8 file
#   MACOS_NOTARY_KEY_ID      the ID of that key
#   MACOS_NOTARY_ISSUER_ID   the ID of who issued it
# With the first alone the app is signed and not notarized. See docs/signing-for-macos.md.
#
# Usage, on a Mac:
#   ./build/Publish-MacOS.sh [version] [arm64|x64]
# The version defaults to the one in Directory.Build.props, the architecture to that of this Mac.
# The result is artifacts-macos/Meerkat.app and artifacts-macos/Meerkat-<version>-osx-<arch>.dmg.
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

identity=${MACOS_SIGNING_IDENTITY:-}
notary_key=${MACOS_NOTARY_KEY:-}
if [ -n "$notary_key" ]; then
    # Said before anything is built: a build takes minutes, and Apple only notarizes what is signed
    # with a Developer ID.
    if [ -z "$identity" ]; then
        echo "MACOS_NOTARY_KEY is set, but MACOS_SIGNING_IDENTITY is not: only a signed app can be notarized." >&2
        exit 1
    fi
    if [ ! -f "$notary_key" ]; then
        echo "MACOS_NOTARY_KEY names no file: $notary_key" >&2
        exit 1
    fi
    if [ -z "${MACOS_NOTARY_KEY_ID:-}" ] || [ -z "${MACOS_NOTARY_ISSUER_ID:-}" ]; then
        echo "MACOS_NOTARY_KEY needs MACOS_NOTARY_KEY_ID and MACOS_NOTARY_ISSUER_ID as well." >&2
        exit 1
    fi
fi

output="$root/artifacts-macos"
publish="$output/publish-$runtime"
app="$output/Meerkat.app"
image="$output/Meerkat-$version-$runtime.dmg"
staging="$output/image-$runtime"
rm -rf "$publish" "$app" "$staging" "$image"
mkdir -p "$output"

# Hands a file to Apple and waits for the answer. Apple looks for malware and checks that everything
# in it is signed, and afterwards knows the file: macOS asks Apple about it when it is first opened.
notarize() {
    answer="$output/notarization.plist"
    xcrun notarytool submit "$1" \
        --key "$notary_key" \
        --key-id "$MACOS_NOTARY_KEY_ID" \
        --issuer "$MACOS_NOTARY_ISSUER_ID" \
        --wait \
        --timeout 30m \
        --output-format plist > "$answer"

    # Asked for, as the tool also ends without an error when Apple said no.
    status=$(plutil -extract status raw -o - "$answer")
    if [ "$status" != "Accepted" ]; then
        echo "Apple did not notarize $1: $status" >&2
        # What Apple found, file by file.
        xcrun notarytool log "$(plutil -extract id raw -o - "$answer")" \
            --key "$notary_key" \
            --key-id "$MACOS_NOTARY_KEY_ID" \
            --issuer "$MACOS_NOTARY_ISSUER_ID" >&2 || true
        exit 1
    fi
    rm -f "$answer"
}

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
if [ -n "$identity" ]; then
    # With the hardened runtime, which Apple requires of what it notarizes, and with the time of
    # signing confirmed by Apple: Apple notarizes nothing without it, and with it the signature stays
    # valid after the certificate has run out.
    codesign --force --deep --options runtime --timestamp \
        --entitlements "$root/build/macos/Meerkat.entitlements" --sign "$identity" "$app"
else
    # Without the hardened runtime: under it macOS loads only libraries that carry the certificate of
    # the program, and a signature made ad hoc carries none, so Meerkat would not load its own.
    codesign --force --deep --sign - "$app"
fi
codesign --verify --deep --strict "$app"

if [ -n "$notary_key" ]; then
    # The app by itself first, although the disk image is notarized below and it is in there: the
    # answer of Apple is attached to the app, so that a Mac without a connection opens it as well once
    # it was copied out of the image. Apple takes an app as an archive only.
    upload="$output/Meerkat-notarization.zip"
    rm -f "$upload"
    ditto -c -k --keepParent "$app" "$upload"
    notarize "$upload"
    rm -f "$upload"
    xcrun stapler staple "$app"
fi

# The disk image shows the app next to the folder it belongs into, to be dragged there.
mkdir -p "$staging"
ditto "$app" "$staging/Meerkat.app"
ln -s /Applications "$staging/Applications"
# More than once: on the Macs of GitHub the first try at times fails with "Resource busy", while
# something of the system still looks at the files.
attempt=1
until hdiutil create -volname Meerkat -srcfolder "$staging" -fs HFS+ -format UDZO -ov "$image"; do
    if [ "$attempt" -ge 3 ]; then
        echo "The disk image could not be created." >&2
        exit 1
    fi
    attempt=$((attempt + 1))
    sleep 5
done
rm -rf "$staging"

if [ -n "$identity" ]; then
    codesign --force --timestamp --sign "$identity" "$image"
fi

if [ -n "$notary_key" ]; then
    notarize "$image"
    xcrun stapler staple "$image"

    # What macOS decides when a user opens the download, asked here so that a release that would be
    # turned away is not published.
    spctl --assess --type open --context context:primary-signature --verbose=2 "$image"
    spctl --assess --type execute --verbose=2 "$app"
fi

echo "Built $app"
echo "Packed $image"
