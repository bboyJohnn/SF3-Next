# Building the SF3 Next desktop client

This guide builds the Windows launcher and desktop client for **0.9.97**. The build script verifies the 0.9.97 package before extracting its resources. To play without compiling, use the [Windows download](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.97/SF3-Next-0.9.97-windows-x64.zip) and the [first launch guide](../README.md#first-launch).

## What the build needs

- Windows x64, .NET Framework 4.8 and PowerShell 7.4 or newer.
- Visual Studio Build Tools with MSBuild, Roslyn, the MSVC x86/x64 C++ tools and a Windows SDK with x86 libraries. The small native launcher runs before the 64-bit .NET client.
- A local copy of [SF3-Next-0.9.97-windows-x64.zip](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.97/SF3-Next-0.9.97-windows-x64.zip). Leave it zipped. The build checks its SHA-256 before extraction and works offline once you have the tools and this file.

The ZIP supplies the matching emulator, network bridge, public relay certificate, non-code resources, license notices and component source archive. The script reads resource data from the packaged assembly without executing it. It compiles both the launcher and the desktop client from this checkout.

## Build

Run the following command from the root of the current checkout. The default output is a new `build` folder inside the repository. If it already exists, choose a new path with `-Destination`.

```powershell
.\Build.ps1 -Package "$HOME\Downloads\SF3-Next-0.9.97-windows-x64.zip"
```

Open `build\SF3-Next.exe` after the command succeeds. Keep the output folder together. You can build without any game files. To play, supply your own ROMs as described in the [player guide](../README.md#first-launch). Launching the rebuilt client uses the same Windows account storage as the regular client.

## Source map

| Path | Purpose |
| --- | --- |
| [bootstrap](../bootstrap) | Native launcher, Windows checks and application manifest |
| [Main.xaml](../Main.xaml) and [App.cs](../App.cs) | Main window, navigation and application startup |
| [languages](../languages) | Interface translations |
| [LobbyWire.cs](../LobbyWire.cs) and [Session.cs](../Session.cs) | Desktop side of lobby communication and game sessions |
| [ReleaseClient.cs](../ReleaseClient.cs) and [UpdateInstall.cs](../UpdateInstall.cs) | Release discovery, package validation and installation |
| [ConnectionSamples.cs](../ConnectionSamples.cs) and [MatchHealth.cs](../MatchHealth.cs) | Network samples and match summaries |
| [ReplayPlayer.cs](../ReplayPlayer.cs), [ReplayBridge.cs](../ReplayBridge.cs) and [ReplayTakeoverInput.cs](../ReplayTakeoverInput.cs) | Playback controls, emulator communication and takeover |
| [TournamentLive.cs](../TournamentLive.cs), [TournamentDirector.cs](../TournamentDirector.cs) and [TournamentManage.cs](../TournamentManage.cs) | Live viewing, external windows and organizer actions |
| [ClientDiagnostics.cs](../ClientDiagnostics.cs) | Local error reports and reconnect diagnostics |
| [Build.ps1](../Build.ps1) | Exact list of C# compilation inputs and resource handling |

Some C# files ending in `Test.cs` or `Tests.cs` define parts of the same window class as the release client. They are required compilation inputs. This build leaves the QA entry point disabled.

The [MIT license](../LICENSE) covers original client code. The source also contains [Phosphor icons](../arcade/fill/LICENSE.txt) and [Tabler icons](../UI-NOTICES.txt) with their own MIT notices. The [replay icon credits](../UI-NOTICES.txt) include authors and license terms for the input display. Artwork, sound, fonts, the emulator, GGPO and other third-party components keep their own terms. See `NOTICE.md` and `licenses` inside the Windows package. Hosting software and deployment configuration are outside this checkout.
