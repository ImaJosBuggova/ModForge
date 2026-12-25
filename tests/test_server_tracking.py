import json
import math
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
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]
SERVER = ROOT / "ModForge.Server" / "bin" / "Debug" / "net10.0" / "ModForge.Server.dll"


def send_packet(connection, code, payload):
    connection.sendall(struct.pack("<BH", code, len(payload)) + payload)


def receive(connection, expected, predicate=lambda _: True, timeout=5):
    deadline = time.monotonic() + timeout

    def read_exact(count):
        data = b""
        while len(data) < count:
            connection.settimeout(max(0.01, deadline - time.monotonic()))
            part = connection.recv(count - len(data))
            if not part:
                raise AssertionError("Server closed the connection")
            data += part
        return data

    while time.monotonic() < deadline:
        code, size = struct.unpack("<BH", read_exact(3))
        payload = read_exact(size)
        if code == expected and predicate(payload):
            return payload
    raise AssertionError(f"Packet {expected} not received")


def transform(connection, x, y, z, pitch=0, yaw=0):
    send_packet(connection, 2, struct.pack("<5f", x, y, z, pitch, yaw))


def state(payload):
    player_id, name_length = struct.unpack_from("<ii", payload)
    name = payload[8:8 + name_length].decode()
    return player_id, name, struct.unpack_from("<5f", payload, 8 + name_length)


