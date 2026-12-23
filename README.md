# ModForge

ModForge is an early multiplayer 3D block-world prototype. The client uses
MonoGame DesktopGL; a separate server generates chunks, accepts TCP connections,
and stores worlds and player data in SQLite.

The long-term vision is an extensible sandbox with block worlds, mod-provided
content, and players who remain asleep in the world after disconnecting. This is
a goal, not a description of completed features.

## Repository

- [ModForge.Client](ModForge.Client/README.md): client, rendering, physics and UI.
- [ModForge.Server](ModForge.Server/README.md): server, worlds and persistence.
- [ModForge.Core](ModForge.Core/README.md): shared protocols and configuration.
- [BaseMod](BaseMod/README.md): client and server plugins, textures and generators.
- [tests](tests/README.md): integration tests and focused .NET probes.
- `.vscode`: build and debug configurations.

## Requirements

- .NET 10 SDK.
- A graphical session with DesktopGL/OpenGL, SDL2 and OpenAL for the client.
- The **Orbitron** font, installed where the MonoGame content builder can find
  it. The font definition is in `ModForge.Client/Content/Orbitron.spritefont`,
  but the font itself is not included.
- Python 3 to run the integration tests.

On Arch Linux:

```bash
sudo pacman -S dotnet-sdk sdl2 openal mesa
```

Check the SDK with `dotnet --list-sdks`. Install Orbitron separately and refresh
the font cache with `fc-cache -f`; `fc-match Orbitron` can help check its
availability. The first client build also restores NuGet packages and the
MonoGame content tools listed in `ModForge.Client/.config/dotnet-tools.json`.

## Running

Start a standalone server from the repository root:

```bash
cd ModForge.Server
dotnet run
```

Choose an existing save or create one and select `BaseWorldGen`, `FlatWorldGen`
or `SingleBlockGen`. The server listens on TCP port **7777** on all interfaces
by default. Its working directory contains `settings.json`, created on first
run; set `Port` before starting the server. Use `/quit` to stop it. Other
non-command console lines are broadcast as chat.

In another terminal:

```bash
cd ModForge.Client
dotnet run
```

Enter a name and select **Multiplayer** to connect; the local defaults are
`127.0.0.1` and `7777`. For **Singleplayer**, select or create a world and the
client starts a local server automatically. **Exit world** saves and returns to
the world list. A loading screen waits for the 27 chunks nearest the player's
saved position; the remaining chunks stream in during play. Building the
client also builds the local server.

Development saves are in `ModForge.Server/Saves`; published singleplayer saves
are in the user configuration directory under `ModForge/Saves`. Running from a
different working directory changes the relative `Saves`, `Mods`, and
`settings.json` paths.

This prototype has no authentication or encryption, and movement validation
does not prevent all cheating. Use it only on a trusted network; do not expose
it to the public internet. Names and operator privileges are not protected by
passwords.

## Gameplay

- Move with WASD, sprint with left Shift, jump with Space and look with the
  mouse. Number keys 1–0 or the mouse wheel select a hotbar slot.
- Left-click attacks or mines. Right-click places a selected block or uses an
  item; an empty hand heals a nearby player. Gravity and block collisions are
  simulated locally and movement is validated by the server.
- Tab opens the inventory with 30 storage slots and seven equipment slots.
  Click or drag items to move or swap them. Only matching registered equipment
  fits equipment slots. Ordinary stacks hold up to 9999 items; durable items
  and equipment occupy one slot each.
- The **Crafting** tab lists recipes for which the storage inventory has the
  ingredients and output space. Click **Craft** and wait for its timer. The server verifies
  ingredients and output space again on completion and updates the inventory
  atomically. A disconnect cancels an unfinished craft without consuming items;
  changing the inventory can also make a pending craft fail.
- Escape opens the in-game menu. Settings include key bindings, mouse
  sensitivity, render distance, VSync and sun shadows. Settings are persisted under
  `ModForge/client-settings.json` in the user configuration directory.
  Render distance applies equally in all three chunk dimensions; high values
  can substantially increase loading time, memory use and world storage.
- Enter opens chat. Operators can use `/help`, `/give`, `/time get`,
  `/time set`, `/weather get`, `/weather set`, `/summon sheep` and `/tp`.
  The server console can grant operator status with `/op <name>`. Singleplayer
  grants it automatically.
- A living player remains as a sleeping body on disconnect. Look at one within
  five blocks and press F to inspect its inventory read-only.
- Players begin with 20 health. Damage, healing, fall damage, death and respawn
  are server-controlled and health is saved with the world.

