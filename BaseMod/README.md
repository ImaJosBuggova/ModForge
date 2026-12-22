# Base mod

Base is distributed as two separate plugins. Build `ModForge.Client` and
`ModForge.Server` normally; each build places its Base DLL in its output
`Mods/Base` directory. Publish also copies these files to `Mods/Base`. Keep
those directories with the corresponding executable when distributing it.
The client and server also load DLLs directly in `Mods` or in its immediate
subdirectories, relative to their working directory. Plugins are trusted code.
The server plugin's generators are kept in `Server/WorldGen`.

## Source layout

- `Client/Blocks/`, `Client/Items/` and `Client/Entities/` contain client
  definitions, with one file per type. Client assets are in `Client/Assets/`,
  including block textures in `Assets/Textures/Blocks/`.
- `Server/Blocks/`, `Server/Items/`, `Server/Entities/` and `Server/Recipes/`
  contain the matching server definitions, with one file per type.
- `Server/WorldGen/` contains the server-side world generators.

Folders organize the source only; namespaces remain `BaseMod.Client` and
`BaseMod.Server` to keep existing saves, block IDs and mod discovery compatible.

Select `BaseWorldGen` when creating a world. New saves use the
`BaseMod.Server.BaseWorldGen.worldgen` marker. Existing
`ModForge.Server.World.BaseWorldGen.worldgen` markers and old Base block type
names remain compatible. A server without the generator reports which mod is
missing; clients without Base use the built-in basic block as a fallback. With
Base installed, unknown blocks fall back to Base stone.

The textures under `Client/Assets/Textures/Blocks/` are copied to
`Mods/Base/Assets/Textures/Blocks/` next to the client plugin DLL and used by matching Base blocks. Grass uses
separate tinted top, side, and dirt textures; dirt, stone, cobblestone, sand, gravel,
bricks, granite, and andesite use single-texture full-block images. Optional
`Assets/Textures/<name>.png` files take precedence over matching packaged
`Blocks/<name>.png` files. Legacy `Textures/<name>.png` overrides are still
supported, after the new overrides. Missing or unreadable textures use generated solid
colors. All clients should install the same mods; there is no mod negotiation.

`BaseWorldGen` creates deterministic plains, forests, deserts and mountains.
Forests have more trees, with oak, birch and spruce growing in plains and forests.
Grass, dandelions, poppies and cornflowers grow on exposed grass in those biomes.
Plants are non-solid cutouts; wood variants can be crafted into their matching
planks and sticks. Deserts contain sand and sandstone, while mountains
have gravel, stone and snow. Low terrain fills with water to sea level, with
sandy lake beds. Terrain has a level spawn at `(0, 1, 0)`.
Previously generated chunks remain unchanged, so boundaries against newly
generated vegetation or trees in existing saves may be abrupt; explore new chunks
or create a new world to see them. Building the client also
builds the local server; published clients include it in `LocalServer`.

Water sources are available as `base:water` (for example, `/give base:water`).
They flow downward and sideways over solid support in loaded chunks; flow
resumes when neighboring chunks load and drains after replacing the source
with a solid block. Water cannot be mined or targeted; blocks behind it can be.
Players can swim by holding jump. Still water is not continuously simulated;
nearby changes and newly loaded chunk boundaries wake the flow. Flow work is
limited per tick. Still and flowing water use animated texture frames; their
transparency is approximate. Their blue/green tint follows the BaseWorldGen
biome at each location, including in worlds using another generator.

## Items

The Base client plugin supplies a survey tool, world clock, position signal,
sword, shovel, axe, pickaxe, bow, arrows and seeds. Operators can use
`/give base:pickaxe` and `/give base:seeds` in existing worlds.
The shovel removes four block health per hit from grass, dirt, sand and gravel,
and one from other blocks. The axe removes four block health per hit from logs
and planks; the pickaxe removes four from stone, cobblestone, bricks, granite,
andesite, sandstone and iron blocks. They use the normal mining cooldown. Each
accepted mining hit wears the equipped tool by one; it breaks at zero. A successful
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
Held and dropped batched blocks and their icons reuse terrain face textures,
plant geometry, and `ICustomChunkBlock` geometry, including cutout transparency.
Held and dropped opaque or cutout blocks use the terrain shader and its normal and
specular maps. Held and dropped item models also receive local lighting; transparent
blocks use the terrain's simpler transparent-material path.
Mods can set `ItemPart.Texture` to use a texture on a model part and register its
normal and specular maps through `NormalMaps` and `SpecularMaps`.
`Use` runs on the client game thread with the current scene and is called only
while gameplay is active. `ItemActions.SendChat` sends ordinary non-command chat
through the existing server protocol. Mods are trusted code, not sandboxed.

Inventory slots, counts and remaining durability are server-authoritative and
persist with the world; players can swap their own slots and use registered
equipment. Right-click a stack to select half, then right-click another slot
to place one item; left-click places or merges the selection. Drag the selection
outside the inventory to drop it, or right-click outside to drop one.
Mined blocks and dropped inventory items fall under gravity, can be picked up
by approaching them, and despawn after three minutes. Breaking short grass
drops seeds; flowers break in one hit and drop themselves. Grass blocks drop dirt
and become dirt when a block is placed above them. Server mods can specify
`ModBlock.CoveredReplacementType` for this behavior. Torch subclasses can override
`LightColor`, `LightRadius` and `LightIntensity`. The use
callback cannot make a server-authoritative change to health, combat, or blocks.
Existing attacks remain independent of the selected item. Client-side world
changes or forged packets are not authoritative item behavior.

Trusted server mods can use `Server.Inventory.SetSlot` or `Server.Inventory.Give`
to grant items. Client-side item use callbacks are not authoritative; meaningful
world-changing effects require separate server-side validation.

## Crafting

The inventory's Crafting tab lists recipes with enough ingredients and output
space. The server checks and applies each recipe after its timer; disconnecting
before completion cancels the craft. One log makes four planks, and two planks
make four sticks. Swords use one stick and two stone; shovels use two sticks
and one stone; axes and pickaxes use two sticks and three stone. Three sticks make a bow,
and one stick plus one stone make four arrows.

Server mods add a public parameterless subclass of `ModForge.Server.Recipe`.
Override its unique `Id`, `OutputItemId`, `DurationMs`, and `Ingredients`, and
optionally `OutputCount`. Ingredients are `RecipeIngredient` values from
`ModForge.Core.Network`. The server discovers recipes via reflection and sends
them to the client. See the [main README](../README.md#mods-and-recipes) for an
example and the recipe limits. Provide the matching output item in the client
mod, and register durable or equipment items on the server.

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

## Particles

Client mods can call `scene.Particles.Spawn(...)` from blocks, items or other
game objects. A `ModForge.Client.Rendering.Particle` defines position,
velocity, acceleration, lifetime, start/end sizes and colors, an optional
texture, and an optional pixel source rectangle. Spawn returns `false` when the
16,384-particle limit is reached. The CPU simulates particles and the built-in
MonoGame shader draws billboard batches grouped by texture.

Blocks can implement `IParticleEmitter` to emit continuously; chunk loading,
removal and unloading register and unregister them automatically. Other objects
can use `AddEmitter` and `RemoveEmitter` explicitly. Emitters outside 48 blocks
of the camera are suspended. Override `Block.EmitBreakParticles` for custom
break effects; the default emits fragments from the block texture. Base's torch
uses an emitter at its flame offset.