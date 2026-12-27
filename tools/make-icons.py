#!/usr/bin/env python3
"""Turns the Tabler icons Hammock uses into src/Hammock.App/Theme/Icons.axaml.

Hammock's icons come from Tabler Icons (MIT licence, licenses/tabler-icons.txt). Only the icons in
ICONS below are copied into the app, as path geometries the Icon control strokes in the theme's colours.

To add an icon:
  1. Find its name at https://tabler.io/icons (the outline style).
  2. Add it to ICONS below, with the resource key the app will use.
  3. Download the package and run this script on it:
       npm pack @tabler/icons@3.60.0
       tar xzf tabler-icons-3.60.0.tgz
       python3 tools/make-icons.py package/icons/outline
  4. Commit the regenerated Icons.axaml. Keep the version in step 3 and VERSION below the same.
"""

import sys
import xml.etree.ElementTree as ET
from pathlib import Path

VERSION = "3.60.0"

# Resource key -> Tabler outline icon name.
ICONS = {
    "Icon.Add": "plus",
    "Icon.Folder": "folder",
    "Icon.NewFolder": "folder-plus",
    "Icon.Expand": "chevron-right",
    "Icon.Collapse": "chevron-down",
    "Icon.CardData": "database",
    "Icon.ShowWhen": "eye-check",
    "Icon.Rename": "pencil",
    "Icon.Duplicate": "copy",
    "Icon.Delete": "trash",
    "Icon.MoveTo": "folder-symlink",
    "Icon.Search": "search",
    "Icon.Snapshot": "camera",
    "Icon.History": "history",
    "Icon.Fields": "forms",
    "Icon.Import": "file-import",
    "Icon.Export": "file-export",
    "Icon.Object": "cube",
    "Icon.Print": "printer",
    "Icon.PreviousPage": "chevron-left",
    "Icon.NextPage": "chevron-right",
    "Icon.Pdf": "file-type-pdf",
    "Icon.Open": "folder-open",
    "Icon.New": "folder-plus",
    "Icon.Close": "x",
    "Icon.Sets": "stack-2",
    "Icon.Cards": "cards",
    "Icon.Info": "info-circle",
    "Icon.Caution": "alert-triangle",
    # Template designer (Phase 2, step 3)
    "Icon.Design": "layout-board",
    "Icon.Select": "pointer",
    "Icon.Rectangle": "square",
    "Icon.Ellipse": "circle",
    "Icon.ArtFrame": "photo",
    "Icon.Text": "typography",
    "Icon.WirePictures": "photo-scan",
    "Icon.Help": "help-circle",
    "Icon.Guide": "book",
    "Icon.GettingStarted": "flag",
    "Icon.Shortcuts": "keyboard",
    "Icon.CrashLog": "file-alert",
    "Icon.Suggest": "sparkles",
    "Icon.ProjectLight": "sun",
    "Icon.TextLeft": "align-left",
    "Icon.TextCentre": "align-center",
    "Icon.TextRight": "align-right",
    "Icon.TextJustify": "align-justified",
    "Icon.Layers": "stack",
    "Icon.Visible": "eye",
    "Icon.Hidden": "eye-off",
    "Icon.Locked": "lock",
    "Icon.Unlocked": "lock-open",
    "Icon.Group": "box-multiple",
    "Icon.Ungroup": "box-off",
    "Icon.Forward": "arrow-bar-up",
    "Icon.Backward": "arrow-bar-down",
    "Icon.AlignLeft": "layout-align-left",
    "Icon.AlignCentre": "layout-align-center",
    "Icon.AlignRight": "layout-align-right",
    "Icon.AlignTop": "layout-align-top",
    "Icon.AlignMiddle": "layout-align-middle",
    "Icon.AlignBottom": "layout-align-bottom",
    "Icon.FlipAcross": "flip-horizontal",
    "Icon.FlipDown": "flip-vertical",
    "Icon.Symmetry": "butterfly",
    "Icon.DistributeHorizontal": "layout-distribute-vertical",
    "Icon.DistributeVertical": "layout-distribute-horizontal",
    "Icon.ZoomFit": "zoom-scan",
    "Icon.Template": "template",
    # Drawing (Phase 2, step 4)
    "Icon.Pen": "vector-bezier",
    "Icon.AddAnchor": "pencil-plus",
    "Icon.DeleteAnchor": "pencil-minus",
    "Icon.AnchorPoint": "vector-bezier-2",
    "Icon.Scissors": "scissors",
    "Icon.Gradient": "gradienter",
    "Icon.DirectSelect": "pointer-2",
    "Icon.ClipMask": "mask",
    "Icon.ReleaseMask": "mask-off",
    "Icon.SymbolFromSelection": "category-plus",
    "Icon.Settings": "settings",
    # In-app updates (ADR 0024)
    "Icon.Update": "cloud-download",
    "Icon.Swatches": "color-swatch",
    "Icon.NoPaint": "square-x",
    # Graphics (Phase 2, step 6)
    "Icon.Place": "photo-plus",
    # Card art links (Phase 2, step 7)
    "Icon.Link": "link",
    "Icon.Unlink": "unlink",
    # Paragraphs (Phase 3, step 2)
    "Icon.MoveUp": "arrow-up",
    "Icon.MoveDown": "arrow-down",
    "Icon.Remove": "minus",
    # The 3D window (ADR 0064)
    "Icon.In3D": "3d-rotate",
    "Icon.TurnOver": "rotate-360",
    "Icon.Straighten": "focus-centered",
    "Icon.SavePicture": "photo-down",
    "Icon.SaveTurning": "movie",
}

