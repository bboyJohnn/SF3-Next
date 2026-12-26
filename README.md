<p align="center">
  <img src="docs/sf3-next.svg" width="100%" alt="SF3 Next · Third Strike online">
</p>

<h1 align="center">SF3 Next</h1>

<p align="center">
  A Windows client for <strong>Street Fighter III: 3rd Strike</strong>.<br>
  Challenge a player, run a bracket or study your replays.
</p>

<p align="center">
  <strong><a href="https://github.com/bboyJohnn/SF3-Next/releases/latest">Download for Windows x64</a></strong>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu">Join Discord</a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>

> [!NOTE]
> **Public alpha · [0.9.44](https://github.com/bboyJohnn/SF3-Next/releases/latest)** for Windows x64
>
> **Development preview · 0.9.57** is not available for download yet. This guide covers both versions. Look for **Preview** to see what’s coming.

[First launch](#first-launch) · [Play](#play) · [Ranked sets](#ranked-sets) · [Tournaments](#tournaments) · [Training](#training) · [Replays](#replays) · [Account](#account) · [Help](#help) · [Source materials](#source-materials) · [Credits](#credits)

## First launch

Use **Windows 10 or 11 x64** with **.NET Framework 4.8 or later**. The portable client includes FBNeo, GGPO rollback and the Iroh network bridge. No separate Fightcade installation, Python, GitHub account or access token is required to play.

1. Open [Releases](https://github.com/bboyJohnn/SF3-Next/releases/latest). Under **Assets**, download the file ending in `-portable-x64.zip`.
2. Extract **the entire client** to a writable folder. Keep the emulator, configuration, public certificate and licenses together.
3. Put your own two game archives in `ROMs`, or point setup to a folder containing both. **Keep the game archives zipped.**
4. Launch **`SF3-Next.exe`**, choose a nickname and let setup verify the files. Your first connection creates a player ID and opens global chat.
5. After joining chat, open **Settings → Client → Back up account**.

```text
SF3 Next/
├── SF3-Next.exe
├── sf3-net.exe
├── emulator/
│   └── sf3-fbneo.exe
└── ROMs/
    ├── sfiii3.zip       ← parent set
    └── sfiii3nr1.zip    ← Japan 990512, No CD
```

This shows the files to look for. Keep the other folders from the ZIP too. The game itself is **not included**. The client verifies file contents as well as names. If either file fails verification, check the [setup instructions](#help) below.

## Play

**Preview · 0.9.57** — Browse the five banners on **Home**. Open the welcome banner for the lobby, GitHub and Discord, or jump straight to matchmaking, settings, tournaments or training.

| I want to… | Where to go |
| --- | --- |
| Play a specific person | In 0.9.44, choose **Challenge** in the online player list. In the **preview**, open the player’s profile and choose **Challenge** beside **Message**. |
| Play for Elo | **Matchmaking → Find match**. The search starts with nearby ratings and low ping, then widens over time. Both players must accept. |
| Host a casual session | **Lobby → Create room**. Choose a public listing or share a private invite code. Take a left or right seat and ready up. Both players must be ready. |
| Watch a set | **Preview** · Open a player’s profile or a live table and choose **Watch match**. Private games require room membership. |
| Stay in touch | **Friends** shows requests and unread messages. Use the player ID to recognize someone after a nickname change. |
| Play offline | Put both game archives in `ROMs` and launch `scripts\Play-Offline.cmd`. |

> [!TIP]
> **Set up P1 on your own PC, even when you sit on the right.** Your seat decides the side you play. Your local P1 mapping decides which buttons you press.

### After the final K.O.

**Public alpha · 0.9.44** — After a loss, tap a punch, kick or Start to play again. The winner keeps their fighter. Ranked sets end at two wins.

**Preview** — Both players have **10 seconds** to request another game. Release any held button, then tap **any punch, kick or Start**. The game keeps running while you decide.

- **Both confirm** → the losing player can pick a new fighter. The winner keeps their fighter and may change Super Art.
- **Either player passes** → the session ends for both. The completed game still counts. Declining a ranked rematch carries no extra penalty.
- **Set complete** → ranked play stops at two wins. Tournament play follows the event’s set length.

### Connection and display

SF3 Next uses GGPO rollback over Iroh and QUIC. The clients try a direct **P2P** path and can use a **Relay** when a direct route is unavailable. Before a match, check ping, jitter and packet loss. A short sample can change during play.

In the **preview**, **ping appears next to your opponent**. The rollback frame count and route appear on your side. Viewers see the players and score without either player’s network readout.

| Settings in the preview | What you can change |
| --- | --- |
| **Appearance** | Theme, wallpaper, player list side and width, connection icons or signal bars |
| **Game** | Match overlay, input delay, in-game chat, rematch timer and confirmation indicators. Hiding the timer leaves the deadline unchanged. |
| **Match acceptance** | Automatically accept a ranked match you searched for. Direct challenges still require a response. |
| **Client** | Language, account backup and local music. Add your own MP3s to `Music`. Playback pauses during matches. |
| **Emulator** | Video, sound, emulation and keyboard or gamepad controls |

## Ranked sets

Winning a **round** earns a round marker. Winning the required rounds earns a **game**. A ranked **set** is first to two games, or **FT2**. At 1–1, the next game decides the set if both players continue.

Elo changes **after each scored ranked game**. Leaving between games preserves the results already earned. Closing the emulator during an active ranked game can count as a forfeit. A network interruption has a **15-second** recovery window.

| D | C | B | A | S |
| :---: | :---: | :---: | :---: | :---: |
| Below 2,500 | 2,500–4,999 | 5,000–7,499 | 7,500–9,999 | 10,000+ |

New players start at **1,500 Elo**. Within a rolling hour, the same pair can play up to three ranked sets, or two involving a forfeit. The limit applies to the next pairing and leaves an active set intact.

Lobby results have their own win/loss record. Only ranked matchmaking changes Elo. Win **100 games with a fighter** across ranked and lobby play to unlock that fighter’s portrait.

## Tournaments

> [!NOTE]
> **Preview** · The tournament tab and bracket tools are coming in a future release.

**Tournaments** has a list and a calendar. Times follow the clock on your PC. Open an event to see the bracket, rules, entrants and chat. Tournament results are separate from ranked Elo.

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

## Training

In **Settings → Emulator → Controls**, choose a keyboard or gamepad, map your buttons and save a named preset. Use **Training** to choose a fighter, dummy, Super Arts and stage. Save the setup to repeat the same drill later.

| Key | During training |
| --- | --- |
| <kbd>F2</kbd> | Confirm the second player’s selection during manual character select |
| <kbd>F3</kbd> | Reset the round |
| <kbd>F4</kbd> | Return to character and Super Art selection |
| <kbd>F5</kbd> | Open FBNeo input settings |

**Preview · Automatic control import** — To edit bindings in FBNeo, launch a game from SF3 Next, press <kbd>F5</kbd> and leave **Auto-save input mapping** enabled. Close the emulator normally to import your changes. Existing named presets stay intact. Save a preset in **Controls** to recall those bindings when reconnecting the controller. Spectating and replay playback skip this import.

For a quick drill, set the dummy to block and test whether a string leaves a gap. Reset with <kbd>F3</kbd> between attempts.

## Replays

- **On this PC** · Open **Replays**, select a game and choose **Watch replay**. Local playback needs the two game archives and works offline.
- **From another player · Preview** · In **Replays → Match history**, choose an online player. Eligible recordings come from that player’s client. If the owner disconnects, try again when they return.
- **Live viewing · Preview** · The table host sends confirmed inputs to authorized viewers over Iroh. You can follow rematches with the running score. Joining a long set late can take time.

For shared replays and live viewing, both sides need clients that support direct transfers. These features are unavailable on 0.9.44.

The room service keeps match results and replay references with checksums. **Replay files stay on player devices.** The service manages viewer access without buffering the input stream.

## Account

Your nickname can change. Your player ID stays tied to a private key in your Windows profile. Sharing your public ID is enough to identify you. Keep the key and backups private.

1. Open **Settings → Client → Back up account** and choose a unique password of at least 12 characters.
2. Store the `.sf3account` file and password separately. Copy your replays, music and game files separately too.
3. On a fresh Windows profile, choose **Restore account** before registering a new player. Restoring will not overwrite a different account. A forgotten backup password cannot be recovered.

The server stores profile data, tournament entries, match results, rating history, friend requests and private messages. Private messages are **not end-to-end encrypted**. Direct connections, including network checks, may expose your IP address to another player. A relay can forward encrypted traffic.

## Help

<details>
<summary><strong>Setup cannot verify the game</strong></summary>

Check the folder for both ZIPs, including file extensions. Use the Japan 990512 No CD revision and matching parent set. Renaming a different set will fail validation. If you moved your game folder, select it again in setup.

</details>

<details>
<summary><strong>I cannot connect or find a match</strong></summary>

Open **Settings → Client → Network diagnostics** to check the lobby and relay. Leave active rooms or spectator sessions before starting a search. Check that the other player is available and that you have not reached the repeat-pair limit. To challenge a friend on 0.9.44, use the online player list.

</details>

<details>
<summary><strong>The update check failed</strong></summary>

The client checks public GitHub Releases at startup. You can still open the client if GitHub is unavailable. Retry from Settings or download the full portable ZIP. Before installing, back up your account, finish any match and close extra client windows.

</details>

<details>
<summary><strong>I found a bug</strong></summary>

[Open an issue](https://github.com/bboyJohnn/SF3-Next/issues) or ask in [Discord](https://discord.gg/NkuJc5cvu). Include the client and Windows versions, game mode, steps to reproduce, expected result and actual error. For network issues, include the route and approximate ping. Hide private details in screenshots. Never attach credentials, account backups or game files.

</details>

## Source materials

GitHub’s automatic **Source code** downloads contain the repository files. For the Windows client, download the **portable x64 ZIP** under [Releases](https://github.com/bboyJohnn/SF3-Next/releases/latest).

- **Fresh install** — Find the corresponding FBNeo, GGPO and network source materials in `licenses/SF3-Sources.zip` inside the portable package.
- **After an in-app update** — The archive on disk may belong to your previous version. Open **Settings**, find the licenses and sources panel and export the archive embedded in your running client.

## Credits

SF3 Next is an independent fan project, unaffiliated with Capcom. Game names, artwork, music and trademarks belong to their respective owners. The MIT license covers original SF3 Next code. Third-party components and media retain separate terms. The bundled emulator is for non-commercial use.

See `LICENSE`, `NOTICE.md` and the `licenses` folder in the portable package for component credits and license terms.

<p align="center">
  <a href="https://github.com/bboyJohnn/SF3-Next/releases/latest"><strong>Download SF3 Next</strong></a>
  &nbsp; · &nbsp; <a href="https://discord.gg/NkuJc5cvu">Join Discord</a>
  &nbsp; · &nbsp; <a href="https://github.com/bboyJohnn/SF3-Next/issues">Report a bug</a>
</p>
