#!/usr/bin/env python3
"""Generates MeerkatIcons.ttf.

The views and the shared code address their icons by the code points of "Segoe Fluent Icons", a font
Linux does not have. This script builds a small font that has a matching icon of the MIT licensed
Fluent UI System Icons at each of these code points, so every glyph string keeps working unchanged.

Usage (from the root of the repository):
    python3 -m venv /tmp/iconfont && /tmp/iconfont/bin/pip install fonttools==4.69.1
    /tmp/iconfont/bin/python linux/tools/IconFont/generate.py            # downloads the icons
    /tmp/iconfont/bin/python linux/tools/IconFont/generate.py --tarball svg-icons-1.1.347.tgz

To add an icon, add a line to ICONS, run the script, commit what it wrote and check the result with
    dotnet run --project linux/tools/Meerkat.Screenshots -- theme-icons
"""

import argparse
import base64
import hashlib
import io
import pathlib
import tarfile
import urllib.request
import xml.etree.ElementTree as ElementTree

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.svgLib.path import parse_path

PACKAGE_VERSION = "1.1.347"
PACKAGE_URL = f"https://registry.npmjs.org/@fluentui/svg-icons/-/svg-icons-{PACKAGE_VERSION}.tgz"
PACKAGE_INTEGRITY = "PnSrUSMa46PUIYtGoKLRrsWvfe5NtDRb4plCoAdggVGyimT36rqOiNWSa3tsAtWY2rS+Z2XD43sjqAZYgMREJg=="

# code point: (name in Segoe Fluent Icons, SVG in Fluent UI System Icons)
ICONS = {
    0xE70B: ("QuickNote", "note_16_regular"),
    0xE70D: ("ChevronDown", "chevron_down_16_regular"),
    0xE70E: ("ChevronUp", "chevron_up_16_regular"),
    0xE710: ("Add", "add_16_regular"),
    0xE711: ("Cancel", "dismiss_16_regular"),
    0xE712: ("More", "more_horizontal_16_regular"),
    0xE713: ("Setting", "settings_16_regular"),
    0xE718: ("Pin", "pin_16_regular"),
    0xE71A: ("Stop", "stop_16_regular"),
    0xE721: ("Search", "search_16_regular"),
    0xE72C: ("Refresh", "arrow_clockwise_16_regular"),
    0xE72E: ("Lock", "lock_closed_16_regular"),
    0xE738: ("Remove", "subtract_16_regular"),
    0xE73A: ("CheckboxComposite", "checkbox_checked_16_regular"),
    0xE73E: ("CheckMark", "checkmark_16_regular"),
    0xE749: ("Print", "print_16_regular"),
    0xE74D: ("Delete", "delete_16_regular"),
    0xE765: ("KeyboardClassic", "keyboard_16_regular"),
    0xE768: ("Play", "play_16_regular"),
    0xE769: ("Pause", "pause_16_regular"),
    0xE76C: ("ChevronRight", "chevron_right_16_regular"),
    0xE774: ("Globe", "globe_16_regular"),
    0xE7B8: ("Package", "box_16_regular"),
    0xE7BA: ("Warning", "warning_16_regular"),
    0xE7C3: ("Page", "document_16_regular"),
    0xE823: ("Recent", "history_16_regular"),
    0xE838: ("FolderOpen", "folder_open_16_regular"),
    0xE840: ("Pinned", "pin_16_filled"),
    0xE8A5: ("Document", "document_text_16_regular"),
    0xE8A7: ("OpenInNewWindow", "open_16_regular"),
    0xE8B7: ("Folder", "folder_16_regular"),
    0xE8BB: ("ChromeClose", "dismiss_20_regular"),
    0xE8D7: ("Permissions", "key_16_regular"),
    0xE8F4: ("NewFolder", "folder_add_16_regular"),
    0xE8FD: ("BulletedList", "text_bullet_list_16_regular"),
    0xE916: ("Stopwatch", "timer_16_regular"),
    0xE930: ("Completed", "checkmark_circle_16_regular"),
    0xE943: ("Code", "code_16_regular"),
    0xE977: ("PC1", "desktop_16_regular"),
    0xE9D9: ("Diagnostic", "pulse_20_regular"),
    0xE9F9: ("ReportDocument", "document_data_16_regular"),
    0xEA18: ("Shield", "shield_16_regular"),
    0xEA39: ("ErrorBadge", "dismiss_circle_16_regular"),
    0xED1A: ("Hide", "eye_off_16_regular"),
    0xEDA2: ("HardDrive", "hard_drive_16_regular"),
}

FAMILY = "Meerkat Icons"
UNITS_PER_EM = 2048
# Segoe's icons nearly fill the em square, Fluent's keep a margin inside their view box. Each icon is
# enlarged around the middle of its view box until its longer side takes FILL of the em, but by no
# more than MAX_SCALE, so that the strokes of all icons stay about equally heavy.
FILL = 0.94
MAX_SCALE = 1.3

HERE = pathlib.Path(__file__).resolve().parent
OUTPUT = HERE.parent.parent / "src" / "Meerkat.Abstractions" / "Assets" / "Fonts"

