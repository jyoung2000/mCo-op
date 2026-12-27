# Playing with Java friends without a directory

## Available in 0.1.6

Minecraft handles friend requests, account identity, privacy settings and online status. Its friend list does not supply a private tunnel address or a request-to-join channel. No MCo-op directory or server URL is needed.

1. Message a friend privately to ask to play. Include your Java name. They can check the name in their Minecraft Friends list.
2. The host opens the world and runs `/coop enable`. This grants temporary access to eligible Java friends. Once the tunnel is ready, choose **Copy IP** in Friends and send the address privately.
3. The guest uses Multiplayer → Direct Connection. The host checks the signed-in UUID. The address grants no permanent membership or save synchronization. Run `/coop disable` to close temporary hosting.

This uses the existing e4mc tunnel and Minecraft services. The host must remain online. Treat the address as private.

## Proposed in-game exchange

The following design removes manual address entry without adding a directory. Delivery uses the players’ choice of private messenger. Automatic background delivery would require a separate agreed channel. Public usernames, UUIDs and presence cannot serve as secrets.

- **Ask** generates a short-lived request addressed to the selected friend. Include a random request ID, sender and target UUIDs, and expiration. Copy on explicit action. Never monitor the clipboard.
- **Review request** imports only on explicit paste. Bound input size and reject unexpected fields, wrong recipients, expired or duplicate IDs, blocked users and nonfriends. Resolve the claimed sender from the current friend list. Show that the sender is unverified until the host confirms the private conversation. Never use the pasted name as identity proof.
- **Accept** explains the scope of access, rechecks the active world and friend list and enables temporary hosting only with the host’s consent. A response binds the request ID and both UUIDs to the current session and its guest address. Decline discards the pending request. Do not include account tokens, persistent keys or world data.
- **Join** checks a matching outstanding request, expiry, sender, recipient and the existing tunnel hostname rules. Show the destination and require confirmation at the title screen. Never auto-connect or leave an open world. Host-side Minecraft authentication and the live guest list remain authoritative.
- Invalidate pending exchanges on logout, removal, disable, world change or timeout. A compromised messenger can spoof messages. Before enabling unattended exchange, require an authenticated transport with explicit device pairing and revocation.

No new wire format ships here. Before implementation, test two signed-in accounts, stale requests, cross-world replay, forged messages, removed friends, lost connectivity and guest disconnection on both loaders.
