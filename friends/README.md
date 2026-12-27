# MCo-op Friends for Java 26.3

**Java Friends is built in.** Use launcher 0.1.10 with MCo-op 0.1.6. Update existing 26.3 instances first. Sign in with a Java account that allows multiplayer and enable the Friends List and incoming requests in Online Options.

1. Choose **Friends → Add friend**, enter the exact Java username and click **Search**. Check the skin and select your instance. The launcher looks up public profiles and skins through Minecraft services. Your account credentials stay with Minecraft.
2. If the game is closed, choose **Open in Minecraft** or create a new instance. Click **Invite** in Minecraft or return to the launcher with that signed-in game running, check the account and choose **Send invite**. The launcher selection expires after ten minutes and cannot send anything by itself.
3. Use **Accept** beside a name in the launcher Friends menu, or open **Co-op Worlds → Friends** in game. In Minecraft choose **Accept** or **Decline**. Use `/coop friends` while playing. Online status depends on your friends’ privacy settings.

[Hosting and sharing a guest address](../docs/FRIEND-EXCHANGE.md) works without a directory. Automatic **Ask** and **Join** below require the optional directory. If you previously set a URL, close the game and choose **Friends → Advanced → Turn off** to return to Java Friends. Private friendships stay on that server.

## Optional private directory

Private directory mode is opt-in. Each group needs one trusted service. Use the same service URL on both clients. This is separate from Minecraft's built-in friends list. The operator can see player names, UUIDs, friendships, pending requests, activity and current tunnel addresses. A malicious operator could authorize unwanted guests. Only configure a service you trust.

## Host the directory

Use Python 3.11 or later on a computer that stays online. The service uses the standard library and SQLite. Keep its directory writable only by the service account. From this directory run

```sh
python -B -m unittest discover -v
python server.py
```

It listens on 127.0.0.1 port 8787. For two local clients use `http://127.0.0.1:8787`. For separate PCs, use your own domain with HTTPS and a reverse proxy on the same host. Keep port 8787 private. For example, with nginx inside an HTTPS virtual host using your certificate, define this zone in the http context

```nginx
limit_req_zone $binary_remote_addr zone=coop_friends:10m rate=5r/s;
```

Then put this location in that host

```nginx
location = /v1 {
    limit_req zone=coop_friends burst=20 nodelay;
    client_max_body_size 2k;
    proxy_pass http://127.0.0.1:8787;
    proxy_read_timeout 12s;
}
```

Allow outbound HTTPS to sessionserver.mojang.com and api.minecraftservices.com. Keep authorization headers and request bodies out of logs. Stop with Ctrl+C. Back up friends.sqlite while stopped. A restart preserves relationships, pending friend requests and request preferences. Presence, join requests and access sessions are temporary. The service is designed for a small private group.

## Connect each player

1. Close Minecraft and install MCo-op 0.1.5 in the instance's mods folder, replacing the previous MCo-op jar. Keep the normal 26.3 loader dependencies. Use a separate test instance to avoid automatic installer repairs.
2. In launcher 0.1.10 choose **Friends → Advanced**, select the instance, enter your server origin and choose **Save server**. For manual setup, create `config/dropin/friends-url.txt` inside that instance. Put the service origin alone on one line, for example `https://friends.example.org`. Do not put any credentials there.
3. Start the game with a signed-in Java account that allows multiplayer and friends. Choose **Co-op Worlds → Friends**. A successful connection shows **Connected**. Remove the file and restart to opt out.
4. Search by exact Java name. **Invite** sends a request to that UUID. Players who have not configured this service can receive their request when they first connect. Both users must use the service to exchange status or play through Friends.
5. Accept or decline in Friends. **Ask** requests that someone in singleplayer start sharing. The host sees your name. Accepting starts guest access for **all mutual friends** for this session. Once hosting is ready, leave your own world and select **Join** from the title menu. This never abandons an open world automatically.

## Chat

| Command | Action |
| --- | --- |
| `/coop friends` | Open friends, online status and pending requests |
| `/coop add friend Alex` | Request friendship with Alex |
| `/coop remove friend Alex` | Remove the friendship or cancel a pending request |
| `/coop enable` | Open your current private world to verified friends |
| `/coop disable` | Close temporary sharing and disconnect guests |

Omit the name to open the Friends screen. The client handles typed commands locally. Existing `/coop code` and `/coop code share` retain their full-trust meaning. No friend action gives out a world key or a synchronized copy.

Temporary sharing requires e4mc hosting and a compatible game and mod setup. Close an existing manual LAN session before enabling it. On an already persistent MCo-op world, disabling friend sharing hides its listing and disconnects friend guests. Existing invitation rights and the world's independent guest policy remain in effect.

In private directory mode, status refreshes about every seven seconds. A disconnected player expires after 35 seconds. Join requests expire after 90 seconds or when the host changes worlds. The client stops temporary sharing after 30 seconds without a valid directory refresh. If a link cannot be established, check the URL, HTTPS certificate, Java account permissions and e4mc availability. The service never needs your Microsoft password, access token, world invite or save.
