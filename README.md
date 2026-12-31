<p align="center">
  <img src="docs/screenshots/home.png" width="100%" alt="SF3 Next home screen with the 3rd Strike banner, global chat and online players">
</p>

<h1 align="center">SF3 Next</h1>
<p align="center">
  <strong>Street Fighter III: 3rd Strike</strong> for Windows x64<br>
  Meet in global chat, play a ranked set or run an eight-table tournament.
</p>

<p align="center">
  <a href="https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.87/SF3-Next-0.9.87-windows-x64.zip"><strong>⬇ Download for Windows</strong></a>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu"><strong>💬 Join Discord</strong></a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>

<p align="center"><sub>ALPHA &nbsp; / &nbsp; 0.9.87 &nbsp; / &nbsp; FBNeo &nbsp; + &nbsp; GGPO rollback &nbsp; / &nbsp; Iroh over QUIC</sub></p>

[First launch](#first-launch) · [Play](#play) · [Network graph](#network-graph) · [Match report](#match-report) · [Ranked sets](#ranked-sets) · [Tournaments](#tournaments) · [Training](#training) · [Replays](#replays) · [Account](#account) · [Help](#help) · [Source](#source-materials) · [Credits](#credits)

> [!NOTE]
> **Testing the netcode?** Try the [network graph](#network-graph) and share a [match report](#match-report) with your feedback. The home, settings, training and match report screenshots use 0.9.70 with sample players. The in-game graph comes from a two-player test with simulated delay. Some other examples show earlier builds.

## In this release

[0.9.87](https://github.com/bboyJohnn/SF3-Next/releases/tag/v0.9.87) updates GGPO frame timing, monitors connection quality and retries lobby sign-in after a disconnect. If you see stutter, note the video preset and route, then [save a match report](#match-report) before closing the client.

## First launch

Use **Windows 10 or 11 x64** with **.NET Framework 4.8 or later**. The portable ZIP includes the emulator and network software. You can play without a Fightcade installation, a GitHub account or developer tools.

> [!IMPORTANT]
> **Already on 0.9.70?** Back up your account, finish your match and close extra client windows. Choose **Update and restart** when prompted. Your Windows profile stores your account, settings and replays.

For a fresh installation or an older layout with sf3-net.exe in the top-level folder, use a new empty folder. New profiles start with the CRT 3×3 video preset.

1. Download [SF3 Next 0.9.87 for Windows x64](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.87/SF3-Next-0.9.87-windows-x64.zip). You can check the [SHA-256 checksum](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.87/SHA256SUMS.txt). This alpha is unsigned. Keep security protections enabled and stop if a security alert appears.
2. **Extract the entire ZIP** to a new folder you can write to. Never extract it over an older installation.
3. Put your own **`sfiii3.zip`** and **`sfiii3nr1.zip`** in `ROMs`, or point the client to a folder containing both. Keep these two archives zipped.
4. Run **`SF3-Next.exe`** in the top-level folder. It checks Windows and .NET before starting the client. Use this launcher every time.
5. New players start in English. Use the language menu on the welcome screen, enter a nickname and confirm your game folder. Returning players keep their language. The client verifies the game files. Your first online connection creates a player ID and opens global chat.
6. Open **Settings → Client → Back up account** before switching computers.

<details>
<summary><strong>📁 Where do the game files go?</strong></summary>

```text
SF3 Next/
├── SF3-Next.exe              Launch here
├── system/
│   ├── client.exe            Client interface
│   ├── sf3-net.exe           Network bridge
│   └── server/
│       └── relay/
│           └── ca.der        Public relay certificate
├── emulator/
│   └── sf3-fbneo.exe         Game emulator
└── ROMs/
    ├── sfiii3.zip            Parent set
    └── sfiii3nr1.zip         Japan 990512, No CD
```

Keep the other folders in the package too. Game ROMs are **not included**. The client checks file contents, so renaming another revision will fail. See `client/ROM.md` in the package for details.

</details>

### System check

<table>
<tr>
<td width="51%" valign="top">

**On a new PC** the client checks Windows, .NET, graphics, the emulator, the network bridge, the relay certificate and folder access.

If something is missing, choose **Open link** to visit the suggested site. Install the component yourself, then select **Retry**. Restart the client if Windows asks you to.

**Already playing?** Open **Settings → Client → Check system** to repeat the checks. ROM verification runs separately.

</td>
<td width="49%" align="center">
<img src="docs/screenshots/system-check.png" alt="Example of a system check with missing .NET Framework and an optional DirectX library" width="100%">
<br><sub>Example with simulated missing components</sub>
</td>
</tr>
</table>

Direct3D 11 is the default. Only the optional **Direct3D 9 Alt** renderer needs the legacy DirectX helper shown above. The client never installs system software for you.

## Play

On **Home**, use the arrows to browse the banners. Jump to matchmaking, settings, tournaments or training. The welcome banner opens the lobby and includes links to GitHub and Discord.

| I want to… | Where to go |
| --- | --- |
| Play a specific person | **Home → Online players → player profile → Challenge**. The button sits beside **Message**. If the player is busy, check their current activity instead. |
| Play for Elo | **Matchmaking → Find match**. The search starts with nearby ratings and low ping, then widens over time. Both players must accept. |
| Host a casual session | **Lobby → Create room**. Choose a public listing or share a private invite code. Take a left or right seat and ready up. Both players must be ready. |
| Watch a set | Open a player’s profile or a live table and choose **Watch match** when a slot is available. Private games require room membership. |
| Stay in touch | **Friends** shows requests and unread messages. Use the player ID to recognize someone after a nickname change. |
| Play offline | Put both game archives in `ROMs` and launch `scripts\Play-Offline.cmd`. |

> [!TIP]
> **Set up P1 on your own PC, even when you sit on the right.** Your seat decides the side you play. Your local P1 mapping decides which buttons you press.

### After the final K.O.

Both players have **10 seconds** to request another game. Release any held button, then tap **any punch, kick or Start**. The game keeps running while you decide.

- **Both confirm** → the losing player can pick a new fighter. The winner keeps their fighter and may change Super Art.
- **Either player passes** → the session ends for both. The completed game still counts. Declining a ranked rematch carries no extra penalty.
- **Set complete** → ranked play stops at two wins. Tournament play follows the event’s set length.

### Connection and display

**Before a match** · A value such as ~20 ms is an estimate based on approximate network regions. The server looks up both connections in an offline database, groups locations into broad areas and sends only a rounded estimate to the players. The profile flag has no effect. VPNs and indirect routes can skew this estimate. [IP Geolocation by DB-IP](https://db-ip.com) uses [City Lite](https://db-ip.com/db/download/ip-to-city-lite) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

The client checks connectivity through a relay. Hover over the ping in a match offer or focus the info button to see the relay measurement. The actual match ping becomes available once you connect. When no regional estimate is available, the lobby shows the relay round trip if measured. Ranked and ping-limited tournament matches require a successful check and compare the lower of the regional estimate and the measured relay round trip against the limit. A missing measurement never triggers a direct fallback.

A yellow Relay warning means that at least 10% of the probe replies were missing or measured jitter reached 30 ms, with at least seven replies. This measures the relay check before the match. The connection used for play may differ. The warning leaves the ready and auto-accept settings unchanged.

**Playing** · Both players must mark themselves ready at the table. For a challenge, the challenger sends the invitation and the other player accepts. Ranked play requires both players to accept, including any auto-accept preference they have enabled. Only then can the game try direct P2P using GGPO rollback over Iroh and QUIC. The network bridge compares measured latency, variation and missed probe replies across available paths. It favors P2P when the measurements are close and can use Relay when it performs better. Automatic input delay uses the measured route at launch. From 140 ms RTT, it reserves up to one extra frame (about 17 ms) to reduce prediction corrections. This shares the jitter allowance and keeps the five-frame limit. Delay stays fixed during play. Manual settings stay unchanged.

In a match, **ping appears next to your opponent**. The rollback frame count and route appear on your side. Viewers see the players and score without either player’s network readout.

| Settings | What you can change |
| --- | --- |
| **Appearance** | Theme, wallpaper, player list side and width, connection icons or signal bars |
| **Game** | Match overlay, network graph, input delay, in-game chat, rematch timer and confirmation indicators. Hiding the timer leaves the deadline unchanged. |
| **Match acceptance** | Automatically accept a ranked match you searched for. Direct challenges still require a response. |
| **Client** | Language, account backup and local music. Add your own MP3s to `Music`. Playback pauses during matches. |
| **Emulator** | Video, sound, emulation and keyboard or gamepad controls |

<p align="center">
  <img src="docs/screenshots/appearance.png" width="82%" alt="Appearance settings with themes, backgrounds and player list options">
  <br><sub>Settings → Appearance · Customize the lobby without changing the game.</sub>
</p>

## Network graph

Open **Settings → Game → Network and rollback graph**, select **On**, then **Save** before your next online match. The graph starts off by default. You can show it even with the top bar hidden.

<p align="center">
  <img src="docs/screenshots/network-graph.png" width="768" alt="The P, J and R plots at the bottom of a two-player match">
  <br><sub>Read the newest values on the right of each trace. The game keeps running while you monitor the connection.</sub>
</p>

| Row | What it shows | How to read it |
| --- | --- | --- |
| **P** | Ping in milliseconds | A higher round trip means your inputs take longer to reach the other player. |
| **J** | Jitter in milliseconds | Spikes mean the time between sending a packet and getting a reply is changing. |
| **R** | Rollback depth in frames | A spike shows how far GGPO had to rewind to apply late input. |
| **L** | Outgoing QUIC packet loss | The most recent five seconds of transport data, including control packets. Values above 10% reach the top of the graph. |

The counter needs at least one second of data and 32 sent packets on the same connection. It resets after a path change or a long gap. Loss detection can lag, and a relay may hide losses on the underlying network. A red indicator warns about loss at 3% or more, or jitter at 30 ms or more. It does not stop the match.

A match can switch between **Relay** and **P2P**. An improvement must persist for 650 ms before replacing a healthy route. When a path fails, a working backup can take over without waiting for that interval. The graph starts a new trace when the route changes. A dash means a fresh measurement is unavailable. The input delay stays fixed until you start a new session.

<details>
<summary><strong>Where is the switch?</strong></summary>

![Settings, Game, Network and rollback graph](docs/screenshots/game-settings.png)

</details>

## Reconnection and error reports

If the lobby loses its connection, leave the client open. It retries the login automatically with the same profile. A temporary outage does not queue chat messages or invitations for later delivery. Check the room after reconnecting because the server may have closed a match or released a seat. The ranked recovery deadline remains 15 seconds.

**Settings → Client → Local error reports** opens the error folder on this PC. SF3 Next keeps up to 20 small JSON files in @BT@%LOCALAPPDATA%\SF3Next\client\diagnostics\errors@BT@. Entries include the app version, UTC timestamp, category and available numeric error codes or reconnect timings. The app excludes exception text, paths, account details and chat. Repeated events of the same type are limited to one every 15 seconds. Nothing is sent automatically.

## Match report

After an online session, check **Last match quality** below the player list. If you dismiss the card, open **Settings → Client** while the app is still running. Select **Report a problem** to save a JSON file on your PC. Review it and share it yourself if you want help.

![Example of a completed session with average ping, jitter, maximum rollback and matching samples](docs/screenshots/match-quality.png)

- **Average ping** covers measured samples from the session. The report counts P2P and Relay samples separately. Jitter is the average absolute change between consecutive round trips on the same route. The live graph smooths these changes.
- **RB max** is the deepest rollback recorded across the session, including rematches.
- **Matching samples** count comparisons of the same confirmed frame on both PCs. Clients exchange a checksum of the game's main RAM every 60 confirmed frames. They do not compare the entire emulator state. Older clients may provide no samples. A missing sample does not count as a mismatch.
- **DESYNC** appears on the graph after two mismatches. Treat it as a reason to compare what each player saw. It cannot change a score or decide a match. If comparisons stop for 600 confirmed frames after the first comparison, the report marks the interruption until comparisons resume.

The report includes the client version, network measurements, delay, comparison counts, first mismatched frame and session flags. It excludes names, IDs, IP addresses, account keys, chat, input history and the checksums themselves. Nothing is uploaded by the report button. When a comparison fails, the client also keeps the most recent mismatch report for that profile in `%LOCALAPPDATA%\SF3Next\client\diagnostics`.

## Ranked sets

![Ranked matchmaking with the player count, search range and current ping limit](docs/screenshots/matchmaking.png)

In this example, Maru has **8,126 Elo**. The search starts at 8,026–8,226 with an 80 ms ping limit. The range widens as the wait grows.

Winning a **round** earns a round marker. Winning the required rounds earns a **game**. A ranked **set** is first to two games, or **FT2**. At 1–1, the next game decides the set if both players continue.

Elo changes **after each scored ranked game**. Leaving between games preserves the results already earned. Closing the emulator during an active ranked game can count as a forfeit. A network interruption has a **15-second** recovery window.

| ⚪ D | 🟢 C | 🔵 B | 🟣 A | 🟡 S |
| :---: | :---: | :---: | :---: | :---: |
| Below 2,500 | 2,500–4,999 | 5,000–7,499 | 7,500–9,999 | 10,000+ |

New players start at **1,500 Elo**. Within a rolling hour, the same pair can play up to three ranked sets, or two involving a forfeit. The limit applies to the next pairing and leaves an active set intact.

Lobby results have their own win/loss record. Only ranked matchmaking changes Elo. Win **100 games with a fighter** across ranked and lobby play to unlock that fighter’s portrait.

## Tournaments

**Tournaments** has a list and a calendar. Times follow the clock on your PC. Open an event to see the bracket, rules, entrants and chat. Tournament results are separate from ranked Elo.

![Midnight Arcade Cup bracket with a live semifinal, a held match and player chat](docs/screenshots/bracket.png)

**Reading the bracket** · In the example above, CrossCounter and Arcade are tied 1–1 on Table 1. Onyx and Maru are on hold. Select **My match** to find your pairing or **Full bracket** to see how the winners and losers advance.

### Enter an event

1. Open the listing or enter its private code. Select **Register**, or **Join waitlist** for a full event.
2. For manual check-in, reopen the event during the check-in window. Select **Check in** in the top right, next to **Withdraw**. Waitlisted players should check in too.
3. Watch the bracket for your call. Leave any other room or matchmaking queue, then choose **Ready to play**. Both players need to confirm.
4. If a connection drops, look for a recovery countdown. You may need to ready up again. The event keeps the confirmed score. An unresolved interruption can go to a judge.

> [!IMPORTANT]
> **Registration and check-in are separate.** By default, check-in opens 15 minutes before the start. For a 20:00 event, the button appears at 19:45. At least two eligible players must check in. An event with too few confirmed players cancels at its scheduled start.

### Host an event

Creating an event gives you organizer controls. **Register separately if you want to compete.** For a quick event, choose **Entry → Check-in → Automatic** during creation. Once everyone has joined, use **Manage → Start now**. Starting early admits only eligible, confirmed players.

| Format | Capacity | Progression |
| --- | ---: | --- |
| Single elimination | 4–128 | One lost set ends a run |
| Double elimination | 4–128 | A first loss moves the player to the lower bracket. A grand final reset is optional. |
| Round robin | 4–16 | Everyone plays everyone |
| Swiss | 4–64 | Pairings follow the standings |
| Groups and playoffs | 4–64 | Group play leads into a knockout bracket |

Choose random or Elo seeding, **one to eight tables**, and FT1, FT2, FT3, FT5 or FT10. You can run early matches in parallel and play finals one at a time. Organizers can appoint judges and streamers, pause an event and review interrupted sets.

Checked-in competitors and spectators use separate chats. The profile shows podium finishes. Open **All events** for placements and choose **Pin to profile** to feature one of your events.

<p align="center">
  <img src="docs/screenshots/podium.png" width="82%" alt="The tournament podium with the winner in the center and the other two medalists">
  <br><sub>Midnight Arcade Cup · Final standings</sub>
</p>

## Training

![Training settings for Ryu against Ken, with dummy defense and hotkeys](docs/screenshots/training.png)

In **Settings → Emulator → Controls**, choose a keyboard or gamepad, map your buttons and save a named preset. Use **Training** to choose a fighter, dummy, Super Arts and stage. Save the setup to repeat the same drill later.

| Key | During training |
| --- | --- |
| <kbd>F2</kbd> | Confirm the second player’s selection during manual character select |
| <kbd>F3</kbd> | Reset the round |
| <kbd>F4</kbd> | Return to character and Super Art selection |
| <kbd>F5</kbd> | Open FBNeo input settings |
| <kbd>F6</kbd> / <kbd>F7</kbd> | Record or play a sequence |
| <kbd>F8</kbd> | Switch recording slots |
| <kbd>F9</kbd> / <kbd>F11</kbd> | Show hitboxes or input history |

To edit bindings in FBNeo, launch a game from SF3 Next, press <kbd>F5</kbd> and leave **Auto-save input mapping** enabled. Close the emulator normally to import your changes. Existing named presets stay intact. Save a preset in **Controls** to recall those bindings when reconnecting the controller. Spectating and replay playback skip this import.

> [!TIP]
> **Try a combo check.** Set the dummy to block after the first hit. If the dummy blocks the next attack, there’s a gap in your string. Reset with <kbd>F3</kbd> and try a different timing.

## Replays

- **On this PC** · Open **Replays**, select a game and choose **Watch replay**. Local playback needs the two game archives and works offline.
- **From another player** · In **Replays → Match history**, choose an online player. Eligible recordings come from that player’s client. If the owner disconnects, try again when they return.
- **Live viewing** · The table host sends confirmed inputs to authorized viewers over an encrypted Iroh relay connection. You can follow rematches with the running score. Joining a long set late can take time.

The room service keeps match results and replay references with checksums. **Replay files stay on player devices.** The service manages viewer access without buffering the input stream.

## Account

**Account migration since 0.9.60** · Close older copies of SF3 Next before opening the new client. On first launch the client moves existing account keys from %LOCALAPPDATA%\SF3Next\relay-test to %LOCALAPPDATA%\SF3Next\profiles. If interrupted, start the new client again. If two different keys share a filename, both are preserved and sign-in is paused. Check your backups before making any changes. Versions before 0.9.60 still look in the old folder. Use 0.9.65 or later for relay-only lobby measurements and 0.9.66 or later for regional estimates.

Your nickname can change. Your player ID stays tied to a private key in your Windows profile. Sharing your public ID is enough to identify you. Keep the key and backups private.

1. Open **Settings → Client → Back up account** and choose a unique password of at least 12 characters.
2. Store the `.sf3account` file and password separately. Copy your replays, music and game files separately too.
3. On a fresh Windows profile, choose **Restore account** before registering a new player. Restoring will not overwrite a different account. A forgotten backup password cannot be recovered.

The server stores profile data, tournament entries, match results, rating history, friend requests and private messages. Private messages are **not end-to-end encrypted**. Lobby checks, live viewing and replay transfers use a separate relay-only connection in this version. The relay operator sees connection addresses. A direct game connection can reveal your IP address to the opponent. Earlier client versions may probe directly before a match. Both players should update.

## Help

<details>
<summary><strong>The client does not open on a new PC</strong></summary>

Run `SF3-Next.exe` from the top-level folder to check Windows and .NET. Get the [Microsoft .NET Framework 4.8 Runtime](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) if prompted. If `system/client.exe` or another component is missing, extract the full ZIP into a new, empty folder.

</details>

<details>
<summary><strong>Setup cannot verify the game</strong></summary>

Check the folder for both ZIPs, including file extensions. Use the Japan 990512 No CD revision and matching parent set. Renaming a different set will fail validation. If you moved your game folder, select it again in setup.

</details>

<details>
<summary><strong>I cannot connect or find a match</strong></summary>

Open **Settings → Client → Network diagnostics** to check the lobby and relay. Leave active rooms or spectator sessions before starting a search. Check that the other player is available and that you have not reached the repeat-pair limit. To play a particular friend, use their profile.

</details>

<details>
<summary><strong>The update check failed</strong></summary>

The client checks public GitHub Releases at startup. You can still open the client if GitHub is unavailable. Retry from Settings. After a successful update, the client verifies the installed files and removes the temporary backup. Account backups and replays are kept separately.

</details>

<details>
<summary><strong>I found a bug</strong></summary>

[Open an issue](https://github.com/bboyJohnn/SF3-Next/issues) or ask in [Discord](https://discord.gg/NkuJc5cvu). Include the client and Windows versions, game mode, steps to reproduce, expected result and actual error. For network issues, include the [match report](#match-report) if available and describe what each player saw. Hide private details in screenshots. Never attach credentials, account backups or game files.

</details>

## Source materials

The Windows client source lives at the repository root. Start with [App.cs](App.cs) and [Main.xaml](Main.xaml), or use [Build.ps1](Build.ps1) to compile the launcher and desktop client. See the [build guide](docs/BUILD.md) and the [MIT license](LICENSE) for the original code.

GitHub’s automatic **Source code** downloads contain the repository files. The Windows package for this guide is `SF3-Next-0.9.87-windows-x64.zip`.

- **Fresh install** — Find the corresponding FBNeo, GGPO and network source materials in `licenses/SF3-Sources.zip` inside the portable package.
- **After an in-app update** — The archive on disk may belong to your previous version. Open **Settings**, find the licenses and sources panel and export the archive embedded in your running client.

## Credits

SF3 Next is an independent fan project, unaffiliated with Capcom. Game names, artwork, music and trademarks belong to their respective owners. The MIT license covers original SF3 Next code. Third-party components and media retain separate terms. The bundled emulator is for non-commercial use.

See `LICENSE`, `NOTICE.md` and the `licenses` folder in the portable package for component credits and license terms.

<p align="center">
  <a href="#sf3-next">↑ Back to top</a> &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.87/SF3-Next-0.9.87-windows-x64.zip"><strong>Download SF3 Next</strong></a>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu">Join Discord</a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>
