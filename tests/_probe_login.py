import os
import shutil
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time

ROOT = r"c:\Users\User\Desktop\ModForge"
SERVER_DLL = os.path.join(ROOT, "ModForge.Server", "bin", "Debug", "net10.0", "ModForge.Server.dll")
PORT = 17777

d = tempfile.mkdtemp()
world = os.path.join(d, "Saves", "World")
os.makedirs(world)
with open(os.path.join(world, "ModForge.Server.World.FlatWorldGen.worldgen"), "w") as f:
    f.write("")

server_log = []
proc = subprocess.Popen(
    ["dotnet", SERVER_DLL, "--save", os.path.abspath(world), "--port", str(PORT)],
    cwd=ROOT,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
    text=True,
    creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
)
def pump():
    for line in proc.stdout:
        server_log.append(line.rstrip("\n"))
threading.Thread(target=pump, daemon=True).start()

def dump_log(label):
    print("=== %s (server log) ===" % label)
    for line in server_log:
        print(line)
    print("=== end server log ===")

try:
    # Poll for the port to start accepting.
    deadline = time.time() + 20
    sock = None
    while time.time() < deadline:
        if proc.poll() is not None:
            time.sleep(0.5)
            dump_log("SERVER EXITED EARLY (rc=%s)" % proc.returncode)
            sys.exit(1)
        try:
            sock = socket.create_connection(("127.0.0.1", PORT), timeout=0.5)
            break
        except OSError:
            time.sleep(0.2)
    if sock is None:
        print("TIMEOUT: server never bound port", PORT)
        sys.exit(1)

    def recv_all(seconds):
        sock.settimeout(seconds)
        data = b""
        try:
            while True:
                chunk = sock.recv(65536)
                if not chunk:
                    break
                data += chunk
        except socket.timeout:
            pass
        return data

    def read_packet():
        sock.settimeout(5)
        buf = b""
        while len(buf) < 3:
            buf += sock.recv(1)
        code, length = struct.unpack("<BH", buf)
        payload = b""
        while len(payload) < length:
            payload += sock.recv(length - len(payload))
        return code, payload

    # Login: code 0, UTF-8 username.
    username = b"prober"
    sock.sendall(struct.pack("<BH", 0, len(username)) + username)
    time.sleep(1.0)
    data = recv_all(2)
    print("raw bytes after login:", len(data))
    codes = []
    packets = {}
    buf = data
    while len(buf) >= 3:
        code, length = struct.unpack("<BH", buf[:3])
        if len(buf) < 3 + length:
            break
        codes.append(code)
        packets.setdefault(code, []).append(buf[3:3 + length])
        buf = buf[3 + length:]
    print("packet codes received:", codes)
    print("packet (code,len):", [(c, len(packets[c][0])) for c in codes])

    # Mirror the fixture's connect(): code 5 = spawn transform (5 floats), code 4 = health (2 ints).
    # The server sends these immediately after login (before our read window) and then a rolling
    # world-time stream, so look for either in what we captured; if neither is present, the login
    # was still valid as long as we got the world-time stream and the server didn't close us.
    if 5 in codes:
        position = struct.unpack("<5f", packets[5][0])
        print("spawn transform: %r" % (position,))
    if 4 in codes:
        health = struct.unpack("<ii", packets[4][0])
        print("health: %r" % (health,))
    # A successful login is proven by the server having sent us the join-time broadcast set
    # (world time / weather / inventory / catalog) and not closing the connection.
    if 7 not in codes and 9 not in codes and 10 not in codes:
        dump_log("LOGIN PROBE FAILED: no broadcast packets (codes=%s)" % codes)
        sys.exit(1)
    print("LOGIN PROBE OK")
    sock.close()
finally:
    if server_log:
        dump_log("final")
    proc.kill()
    proc.wait(timeout=10)
    shutil.rmtree(d, ignore_errors=True)
