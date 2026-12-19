# Base mod

Base is distributed as two separate plugins. Build `ModForge.Client` and
`ModForge.Server` normally; each build places its Base DLL in its output
`Mods/Base` directory. Publish also copies these files to `Mods/Base`. Keep
those directories with the corresponding executable when distributing it.
The client and server also load DLLs directly in `Mods` or in its immediate
subdirectories, relative to their working directory. Plugins are trusted code.
The server plugin's generators are kept in `Server/WorldGen`.

## Source layout

- `Client/` contains the client plugin, including `Blocks.cs`, items and entities.
  These types use client and graphics APIs, so they belong to the client project.
- `Server/` contains server block definitions and the world generators compiled
  into the server plugin.
- `Textures/` contains optional PNG files copied next to the client plugin DLL.

Select `BaseWorldGen` when creating a world. Existing
`ModForge.Server.World.BaseWorldGen.worldgen` markers and Base block type names
remain compatible. A server without the generator reports which mod is missing;
clients without Base use the built-in basic block as a fallback. With Base
installed, unknown blocks fall back to Base stone.

Place optional `grass.png`, `dirt.png`, and `stone.png` in the source
`BaseMod/Textures` directory before building, or next to the installed client DLL in
`Mods/Base/Textures`. Each image covers all faces of its block. Missing or
unreadable textures use generated solid colors. All clients should install the
same mods; there is no mod negotiation.

The deterministic terrain has a level spawn at `(0, 1, 0)`. Building the client
also builds the local server; published clients include it in `LocalServer`.

## Items

The Base client plugin supplies a survey tool, world clock, position signal,
sword, bow and arrows. New inventories include a sword, bow and 20 arrows;
operators can use `/give base:sword`, `/give base:bow` and `/give base:arrow 20`
in existing worlds. Left-click attacks or fires the selected bow. Right-click
with an empty slot heals a nearby player. Bow hits are server-validated and
instantaneous; the moving arrow is a visual effect, not a ballistic projectile.
Select a hotbar slot with the number keys or mouse wheel, then use the bound
Use action (right mouse by default). The survey tool reports the targeted block;
the clock reports the server-synchronized world time; the signal sends the
client's position as a normal chat message. Signal coordinates are not verified
by the server and should not be treated as authoritative.

Client plugins define concrete `Item` classes with public parameterless
constructors. The loader discovers them automatically via reflection. Reference
the client and MonoGame assemblies and put the plugin DLL in a client `Mods`
directory or one of its immediate children. For example:

```csharp
using Microsoft.Xna.Framework;
using ModForge.Client.Items;
using ModForge.Client.Scenes;

public sealed class MyItem : Item
{
	public override string Id => "example:my_item";
	public override string Name => "My item";
	public override string Icon => "M";
	public override Color Color => Color.Teal;
	public override void Use(GameScene scene) => scene.Chat.AddMessage("Item used.");
}
```

IDs are case-sensitive and must be unique; use a mod-specific prefix. Names and
icons must be nonempty. Discovery is deterministic by assembly and type name;
duplicate IDs are skipped. `IItemProvider` and `ItemRegistry` were removed.
An operator can put an item into inventory with `/give example:my_item` or
`/give <player name> example:my_item 2`. The HUD uses text icons and a color,
not item textures.
`Use` runs on the client game thread with the current scene and is called only
while gameplay is active. `ItemActions.SendChat` sends ordinary non-command chat
through the existing server protocol. Mods are trusted code, not sandboxed.

Inventory slots and counts are server-authoritative and persist with the world;
players can swap their own slots. There is no acquisition, durability, crafting,
equipment, mod negotiation, or server-side item-definition registry. The use
callback cannot make a server-authoritative change to health, combat, or blocks.
Existing attacks remain independent of the selected item. Client-side world
changes or forged packets are not authoritative item behavior.

Trusted server mods can use `Server.Inventory.SetSlot` or `Server.Inventory.Give`
to grant items. Client-side item use callbacks are not authoritative; meaningful
world-changing effects require separate server-side validation.

## Placeable Blocks

Concrete client `Block` classes are discovered as inventory items. A server mod
can make one placeable by adding a parameterless `ModBlock` subclass whose
`BlockType` is the client class's full name. Override `MaxHealth` to change the
default of 20. Both client and server mods must be installed. Existing Base dirt,
grass and stone definitions follow this pattern.