class ServerFixture(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Windows: stray dotnet.exe processes from a previous failed run lock data.db and
        # block tearDown's rmtree. Clear them before any test in this class touches a save dir.
        try:
            subprocess.run(["taskkill", "/F", "/IM", "dotnet.exe"],
                           capture_output=True, text=True, timeout=10)
        except Exception:
            pass

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.directory = Path(self.temp.name)
        # Non-interactive --save mode keeps everything (data.db, worldgen marker and the
        # config JSONs) directly in the save root, unlike the old interactive Saves/World layout.
        self.database = self.directory / "data.db"
        (self.directory / "ModForge.Server.World.FlatWorldGen.worldgen").touch()
        self.clients = []
        self.start_server()

    def start_server(self):
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            self.port = listener.getsockname()[1]
        # Non-interactive CLI path: --save <dir> --port <port>. The server binds 127.0.0.1
        # and resolves the world from the single *.worldgen marker in the save dir (setUp).
        # stdin stays open so the console loop (Server.Start) still receives /quit and the
        # operator commands other tests rely on; stdout is pumped by a daemon thread so the
        # 4 KB pipe buffer never fills and deadlocks the server.
        stdout_lines = []
        stdout_lock = threading.Lock()

        def pump_stdout(stream):
            for line in iter(stream.readline, ""):
                with stdout_lock:
                    stdout_lines.append(line)

        self.server = subprocess.Popen(
            ["dotnet", str(SERVER), "--save", str(self.directory), "--port", str(self.port)],
            cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
            stderr=subprocess.PIPE, text=True,
        )
        self._stdout_thread = threading.Thread(
            target=pump_stdout, args=(self.server.stdout,), daemon=True)
        self._stdout_thread.start()

        deadline = time.monotonic() + 25
        last_error = None
        while time.monotonic() < deadline:
            if self.server.poll() is not None:
                stderr = self.server.stderr.read() if not self.server.stderr.closed else ""
                with stdout_lock:
                    captured = "".join(stdout_lines)
                self.fail(
                    f"Server exited before it was ready (code={self.server.returncode}).\n"
                    f"stdout: {captured}\nstderr: {stderr}")
            try:
                socket.create_connection(("127.0.0.1", self.port), timeout=1).close()
            except OSError as exc:
                last_error = exc
                time.sleep(0.2)
                continue
            with stdout_lock:
                if any("Server started" in line for line in stdout_lines):
                    return
            time.sleep(0.1)
        self.fail(f"Server did not become ready in time (last error: {last_error})")

    def stop_server(self):
        for client in self.clients:
            client.close()
        self.clients.clear()
        server = self.server
        self.server = None
        self._stdout_thread = None
        if server is not None:
            if server.poll() is None:
                try:
                    server.stdin.write("/quit\n")
                    server.stdin.flush()
                except (BrokenPipeError, OSError):
                    pass
                try:
                    server.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    server.kill()
                    server.wait(timeout=10)
            for stream in (server.stdin, server.stdout, server.stderr):
                try:
                    if not stream.closed:
                        stream.close()
                except Exception:
                    pass
            # Give the OS a moment to release data.db before removing the directory.
            time.sleep(0.5)
        for attempt in range(3):
            try:
                self.temp.cleanup()
                break
            except Exception:
                if attempt == 2:
                    shutil.rmtree(self.temp.name, ignore_errors=True)
                else:
                    time.sleep(1.0)

    def tearDown(self):
        if self.server is not None:
            self.stop_server()

    def connect(self, username):
        client = socket.create_connection(("127.0.0.1", self.port), timeout=2)
        self.clients.append(client)
        send_packet(client, 0, username.encode())
        position = struct.unpack("<5f", receive(client, 5))
        health = struct.unpack("<ii", receive(client, 4))
        return client, position, health

    def seed(self, name, x, y, z, health=20, pitch=0, yaw=0):
        with sqlite3.connect(self.database) as db:
            db.execute("INSERT INTO Players (Username, PositionX, PositionY, PositionZ, RotationX, RotationY, Health) "
                       "VALUES (?, ?, ?, ?, ?, ?, ?)", (name, x, y, z, pitch, yaw, health))


class ServerTrackingTests(ServerFixture):
    def test_ping_echo(self):
        alice, _, _ = self.connect("Alice")
        payload = struct.pack("<q", 12345678901234)
        send_packet(alice, 30, b"bad")
        send_packet(alice, 30, payload)
        self.assertEqual(receive(alice, 30), payload)

    def test_traffic_command(self):
        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        time.sleep(0.2)
        alice, _, _ = self.connect("Alice")
        transform(alice, 1, 2, 3)
        sent = 3 + len("Alice") + (3 + 5 * 4) + (3 + len("/traffic"))
        send_packet(alice, 8, b"/traffic")
        reply = receive(alice, 0, lambda payload: b"Total:" in payload)
        self.assertIn(b"Alice: up %d B" % sent, reply)
        self.assertIn(b"Total: up %d B" % sent, reply)
        self.assertIn(b"(1 online)", reply)

    def test_chunk_request_range_limits(self):
        alice, _, _ = self.connect("Alice")
        for coordinates in ((2, 1, 0), (20, 20, -20), (-20, -20, 20),
                            (21, 1, 0), (0, 21, 0), (0, -21, 0)):
            send_packet(alice, 1, struct.pack("<3i", *coordinates))
        send_packet(alice, 8, b"chunk-range-check")
        receive(alice, 0, lambda payload: b"chunk-range-check" in payload)
        expected = {(2, 1, 0), (20, 20, -20), (-20, -20, 20)}
        deadline = time.monotonic() + 5
        chunks = set()
        while time.monotonic() < deadline:
            with sqlite3.connect(self.database) as database:
                chunks = set(database.execute("SELECT X, Y, Z FROM Chunks"))
            if expected.issubset(chunks):
                break
            time.sleep(0.02)
        self.assertTrue(expected.issubset(chunks))
        self.assertNotIn((21, 1, 0), chunks)
        self.assertNotIn((0, 21, 0), chunks)
        self.assertNotIn((0, -21, 0), chunks)

    def test_chat_commands_and_operator_persistence(self):
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        send_packet(alice, 8, b"Hello world")
        for connection in (alice, bob):
            self.assertEqual(receive(connection, 0, lambda data: data == b"<Alice> Hello world"),
                             b"<Alice> Hello world")

        send_packet(bob, 8, b"/time set night")
        self.assertIn(b"permission", receive(bob, 0, lambda data: b"permission" in data))
        send_packet(bob, 8, b"/time get")
        self.assertIn(b"permission", receive(bob, 0, lambda data: b"permission" in data))
        send_packet(bob, 8, b"bad\nmessage")
        self.assertIn(b"invalid", receive(bob, 0, lambda data: b"invalid" in data))
        send_packet(bob, 8, b"x" * 513)
        self.assertIn(b"too long", receive(bob, 0, lambda data: b"too long" in data))

        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        receive(alice, 0, lambda data: b"now an operator" in data)
        send_packet(alice, 8, b"/help")
        self.assertIn(b"/time get", receive(alice, 0, lambda data: b"Commands:" in data))
        send_packet(alice, 8, b"/op Bob")
        self.assertIn(b"console", receive(alice, 0, lambda data: b"console" in data))
        for invalid in (b"/time set", b"/time set -1", b"/time set 1440", b"/time set 0.5", b"/time get extra"):
            send_packet(alice, 8, invalid)
            self.assertIn(b"Usage:", receive(alice, 0, lambda data: b"Usage:" in data))
        send_packet(alice, 8, b"/settime noon")
        self.assertIn(b"Unknown command", receive(alice, 0, lambda data: b"Unknown command" in data))
        send_packet(alice, 8, b"/time set 0")
        receive(alice, 7, lambda data: struct.unpack("<dd", data)[0] < 0.001)
        receive(alice, 0, lambda data: data == b"Time set to 00:00 (0 minutes).")
        send_packet(alice, 8, b"/time get")
        current = receive(alice, 0, lambda data: data.startswith(b"Time: "))
        first = int(re.search(rb"\((\d+) minutes\)", current).group(1))
        self.assertLessEqual(first, 1)
        time.sleep(2.2)
        send_packet(alice, 8, b"/time get")
        current = receive(alice, 0, lambda data: data.startswith(b"Time: "))
        later = int(re.search(rb"\((\d+) minutes\)", current).group(1))
        self.assertGreaterEqual(later - first, 2)
        self.assertLessEqual(later - first, 4)
        send_packet(alice, 8, b"/time set 1439")
        receive(alice, 0, lambda data: data == b"Time set to 23:59 (1439 minutes).")
        time.sleep(1.3)
        send_packet(alice, 8, b"/time get")
        current = receive(alice, 0, lambda data: data.startswith(b"Time: "))
        self.assertLess(int(re.search(rb"\((\d+) minutes\)", current).group(1)), 5)
        send_packet(alice, 8, b"/time set night")
        for connection in (alice, bob):
            data = receive(connection, 7, lambda data: 0.85 <= struct.unpack("<dd", data)[0] < 0.86)
            self.assertEqual(struct.unpack("<dd", data)[1], 1440)
        self.server.stdin.write("/time set day\n")
        self.server.stdin.flush()
        for connection in (alice, bob):
            receive(connection, 7, lambda data: 0.35 <= struct.unpack("<dd", data)[0] < 0.36)

        self.stop_server()
        self.assertEqual(json.loads((self.database.parent / "operators.json").read_text()), ["Alice"])
        self.start_server()
        alice, _, _ = self.connect("Alice")
        send_packet(alice, 8, b"/time set midnight")
        receive(alice, 7, lambda data: struct.unpack("<dd", data)[0] < 0.01)

    def test_sprint_speed_and_excessive_movement(self):
        self.seed("Runner", 0, 0.6, 0)
        runner, _, _ = self.connect("Runner")
        for step in range(1, 26):
            time.sleep(0.1)
            transform(runner, step * 0.75, 0.6, 0)
        time.sleep(0.2)
        with sqlite3.connect(self.database) as db:
            position = db.execute("SELECT PositionX FROM Players WHERE Username='Runner'").fetchone()
        self.assertAlmostEqual(position[0], 18.75)
        transform(runner, 50, 0.6, 0)
        correction = receive(runner, 6)
        self.assertAlmostEqual(struct.unpack_from("<5f", correction, 4)[0], 18.75)

    def test_normal_speed_jump_and_delayed_updates(self):
        self.seed("Runner", 0, 0.6, 0)
        runner, _, _ = self.connect("Runner")
        for x, y, delay in [
            (0.5, 1.3, 0.1), (1.0, 1.7, 0.1), (1.5, 1.8, 0.1),
            (2.0, 1.6, 0.1), (2.5, 1.1, 0.1), (3.0, 0.6, 0.1),
            (4.5, 0.6, 0.3), (9.5, 0.6, 1.0),
        ]:
            time.sleep(delay)
            transform(runner, x, y, 0)
        time.sleep(0.2)
        with sqlite3.connect(self.database) as db:
            position = db.execute("SELECT PositionX, PositionY FROM Players WHERE Username='Runner'").fetchone()
        self.assertAlmostEqual(position[0], 9.5)
        self.assertAlmostEqual(position[1], 0.6, places=5)

    def test_jump_over_block_uses_vertical_checkpoint(self):
        self.seed("Jumper", 0, 1.4, 1)
        with sqlite3.connect(self.database) as db:
            chunk = db.execute("INSERT INTO Chunks (X, Y, Z) VALUES (0, 0, 0)").lastrowid
            db.execute("INSERT INTO Blocks (X, Y, Z, Type, Health, Surface, Opaque, ChunkId) "
                       "VALUES (0, 1, 0, 'BaseMod.Client.StoneBlock', 20, 1, 1, ?)", (chunk,))
        client, _, _ = self.connect("Jumper")
        transform(client, 0, 1.6, 0.7)
        correction = receive(client, 6)
        send_packet(client, 6, correction[:4])
        transform(client, 0, 1.6, 1)
        transform(client, 0, 1.6, 0.7)
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            with sqlite3.connect(self.database) as db:
                position = db.execute("SELECT PositionY, PositionZ FROM Players WHERE Username='Jumper'").fetchone()
            if math.isclose(position[1], 0.7, abs_tol=0.001):
                break
            time.sleep(0.02)
        self.assertAlmostEqual(position[0], 1.6, places=3)
        self.assertAlmostEqual(position[1], 0.7, places=3)

    def test_slide_along_block_at_chunk_boundary(self):
        self.seed("EdgeRunner", 15, 0.6, 4)
        with sqlite3.connect(self.database) as db:
            chunk = db.execute("INSERT INTO Chunks (X, Y, Z) VALUES (1, 0, 0)").lastrowid
            db.execute("INSERT INTO Blocks (X, Y, Z, Type, Health, Surface, Opaque, ChunkId) "
                       "VALUES (0, 1, 4, 'BaseMod.Client.StoneBlock', 20, 1, 1, ?)", (chunk,))
        client, _, _ = self.connect("EdgeRunner")
        transform(client, 15.1999, 0.6, 4)
        time.sleep(0.1)
        transform(client, 15.1999, 0.6, 4.5)
        deadline = time.monotonic() + 3
        while time.monotonic() < deadline:
            with sqlite3.connect(self.database) as db:
                position = db.execute("SELECT PositionX, PositionZ FROM Players WHERE Username='EdgeRunner'").fetchone()
            if math.isclose(position[1], 4.5, abs_tol=0.001):
                break
            time.sleep(0.02)
        self.assertAlmostEqual(position[0], 15.1999, places=3)
        self.assertAlmostEqual(position[1], 4.5, places=3)
        transform(client, 15.4, 0.6, 4.5)
        correction = receive(client, 6)
        self.assertAlmostEqual(struct.unpack_from("<5f", correction, 4)[0], 15.1999, places=3)

    def test_sprint_after_one_second_delay_is_not_rejected(self):
        self.seed("Runner", 0, 0.6, 0)
        runner, _, _ = self.connect("Runner")
        time.sleep(1.05)
        transform(runner, 7.5, 0.6, 0)
        deadline = time.monotonic() + 5
        position = None
        while time.monotonic() < deadline:
            with sqlite3.connect(self.database) as db:
                position = db.execute("SELECT PositionX FROM Players WHERE Username='Runner'").fetchone()
            if position and math.isclose(position[0], 7.5):
                break
            time.sleep(0.02)
        self.assertAlmostEqual(position[0], 7.5)

    def test_movement_validation_correction_and_reconnect(self):
        alice, initial, health = self.connect("Alice")
        self.assertEqual(initial, (0, 1, 0, 0, 0))
        self.assertEqual(health, (20, 20))
        time.sleep(0.15)
        transform(alice, 0.5, 1, 0, 0.25, 0.5)
        time.sleep(0.15)
        transform(alice, 30, 1, 0)
        correction = receive(alice, 6)
        correction_id = struct.unpack_from("<i", correction)[0]
        accepted = struct.unpack_from("<5f", correction, 4)
        self.assertAlmostEqual(accepted[0], 0.5)
        transform(alice, 1.0, 1, 0)
        send_packet(alice, 6, struct.pack("<i", correction_id))
        time.sleep(0.15)
        transform(alice, 0.75, 1, 0, 0.25, 0.5)
        time.sleep(0.15)
        send_packet(alice, 2, b"bad")
        transform(alice, math.nan, 0, 0)
        time.sleep(0.1)
        alice.close()
        self.clients.remove(alice)
        time.sleep(0.2)
        alice, position, health = self.connect("Alice")
        self.assertAlmostEqual(position[0], 0.75)
        self.assertEqual(health, (20, 20))

    def test_existing_database_is_migrated(self):
        self.stop_server()
        with sqlite3.connect(self.database) as db:
            db.execute("ALTER TABLE Players DROP COLUMN Health")
            db.execute("INSERT INTO Players (Username, PositionX, PositionY, PositionZ, RotationX, RotationY) "
                       "VALUES ('Legacy', 2, 1, 0, 0, 0)")
        self.start_server()
        _, position, health = self.connect("Legacy")
        self.assertEqual(position, (2, 1, 0, 0, 0))
        self.assertEqual(health, (20, 20))

    def test_world_time_sync_and_restart(self):
        alice, _, _ = self.connect("Alice")
        initial, day_length = struct.unpack("<dd", receive(alice, 7))
        bob, _, _ = self.connect("Bob")
        joined, bob_day_length = struct.unpack("<dd", receive(bob, 7))
        self.assertEqual(day_length, 1440)
        self.assertEqual(day_length, bob_day_length)
        self.assertGreaterEqual(initial, 0.25)
        self.assertLess((joined - initial) % 1, 0.01)

        alice_update, _ = struct.unpack("<dd", receive(alice, 7))
        bob_update, _ = struct.unpack("<dd", receive(bob, 7))
        self.assertGreater((alice_update - initial) % 1, 0.0001)
        self.assertAlmostEqual(alice_update, bob_update, places=10)

        self.stop_server()
        saved = json.loads((self.database.parent / "world-time.json").read_text())
        self.assertGreaterEqual(saved, alice_update)
        self.start_server()
        alice, _, _ = self.connect("Alice")
        restored, _ = struct.unpack("<dd", receive(alice, 7))
        self.assertLess((restored - saved) % 1, 0.01)


class WorldTimeTrackerTests(unittest.TestCase):
    def test_time_commands_from_server_console(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            save = directory / "Saves" / "World"
            save.mkdir(parents=True)
            (save / "ModForge.Server.World.FlatWorldGen.worldgen").touch()
            with socket.socket() as listener:
                listener.bind(("127.0.0.1", 0))
                port = listener.getsockname()[1]
            (directory / "settings.json").write_text(json.dumps({"Port": port}))
            result = subprocess.run(["dotnet", str(SERVER)], cwd=directory,
                                    input="0\n/time set 123\n/time get\n/quit\n",
                                    capture_output=True, text=True, timeout=15)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("Time set to 02:03 (123 minutes).", result.stdout)
            self.assertIn("Time: 02:03 (123 minutes).", result.stdout)

    def test_tracker_interpolation_and_invalid_packets(self):
        with tempfile.TemporaryDirectory() as directory:
            directory = Path(directory)
            core = escape(str(ROOT / "ModForge.Core" / "ModForge.Core.csproj"))
            tracker = escape(str(ROOT / "ModForge.Client" / "World" / "WorldTimeTracker.cs"))
            (directory / "TrackerTest.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="{core}" /><Compile Include="{tracker}" /></ItemGroup>
</Project>''')
            (directory / "Program.cs").write_text('''using System;
using ModForge.Client.World;
using ModForge.Core.Network;

var tracker = new WorldTimeTracker();
void Check(bool condition) { if (!condition) throw new Exception("Tracker assertion failed"); }
Check(!tracker.Process(new NetworkPacket(6, Array.Empty<byte>())));
Check(tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, Array.Empty<byte>())) && !tracker.HasTime);
var data = new WorldTimeData { NormalizedTime = 0.99, DayLengthSeconds = 100 };
Check(tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize())) && tracker.HasTime);
tracker.Update(2);
Check(Math.Abs(tracker.NormalizedTime - 0.01) < 1e-10);
data.NormalizedTime = double.NaN;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
tracker.Update(-1);
Check(Math.Abs(tracker.NormalizedTime - 0.01) < 1e-10);
data.NormalizedTime = 0.011;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
Check(Math.Abs(tracker.NormalizedTime - 0.01) < 1e-10);
tracker.Update(1);
Check(Math.Abs(tracker.NormalizedTime - 0.0205) < 1e-10);
data.NormalizedTime = 0.5;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
Check(Math.Abs(tracker.NormalizedTime - 0.5) < 1e-10);
data.NormalizedTime = 0.999;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
data.NormalizedTime = 0.001;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
Check(Math.Abs(tracker.NormalizedTime - 0.999) < 1e-10);
tracker.Update(0.5);
Check(Math.Abs(tracker.NormalizedTime - 0.0045) < 1e-10);
data.NormalizedTime = 0.5;
data.DayLengthSeconds = double.Epsilon;
tracker.Process(new NetworkPacket(WorldTimeData.PacketCode, data.Serialize()));
tracker.Update(double.MaxValue);
Check(double.IsFinite(tracker.NormalizedTime) && tracker.NormalizedTime >= 0 && tracker.NormalizedTime < 1);
''')
            result = subprocess.run(["dotnet", "run", "--project", str(directory / "TrackerTest.csproj")],
                                    capture_output=True, text=True, timeout=60)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
