# Playing with Java friends without a directory

## Play together

1. Open **Friends** in the Windows launcher. Keep your signed-in 26.3 game open. Use **Add friend** to find a Java name, check the skin and send an invite. Accept in the launcher or the game.
2. Pair once. One of you clicks **Copy code** next to the friend and sends it privately. The other clicks **Paste code** on the matching row. Only one person creates a code. Both sides save the link on this Windows account across instances. Treat this code as a secret. It is separate from a permanent world invitation.
3. When your friend is in singleplayer, click **Request to join**. The host can choose **Allow join** to enable temporary hosting for eligible Java friends. The host can also use `/coop enable`. Wait for the tunnel address to be published. Activity updates can take a minute.
4. Check the activity card for the game, loader, modpack and version. Use **Download modpack** to install a separate instance without launching or joining. For a published pack this includes the provider’s pack files and settings. For a custom setup, a hosting friend can supply the active mod jars only.
5. Choose **Download mods & join** at the Minecraft title screen to match the actual host setup. Existing matching mods are reused. If different files are needed, the game downloads and verifies them. Check **Review files**. Only choose **Run & join** if you trust the host. That button authorizes running third-party code in a separate 26.3 instance. The launcher checks the same account, host session and mod list before attempting to connect.
6. Run `/coop disable` to end guest hosting. To stop exchanging activity, open **… → Unlink**. If both people created different codes, unlink both and have just one person create a new code.

The guest transfer sends only mod jars. The launcher uses its supported loader version. Custom configuration, shaders, resource packs, other pack overrides, saves and permanent membership are excluded. Packs that need custom settings may still require manual setup. A published pack name is available for packs installed through this launcher. Other setups show a mod count and loader.

## Implementation and privacy

Pairing is optional. It shares game activity separately from Minecraft presence, including the pack label, loader, optional published provider, project and version information, a digest of the mod list, session identifier and, while sharing, the guest tunnel address. Both players must trust the person they give the code to. The code contains two UUIDs and a random 32-byte secret. It is stored privately under the Windows user profile, outside exported instances. Each direction uses a separate derived key with the existing signed and encrypted pkarr transport. Public relays can observe metadata such as timing and source IP. There is no group server to run.

The game polls paired friends approximately every 12 seconds, refreshes activity every 40 seconds and ignores activity older than 90 seconds. Requests target one session and expire after 90 seconds. Disabling sharing or changing worlds invalidates a temporary session. Stale listings can remain briefly. Admission checks still use the live Java friend list. A pair link grants no permanent membership or save sync. Existing world guest policy still applies.

The guest mod connection uses a separate protocol on the existing game tunnel. The first seven sync marker bytes are followed by 0x47. Session keys derive from the pair secret, host and world session. The guest sends a session key identifier and a fresh client nonce, receives a fresh server nonce and returns the existing sync client proof. Only the guest channel accepts these keys. SecureChannel protects the manifest and file frames. The guest compares the manifest hash to the published value. File requests identify only a listed SHA-512 and an aligned offset. The host sends at most 256 KiB per response and checks the live offer and path policy. No world transfer operations are available.

Local copies and Modrinth hash matches are preferred. Host-only jars require a direct path or the host’s existing bulkSyncOverRelay opt-in. Files are verified by size and SHA-512 in the game store, then checked again during instance creation. Verification establishes which bytes were downloaded. It cannot establish whether a mod is safe to run.

If relays are unavailable and both players already have matching mods, the host can use **Copy IP** in game and privately share the address for Multiplayer → Direct Connection.
