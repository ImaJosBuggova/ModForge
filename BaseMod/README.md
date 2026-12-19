# Base mod

Base is distributed as two separate plugins. Build `ModForge.Client` and
`ModForge.Server` normally; each build places its Base DLL in its output
`Mods/Base` directory. Publish also copies these files to `Mods/Base`. Keep
those directories with the corresponding executable when distributing it.
The client and server also load DLLs directly in `Mods` or in its immediate
subdirectories, relative to their working directory. Plugins are trusted code.
The server plugin's generators are kept in `Server/WorldGen`.

## Source layout

- `Client/` contains the client plugin, including one file per block in
  `Blocks/`, items, entities, and the block textures in `Textures/`. These types
  use client and graphics APIs, so they belong to the client project.
- `Server/` contains server block definitions and the world generators compiled
  into the server plugin.

Select `BaseWorldGen` when creating a world. New saves use the
`BaseMod.Server.BaseWorldGen.worldgen` marker. Existing
`ModForge.Server.World.BaseWorldGen.worldgen` markers and old Base block type
names remain compatible. A server without the generator reports which mod is
missing; clients without Base use the built-in basic block as a fallback. With
Base installed, unknown blocks fall back to Base stone.

The textures under `Client/Textures/block/` are copied next to the client plugin
DLL in `Mods/Base/Textures/block/` and used by matching Base blocks. Grass uses
separate tinted top, side, and dirt textures; dirt, stone, cobblestone, sand, gravel,
bricks, granite, and andesite use single-texture full-block images. Optional
root-level `<name>.png` files take precedence over matching packaged
`block/<name>.png` files. Missing or unreadable textures use generated solid
colors. All clients should install the same mods; there is no mod negotiation.

The deterministic terrain has a level spawn at `(0, 1, 0)`. Building the client
also builds the local server; published clients include it in `LocalServer`.

## Items

The Base client plugin supplies a survey tool, world clock, position signal,
sword, shovel, axe, bow and arrows. New inventories include a sword, shovel,
axe, bow and 20 arrows; operators can use `/give base:sword`, `/give base:shovel`,
`/give base:axe`, `/give base:bow` and `/give base:arrow 20` in existing worlds.
The shovel removes four block health per hit from grass, dirt, sand and gravel,
and one from other blocks. The axe removes four block health per hit from logs
and planks. Both use the normal block health and mining cooldown. Each accepted
mining hit wears the equipped tool by one; it breaks at zero. A successful
sword melee hit also costs one durability and breaks the sword at zero.
Left-click attacks or fires the selected bow. Right-click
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
`/give <player name> example:my_item 2`. The inventory and HUD render the
item's 3D `Model` or its block model, with a text fallback.
`Use` runs on the client game thread with the current scene and is called only
while gameplay is active. `ItemActions.SendChat` sends ordinary non-command chat
through the existing server protocol. Mods are trusted code, not sandboxed.

Inventory slots, counts and remaining durability are server-authoritative and
persist with the world; players can swap their own slots. There is no crafting,
equipment or mod negotiation. The use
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
default of 20, or `MiningCategory` to classify blocks (default is `Default`;
`Loose` is suited to shovels and `Wood` to axes). Server mods can define a parameterless
`ModMiningTool` to set an item ID, effective category and damage per hit.
Override `MaxDurability` on both the server tool and matching client item to
enable wear and its indicator. The default zero means no durability. Durable
items occupy individual slots; matching client and server maxima must agree.
Other durable items can be registered using a `ModDurableItem` subclass; their
gameplay-specific wear must be implemented server-side.
Both client and server mods must be installed. Existing Base dirt, grass, and stone definitions follow this pattern. Additional
Base block item IDs are derived from their distinct client class names in the
`base` namespace.