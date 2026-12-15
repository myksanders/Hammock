"""Split a print PDF into its ink plates with Ghostscript and check them.

Usage: python3 -I plates.py <file.pdf> <output-dir>

Produces plates.png (composite + one tile per plate) and prints pass/fail checks:
  - every plate (C, M, Y, K, and spots) exists
  - registration marks appear on every plate
  - black text is on the K plate only (it must not show up in C, M or Y)
  - the Foil plate carries ink only inside the card (never in the marks area)
Requires Ghostscript and Pillow.
"""
import glob
import os
import subprocess
import sys

from PIL import Image, ImageDraw, ImageOps


def pixels(image):
    """Flat pixel list; works with old (getdata) and new (get_flattened_data) Pillow."""
    return list(getattr(image, "get_flattened_data", image.getdata)())

pdf, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
base = os.path.join(out, "sep")
subprocess.run(["gs", "-q", "-dNOPAUSE", "-dBATCH", "-sDEVICE=tiffsep", "-r150", "-dFirstPage=1", "-dLastPage=1",
                f"-sOutputFile={base}.tif", pdf], check=True)

plates = {}
for path in sorted(glob.glob(base + "(*).tif")):
    name = path[len(base) + 1:-5]
    # tiffsep plates are 8-bit grey where 0 = full ink; invert so ink is bright.
    plates[name] = ImageOps.invert(Image.open(path).convert("L"))
composite = Image.open(base + ".tif").convert("RGB")

W, H = composite.size
checks = []
def check(label, ok):
    checks.append(ok)
    print(("PASS  " if ok else "FAIL  ") + label)

check("plates found: " + ", ".join(plates), all(p in plates for p in ["Cyan", "Magenta", "Yellow", "Black", "Foil"]))

# Registration marks: the top-left corner area outside the bleed must have ink on every plate.
corner = (0, 0, int(W * 0.2), int(H * 0.13))
check("registration marks on every plate", all(p.crop(corner).getextrema()[1] > 200 for p in plates.values()))

# Rules text sits in the lower part of the card. Where K is solid (text), C/M/Y must equal the
# surrounding paper tint (no text shapes): compare max ink under text vs. the box background.
box = (int(W * 0.25), int(H * 0.60), int(W * 0.75), int(H * 0.78))
k = pixels(plates["Black"].crop(box))
text_px = [i for i, v in enumerate(k) if v > 230]
for ch in ["Cyan", "Magenta", "Yellow"]:
    data = pixels(plates[ch].crop(box))
    paper = max(set(data), key=data.count)  # the rules-box paper tint: the most common value
    under = [data[i] for i in text_px]
    worst = max(under) if under else 0
    # Overprinting black leaves the paper tint untouched under the text: no text shapes, no knockout.
    check(f"black text not in {ch} plate (paper tint {paper}, under text max {worst})", worst <= paper + 3 and min(under) >= paper - 3)
foil = plates.get("Foil")
if foil:
    # Ignore the marks area (every plate carries registration marks); look at the bleed box only.
    bleed = (int(W * 0.118), int(H * 0.093), int(W * 0.882), int(H * 0.907))  # just inside the bleed edge, where crop marks start
    trim = (int(W * 0.146), int(H * 0.114), int(W * 0.854), int(H * 0.886))
    inner = foil.crop(bleed).point(lambda v: 255 if v > 40 else 0).getbbox()
    bbox = inner and (inner[0] + bleed[0], inner[1] + bleed[1], inner[2] + bleed[0], inner[3] + bleed[1])
    inside = bbox and bbox[0] >= trim[0] and bbox[1] >= trim[1] and bbox[2] <= trim[2] and bbox[3] <= trim[3]
    check(f"foil ink only inside the trim (ink bounds {bbox})", bool(inside))

# Montage: composite first, then each plate tinted in its ink colour.
tints = {"Cyan": (0, 160, 230), "Magenta": (230, 0, 140), "Yellow": (240, 200, 0), "Black": (20, 20, 20), "Foil": (190, 150, 60)}
tiles = [("Composite", composite)]
for name, plate in plates.items():
    ink = tints.get(name, (90, 90, 90))
    tiles.append((name, ImageOps.colorize(plate, (255, 255, 255), ink)))
label_h = 40
sheet = Image.new("RGB", (W * len(tiles) + 20 * (len(tiles) + 1), H + label_h + 40), (48, 48, 48))
draw = ImageDraw.Draw(sheet)
for i, (name, tile) in enumerate(tiles):
    x = 20 + i * (W + 20)
    sheet.paste(tile, (x, label_h + 20))
    draw.text((x, 18), name + (" plate" if name != "Composite" else ""), fill=(240, 240, 240))
sheet.save(os.path.join(out, "plates.png"))
print(f"\n{sum(checks)}/{len(checks)} checks passed; montage: {os.path.join(out, 'plates.png')}")
sys.exit(0 if all(checks) else 1)
