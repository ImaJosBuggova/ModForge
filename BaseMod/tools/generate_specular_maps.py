#!/usr/bin/env python3
"""Generate RGB roughness, metallic and reflectivity maps for Base blocks."""
from pathlib import Path

from PIL import Image, ImageFilter

BLOCKS = Path(__file__).resolve().parent.parent / "Client" / "Assets" / "Textures" / "Blocks"
MATERIALS = {
    "andesite": (205, 0), "bricks": (195, 0), "cobblestone": (215, 0),
    "dirt": (225, 0), "granite": (175, 0), "grass_block_side": (220, 0),
    "grass_block_top": (220, 0), "gravel": (220, 0), "iron_block": (75, 255),
    "oak_leaves": (185, 0), "oak_log": (205, 0), "oak_log_top": (205, 0),
    "oak_planks": (195, 0), "sand": (230, 0), "sandstone": (210, 0),
    "snow": (200, 0), "stone": (205, 0),
}


def generate(name, roughness, metallic):
    source = Image.open(BLOCKS / f"{name}.png").convert("L").resize((256, 256), Image.Resampling.LANCZOS)
    source = source.filter(ImageFilter.GaussianBlur(1))
    # Subtle variation in roughness follows the texture; the other channels stay constant.
    rough = source.point(lambda value: max(0, min(255, round(roughness + (128 - value) * 0.18))))
    metal = Image.new("L", source.size, metallic)
    reflectivity = Image.new("L", source.size, 128)
    result = Image.merge("RGB", (rough, metal, reflectivity))
    result.info.clear()
    result.save(BLOCKS / f"{name}_s.png", optimize=True)


if __name__ == "__main__":
    for texture, settings in MATERIALS.items():
        generate(texture, *settings)
        print(f"{texture}_s.png")
