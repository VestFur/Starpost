#!/usr/bin/env python3
"""Generate MSIX logo assets for the Starpost isolation prototype from the
official star icon. Output: Installer/Msix/Assets/*.png (deterministic)."""
from __future__ import annotations
import hashlib
import os
import sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
DEFAULT_SRC = os.path.join(REPO, "assets", "Star-large.png")
OUT_DIR = os.path.join(HERE, "Assets")
BG = (11, 23, 48, 255)  # #0B1730, same as VisualElements BackgroundColor


def make_icon(src: Image.Image, size: int, background, icon_size: int) -> Image.Image:
    canvas = Image.new("RGBA", (size[0], size[1]), background)
    icon = src.resize((icon_size, icon_size), Image.Resampling.LANCZOS)
    offset = ((size[0] - icon_size) // 2, (size[1] - icon_size) // 2)
    canvas.alpha_composite(icon, offset)
    return canvas


def main() -> int:
    src_path = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_SRC
    out_dir = sys.argv[2] if len(sys.argv) > 2 else OUT_DIR
    os.makedirs(out_dir, exist_ok=True)
    src = Image.open(src_path).convert("RGBA")
    if src.size != (256, 256):
        raise SystemExit(f"unexpected source icon size: {src.size}")
    specs = {
        # name: (canvas (w,h), background, icon size)
        "StoreLogo.png": ((50, 50), (0, 0, 0, 0), 50),
        "Square44x44Logo.png": ((44, 44), (0, 0, 0, 0), 44),
        "Square150x150Logo.png": ((150, 150), (0, 0, 0, 0), 150),
        "Square310x310Logo.png": ((310, 310), (0, 0, 0, 0), 310),
        "Wide310x150Logo.png": ((310, 150), BG, 120),
        "SplashScreen.png": ((620, 300), BG, 180),
    }
    for name, (size, background, icon_size) in specs.items():
        img = make_icon(src, size, background, icon_size)
        path = os.path.join(out_dir, name)
        img.save(path, "PNG", optimize=True)
        digest = hashlib.sha256(open(path, "rb").read()).hexdigest()
        print(f"{name} {size[0]}x{size[1]} {os.path.getsize(path)}B sha256={digest}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())