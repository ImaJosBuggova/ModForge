import json
import shutil
import sqlite3
import subprocess
import time
import unittest
from xml.sax.saxutils import escape

from test_server_tracking import ROOT, ServerFixture, receive, send_packet


class CraftingTests(ServerFixture):
    def test_external_mod_recipe_and_durable_output(self):
        self.stop_server()
        project = self.directory / "RecipePlugin"
        project.mkdir()
        server_project = escape(str(ROOT / "ModForge.Server" / "ModForge.Server.csproj"))
        (project / "RecipePlugin.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{server_project}" AdditionalProperties="BuildBaseMods=false" /></ItemGroup>
</Project>''')
        (project / "Recipe.cs").write_text('''using ModForge.Server;
using ModForge.Core.Network;
public sealed class CustomRecipe : Recipe
{
    public override string Id => "example:sword";
    public override string OutputItemId => "base:sword";
    public override int DurationMs => 100;
    public override RecipeIngredient[] Ingredients => [new("base:dirt", 2)];
}''')
        result = subprocess.run(["dotnet", "build", str(project / "RecipePlugin.csproj"), "-v:q",
                                 "-p:BuildBaseMods=false"], capture_output=True, text=True, timeout=120)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        plugin = self.directory / "Mods" / "Example"
        plugin.mkdir(parents=True)
        shutil.copy2(project / "bin" / "Debug" / "net10.0" / "RecipePlugin.dll", plugin)
        self.start_server()
        client, _, _ = self.connect("ModCrafter")
        receive(client, 10)
        catalog = json.loads(receive(client, 23))
        self.assertIn("example:sword", [recipe["Id"] for recipe in catalog])
        send_packet(client, 23, json.dumps("example:sword").encode())
        self.assertEqual(json.loads(receive(client, 24))["DurationMs"], 100)
        receive(client, 10)
        self.assertEqual(json.loads(receive(client, 24))["Message"], "Crafting complete.")
        with sqlite3.connect(self.database) as db:
            player_id = db.execute("SELECT Id FROM Players WHERE Username='ModCrafter'").fetchone()[0]
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:dirt'", (player_id,)).fetchone()[0], 18)
            self.assertEqual(db.execute("SELECT COUNT(*) FROM InventorySlots WHERE PlayerId=? AND ItemId='base:sword' AND Durability=100", (player_id,)).fetchone()[0], 2)

    def test_reflected_recipes_delayed_atomic_crafting(self):
        client, _, _ = self.connect("Crafter")
        receive(client, 10)
        catalog = json.loads(receive(client, 23))
        recipes = {recipe["Id"]: recipe for recipe in catalog}
        self.assertTrue({"base:planks", "base:stick", "base:sword", "base:shovel", "base:axe", "base:bow", "base:arrow"} <= recipes.keys())
        self.assertEqual(recipes["base:planks"]["Ingredients"], [{"ItemId": "base:log", "Count": 1}])
        self.assertEqual(recipes["base:planks"]["OutputCount"], 4)
        self.assertEqual(recipes["base:stick"]["Ingredients"], [{"ItemId": "base:planks", "Count": 2}])
        self.assertEqual(recipes["base:stick"]["OutputCount"], 4)
        self.assertEqual(recipes["base:axe"]["Ingredients"], [{"ItemId": "base:stick", "Count": 2}, {"ItemId": "base:stone", "Count": 3}])
        with sqlite3.connect(self.database) as db:
            player_id = db.execute("SELECT Id FROM Players WHERE Username='Crafter'").fetchone()[0]
            db.execute("INSERT INTO InventorySlots (PlayerId, Slot, ItemId, Count) VALUES (?, 20, 'base:log', 2)", (player_id,))

        def request(recipe_id):
            send_packet(client, 23, json.dumps(recipe_id).encode())

        def status():
            return json.loads(receive(client, 24))

        request("unknown:recipe")
        self.assertIn("rejected", status()["Message"])
        start = time.monotonic()
        request("base:planks")
        self.assertEqual(status()["DurationMs"], 1000)
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND Slot=20", (player_id,)).fetchone()[0], 2)
        request("base:planks")
        self.assertIn("Already crafting", status()["Message"])
        receive(client, 10)
        self.assertEqual(status()["Message"], "Crafting complete.")
        self.assertGreaterEqual(time.monotonic() - start, 0.9)
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:log'", (player_id,)).fetchone()[0], 1)
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:planks'", (player_id,)).fetchone()[0], 4)

        request("base:stick")
        self.assertEqual(status()["DurationMs"], 1000)
        receive(client, 10)
        self.assertEqual(status()["Message"], "Crafting complete.")
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:planks'", (player_id,)).fetchone()[0], 2)
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:stick'", (player_id,)).fetchone()[0], 4)

        request("base:planks")
        self.assertEqual(status()["DurationMs"], 1000)
        with sqlite3.connect(self.database) as db:
            db.execute("UPDATE InventorySlots SET Count=9999 WHERE PlayerId=? AND ItemId='base:planks'", (player_id,))
            db.execute("UPDATE InventorySlots SET Count=2 WHERE PlayerId=? AND ItemId='base:log'", (player_id,))
            for slot in range(30):
                db.execute("INSERT OR IGNORE INTO InventorySlots (PlayerId, Slot, ItemId, Count) VALUES (?, ?, 'full:item', 9999)",
                           (player_id, slot))
        self.assertIn("failed", status()["Message"])
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:log'", (player_id,)).fetchone()[0], 2)
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:planks'", (player_id,)).fetchone()[0], 9999)
            db.execute("DELETE FROM InventorySlots WHERE PlayerId=? AND ItemId='full:item'", (player_id,))
        request("base:planks")
        self.assertEqual(status()["DurationMs"], 1000)
        client.close()
        self.clients.remove(client)
        time.sleep(1.2)
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:log'", (player_id,)).fetchone()[0], 2)
            self.assertEqual(db.execute("SELECT Count FROM InventorySlots WHERE PlayerId=? AND ItemId='base:planks'", (player_id,)).fetchone()[0], 9999)


if __name__ == "__main__":
    unittest.main()
