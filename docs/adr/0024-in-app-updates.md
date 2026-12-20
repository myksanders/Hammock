# 0024. In-app updates with Velopack, fed from GitHub releases

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Each merged milestone becomes a GitHub release (decision L). Until now a release carried a Windows zip, and
trying a new version meant downloading it, unpacking it and replacing the old folder by hand. The lead asked for
updates inside the app. The roadmap had auto-update in Phase 9, with installers and code signing; the lead's
request brings the update part forward, while signing and notarisation stay in Phase 9.

What updating needs: find out that there is a newer release, download it (small, when only a little changed),
swap it in while Hammock is not running, and start again where the person was, without losing unsaved work. On
Windows, macOS and Linux alike, with a permissive licence (ADR 0004).

## Decision
**Velopack** (MIT, `Velopack` NuGet package and its `vpk` packaging tool, both at 1.2.161) installs and updates
Hammock. It is the maintained successor of Squirrel, works on all three systems, makes delta packages, and reads
its updates straight from GitHub releases. The alternatives: a check that only links to the download page (no
one-click install), NetSparkle (MIT, but Windows-first and its own feed and signing to run), and ClickOnce or
MSIX (Windows only).

**How a release is made.** Publishing a release still starts `release.yml`. It now has a job per system that
builds Hammock, runs `vpk pack` and attaches what it makes to the release:

| System | Install once with | Channel | Feed |
|---|---|---|---|
| Windows (x64) | `Hammock-win-Setup.exe`, or the self-updating `Hammock-win-Portable.zip` | `win` | `releases.win.json` |
| macOS (Apple silicon) | `Hammock-osx-Setup.pkg`, or `Hammock-osx-Portable.zip` | `osx` | `releases.osx.json` |
| Linux (x64) | `Hammock.AppImage` | `linux` | `releases.linux.json` |

The package id `Hammock` must never change: installed copies are known by it. Each job first fetches the previous
release's package, so the new release also carries a small delta package. CI makes the same packages on every
push, and on Windows installs Hammock with the Setup file and checks that the installed copy starts.

**How Hammock updates.** `Hammock.Services.Updates` holds it, testable without the UI:
- `IAppUpdater` finds, downloads and installs; `VelopackUpdater` is the real one (reading the public repository's
  releases, so no sign-in or token is built in), `NoUpdater` the one for copies that can't update.
- `AppUpdates` is the steps the window shows: unavailable, checking, up to date, available, downloading, ready,
  or failed. It never throws: a failed check or download is a state, and a check gives up after a minute.
- `Program.Main` lets Velopack act first (`VelopackApp.Build().Run()`), as Velopack requires. This one call is in
  the App layer itself because `vpk` checks that the app's own entry point makes it; the architecture tests allow
  the App project Velopack for it.

**What the person sees.**
- When Hammock starts it checks quietly (a preference, on by default, in Edit → Preferences). Only a newer
  version shows anything: a bar under the top bar, "Hammock 0.6.0 is available", with **Update and Restart** and
  **Later**.
- **Update and Restart** downloads (with progress), saves the open project and waits for the save, closes it,
  installs and starts the new version with the same project open. If the project won't save, the restart is
  called off and says so; the update stays downloaded.
- **Help → Check for Updates** always answers: up to date, available, failed, or that this copy can't update
  itself because it wasn't installed from a release (a zip from CI or a build from source).
- A downloaded update that wasn't restarted into installs the next time Hammock starts.

Only stable releases are offered; a release marked pre-release on GitHub is skipped.

## Consequences
- The lead installs Hammock once with the Setup file; from then on updates arrive in the app. Copies unpacked
  from earlier zips can't update themselves. The first update shown in the app is the release after the first one
  made with this workflow.
- Builds are not code signed yet (Phase 9). Windows SmartScreen and macOS Gatekeeper warn on first install
  (on macOS: right-click → Open); updates themselves need no further approval on Windows and Linux. The macOS
  package is for Apple silicon only until there is a reason to build for Intel Macs too.
- Hammock installs per person, not per computer (Windows: `%LocalAppData%\Hammock`); settings stay in their own
  folder (ADR 0020) and survive updates and reinstalls.
- Asking GitHub for releases uses its public, unauthenticated API, limited to 60 requests an hour per network
  address. One check per start is far below that; a failed check is silent at start.
- Velopack's own programs (the installer and `Update`) are written in Rust and packed into each release by `vpk`.
  They are MIT, like the library. The Rust libraries in Velopack's lock file at that version were checked: all
  are permissive or offer a permissive choice (MIT, Apache-2.0, BSD, ISC, zlib, Unicode, CDLA-Permissive for the
  bundled list of root certificates); the one exception, cbindgen (MPL-2.0), is a build tool that isn't shipped. `licenses/velopack.txt` ships with the app.
- The vpk version in the workflows and the Velopack package version must move together.
