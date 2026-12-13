import sqlite3
import struct
import time

from test_server_tracking import ServerFixture, receive, send_packet, state, transform


def packets_until_chat(connection, marker):
    send_packet(connection, 8, marker.encode())
    packets = []

    def read_exact(count):
        data = b""
        while len(data) < count:
            connection.settimeout(5)
            part = connection.recv(count - len(data))
            if not part:
                raise AssertionError("Server closed the connection")
            data += part
        return data

    while True:
        code, size = struct.unpack("<BH", read_exact(3))
        payload = read_exact(size)
        if code == 0 and payload.endswith(marker.encode()):
            return packets
        packets.append((code, payload))


def inventory_slots(payload):
    slots = {}
    offset = 6
    for _ in range(payload[5]):
        slot, count, length = struct.unpack_from("<BiB", payload, offset)
        offset += 6
        item = payload[offset:offset + length].decode("utf-8")
        offset += length
        slots[slot] = (item, count)
    return slots


class SleepingPlayerTests(ServerFixture):
    def player_id(self, name):
        with sqlite3.connect(self.database) as database:
            return database.execute("SELECT Id FROM Players WHERE Username = ?", (name,)).fetchone()[0]

    def test_inspect_sleeping_inventory_and_reconnect(self):
        self.seed("Alice", 0, 0.6, 0)
        self.seed("Bob", 0, 0.6, -3)
        bob, _, _ = self.connect("Bob")
        alice, _, _ = self.connect("Alice")
        receive(alice, 2, lambda payload: state(payload)[1] == "Bob")
        send_packet(bob, 8, b"/give example:gift 2")
        receive(bob, 0, lambda payload: b"permission" in payload)
        self.server.stdin.write("/op Alice\n")
        self.server.stdin.flush()
        receive(alice, 0, lambda payload: b"now an operator" in payload)
        send_packet(alice, 8, b"/give base:clock 2")
        own = receive(alice, 10, lambda payload: payload[4] == 0 and
                  ("base:clock", 3) in inventory_slots(payload).values())
        self.assertIn(("base:clock", 3), inventory_slots(own).values())
        bob_id = self.player_id("Bob")
        bob.close()
        receive(alice, 12, lambda payload: state(payload)[0] == bob_id)
        send_packet(alice, 11, struct.pack("<i", bob_id))
        viewed = receive(alice, 10, lambda payload: payload[4] == 1)
        self.assertEqual(struct.unpack_from("<i", viewed)[0], bob_id)
        self.assertIn(b"base:survey", viewed)
        send_packet(alice, 8, b"/give Bob example:gift 2")
        receive(alice, 0, lambda payload: b"Gave 2 example:gift to Bob" in payload)
        send_packet(alice, 11, struct.pack("<i", bob_id))
        viewed = receive(alice, 10, lambda payload: payload[4] == 1 and b"example:gift" in payload)
        self.assertIn(("example:gift", 2), inventory_slots(viewed).values())
        send_packet(alice, 10, bytes((1, 0, 10)))
        receive(alice, 10, lambda payload: payload[4] == 0)
        send_packet(alice, 11, struct.pack("<i", bob_id))
        self.assertEqual(receive(alice, 10, lambda payload: payload[4] == 1), viewed)

        transform(alice, 0, 0.6, 0, yaw=3.1415927)
        send_packet(alice, 11, struct.pack("<i", bob_id))
        self.assertFalse(any(code == 10 and payload[4] == 1
                             for code, payload in packets_until_chat(alice, "away-check")))
        bob, _, _ = self.connect("Bob")
        receive(alice, 13, lambda payload: struct.unpack("<i", payload)[0] == bob_id)
        send_packet(alice, 11, struct.pack("<i", bob_id))
        self.assertFalse(any(code == 10 and payload[4] == 1
                             for code, payload in packets_until_chat(alice, "online-check")))

    def test_disconnect_reconnect_late_join_and_restart(self):
        alice, _, _ = self.connect("Alice")
        bob, _, _ = self.connect("Bob")
        receive(alice, 2, lambda payload: state(payload)[1] == "Bob")
        bob_id = self.player_id("Bob")
        bob.close()
        sleeper = receive(alice, 12, lambda payload: state(payload)[0] == bob_id)
        self.assertEqual(state(sleeper)[1], "Bob")
        self.assertEqual(state(sleeper)[2], (0, 1, 0, 0, 0))

        charlie, _, _ = self.connect("Charlie")
        self.assertEqual(state(receive(charlie, 12, lambda payload: state(payload)[0] == bob_id))[1], "Bob")
        bob, _, _ = self.connect("Bob")
        for observer in (alice, charlie):
            self.assertEqual(receive(observer, 13, lambda payload: struct.unpack("<i", payload)[0] == bob_id),
                             struct.pack("<i", bob_id))
        self.assertFalse(any(code == 12 and state(payload)[0] == bob_id
                             for code, payload in packets_until_chat(bob, "self-check")))

        self.stop_server()
        self.start_server()
        alice, _, _ = self.connect("Alice")
        restored = receive(alice, 12, lambda payload: state(payload)[0] == bob_id)
        self.assertEqual(state(restored)[1], "Bob")
        self.assertEqual(self.player_id("Bob"), bob_id)

    def test_living_offline_only_and_chunk_range_changes(self):
        self.seed("Observer", 15.8, 0.6, 0)
        self.seed("Far", 32, 0.6, 0, yaw=1.25)
        self.seed("Dead", 16, 0.6, 0, health=0)
        self.seed("Nearby", 15, 0.6, 0)
        observer, _, _ = self.connect("Observer")
        initial = packets_until_chat(observer, "initial-check")
        initial_sleepers = [state(payload) for code, payload in initial if code == 12]
        self.assertEqual([entry[1] for entry in initial_sleepers], ["Nearby"])

        transform(observer, 16.3, 0.6, 0)
        far_id = self.player_id("Far")
        far = receive(observer, 12, lambda payload: state(payload)[0] == far_id)
        self.assertAlmostEqual(state(far)[2][4], 1.25)
        time.sleep(0.1)
        transform(observer, 15.8, 0.6, 0)
        self.assertEqual(receive(observer, 13, lambda payload: struct.unpack("<i", payload)[0] == far_id),
                         struct.pack("<i", far_id))

        nearby, _, _ = self.connect("Nearby")
        receive(observer, 13, lambda payload: struct.unpack("<i", payload)[0] == self.player_id("Nearby"))
        packets = packets_until_chat(observer, "online-check")
        self.assertFalse(any(code == 12 and state(payload)[1] in ("Nearby", "Dead", "Observer")
                             for code, payload in packets))

    def test_online_exclusion_and_health_change(self):
        self.seed("Sleeper", 1, 0.6, 0)
        online, _, _ = self.connect("Online")
        observer, _, _ = self.connect("Observer")
        packets = packets_until_chat(observer, "visibility-check")
        names = [state(payload)[1] for code, payload in packets if code == 12]
        self.assertIn("Sleeper", names)
        self.assertNotIn("Online", names)
        self.assertNotIn("Observer", names)

        sleeper_id = self.player_id("Sleeper")
        with sqlite3.connect(self.database) as database:
            database.execute("UPDATE Players SET Health = 0 WHERE Id = ?", (sleeper_id,))
        transform(observer, 0, 1, 0)
        self.assertEqual(receive(observer, 13, lambda payload: struct.unpack("<i", payload)[0] == sleeper_id),
                         struct.pack("<i", sleeper_id))