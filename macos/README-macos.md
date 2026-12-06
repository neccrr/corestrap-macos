# Corestrap for macOS

This folder holds the macOS port of Corestrap. Upstream code in `../Bloxstrap/` stays the source of
truth: the macOS projects **link** its platform-neutral files instead of copying them, so a normal
merge from upstream brings fixes to both platforms.

Status: **phase 1**: the engine and command line, plus a `Corestrap.app` that opens
`roblox-player://` links with a small progress window. The full settings UI (Avalonia) is phase 2.

## Install and use

1. Download `Corestrap-macOS.zip` from the latest CI run or release and unzip it.
2. Move `Corestrap.app` to `/Applications` (or `~/Applications`).
3. Builds are ad-hoc signed, not notarized, so the first time: right-click `Corestrap.app` > **Open** > **Open**,
   or run `xattr -dr com.apple.quarantine /Applications/Corestrap.app`.
4. Open it once. It downloads Roblox, makes itself the handler for `roblox-player` links, and starts Roblox.
   From then on, **Play** on roblox.com goes through Corestrap.

Command line (`/Applications/Corestrap.app/Contents/MacOS/corestrap --help`):

```sh
corestrap                       # update Roblox if needed and launch it
corestrap install               # install or update Roblox only
corestrap flags set FIntDebugForceMSAASamples 4
corestrap flags                 # list FastFlags
corestrap status                # version, folders, link handler
corestrap open logs             # open the log folder in Finder
corestrap uninstall             # give links back to Roblox and delete Corestrap's data
```

## Where things live

| What | Where |
|---|---|
| Settings, state, Roblox versions, mods | `~/Library/Application Support/corestrap` |
| Downloads | `~/Library/Caches/corestrap` |
| Corestrap logs | `~/Library/Logs/corestrap` |
| Roblox logs (read for activity tracking) | `~/Library/Logs/Roblox` |

`Settings.json` has the same format as on Windows. `MacSettings.json` holds the macOS-only options
(`ResignRobloxBundle`, `ForceIntelRoblox`) and `MacState.json` replaces the registry keys.

## Build from source

```sh
xcode-select --install                 # swiftc, lipo, codesign
brew install --cask dotnet-sdk         # .NET 10 SDK (macOS 14 or later)

cd corestrap-macos
dotnet test macos/Corestrap.Mac.sln    # unit tests (also run on Linux)
./macos/scripts/build-app.sh           # builds arm64 + x86_64 engines, universal launcher, ad-hoc signs
open macos/out/Corestrap.app

codesign --verify --deep --strict macos/out/Corestrap.app
macos/out/Corestrap.app/Contents/MacOS/corestrap status
```

For a distributable build, sign with a Developer ID and notarize:

```sh
SIGN_IDENTITY="Developer ID Application: Your Name (TEAMID)" ./macos/scripts/build-app.sh
ditto -c -k --keepParent macos/out/Corestrap.app Corestrap-macOS.zip
xcrun notarytool submit Corestrap-macOS.zip --keychain-profile <profile> --wait
xcrun stapler staple macos/out/Corestrap.app
```

## Layout

```
macos/
  Corestrap.Core/        engine library (net10.0): linked upstream files + macOS replacements
    Platform/            App shim, Paths, FileLock (flock), MacOS (ditto/xattr/codesign/Launch Services), Frontend shim
    AppData/             RobloxPlayer.app layout
    Roblox/              MacBootstrapper, MacDeployment, UrlHandlers, MacWatcher
  Corestrap.Cli/         `corestrap` command line
  Corestrap.Core.Tests/  xunit tests
  launcher/main.swift    Cocoa launcher: receives roblox-player:// Apple Events, shows progress
  bundle/                Info.plist (CFBundleURLTypes), entitlements, CLI wrapper
  scripts/               build-app.sh, sign.sh
```

## How Windows features map to macOS

| Windows (upstream) | macOS |
|---|---|
| `%LocalAppData%\Corestrap` | `~/Library/Application Support/corestrap` (+ Caches, Logs) |
| Registry protocol keys | `CFBundleURLTypes` in Info.plist + Launch Services default handler; the previous handler is restored on uninstall |
| Registry channel key | `MacState.json` |
| Named mutexes | `flock()` lock files in `Application Support/corestrap/Locks` |
| ~25 package zips + SharpZipLib | one `RobloxPlayer.zip` per version (`setup.rbxcdn.com/mac/[arm64/]`), extracted with `ditto -x -k` |
| `RobloxPlayerBeta.exe` + args | `open -a RobloxPlayer.app <roblox-player URL>` |
| `explorer.exe` | `open` / `open -R` |
| Cancel button, WM_CLOSE | SIGINT / SIGTERM |

Downloaded Roblox bundles have `com.apple.quarantine` removed. Corestrap keeps Roblox's own code
signature: adding `ClientSettings/ClientAppSettings.json` does not stop it from launching. If macOS
ever refuses to open Roblox after FastFlags are applied, set `"ResignRobloxBundle": true` in
`MacSettings.json` to ad-hoc re-sign it (`codesign --force --deep --sign -`).

On Apple Silicon, Corestrap installs the native arm64 Roblox build and falls back to the Intel build
(run through Rosetta 2) if no arm64 build exists for a version. `"ForceIntelRoblox": true` forces the Intel build.

## Not ported yet (`TODO(macos)`)

- **Settings UI, bootstrapper themes, menu bar item:** phase 2, with Avalonia.
- **File mods** (sounds, cursors, fonts, avatar background, emoji): skipped with a notice. They change
  Roblox's signed bundle and need testing against Roblox's anti-tamper first.
- **Roblox Studio:** `corestrap studio` explains it is not supported yet.
- **Self-update:** not wired up; download new builds from releases.
- **Analytics:** upstream's stats/crash reporting to services.corestrap.app is disabled in this fork.
- **Dropped (Windows only):** WebView2 install, compatibility flags / run as admin, desktop and Start Menu shortcuts.

## Upstream files changed

Only one, kept behind `#if CORESTRAP_MACOS` so Windows builds are unchanged:

- `Bloxstrap/Integrations/ActivityWatcher.cs`: Roblox log folder on macOS (`~/Library/Logs/Roblox`).

Plus a new workflow, `.github/workflows/ci-macos.yml`.
