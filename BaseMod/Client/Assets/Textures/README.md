The `Blocks/` directory contains textures used by Base's placeable blocks. The
client build copies `Assets/` next to the Base client plugin DLL; missing or
unreadable block textures use solid-color fallbacks. Optional `<name>.png` files
directly in `Assets/Textures/` override matching packaged `Blocks/<name>.png`
files. Existing overrides in `Textures/` next to the plugin DLL are also
supported, after the new overrides.