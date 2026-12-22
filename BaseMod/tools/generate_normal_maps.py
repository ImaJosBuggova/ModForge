#!/usr/bin/env python3
"""Generate <name>_n.png tangent-space normal maps from Base block textures.

Green points up in the image (OpenGL convention). Requires Pillow.
"""
import math
from pathlib import Path

from PIL import Image, ImageFilter

BLOCKS = Path(__file__).resolve().parent.parent / "Client" / "Assets" / "Textures" / "Blocks"
SIZE = 256

# name: (steepest tilt in degrees, height follows brightness: 1, or opposes it: -1)
TEXTURES = {
    "andesite": (40, -1),  # light mortar around darker stones
    "bricks": (45, -1),  # light mortar around darker bricks
    "cobblestone": (45, 1),
    "dirt": (32, 1),
    "granite": (45, 1),
    "grass_block_side": (32, 1),
    "grass_block_top": (25, 1),
    "gravel": (42, 1),
    "iron_block": (18, 1),
    "oak_leaves": (30, 1),
    "oak_log": (35, 1),
    "oak_log_top": (20, 1),
    "oak_planks": (35, 1),
    "sand": (14, 1),
    "sandstone": (22, -1),  # light veins are cracks
    "snow": (12, 1),
    "stone": (30, 1),
}


def generate(name, max_tilt, sign):
    image = Image.open(BLOCKS / f"{name}.png").convert("RGBA").resize((SIZE, SIZE), Image.LANCZOS)
    alpha = image.getchannel("A").tobytes()
    gray = image.convert("L").tobytes()
    opaque = [g for g, a in zip(gray, alpha) if a >= 128]
    mean = round(sum(opaque) / len(opaque))
    filled = bytes(g if a >= 128 else mean for g, a in zip(gray, alpha))

    # Blur a 3x3 tiling so the filter wraps around the texture edges.
    tile = Image.frombytes("L", (SIZE, SIZE), filled)
    tiled = Image.new("L", (SIZE * 3, SIZE * 3))
    for x in range(3):
        for y in range(3):
            tiled.paste(tile, (x * SIZE, y * SIZE))
    height = tiled.filter(ImageFilter.GaussianBlur(1.5)).crop((SIZE, SIZE, SIZE * 2, SIZE * 2)).tobytes()

    # The grass fringe and dirt bottom of the side texture must not wrap into each other.
    wrap_y = name != "grass_block_side"

    def at(x, y):
        y = y % SIZE if wrap_y else min(max(y, 0), SIZE - 1)
        return sign * height[y * SIZE + x % SIZE]

    slopes = []
    for y in range(SIZE):
        for x in range(SIZE):
            dx = (at(x + 1, y - 1) + 2 * at(x + 1, y) + at(x + 1, y + 1)
                  - at(x - 1, y - 1) - 2 * at(x - 1, y) - at(x - 1, y + 1))
            dy = (at(x - 1, y + 1) + 2 * at(x, y + 1) + at(x + 1, y + 1)
                  - at(x - 1, y - 1) - 2 * at(x, y - 1) - at(x + 1, y - 1))
            slopes.append((dx, dy))

    # Scale per texture so low-contrast art still gets visible, but bounded, relief.
    magnitudes = sorted(math.hypot(dx, dy) for dx, dy in slopes)
    reference = max(magnitudes[int(len(magnitudes) * 0.98)], 1.0)
    scale = math.tan(math.radians(max_tilt)) / reference
    limit = math.tan(math.radians(max_tilt))

    pixels = bytearray()
    for (dx, dy), a in zip(slopes, alpha):
        nx, ny = (-dx * scale, dy * scale) if a >= 128 else (0.0, 0.0)
        clamp = min(1.0, limit / max(math.hypot(nx, ny), 1e-9))
        nx, ny = nx * clamp, ny * clamp
        length = math.sqrt(nx * nx + ny * ny + 1.0)
        pixels.extend(round((component / length * 0.5 + 0.5) * 255) for component in (nx, ny, 1.0))
    Image.frombytes("RGB", (SIZE, SIZE), bytes(pixels)).save(BLOCKS / f"{name}_n.png", optimize=True)


if __name__ == "__main__":
    for texture, settings in TEXTURES.items():
        generate(texture, *settings)
        print(f"{texture}_n.png")
