import uuid
import unittest
import threading
import urllib.request
import json
from server import Directory, Handler, Problem, ThreadingHTTPServer


class FriendsTest(unittest.TestCase):
    def setUp(self):
        self.ids = {name: str(uuid.uuid4()) for name in ("Alex", "Sam", "Pat")}
        self.directory = Directory(":memory:", lambda name, proof: (self.ids[name], name),
                                   lambda name: (self.ids[name.title()], name.title()))
        self.addCleanup(self.directory.db.close)
        self.now = 100
        self.tokens = {}
        for name in self.ids:
            proof = self.api(name, "challenge", name)["nonce"] + "0123456789abcdef"
            self.tokens[name] = self.api(name, "login", name, proof=proof)["token"]
            self.api(name, "poll", state="online", receive=True)

    def api(self, who, op, name="", **values):
        return self.directory.call(dict(op=op, name=name, **values), self.tokens.get(who, ""), self.now)

    def poll(self, who, state="online", world="a", address=""):
        return self.api(who, "poll", state=state, world=world, address=address, receive=True)["rows"]

    def pair(self):
        self.api("Alex", "add", "Sam")
        self.api("Sam", "accept", "Alex")

    def test_auth(self):
        with self.assertRaises(Problem):
            self.api("Nobody", "search", "Alex")
        nonce = self.api("Alex", "challenge", "Alex")["nonce"]
        proof = nonce + "a" * 16
        self.api("Alex", "login", "Alex", proof=proof)
        with self.assertRaises(Problem):
            self.api("Alex", "login", "Alex", proof=proof)
        with self.assertRaises(Problem):
            self.poll("Alex")

    def test_private_until_accepted(self):
        self.assertEqual(self.api("Alex", "search", "sAM"), dict(name="Sam", id=self.ids["Sam"]))
        self.now += 1
        self.api("Alex", "add", "Sam")
        row = self.poll("Sam")[0]
        self.assertEqual((row["relation"], row["name"], row["state"]), ("incoming", "Alex", "offline"))
        self.assertEqual(self.poll("Alex")[0]["state"], "offline")
        with self.assertRaises(Problem):
            self.api("Alex", "join", "Sam")
        self.api("Sam", "remove", "Alex")
        self.assertEqual(self.poll("Alex"), [])

    def test_request_then_host_and_remove(self):
        self.pair()
        self.poll("Sam", "solo")
        self.assertEqual(self.poll("Alex")[0]["state"], "solo")
        self.api("Alex", "request", "Sam")
        self.assertTrue(self.poll("Sam", "solo")[0]["request"])
        self.api("Sam", "approve", "Alex", world="a")
        domain = "tiny-hill.na.e4mc.link"
        self.poll("Sam", "coop", address=domain)
        self.assertEqual(self.api("Alex", "join", "Sam"), {"address": domain})
        self.assertTrue(self.poll("Sam", "coop", address=domain)[0]["joining"])
        self.assertEqual(self.poll("Pat"), [])
        with self.assertRaises(Problem):
            self.api("Pat", "join", "Sam")
        self.api("Alex", "remove", "Sam")
        with self.assertRaises(Problem):
            self.api("Alex", "join", "Sam")
        self.assertEqual(self.poll("Sam"), [])

    def test_old_world_and_expiry(self):
        self.pair()
        self.poll("Sam", "solo")
        self.api("Alex", "request", "Sam")
        self.assertFalse(self.poll("Sam", "solo", "b")[0]["request"])
        with self.assertRaises(Problem):
            self.api("Sam", "approve", "Alex", world="b")
        self.now += 36
        self.assertEqual(self.poll("Alex")[0]["state"], "offline")
        with self.assertRaises(Problem):
            self.api("Alex", "request", "Sam")

    def test_bad_target_and_opt_out(self):
        self.api("Sam", "poll", state="online", receive=False)
        with self.assertRaises(Problem):
            self.api("Alex", "add", "Sam")
        with self.assertRaises(Problem):
            self.api("Sam", "add", "Alex", id=self.ids["Pat"])
        with self.assertRaises(Problem):
            self.poll("Sam", "coop", address="localhost")

    def test_new_player_gets_offline_invitation(self):
        self.ids["Taylor"] = str(uuid.uuid4())
        found = self.api("Alex", "search", "Taylor")
        self.api("Alex", "add", "Taylor", id=found["id"])
        proof = self.api("Taylor", "challenge", "Taylor")["nonce"] + "a" * 16
        self.tokens["Taylor"] = self.api("Taylor", "login", "Taylor", proof=proof)["token"]
        invite = self.poll("Taylor")[0]
        self.assertEqual((invite["name"], invite["relation"]), ("Alex", "incoming"))

    def test_decline_and_disable(self):
        self.pair()
        self.poll("Sam", "solo")
        self.api("Alex", "request", "Sam")
        self.api("Sam", "decline", "Alex", world="a")
        self.assertFalse(self.poll("Sam", "solo")[0]["request"])
        self.poll("Sam", "coop", address="warm-hill.eu.e4mc.link")
        self.poll("Sam", "solo")
        with self.assertRaises(Problem):
            self.api("Alex", "join", "Sam")

    def test_unverified_identity_never_receives_token(self):
        def reject(name, proof):
            raise Problem("Java session verification failed")
        self.directory.verifier = reject
        proof = self.api("Pat", "challenge", "Sam")["nonce"] + "a" * 16
        with self.assertRaises(Problem):
            self.api("Pat", "login", "Sam", proof=proof)
        self.assertEqual(len(self.directory.sessions), 3)

    def test_http(self):
        server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        server.directory = self.directory
        self.addCleanup(server.server_close)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.shutdown)
        request = urllib.request.Request("http://127.0.0.1:%d/v1" % server.server_port,
            json.dumps({"op": "search", "name": "Sam"}).encode(),
            {"Authorization": "Bearer " + self.tokens["Alex"], "Content-Type": "application/json"})
        with urllib.request.urlopen(request, timeout=2) as response:
            self.assertEqual(json.load(response)["id"], self.ids["Sam"])