LICENSE_TEXT = f"""MeerkatIcons.ttf is built from Fluent UI System Icons (npm @fluentui/svg-icons {PACKAGE_VERSION}),
https://github.com/microsoft/fluentui-system-icons, by linux/tools/IconFont/generate.py.
The icons are scaled and mapped to other code points; they are otherwise unchanged.

MIT License

Copyright (c) 2020 Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
"""


def load_package(tarball):
    if tarball:
        data = pathlib.Path(tarball).read_bytes()
    else:
        with urllib.request.urlopen(PACKAGE_URL, timeout=120) as response:
            data = response.read()
    if base64.b64encode(hashlib.sha512(data).digest()).decode() != PACKAGE_INTEGRITY:
        raise SystemExit("The icon package does not have the expected checksum.")
    # Members are read into memory; nothing of the archive is unpacked to disk.
    return tarfile.open(fileobj=io.BytesIO(data), mode="r:gz")


def read_icon(package, name):
    """Returns the size of the view box and the path data of an icon."""
    root = ElementTree.fromstring(package.extractfile(f"package/icons/{name}.svg").read())
    left, top, width, height = (float(value) for value in root.get("viewBox").split())
    if left or top or width != height:
        raise SystemExit(f"{name}: unexpected view box")
    paths = []
    for element in root.iter():
        tag = element.tag.rsplit("}", 1)[-1]
        if tag == "path":
            if element.get("fill-rule") == "evenodd" or element.get("transform"):
                raise SystemExit(f"{name}: uses a feature this script does not handle")
            paths.append(element.get("d"))
        elif tag != "svg":
            raise SystemExit(f"{name}: unexpected element {tag}")
    return width, paths


def draw(paths, pen):
    for data in paths:
        parse_path(data, pen)


def build_glyph(size, paths):
    bounds = BoundsPen(None)
    draw(paths, bounds)
    x_min, y_min, x_max, y_max = bounds.bounds
    longer_side = max(x_max - x_min, y_max - y_min)
    # Never enlarge so far that the drawing, which need not be centred, would leave the em square.
    reach = max(size / 2 - x_min, x_max - size / 2, size / 2 - y_min, y_max - size / 2)
    scale = max(1.0, min(MAX_SCALE, FILL * size / longer_side, size / 2 / reach))
    unit = UNITS_PER_EM / size * scale
    middle = UNITS_PER_EM / 2
    # SVG counts y downwards, fonts upwards; the middle of the view box lands in the middle of the em.
    transform = (unit, 0, 0, -unit, middle - unit * size / 2, middle + unit * size / 2)
    glyph = TTGlyphPen(None)
    draw(paths, TransformPen(Cu2QuPen(glyph, max_err=1.0, reverse_direction=True), transform))
    return glyph.glyph()


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--tarball", help=f"a local copy of {PACKAGE_URL}")
    arguments = parser.parse_args()

    package = load_package(arguments.tarball)
    names = [".notdef", "space"] + [f"uni{code:04X}" for code in ICONS]
    glyphs = {".notdef": TTGlyphPen(None).glyph(), "space": TTGlyphPen(None).glyph()}
    for code, (_, icon) in ICONS.items():
        glyphs[f"uni{code:04X}"] = build_glyph(*read_icon(package, icon))

    font = FontBuilder(UNITS_PER_EM, isTTF=True)
    font.setupGlyphOrder(names)
    font.setupCharacterMap({0x20: "space", **{code: f"uni{code:04X}" for code in ICONS}})
    font.setupGlyf(glyphs)
    glyf = font.font["glyf"]
    font.setupHorizontalMetrics({name: (UNITS_PER_EM, getattr(glyf[name], "xMin", 0)) for name in names})
    # Like Segoe Fluent Icons: the line is exactly as high as the font size and sits on the baseline.
    font.setupHorizontalHeader(ascent=UNITS_PER_EM, descent=0, lineGap=0)
    font.setupNameTable({"familyName": FAMILY, "styleName": "Regular", "psName": "MeerkatIcons-Regular",
                         "licenseDescription": "MIT, see MeerkatIcons.LICENSE.txt"})
    font.setupOS2(version=4, sTypoAscender=UNITS_PER_EM, sTypoDescender=0, sTypoLineGap=0,
                  usWinAscent=UNITS_PER_EM, usWinDescent=0, fsSelection=(1 << 6) | (1 << 7))
    font.setupPost()
    # Fixed dates, so that the same input gives the same file.
    font.updateHead(created=3_800_000_000, modified=3_800_000_000)
    font.font.recalcTimestamp = False

    OUTPUT.mkdir(parents=True, exist_ok=True)
    font.save(OUTPUT / "MeerkatIcons.ttf")
    (OUTPUT / "MeerkatIcons.LICENSE.txt").write_text(LICENSE_TEXT, encoding="utf-8")
    # The table of the font, for people and for the screenshot that shows every icon.
    table = "".join(f"{code:04X}\t{segoe}\t{icon}\n" for code, (segoe, icon) in ICONS.items())
    (OUTPUT / "MeerkatIcons.codepoints.txt").write_text(table, encoding="utf-8")
    print(f"{OUTPUT / 'MeerkatIcons.ttf'}: {len(ICONS)} icons")


if __name__ == "__main__":
    main()