BaseMod's world generator creates plains, forests, deserts and mountains with
different terrain and vegetation. Low-lying areas fill with water, which flows
when the surrounding terrain changes. Existing saved chunks are not
regenerated, so terrain at the edge of an older save may have abrupt transitions.
Exposed water surfaces sit slightly below the block top. Base water is tinted by
the BaseWorldGen biome at its coordinates. The current
generator has plains, forests, deserts and mountains, not swamp or ocean biomes.
At night, stars rotate with the synchronized world time.
Terrain uses local ambient occlusion and dynamic sun shadows. The shadow map
covers an 80-block radius in light space around the camera, includes batched opaque and cutout
blocks, filters shadow edges to reduce shimmer, and can be disabled in Video settings. Water and non-batched objects
do not cast shadows. Client-side skylight spreads through openings and fades over
eight blocks; it uses the loaded surface geometry, so lighting near unloaded chunks
or hidden terrain is approximate. Lighting uses progressively coarser samples
throughout the render distance. Daylight changes are applied in the terrain shader
without rebuilding meshes; distant lighting is approximate. Video > Display offers
resolution and windowed, borderless or fullscreen modes. Linux users can select a
GPU for the next launch and see the active OpenGL renderer; GPU offload depends on
driver and system support. The DesktopGL shader is checked in as
`ModForge.Client/Rendering/SunShadows.mgfxo`; regenerate it from
`SunShadows.fx` with the MonoGame effect compiler when changing the shader
(the compiler requires Wine on Linux).
The strongest visible local light at each terrain-face sample also contributes a
colored, view-dependent specular highlight, including at night. Local-light
visibility and lighting LOD use the same approximation as diffuse light.
The highlight uses the source color and intensity and fades linearly to zero at
its radius. Bright highlights preserve the light's color, and direct sun highlights
fade with sky visibility in caves.

BaseMod supplies blocks, trees, a survey tool, clock, position signal, sword,
shovel, axe, bow and arrows. Shovels are effective on loose blocks and axes on
wood; tools wear out with use. Bow hits are validated immediately by the server;
the visible flying arrow is a visual effect. The Base recipes produce planks,
swords, shovels, axes, bows and arrows using logs, planks, sticks and stone.

The server stores generated 16-block chunks and block health in each world's
`data.db`. It manages a 24-minute day/night cycle and persistent clear or rainy
weather. Time does not advance while the server is stopped. Rain currently
passes through shelters.

## Mods and recipes

Client and server load DLLs from `Mods` and its immediate subdirectories at
startup. The **Mods** menu enables or disables discovered client mods; it does
not install or delete them. Disabled IDs are stored in
`Mods/.modforge-disabled.json`. Client and server share that state only if they
load the same directory. Restart a running game or server to apply changes.
Plugins are trusted code. There is no mod negotiation; install matching mods on
the client and server.

BaseMod builds into the corresponding `Mods/Base` directories. Texture
placement, item definitions and other modding details are documented in
[BaseMod](BaseMod/README.md). Mods can supply client items, blocks, entities and
weather, and server-side blocks, generators, entities, weather and recipes.

Define a server recipe by deriving from `Recipe` with a public parameterless
constructor. The server discovers it via reflection and sends the catalog to
clients:

```csharp
using ModForge.Core.Network;
using ModForge.Server;

public sealed class MyRecipe : Recipe
{
    public override string Id => "example:tool";
    public override string OutputItemId => "example:tool";
    public override int OutputCount => 1;
    public override int DurationMs => 2000;
    public override RecipeIngredient[] Ingredients => [new("base:planks", 2)];
}
```

IDs are case-sensitive and recipe IDs must be unique. Durations are 1–600000 ms,
and recipes require 1–32 distinct ingredients. Ingredients are consumed from
storage, not equipment; items with durability are not ingredients. The client
mod must also provide the output item if it needs its name or model displayed.
Durable and equipment outputs require matching server registrations.

### Weather mods

Define a server `WeatherType` with a unique ID and a public parameterless
constructor. A client `IWeatherEffect` marked with the same
`[WeatherEffect("mod:id")]` is discovered by reflection. Effects implement
`Update`, `Draw` and `Dispose`; they can accept a `GraphicsDevice` constructor.
The server will not open a saved world whose weather type is unavailable.

## Stats and networking

`ModForge.Core.StatCollection` stores named, typed stats. `Add<T>` registers a
stat, `Get<T>(name).Value` accesses it, and `StatChanged` fires on changes.
Players use integer `Health` and `MaxHealth`; tool durability is stored
separately in inventory slots.

TCP messages have a one-byte code, a two-byte little-endian payload length and
up to 65535 payload bytes. Client and server should be updated together. The
main packet codes are:

| Direction | Codes | Contents |
| --- | --- | --- |
| Client → server | 0–6 | Login, chunks, transform, attack, land, respawn, correction acknowledgement |
| Client → server | 8, 10–11 | Chat, inventory operation, inspect sleeper |
| Client → server | 14–16 | Combat, render distance, selected hotbar slot |
| Client → server | 18, 22–23 | Block interaction, chunk unload, JSON recipe ID request |
| Client → server | 25–26 | Predicted block interaction and arrow shot |
| Server → client | 0–7 | Chat, chunk, player state/removal, health, spawn, correction, time |
| Server → client | 9–14 | Weather, inventory, sleeper state/removal, arrow event |
| Server → client | 17 | Player hit feedback |
| Server → client | 19–21 | Block update, entity state/removal |
| Server → client | 23–24 | JSON recipe catalog and crafting status |
| Server → client | 25–26 | Predicted interaction confirmation or rejection |

Client movement is predicted locally; the server validates speed, jump height
and paths against world blocks. A rejected movement is corrected to the last
accepted position. Network delay and unloaded or changing chunks can still
cause corrections.
Block predictions are reconciled with the server's confirmed state. A successful
break includes newly exposed adjacent blocks in the same response; concealed
blocks are not sent in advance.

## Verification

```bash
dotnet build ModForge.Server/ModForge.Server.csproj
dotnet build ModForge.Client/ModForge.Client.csproj
python -m unittest discover -s tests -v
```

See [tests/README.md](tests/README.md) for targeted client probes and their
graphics requirements.
