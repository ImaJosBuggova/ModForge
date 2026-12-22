The `Blocks/` directory contains textures used by Base's placeable blocks. The
client build copies `Assets/` next to the Base client plugin DLL; missing or
unreadable block textures use solid-color fallbacks. Optional `<name>.png` files
directly in `Assets/Textures/` override matching packaged `Blocks/<name>.png`
files. Existing overrides in `Textures/` next to the plugin DLL are also
supported, after the new overrides.
## Normal maps

`Blocks/<name>_n.png` is the tangent-space normal map (green up) for
`Blocks/<name>.png`. Regenerate them with
`python3 BaseMod/tools/generate_normal_maps.py` (requires Pillow). A normal map
is only read from the directory of the albedo actually in use, so an override
stays flat unless it ships its own `<name>_n.png`. Animated water has none.
Mods can use `NormalMaps.Load` or `NormalMaps.Register`. Relief is visible in
direct sunlight, including when sun shadows are disabled.

## Physical materials

`<name>_s.png` next to the active albedo supplies linear material data: red is
roughness (0 smooth, 255 rough), green is metallic (0 dielectric, 255 metal),
and blue is dielectric reflectivity (128 corresponds to F0 = 0.04). Missing
maps use a rough dielectric material. The terrain shader combines these maps
with normal maps, sunlight, shadows and an approximate ambient sky term; it
does not provide environment reflections. Mods can use `SpecularMaps.Load` or
`SpecularMaps.Register`. Generate the Base maps with
`python3 BaseMod/tools/generate_specular_maps.py` (requires Pillow).
High, medium and low texture quality use the original, half and quarter
dimensions of each material map respectively (capped by the albedo size).