SVG = "{http://www.w3.org/2000/svg}"


def num(element, name):
    return float(element.get(name, "0"))


def path_data(element):
    """The SVG path data for one drawing element, or None for the invisible bounding box."""
    tag = element.tag.removeprefix(SVG)
    if element.get("stroke") == "none":
        return None
    if tag == "path":
        return element.get("d")
    if tag == "circle":
        cx, cy, r = num(element, "cx"), num(element, "cy"), num(element, "r")
        return f"M{cx - r} {cy}a{r} {r} 0 1 0 {2 * r} 0a{r} {r} 0 1 0 {-2 * r} 0"
    if tag == "ellipse":
        cx, cy, rx, ry = num(element, "cx"), num(element, "cy"), num(element, "rx"), num(element, "ry")
        return f"M{cx - rx} {cy}a{rx} {ry} 0 1 0 {2 * rx} 0a{rx} {ry} 0 1 0 {-2 * rx} 0"
    if tag == "line":
        return f"M{num(element, 'x1')} {num(element, 'y1')}L{num(element, 'x2')} {num(element, 'y2')}"
    if tag in ("polyline", "polygon"):
        points = element.get("points").replace(",", " ").split()
        pairs = [f"{points[i]} {points[i + 1]}" for i in range(0, len(points), 2)]
        return "M" + "L".join(pairs) + ("z" if tag == "polygon" else "")
    if tag == "rect":
        x, y, w, h = num(element, "x"), num(element, "y"), num(element, "width"), num(element, "height")
        if element.get("rx") or element.get("ry"):
            raise ValueError("rounded rect: convert this icon by hand")
        return f"M{x} {y}h{w}v{h}h{-w}z"
    raise ValueError(f"unsupported SVG element <{tag}>")


def icon_geometry(svg_file):
    root = ET.parse(svg_file).getroot()
    if root.get("viewBox") != "0 0 24 24":
        raise ValueError(f"{svg_file}: expected a 24 × 24 icon")
    parts = [d for d in (path_data(e) for e in root.iter() if e is not root) if d]
    return " ".join(parts)


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    folder = Path(sys.argv[1])
    lines = [
        "<!-- Generated by tools/make-icons.py from Tabler Icons " + VERSION + " (MIT, licenses/tabler-icons.txt).",
        "     Don't edit by hand: change the list in the script and run it again. -->",
        '<ResourceDictionary xmlns="https://github.com/avaloniaui"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
    ]
    for key, name in sorted(ICONS.items()):
        lines.append(f'  <!-- {name} -->')
        lines.append(f'  <StreamGeometry x:Key="{key}">{icon_geometry(folder / (name + ".svg"))}</StreamGeometry>')
    lines.append("</ResourceDictionary>")
    out = Path(__file__).resolve().parent.parent / "src/Hammock.App/Theme/Icons.axaml"
    out.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"Wrote {len(ICONS)} icons to {out}")


if __name__ == "__main__":
    main()
