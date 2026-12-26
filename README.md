<p align="center">
  <img src="docs/screenshots/home.png" width="100%" alt="SF3 Next home screen with the 3rd Strike banner, global chat and online players">
</p>

<h1 align="center">SF3 Next</h1>
<p align="center">
  <strong>Street Fighter III: 3rd Strike</strong> for Windows x64<br>
  Meet in global chat, play a ranked set or run an eight-table tournament.
</p>

<p align="center">
  <a href="https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.62/SF3-Next-0.9.62-windows-x64.zip"><strong>⬇ Download for Windows</strong></a>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu"><strong>💬 Join Discord</strong></a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>

<p align="center"><sub>ALPHA &nbsp; / &nbsp; 0.9.62 GUIDE &nbsp; / &nbsp; FBNeo &nbsp; + &nbsp; GGPO rollback &nbsp; / &nbsp; Iroh over QUIC</sub></p>

[First launch](#first-launch) · [Play](#play) · [Ranked sets](#ranked-sets) · [Tournaments](#tournaments) · [Training](#training) · [Replays](#replays) · [Account](#account) · [Help](#help) · [Source](#source-materials) · [Credits](#credits)

> [!NOTE]
> **New installation?** Download the Windows ZIP above and start `SF3-Next.exe`. The separate `-portable-x64.zip` asset is for older clients using the built-in updater. The screenshots show the 0.9.58 interface with sample players, messages and results.

## First launch

**New in 0.9.62** · A new profile on a clean installation starts with **CRT 3×3**. You can switch presets under **Settings → Emulator → Video**. If you already have FBNeo settings, the client leaves them in place.

Use **Windows 10 or 11 x64** with **.NET Framework 4.8 or later**. The portable ZIP includes the emulator and network software. You can play without a Fightcade installation, a GitHub account or developer tools.

> [!IMPORTANT]
> **Already playing?** Finish your match, back up your account and close extra windows. Choose **Update and restart** in SF3 Next. Your current video preset, controls, account and folder layout stay in place. For the new single-launcher layout, extract the full Windows ZIP into a new, empty folder. Keep the same Windows account to retain your profile and local replays. Once your keys have migrated, use 0.9.61 or later.

1. Download [**SF3-Next-0.9.62-windows-x64.zip**](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.62/SF3-Next-0.9.62-windows-x64.zip). You can verify the ZIP against [SHA256SUMS.txt](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.62/SHA256SUMS.txt).
2. **Extract the entire ZIP** to a new folder you can write to. Never extract it over an older installation.
3. Put your own **`sfiii3.zip`** and **`sfiii3nr1.zip`** in `ROMs`, or point the client to a folder containing both. Keep these two archives zipped.
4. Run **`SF3-Next.exe`** in the top-level folder. It checks Windows and .NET before starting the client. Use this launcher every time.
5. On first launch, choose a nickname and confirm your game folder. The client verifies the game files. Your first online connection creates a player ID and opens global chat.
6. Open **Settings → Client → Back up account** before switching computers.

<details>
<summary><strong>📁 Where do the game files go?</strong></summary>

```text
SF3 Next/
├── SF3-Next.exe              Launch here
├── FILES-RU.md               Folder guide in Russian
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

Keep the other folders in the package too. See `FILES-RU.md` in the top-level folder for a Russian guide to settings, profiles and replays. Game ROMs are **not included**. The client checks file contents, so renaming another revision will fail. See `client/ROM.md` in the package for details.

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

SF3 Next uses GGPO rollback over Iroh and QUIC. The clients try a direct **P2P** path and can use a **Relay** when a direct route is unavailable. Before a match, check ping, jitter and packet loss. A short sample can change during play.

In a match, **ping appears next to your opponent**. The rollback frame count and route appear on your side. Viewers see the players and score without either player’s network readout.

| Settings | What you can change |
| --- | --- |
| **Appearance** | Theme, wallpaper, player list side and width, connection icons or signal bars |
| **Game** | Match overlay, input delay, in-game chat, rematch timer and confirmation indicators. Hiding the timer leaves the deadline unchanged. |
| **Match acceptance** | Automatically accept a ranked match you searched for. Direct challenges still require a response. |
| **Client** | Language, account backup and local music. Add your own MP3s to `Music`. Playback pauses during matches. |
| **Emulator** | Video, sound, emulation and keyboard or gamepad controls |

<p align="center">
  <img src="docs/screenshots/appearance.png" width="82%" alt="Appearance settings with themes, backgrounds and player list options">
  <br><sub>Settings → Appearance · Customize the lobby without changing the game.</sub>
</p>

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
- **Live viewing** · The table host sends confirmed inputs to authorized viewers over Iroh. You can follow rematches with the running score. Joining a long set late can take time.

The room service keeps match results and replay references with checksums. **Replay files stay on player devices.** The service manages viewer access without buffering the input stream.

## Account

**Account migration since 0.9.60** · Close older copies of SF3 Next before opening the new client. On first launch the client moves existing account keys from `%LOCALAPPDATA%\SF3Next\relay-test` to `%LOCALAPPDATA%\SF3Next\profiles`. If interrupted, start the new client again. If two different keys share a filename, both are preserved and sign-in is paused. Check your backups before making any changes. Versions before 0.9.60 still look in the old folder. Use 0.9.61 or later for online play.

Your nickname can change. Your player ID stays tied to a private key in your Windows profile. Sharing your public ID is enough to identify you. Keep the key and backups private.

1. Open **Settings → Client → Back up account** and choose a unique password of at least 12 characters.
2. Store the `.sf3account` file and password separately. Copy your replays, music and game files separately too.
3. On a fresh Windows profile, choose **Restore account** before registering a new player. Restoring will not overwrite a different account. A forgotten backup password cannot be recovered.

The server stores profile data, tournament entries, match results, rating history, friend requests and private messages. Private messages are **not end-to-end encrypted**. Direct connections, including network checks, may expose your IP address to another player. A relay can forward encrypted traffic.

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

The client checks public GitHub Releases at startup. You can still open the client if GitHub is unavailable. Retry from Settings. If the built-in update is unavailable, follow the [fresh installation steps](#first-launch).

</details>

<details>
<summary><strong>I found a bug</strong></summary>

[Open an issue](https://github.com/bboyJohnn/SF3-Next/issues) or ask in [Discord](https://discord.gg/NkuJc5cvu). Include the client and Windows versions, game mode, steps to reproduce, expected result and actual error. For network issues, include the route and approximate ping. Hide private details in screenshots. Never attach credentials, account backups or game files.

</details>

## Source materials

The [0.9.62 client source](https://github.com/bboyJohnn/SF3-Next/tree/v0.9.62/client) matches the Windows download above. See [Build the Windows client](docs/BUILD.md) for instructions and the [MIT license](LICENSE) for the original code.

- **Fresh install** — Find the corresponding FBNeo, GGPO and network source materials in `licenses/SF3-Sources.zip` inside the portable package.
- **After an in-app update** — The archive on disk may belong to your previous version. Open **Settings**, find the licenses and sources panel and export the archive embedded in your running client.

## Credits

SF3 Next is an independent fan project, unaffiliated with Capcom. Game names, artwork, music and trademarks belong to their respective owners. The MIT license covers original SF3 Next code. Third-party components and media retain separate terms. The bundled emulator is for non-commercial use.

See `LICENSE`, `NOTICE.md` and the `licenses` folder in the portable package for component credits and license terms.

<p align="center">
  <a href="#sf3-next">↑ Back to top</a> &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.62/SF3-Next-0.9.62-windows-x64.zip"><strong>Download SF3 Next</strong></a>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu">Join Discord</a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>
