#!/bin/sh
# Installs a build of Meerkat (see publish.sh) for the current user. No root rights are needed.
#
#   install.sh [folder]       installs the build in the folder; without one, the build next to this script
#   install.sh --uninstall    removes Meerkat again; settings and plugins stay
#
# Running it again replaces the installed build. Plugins the build brings along in user-plugins/ (see
# publish.sh) go into the plugins folder of the user, replacing those of the same name.
set -eu

id=io.github.dominique_boerner.meerkat
data=${XDG_DATA_HOME:-"$HOME/.local/share"}
config=${XDG_CONFIG_HOME:-"$HOME/.config"}
target="$HOME/.local/opt/meerkat"
link="$HOME/.local/bin/meerkat"
entry="$data/applications/$id.desktop"
autostart="$config/autostart/$id.desktop"

fail() {
    echo "install.sh: $*" >&2
    exit 1
}

# Compares with the program a process runs, so that nothing else with "meerkat" in its command line counts.
is_running() {
    for process in /proc/[0-9]*/exe; do
        case $(readlink "$process" 2>/dev/null || true) in
            "$target/Meerkat" | "$target/Meerkat (deleted)") return 0 ;;
        esac
    done

    return 1
}

# The running program loads parts of itself when it needs them, so it must not be replaced under its feet.
stop_meerkat() {
    is_running || return 0
    "$target/Meerkat" quit >/dev/null 2>&1 || true
    attempts=0
    while is_running; do
        attempts=$((attempts + 1))
        [ "$attempts" -le 100 ] || fail "Meerkat is still running; quit it and run this again."
        sleep 0.1
    done

    was_running=yes
}

# Only files Meerkat or this script wrote are touched; an entry somebody made stays.
is_ours() {
    [ -f "$1" ] && grep -q '^X-Meerkat-Generated=true$' "$1"
}

# One argument of an "Exec" line: quoted for the command line, then for the file, as the specification has it.
quote_exec() {
    printf '"%s"' "$(printf '%s' "$1" | sed -e 's/["`$\\]/\\&/g' -e 's/%/%%/g' -e 's/\\/\\\\/g')"
}

# The same text Meerkat writes itself when it starts, so it finds nothing to change.
write_entry() {
    program=$(quote_exec "$target/Meerkat")
    icon=$(printf '%s' "$target/meerkat.svg" | sed -e 's/\\/\\\\/g')
    cat <<ENTRY
[Desktop Entry]
Type=Application
Name=Meerkat
Comment=An unobtrusive desktop overlay for developers
Exec=$program
Terminal=false
X-Meerkat-Generated=true
Icon=$icon
Categories=Development;Utility;
Actions=toggle;search;visibility;capture-note;capture-task;quit;
ENTRY
    for action in "toggle:Open or close the panel" "search:Search actions" "visibility:Show or hide Meerkat" \
        "capture-note:Quick note" "capture-task:New task" "quit:Quit Meerkat"; do
        printf '\n[Desktop Action %s]\nName=%s\nExec=%s %s\n' "${action%%:*}" "${action#*:}" "$program" "${action%%:*}"
    done
}

refresh_menu() {
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database "$data/applications" >/dev/null 2>&1 || true
    fi
}

uninstall() {
    stop_meerkat
    if [ -L "$link" ] && [ "$(readlink "$link")" = "$target/Meerkat" ]; then
        rm -f -- "$link"
    fi

    if is_ours "$entry"; then
        rm -f -- "$entry"
    fi

    # An autostart entry for another copy of Meerkat is none of this one's business.
    if is_ours "$autostart" && grep -qF -- "Exec=$(quote_exec "$target/Meerkat")" "$autostart"; then
        rm -f -- "$autostart"
    fi

    rm -rf -- "$target" "$target.new" "$target.old"
    refresh_menu
    echo "Meerkat was removed. Settings stay in $config/Meerkat and plugins in $data/Meerkat."
}

# A folder per plugin, named like its assembly. One that is replaced is copied beside the plugins folder
# first, where Meerkat does not look for plugins.
install_plugins() {
    for plugin in "$1"/user-plugins/*; do
        name=$(basename -- "$plugin")
        [ -f "$plugin/$name.dll" ] || continue
        mkdir -p -- "$data/Meerkat/plugins"
        rm -rf -- "$data/Meerkat/$name.new"
        cp -R -- "$plugin" "$data/Meerkat/$name.new"
        stop_meerkat
        rm -rf -- "$data/Meerkat/plugins/$name"
        mv -- "$data/Meerkat/$name.new" "$data/Meerkat/plugins/$name"
        echo "Plugin $name is in $data/Meerkat/plugins/$name."
    done
}

install_meerkat() {
    source_folder=$1
    [ -d "$source_folder" ] || fail "$source_folder is not a folder."
    source_folder=$(CDPATH= cd -- "$source_folder" && pwd -P)
    [ -f "$source_folder/Meerkat" ] && [ -f "$source_folder/Meerkat.dll" ] ||
        fail "$source_folder holds no build of Meerkat; make one with linux/publish.sh."

    if [ -e "$link" ] || [ -L "$link" ]; then
        [ -L "$link" ] && [ "$(readlink "$link")" = "$target/Meerkat" ] ||
            fail "$link exists and is not Meerkat's link; remove it first."
    fi

    # Run from the installed folder there is nothing to copy, only the rest to put right.
    mkdir -p -- "$(dirname -- "$target")"
    if [ ! -d "$target" ] || [ "$(CDPATH= cd -- "$target" && pwd -P)" != "$source_folder" ]; then
        # Copied beside the old build first, so that a failed copy leaves that one as it was.
        rm -rf -- "$target.new" "$target.old"
        cp -R -- "$source_folder" "$target.new"
        chmod +x -- "$target.new/Meerkat"
        stop_meerkat
        if [ -e "$target" ]; then
            mv -- "$target" "$target.old"
        fi

        mv -- "$target.new" "$target"
        rm -rf -- "$target.old"
    fi

    mkdir -p -- "$(dirname -- "$link")"
    ln -sfn -- "$target/Meerkat" "$link"

    # Taken from the installed copy, which holds the same as the build.
    install_plugins "$target"

    if [ ! -e "$entry" ] || is_ours "$entry"; then
        mkdir -p -- "$(dirname -- "$entry")"
        write_entry >"$entry"
        refresh_menu
    else
        echo "Kept the existing $entry, which was not written by Meerkat."
    fi

    echo "Meerkat is installed in $target."
    [ "$was_running" = no ] || echo "The running Meerkat was quit; start it again."
    case ":$PATH:" in
        *":$HOME/.local/bin:"*) echo "Start it with: meerkat" ;;
        *) echo "Start it from the application menu or with: $link" ;;
    esac
    command -v secret-tool >/dev/null 2>&1 ||
        echo "Note: to keep tokens and passwords, install the package libsecret-tools (secret-tool)."
}

[ -n "${HOME:-}" ] || fail "HOME is not set."
[ "$(id -u)" -ne 0 ] || fail "Run this as the user who is going to use Meerkat, not as root."
was_running=no

case ${1:-} in
    --uninstall) uninstall ;;
    -h | --help) sed -n '2,8s/^# \{0,1\}//p' "$0" ;;
    -*) fail "Unknown option $1." ;;
    *)
        here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
        if [ $# -gt 0 ]; then
            install_meerkat "$1"
        elif [ -f "$here/Meerkat.dll" ]; then
            install_meerkat "$here"
        else
            install_meerkat "$here/artifacts/publish/linux-x64"
        fi
        ;;
esac
