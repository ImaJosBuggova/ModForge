The `block/` directory contains textures used by Base's placeable blocks. The
client build copies this folder next to the Base client plugin DLL; missing or
unreadable block textures use solid-color fallbacks. Optional root-level
`<name>.png` files override the matching packaged `block/<name>.png`.