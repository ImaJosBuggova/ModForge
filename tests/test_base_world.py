import json
import queue
import re
import shutil
import socket
import sqlite3
import struct
import subprocess
import tempfile
import threading
import time
import unittest
from pathlib import Path

from test_server_tracking import SERVER, receive, send_packet


class BaseWorldTests(unittest.TestCase):
    def test_base_plugin_from_working_directory_and_missing_plugin(self):
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            distribution = directory / "server"
            shutil.copytree(SERVER.parent, distribution)
            plugin = distribution / "Mods" / "Base" / "Base.Server.dll"
            plugin_bytes = plugin.read_bytes()
            plugin.unlink()
            save = directory / "World"
            save.mkdir()
            (save / "ModForge.Server.World.BaseWorldGen.worldgen").touch()
            with socket.socket() as reservation:
                reservation.bind(("127.0.0.1", 0))
                port = reservation.getsockname()[1]
            command = ["dotnet", str(distribution / SERVER.name), "--save", str(save), "--port", str(port)]
            missing = subprocess.run(command, cwd=directory, capture_output=True, text=True, timeout=15)
            self.assertNotEqual(missing.returncode, 0)
            self.assertIn("World generator 'ModForge.Server.World.BaseWorldGen' was not found", missing.stderr)

            mods = directory / "Mods" / "CustomBase"
            mods.mkdir(parents=True)
            (mods / "Base.Server.dll").write_bytes(plugin_bytes)
            client_mod = SERVER.parents[4] / "ModForge.Client" / "bin" / "Debug" / "net10.0" / "Mods" / "Base" / "Base.Client.dll"
            if client_mod.exists():
                shutil.copyfile(client_mod, mods / "Base.Client.dll")
            server = subprocess.Popen(command, cwd=directory, stdin=subprocess.PIPE,
                                      stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
            try:
                deadline = time.monotonic() + 15
                while True:
                    try:
                        with socket.create_connection(("127.0.0.1", port), timeout=1):
                            break
                    except OSError:
                        if server.poll() is not None or time.monotonic() >= deadline:
                            self.fail("Server did not start with the working-directory plugin")
                        time.sleep(0.05)
            finally:
                if server.poll() is None:
                    server.stdin.write("/quit\n")
                    server.stdin.flush()
                stdout, stderr = server.communicate(timeout=10)
            self.assertEqual(server.returncode, 0, stdout + stderr)
            if client_mod.exists():
                self.assertIn("Failed to load some types", stderr)

    def test_create_save_and_serve_persistent_base_chunks(self):
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            with socket.socket() as listener:
                listener.bind(("127.0.0.1", 0))
                port = listener.getsockname()[1]
            (directory / "settings.json").write_text(json.dumps({"Port": port}))
            server = subprocess.Popen(
                ["dotnet", str(SERVER)], cwd=directory, stdin=subprocess.PIPE,
                stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
            )
            lines = queue.Queue()
            reader = threading.Thread(target=lambda: [lines.put(line) for line in server.stdout], daemon=True)
            reader.start()
            client = None
            other_client = None
            try:
                server.stdin.write("N\nBaseWorld\n")
                server.stdin.flush()
                deadline = time.monotonic() + 15
                while True:
                    line = lines.get(timeout=max(0.1, deadline - time.monotonic()))
                    match = re.fullmatch(r"\[(\d+)\] BaseWorldGen\s*", line)
                    if match:
                        server.stdin.write(match.group(1) + "\n")
                        server.stdin.flush()
                        break
                while True:
                    try:
                        client = socket.create_connection(("127.0.0.1", port), timeout=1)
                        break
                    except OSError:
                        if server.poll() is not None or time.monotonic() >= deadline:
                            self.fail("Server did not start")
                        time.sleep(0.05)

                save = directory / "Saves" / "BaseWorld"
                self.assertTrue((save / "ModForge.Server.World.BaseWorldGen.worldgen").exists())
                send_packet(client, 0, b"BaseTester")
                self.assertEqual(struct.unpack("<5f", receive(client, 5)), (0, 1, 0, 0, 0))
                receive(client, 4)

                def chunk(x, y, z):
                    send_packet(client, 1, struct.pack("<3i", x, y, z))
                    return receive(client, 1)

                first = chunk(0, 0, 0)
                self.assertEqual(first, chunk(0, 0, 0))
                other_client = socket.create_connection(("127.0.0.1", port), timeout=2)
                send_packet(other_client, 0, b"OtherTester")
                receive(other_client, 5)
                receive(other_client, 4)
                send_packet(other_client, 1, struct.pack("<3i", 0, 0, 0))
                self.assertEqual(first, receive(other_client, 1))
                count, = struct.unpack_from("<i", first)
                offset = 4
                names = []
                for _ in range(count):
                    length, = struct.unpack_from("<i", first, offset)
                    offset += 4
                    names.append(first[offset:offset + length].decode())
                    offset += length
                self.assertIn("ModForge.Client.Mods.Base.GrassBlock", names)
                self.assertEqual(struct.unpack_from("<3iB", first, offset), (0, 0, 0, 16))
                self.assertGreater(struct.unpack_from("<i", first, offset + 13)[0], 0)
                chunk(-1, -1, 0)
                with sqlite3.connect(save / "data.db") as database:
                    block_types = {row[0] for row in database.execute("SELECT DISTINCT Type FROM Blocks")}
                self.assertTrue({"ModForge.Client.Mods.Base.GrassBlock", "ModForge.Client.Mods.Base.DirtBlock",
                                 "ModForge.Client.Mods.Base.StoneBlock"}.issubset(block_types))
            finally:
                if client is not None:
                    client.close()
                if other_client is not None:
                    other_client.close()
                if server.poll() is None:
                    server.stdin.write("/quit\n")
                    server.stdin.flush()
                    try:
                        server.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        server.kill()
                        server.wait()
                server.stdin.close()
                reader.join(timeout=2)
                server.stdout.close()
                errors = server.stderr.read()
                server.stderr.close()
                self.assertEqual(server.returncode, 0, errors)