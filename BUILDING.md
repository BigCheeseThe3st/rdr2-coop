# Building RDR2 Co-op from source

Everything compiled in the download comes from this repository:

| File in the download | Source | Built by |
|---|---|---|
| `RDR2Coop.asi` (the loader: hosts .NET 9 inside the game, replaces ScriptHookRDR2DotNet's native part) | `host/RDR2Coop.cpp` | `host/build.sh` (zig, cross-compiled; `host/` says the version) |
| `RDR2Coop/RDR2Coop.Core.dll` (script scheduling, natives, memory, keys, log) | `api/Core` (port of ScriptHookRDR2DotNet V2's core) | `api/Core/RDR2Coop.Core.csproj` |
| `RDR2Coop/RDR2Coop.Api.dll` (the RDR2, RDR2.Native, RDR2.Math, RDR2.UI API) | `api/Api` (port of ScriptHookRDR2DotNet V2's scripting_v3) | `api/Api/RDR2Coop.Api.csproj` |
| `RDR2Coop/RDR2Coop.dll` (the mod, .NET 9) | `src/Net`, `src/Mod` | `src/RDR2Coop.csproj` (target `net9.0`) |
| `RDR2Coop/runtime/` (the .NET 9 runtime, laid out as a dotnet install) | Microsoft's runtime pack (MIT; its licence files are in there) | `host/make-runtime.sh` |
| `shdn/scripts/RDR2Coop.dll` (the mod for ScriptHookRDR2DotNet, .NET Framework 4.8; enRage hosts) | `src/Net`, `src/Mod` | `build.sh` (mono csc) / `src/RDR2Coop.csproj` (target `net48`) |
| `RDR2CoopSetup.exe` (Windows installer) | `tools/WinSetup` | `tools/WinSetup/RDR2CoopSetup.csproj` |
| `RDR2CoopManager.exe` (Windows version manager: switch to another version of the mod) | `tools/WinManager`, with `tools/WinSetup/GameFiles.cs` and `src/Net/UpdateCheck.cs` | `tools/WinManager/RDR2CoopManager.csproj` |
| `setup.py`, `server/relay.py`, `server/setup-server.sh` (installer and server downloads) | as is (Python / shell, not compiled) | - |

`api/` is a port of ScriptHookRDR2DotNet V2 by crosire and Halen84 (zlib licence:
`api/LICENSE`, `api/NOTICE`; shipped as `RDR2Coop/NOTICE.txt`). Not in the download
(third-party, players get them from their authors):
- ScriptHookRDR2 by Alexander Blade, https://www.dev-c.com/rdr2/scripthookrdr2/
- ScriptHookRDR2DotNet V2 2.2.0 (only the enRage version of the mod needs it),
  https://github.com/Halen84/ScriptHookRDR2DotNet-V2/releases/tag/2.2.0
The installers fetch them if missing and check their SHA-256.

## Build (Linux, the way releases are made)

Needs the .NET 9 SDK, zig (the version named in `host/`; it cross-compiles the
loader for Windows) and mono (for the .NET Framework 4.8 build and its tests).

```
./build.sh
```
Builds both versions of the mod, the loader and the runtime folder into `dist/`,
laid out as the game folder: `dist/RDR2Coop.asi`, `dist/RDR2Coop/`,
`dist/scripts/RDR2Coop.ini`, `dist/shdn/scripts/RDR2Coop.dll`. It runs the tests
on the way (below). Only the mod: `dotnet build src/RDR2Coop.csproj -c Release`
(both targets; `-f net9.0` or `-f net48` for one).

## Release

`tools/make-release.sh` builds the download zips in `release/upload`, and for the
in-game update (src/Mod/Updater.cs) signs the two mod builds with the release key
(`~/.config/rdr2-coop/release-signing.pem`, or `RELEASE_KEY=`) and writes `latest.txt`.
Put `RDR2Coop.dll` + `RDR2Coop.dll.sig` (the ScriptHookRDR2DotNet build; the name
must not change, every older install updates from it), `RDR2Coop.net9.dll` +
`RDR2Coop.net9.dll.sig` (the main build) and `latest.txt` on every GitHub release
with the zips: players' mods find the newest version through
`releases/latest/download/latest.txt`. The one-press update replaces only the mod
DLL; a release that changes the loader, Core, Api or the runtime says "download the
zip / run the installer again" in its CHANGELOG line. Keep a backup of the key:
without it no release can be signed, and players would have to update by hand to a
mod built with a new key.

`SKIP_BUILD=1 tools/make-release.sh` packs whatever `dist/` holds (to test the zips).

### What a release must keep (the version manager's contract)

`RDR2CoopManager.exe` and `python3 setup.py --switch` install ANY published version, and copies of them stay
on players' disks for good. They rely on these, for every release, old and new:
- the GitHub release is tagged `v<version>` and carries `RDR2-Coop-<version>.zip` and
  `RDR2-Coop-<version>.zip.sig` (signed with the release key). A release without both is not listed.
- the zip's top folder is `RDR2-Coop/`, holding `RDR2Coop.asi` and `RDR2Coop/` (with `RDR2Coop.dll` in it).
  Only those two are unpacked; `RDR2Coop/backup/` is the player's and is never taken from a zip.
- GitHub's pre-release flag says beta or stable (the manager's Stable and Betas buttons).
- `latest.txt` on the release gives the protocol number shown beside the version (line 2).
- `RDR2Coop.net9.dll` on the release is the same file as `RDR2Coop/RDR2Coop.dll` in the zip: the manager
  finds the installed version by that file's SHA-256 (GitHub publishes each asset's digest).

So: don't rebuild a version under the same number once it is published (`FORCE=1`): players who kept the
first zip have another file than the release says, and the manager shows their version as unknown. Bump it
instead. To withdraw a bad release, turn it into a draft: drafts are not listed. The list comes from
GitHub's API (`api.github.com/repos/.../releases`, 60 anonymous requests an hour per address); when it
can't be reached the manager shows the list it kept from last time.

The manager is compiled here but can't be started on Linux: before a release that touches `tools/WinManager`
or `tools/WinSetup/GameFiles.cs`, start `RDR2CoopManager.exe` once on Windows and switch a version.

## Tests

`./build.sh` runs them all: `tests/NetTests` (mod and network protocol, and the version
manager's list and file swap) under mono and under dotnet, `api/CoreTests` (the script
host) under dotnet, the server's `python3 -m unittest test_relay` in `server/`, and
`python3 -m unittest test_setup` in `tests/` (setup.py's `--versions` and `--switch`).
