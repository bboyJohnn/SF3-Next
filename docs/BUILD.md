# Building the SF3 Next desktop client

The **main** branch builds the **0.9.62 development client**. New profiles start with the CRT 3×3 preset. Existing profiles keep their settings. For the exact launcher and client sources used by the published 0.9.61 build, use [the 0.9.61 source snapshot](https://github.com/bboyJohnn/SF3-Next/tree/cb7fcf7a6c4bed68f95adb46ec021eb8ae007e6a). To play without compiling, use the [Windows download](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.61/SF3-Next-0.9.61-windows-x64.zip) and the [first launch guide](../README.md#first-launch).

## What the build needs

- Windows x64, .NET Framework 4.8 and PowerShell 7.4 or newer.
- Visual Studio Build Tools with MSBuild, Roslyn, the MSVC x86/x64 C++ tools and a Windows SDK with x86 libraries. The small native launcher runs before the 64-bit .NET client.
- A local copy of [SF3-Next-0.9.61-windows-x64.zip](https://github.com/bboyJohnn/SF3-Next/releases/download/v0.9.61/SF3-Next-0.9.61-windows-x64.zip). Leave it zipped. The build checks its SHA-256 before extraction and works offline once you have the tools and this file.

The ZIP supplies the matching emulator, network bridge, public relay certificate, non-code resources, license notices and component source archive. The script reads resource data from the packaged assembly without executing it. It compiles both the launcher and the desktop client from this checkout.

## Build

Both source versions use the 0.9.61 ZIP for companion files, including its player guide. The v0.9.61 release tag predates the client source publication. From the repository root in PowerShell, point `-Package` to your downloaded file and choose an output directory that does not exist yet.

```powershell
.\client\Build.ps1 -Package "$HOME\Downloads\SF3-Next-0.9.61-windows-x64.zip" -Destination .\build
```

Open `build\SF3-Next.exe` after the command succeeds. Keep the output folder together. You can build without any game files. To play, supply your own ROMs as described in the [player guide](../README.md#first-launch). Launching the rebuilt client uses the same Windows account storage as the regular client.

## Source map

| Path | Purpose |
| --- | --- |
| [client/bootstrap](../client/bootstrap) | Native launcher, Windows checks and application manifest |
| [client/Main.xaml](../client/Main.xaml) and [client/App.cs](../client/App.cs) | Main window, navigation and application startup |
| [client/languages](../client/languages) | Interface translations |
| [client/LobbyWire.cs](../client/LobbyWire.cs) and [client/Session.cs](../client/Session.cs) | Desktop side of lobby communication and game sessions |
| [client/ReleaseClient.cs](../client/ReleaseClient.cs) and [client/UpdateInstall.cs](../client/UpdateInstall.cs) | Release discovery, package validation and installation |
| [client/Build.ps1](../client/Build.ps1) | Exact list of C# compilation inputs and resource handling |

Some C# files ending in `Test.cs` or `Tests.cs` define parts of the same window class as the release client. They are required compilation inputs. This build leaves the QA entry point disabled.

The [MIT license](../LICENSE) covers original client code. The source also contains [Phosphor icons](../client/arcade/fill/LICENSE.txt) and [Tabler icons](../client/UI-NOTICES.txt) with their own MIT notices. Artwork, sound, fonts, the emulator, GGPO and other third-party components keep their own terms. See `NOTICE.md` and `licenses` inside the Windows package. Hosting software and deployment configuration are outside this checkout.
