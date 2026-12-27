"""MCo-op social directory. Bind only to loopback, behind a trusted TLS proxy."""
import json
import re
import secrets
import sqlite3
import threading
import time
import urllib.parse
import urllib.request
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

NAME = re.compile(r"[a-zA-Z0-9_]{1,16}")
DOMAIN = re.compile(r"(?:[a-z0-9-]{1,63}\.){1,3}e4mc\.link")


class Problem(Exception):
    pass


def verify(name, digest):
    query = urllib.parse.urlencode(dict(username=name, serverId=digest))
    url = "https://sessionserver.mojang.com/session/minecraft/hasJoined?" + query
    try:
        with urllib.request.urlopen(url, timeout=6) as response:
            profile = json.loads(response.read(65536))
        player = uuid.UUID(profile["id"])
        if player.version == 4 and profile["name"].lower() == name.lower():
            return str(player), profile["name"]
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        pass
    raise Problem("Java session verification failed")


def lookup(name):
    url = "https://api.minecraftservices.com/minecraft/profile/lookup/name/" + name
    try:
        with urllib.request.urlopen(url, timeout=6) as response:
            profile = json.loads(response.read(8192))
        player = uuid.UUID(profile["id"])
        if player.version == 4 and profile["name"].lower() == name.lower():
            return str(player), profile["name"]
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        pass
    raise Problem("Java profile not found or lookup unavailable")


