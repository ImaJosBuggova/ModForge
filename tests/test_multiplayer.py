import math
import socket
import sqlite3
import struct
import time

from test_server_tracking import ServerFixture, receive, send_packet, state, transform


class MultiplayerTests(ServerFixture):
    def test_visibility_boundary_and_disconnect(self):
        self.seed("Alice", 0, 1, 0)
        self.seed("Bob", 31.9, 1, 0)
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        bob_id = state(receive(alice, 2, lambda p: state(p)[1] == "Bob"))[0]
        alice_id = state(receive(bob, 2, lambda p: state(p)[1] == "Alice"))[0]
        time.sleep(0.1)
        transform(bob, 32, 1, 0)
        self.assertEqual(struct.unpack("<i", receive(alice, 3))[0], bob_id)
        self.assertEqual(struct.unpack("<i", receive(bob, 3))[0], alice_id)
        time.sleep(0.1)
        transform(bob, 31.8, 1, 0)
        receive(alice, 2, lambda p: state(p)[0] == bob_id)
        bob.close()
        self.clients.remove(bob)
        self.assertEqual(struct.unpack("<i", receive(alice, 3))[0], bob_id)
        self.assertIn(b"Bob left the game", receive(alice, 0, lambda payload: b"Bob left the game" in payload))

    def test_weapons_healing_and_arrow_inventory(self):
        self.seed("Alice", 0, 1, 2)
        self.seed("Bob", 0, 1, -2)
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        bob_id = state(receive(alice, 2, lambda payload: state(payload)[1] == "Bob"))[0]
        receive(bob, 2, lambda payload: state(payload)[1] == "Alice")

        def action(kind, slot, target=bob_id):
            send_packet(alice, 14, struct.pack("<BBi", kind, slot, target))

        action(1, 6)
        self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (16, 20))
        time.sleep(0.55)
        action(3, 6)
        self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (20, 20))
        time.sleep(0.55)
        action(1, 3)
        self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (13, 20))
        time.sleep(0.55)
        action(2, 4)
        shot = receive(alice, 14)
        self.assertEqual(struct.unpack_from("<ii", shot)[1], bob_id)
        self.assertEqual(receive(bob, 14), shot)
        self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (7, 20))
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Count FROM InventorySlots WHERE ItemId='base:arrow' AND PlayerId=(SELECT Id FROM Players WHERE Username='Alice')").fetchone()[0], 19)
        time.sleep(0.55)
        action(3, 3)
        action(2, 3)
        time.sleep(0.1)
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Health FROM Players WHERE Username='Bob'").fetchone()[0], 7)
        action(2, 4, 0)
        shot = receive(alice, 14)
        self.assertEqual(struct.unpack_from("<ii", shot)[1], 0)
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Count FROM InventorySlots WHERE ItemId='base:arrow' AND PlayerId=(SELECT Id FROM Players WHERE Username='Alice')").fetchone()[0], 18)
            database.execute("DELETE FROM InventorySlots WHERE ItemId='base:arrow' AND PlayerId=(SELECT Id FROM Players WHERE Username='Alice')")
        time.sleep(0.55)
        action(2, 4)
        time.sleep(0.1)
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Health FROM Players WHERE Username='Bob'").fetchone()[0], 7)

    def test_combat_health_persistence_and_dead_reconnect(self):
        self.seed("Alice", 0, 1, 2)
        self.seed("Bob", 0, 1, -2)
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        bob_id = state(receive(alice, 2, lambda p: state(p)[1] == "Bob"))[0]
        receive(bob, 2, lambda p: state(p)[1] == "Alice")

        transform(alice, 0, 1, 2, 0, math.pi)
        send_packet(alice, 3, struct.pack("<i", bob_id))
        with self.assertRaises((socket.timeout, AssertionError)):
            receive(bob, 4, timeout=0.25)
        transform(alice, 0, 1, 2, 0, 0)
        send_packet(alice, 3, struct.pack("<i", bob_id))
        self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (16, 20))
        bob.close()
        self.clients.remove(bob)
        receive(alice, 3)
        self.stop_server()
        self.start_server()
        alice, _, _ = self.connect("Alice")
        bob, position, health = self.connect("Bob")
        self.assertEqual(position, (0, 1, -2, 0, 0))
        self.assertEqual(health, (16, 20))
        bob_id = state(receive(alice, 2, lambda p: state(p)[1] == "Bob"))[0]
        for expected in (12, 8, 4, 0):
            time.sleep(0.55)
            send_packet(alice, 3, struct.pack("<i", bob_id))
            self.assertEqual(struct.unpack("<ii", receive(bob, 4)), (expected, 20))
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Health FROM Players WHERE Username='Bob'").fetchone()[0], 0)
        bob.close()
        self.clients.remove(bob)
        time.sleep(0.2)
        bob, position, health = self.connect("Bob")
        self.assertEqual(position, (0, 1, 0, 0, 0))
        self.assertEqual(health, (20, 20))

    def test_wall_blocks_attack_and_movement(self):
        self.seed("Alice", 0, 1, 2)
        self.seed("Bob", 0, 1, -2)
        with sqlite3.connect(self.database) as db:
            chunk = db.execute("INSERT INTO Chunks (X, Y, Z) VALUES (0, 0, 0)").lastrowid
            for y in (1, 2, 3):
                db.execute("INSERT INTO Blocks (X, Y, Z, Type, Surface, Opaque, ChunkId) "
                           "VALUES (0, ?, 0, 'ModForge.Client.Blocks.BasicBlock', 1, 1, ?)", (y, chunk))
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        bob_id = state(receive(alice, 2, lambda p: state(p)[1] == "Bob"))[0]
        send_packet(alice, 3, struct.pack("<i", bob_id))
        with self.assertRaises((socket.timeout, AssertionError)):
            receive(bob, 4, timeout=0.25)
        time.sleep(0.3)
        transform(alice, 0, 1, -0.5)
        correction = receive(alice, 6)
        self.assertEqual(struct.unpack_from("<5f", correction, 4)[:3], (0, 1, 2))
        correction_id = struct.unpack_from("<i", correction)[0]
        send_packet(alice, 6, struct.pack("<i", correction_id))
        time.sleep(0.3)
        transform(alice, 0, 5, 2)
        correction = receive(alice, 6)
        self.assertEqual(struct.unpack_from("<5f", correction, 4)[:3], (0, 1, 2))

    def test_wall_blocks_bow_and_healing(self):
        self.seed("Alice", 0, 1, 2)
        self.seed("Bob", 0, 1, -2, health=10)
        with sqlite3.connect(self.database) as database:
            chunk = database.execute("INSERT INTO Chunks (X, Y, Z) VALUES (0, 0, 0)").lastrowid
            for height in (1, 2, 3):
                database.execute("INSERT INTO Blocks (X, Y, Z, Type, Surface, Opaque, ChunkId) "
                                 "VALUES (0, ?, 0, 'ModForge.Client.Blocks.BasicBlock', 1, 1, ?)", (height, chunk))
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        bob_id = state(receive(alice, 2, lambda payload: state(payload)[1] == "Bob"))[0]
        send_packet(alice, 14, struct.pack("<BBi", 3, 6, bob_id))
        send_packet(alice, 14, struct.pack("<BBi", 2, 4, bob_id))
        shot = receive(alice, 14)
        self.assertEqual(struct.unpack_from("<ii", shot)[1], 0)
        time.sleep(0.1)
        with sqlite3.connect(self.database) as database:
            self.assertEqual(database.execute("SELECT Health FROM Players WHERE Username='Bob'").fetchone()[0], 10)
            self.assertEqual(database.execute("SELECT Count FROM InventorySlots WHERE ItemId='base:arrow' "
                                              "AND PlayerId=(SELECT Id FROM Players WHERE Username='Alice')").fetchone()[0], 19)
    def test_fall_damage_and_manual_respawn(self):
        self.seed("Alice", 2, 8, 2, health=4)
        alice, _, _ = self.connect("Alice")
        time.sleep(0.25)
        transform(alice, 2, 0.6, 2)
        self.assertEqual(struct.unpack("<ii", receive(alice, 4)), (0, 20))
        send_packet(alice, 5, b"")
        self.assertEqual(struct.unpack("<5f", receive(alice, 5)), (0, 1, 0, 0, 0))
        self.assertEqual(struct.unpack("<ii", receive(alice, 4)), (20, 20))
        with sqlite3.connect(self.database) as db:
            self.assertEqual(db.execute("SELECT Health FROM Players WHERE Username='Alice'").fetchone()[0], 20)
