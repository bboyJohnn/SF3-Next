# SF3 Next

A Windows x64 client for playing **Street Fighter III: 3rd Strike** online. SF3 Next includes a standalone FBNeo build, GGPO rollback and an Iroh transport that can connect players directly or through a relay.

[Download the latest Windows release](https://github.com/bboyJohnn/SF3-Next/releases/latest) · [Release history](https://github.com/bboyJohnn/SF3-Next/releases) · [Report a problem](https://github.com/bboyJohnn/SF3-Next/issues)

## First launch

Use 64-bit Windows 10 or 11 with .NET Framework 4.8 or later. You can play without a separate Fightcade installation, Python or a developer toolchain.

1. In **Assets**, download the file ending in `-portable-x64.zip`. GitHub's automatic source archives do not include the application.
2. Extract the entire package to a writable folder. Keep the emulator, configuration, licenses and server certificate together.
3. Put your own **`sfiii3.zip`** and **`sfiii3nr1.zip`** in `ROMs`, or select the folder containing both files during setup. Leave both game archives zipped. The supported game is **Japan 990512, No CD**.
4. Run **`SF3-Next.exe`**, choose a nickname and let the client verify the files. Your first online connection registers a player ID and opens the public chat.
5. Open **Settings → Client** and back up your account before moving to another PC.

The download contains no game ROMs or soundtrack. To play offline, place both game archives in `ROMs` and run `scripts\Play-Offline.cmd`. You can add your own MP3 files to `Music`.

## Playing online

| Mode | How it works |
| --- | --- |
| Ranked | Matchmaking considers connection quality and rating. Each set ends at two game wins. Elo changes after each completed game. |
| Lobby | Join a public room or enter a private code. Pick a seat and ready up. Lobby wins and losses are tracked separately and do not change Elo. |
| Spectating | Join a live table and follow rematches with the running score. |
| Training | Pick your fighter, dummy and stage, then test your controls or practice offline. |
| Replays | Watch recordings saved on your PC. You can request shared replays from a player who is online. |

You may decline a rematch between games without a penalty. Leaving an active ranked game can count as a technical loss. A connection outage has a 15-second recovery window.

Starting with **0.9.39**, ranked matchmaking limits repeat pairings to three sets against the same opponent in a rolling hour, or two sets involving a technical loss. This does not interrupt an ongoing set. The profile flags three or more unilateral technical losses in 24 hours. Character statistics use confirmed results with fighter data, so older matches can be missing from these totals.

## Account and privacy

Your nickname can change while your player ID stays the same. The private key lives in your Windows profile. Use **Back up account** to create a password-protected `.sf3account` file. Choose a unique password of at least 12 characters. Store the file and password separately. On a fresh profile, choose **Restore account** before registering a new player. Restoring will not overwrite a different account.

The account backup does not include game files, music or replays. The server stores profile data, results, rating history, friend requests and private messages. Private messages are not end-to-end encrypted. Replay files stay on player devices. Direct connections, including network probes, can reveal your IP address to another player.

## Updates and troubleshooting

- The client checks GitHub Releases on startup. Finish any match and close extra instances before installing an update. Starting with 0.9.39, the update window shows release notes and the installer can retry an interrupted download.
- If setup opens without an update offer just after a release, check again from Settings a little later. You can also download the full portable ZIP from the release page.
- If the game check fails, verify that both ZIPs are in the same folder and match the supported revision. Renaming a different set will not fix it.
- Open **Settings → Client → Network diagnostics** to check the lobby and relay services. The pre-match check shows the route, ping, jitter and packet loss. A short sample can change during play.
- To report a problem, include the client version, Windows version, exact steps and error text. Remove private data. Never attach a player key, account backup or game archive.

## Licenses and credits

Original SF3 Next code is licensed under MIT. FBNeo, GGPO and other third-party components retain their own licenses. This bundle is intended for non-commercial use. See `LICENSE`, `NOTICE.md` and the component notices in the portable package. A fresh installation includes the corresponding FBNeo, GGPO and transport source materials in `licenses/SF3-Sources.zip`.

**After an in-app update**, the separate source archive on disk may still belong to the previous version. To get the matching copy, open Settings, find the licenses and sources panel and choose the option to save sources. The client exports the archive embedded in the running version.

SF3 Next is an independent fan project and is not affiliated with Capcom. Game names and trademarks belong to their respective owners.