class Directory:
    def __init__(self, path, verifier=verify, resolver=lookup):
        self.db = sqlite3.connect(path, check_same_thread=False)
        self.db.executescript("""
            CREATE TABLE IF NOT EXISTS players(id TEXT PRIMARY KEY, name TEXT UNIQUE COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS edges(src TEXT, dst TEXT, PRIMARY KEY(src,dst));
            CREATE TABLE IF NOT EXISTS optout(id TEXT PRIMARY KEY);
        """)
        self.lock = threading.Lock()
        self.verifier = verifier
        self.resolver = resolver
        self.challenges = {}
        self.sessions = {}
        self.live = {}
        self.requests = {}
        self.cooldown = {}

    def expire(self, now):
        for table in (self.challenges, self.sessions, self.live, self.requests, self.cooldown):
            for key in list(table):
                if table[key][0] <= now:
                    del table[key]

    def call(self, data, token="", now=None):
        now = time.monotonic() if now is None else now
        op = data.get("op")
        name = data.get("name", "")
        if not isinstance(name, str) or (name and not NAME.fullmatch(name)):
            raise Problem("Enter a Java name")
        with self.lock:
            self.expire(now)
            if op == "challenge" and name:
                if len(self.challenges) >= 512:
                    raise Problem("Try later")
                nonce = secrets.token_hex(12)
                self.challenges[nonce] = (now + 30, name)
                return {"nonce": nonce}
            if op in ("search", "add") and name and token in self.sessions:
                me = self.sessions[token][1]
                if (me, "lookup", op) in self.cooldown:
                    raise Problem("Please wait before searching again")
                self.cooldown[me, "lookup", op] = (now + 1,)
                # Verify current name ownership even if an old account used this name.
                # Do not hold the directory lock during network I/O.
            elif op != "login":
                if token not in self.sessions:
                    raise Problem("Sign in again")
                with self.db:
                    return self.action(self.sessions[token][1], op, name, data, now)
            else:
                proof = data.get("proof")
                if not isinstance(proof, str) or not re.fullmatch("[0-9a-f]{40}", proof):
                    raise Problem("Invalid proof")
                challenge = self.challenges.pop(proof[:24], None)
                if not challenge or challenge[1] != name:
                    raise Problem("Expired challenge")
        if op != "login":
            uid, canonical = self.resolver(name)
            with self.lock, self.db:
                if token not in self.sessions:
                    raise Problem("Sign in again")
                self.db.execute("UPDATE players SET name=NULL WHERE name=? AND id<>?", (canonical, uid))
                self.db.execute("INSERT OR REPLACE INTO players VALUES(?,?)", (uid, canonical))
                return self.action(me, op, name, data, now)
        uid, canonical = self.verifier(name, proof)
        with self.lock, self.db:
            self.db.execute("UPDATE players SET name=NULL WHERE name=? AND id<>?", (canonical, uid))
            self.db.execute("INSERT OR REPLACE INTO players VALUES(?,?)", (uid, canonical))
            for old in list(self.sessions):
                if self.sessions[old][1] == uid:
                    del self.sessions[old]
            self.live.pop(uid, None)
            token = secrets.token_urlsafe(32)
            self.sessions[token] = (now + 8 * 3600, uid)
            return {"token": token, "id": uid}

    def action(self, me, op, name, data, now):
        sql = self.db.execute
        if op == "poll":
            state = data.get("state")
            world = data.get("world", "")
            address = data.get("address", "")
            if state not in ("online", "solo", "coop") or not isinstance(world, str) or len(world) > 40:
                raise Problem("Invalid status")
            if state == "coop" and (not isinstance(address, str) or not DOMAIN.fullmatch(address)):
                raise Problem("Invalid tunnel")
            self.live[me] = (now + 35, state, world, address if state == "coop" else "",
                             data.get("receive") is True)
            if data.get("receive") is True:
                sql("DELETE FROM optout WHERE id=?", (me,))
            else:
                sql("INSERT OR IGNORE INTO optout VALUES(?)", (me,))
            rows = []
            for uid, label, outgoing, incoming in sql("""
              SELECT id,name,src IS NOT NULL,dst IS NOT NULL FROM players
              LEFT JOIN (SELECT dst AS src FROM edges WHERE src=?) ON id=src
              LEFT JOIN (SELECT src AS dst FROM edges WHERE dst=?) ON id=dst
              WHERE name IS NOT NULL AND (src IS NOT NULL OR dst IS NOT NULL) ORDER BY name""", (me, me)):
                mutual = outgoing and incoming
                status = self.live[uid][1] if mutual and uid in self.live else "offline"
                join = self.requests.get((uid, me))
                rows.append(dict(id=uid, name=label, state=status, relation="friend" if mutual else
                                 "sent" if outgoing else "incoming",
                                 request=bool(mutual and join and join[1:] == (world, "request") and state == "solo"),
                                 joining=bool(mutual and join and join[1:] == (world, "join") and state == "coop")))
            return {"rows": rows}

        row = sql("SELECT id,name FROM players WHERE name=?", (name,)).fetchone()
        if not row or row[0] == me:
            raise Problem("No other player found on this service")
        uid, label = row
        if data.get("id", uid) != uid:
            raise Problem("Player changed. Search again")
        if op == "search":
            return {"name": label, "id": uid}
        outgoing = sql("SELECT 1 FROM edges WHERE src=? AND dst=?", (me, uid)).fetchone()
        incoming = sql("SELECT 1 FROM edges WHERE src=? AND dst=?", (uid, me)).fetchone()
        if op == "remove":
            for pair in ((me, uid), (uid, me)):
                sql("DELETE FROM edges WHERE src=? AND dst=?", pair)
                self.requests.pop(pair, None)
            return {"message": "Removed " + label}
        if op in ("add", "accept"):
            if outgoing or bool(incoming) != (op == "accept"):
                raise Problem("Check pending requests")
            if not incoming and sql("SELECT 1 FROM optout WHERE id=?", (uid,)).fetchone():
                raise Problem("Requests disabled")
            if not incoming:
                if (me, uid) in self.cooldown:
                    raise Problem("Please wait before sending another request")
                if sql("SELECT count(*) FROM edges WHERE dst=? OR src=?", (uid, uid)).fetchone()[0] >= 400:
                    raise Problem("Friend list full")
                if sql("SELECT count(*) FROM edges WHERE src=?", (me,)).fetchone()[0] >= 200:
                    raise Problem("Friend list full")
                self.cooldown[me, uid] = (now + 60,)
            sql("INSERT INTO edges VALUES(?,?)", (me, uid))
            return {"message": ("Friends with " if incoming else "Request sent to ") + label}
        if not outgoing or not incoming:
            raise Problem("Friends only")
        if op in ("request", "join"):
            target = self.live.get(uid)
            if not target or target[1] != ("coop" if op == "join" else "solo"):
                raise Problem("World unavailable")
            if op == "request" and (me, uid, op) in self.cooldown:
                raise Problem("Please wait before requesting again")
            self.cooldown[me, uid, op] = (now + 35,)
            self.requests[me, uid] = (now + (25 if op == "join" else 90), target[2], op)
            return {"address": target[3]} if op == "join" else {"message": "Asked " + label + " to host"}
        if op in ("approve", "decline"):
            request = self.requests.pop((uid, me), None)
            if not request or request[1:] != (data.get("world"), "request") or uid not in self.live:
                raise Problem("Request expired")
            return {"message": ("Opening for " if op == "approve" else "Declined ") + label}
        raise Problem("Unknown action")


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        status = 200
        try:
            size = int(self.headers.get("Content-Length", 0))
            if self.path != "/v1" or not 0 < size <= 2048 or self.headers.get_content_type() != "application/json":
                raise ValueError()
            data = json.loads(self.rfile.read(size))
            if not isinstance(data, dict):
                raise ValueError()
            auth = self.headers.get("Authorization", "")
            result = self.server.directory.call(data, auth[7:] if auth.startswith("Bearer ") else "")
        except Problem as exc:
            status = 401 if str(exc) == "Sign in again" else 400
            result = {"error": str(exc)}
        except (ValueError, TypeError, RecursionError):
            status, result = 400, {"error": "Invalid request"}
        body = json.dumps(result).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    server = ThreadingHTTPServer(("127.0.0.1", 8787), Handler)
    server.directory = Directory("friends.sqlite")
    server.serve_forever()
