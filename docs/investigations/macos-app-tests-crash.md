# The App tests crashed once on macOS (December 2026)

**Update, 24 December 2026:** the App tests crashed again, on Windows, and this time CI's report named the place: a
Print Setup preview drawing a picture that had been freed. That is a real bug, now fixed; see "Found: Print Setup's
preview" below. It fits the macOS crash (same tests, same kind of crash, timing), but that run left no stack, so it
can't be proven to be the same one.

**In short:** once, on one commit, the program that runs the App tests on macOS crashed in the middle of the run
without any test failing. The same code passed everywhere else, before and after. The cause isn't proven yet. CI
now records which test was running and where the program crashed, so if it happens again the log says so.
Two real risks found along the way are fixed.

## What happened

- CI run 51427321234, job "Build and run spikes (macos-latest)", commit 13c37c7 (pull request 31): the
  `Hammock.App.Tests` process stopped with exit code 139 (a segmentation fault, `SIGSEGV`: native code read or wrote
  memory it doesn't own) about 40 s in. 1341 tests passed and none failed.
- About 90 of the 197 App tests had finished; the other 107 never ran. The App tests run one at a time on Avalonia's
  UI thread, so it was one test, or something left running in the background by an earlier one.
- The same code passed on macOS after merging (commit 4d95b46, job 158914597276), and none of the 40 runs before it
  crashed. So the crash is rare and depends on timing.
- The log can't name the test: Microsoft.Testing.Platform only reports tests once they finish, and a native crash
  leaves no stack trace in the log.

## What CI records now

In the `Test` step of `.github/workflows/ci.yml`:

- **A progress log for every test project** (`tests/Shared/TestProgress.cs`, compiled into every test project by
  `tests/Directory.Build.props`). When `HAMMOCK_TEST_PROGRESS` names a folder, each test writes a line as it starts
  and ends, straight to `<folder>/<project>.log`. A test that started and never ended was running at the crash.
- **A dump and a crash report on Linux and macOS** (`DOTNET_DbgEnableMiniDump=1`, type 2 with the heap, and
  `DOTNET_EnableCrashReport=1`). The .NET runtime writes them to `artifacts/crash/` when a test process crashes.
  The crash report is JSON and lists every thread's stack, both .NET methods and native libraries.
- **When the step fails**, `tools/report-test-crash.py` prints the tests that started and never ended, then the
  crashing thread's stack and the .NET methods on the other threads. The progress logs and dumps are uploaded as the
  `test-crash-<os>` artifact for 14 days. Windows gets the progress log only, because these runtime variables do
  nothing there.

To read a dump on a Mac, use `dotnet-dump analyze <file>`, then `clrstack -all` and `pe`. A macOS dump can only be
read on macOS.

## Found: Print Setup's preview

CI run 51557983515, job "Build and run spikes (windows-latest)", exit code 0xC0000005 (the Windows name for the same
crash). The crashing thread was in `PrintSetupViewModel.DrawAsync`, drawing a sheet: `Pictures.Place` asked a picture
for its width after it had been freed. The test shown as running was a gallery test: the drawing was left over from an
earlier Print Setup test.

`PrintPages` frees its pictures when it is disposed, and Print Setup disposes it whenever a setting changes or the
window closes, without waiting for a preview still being drawn on another thread. So changing a setting quickly, or
closing the window, could crash the app itself. The check below looked at pictures freed by the garbage collector and
missed this one, which is freed by our own `Dispose`.

Now `PrintPages` counts the sheets being drawn from it (`SheetSources`) and frees its pictures when the last one is
done. Tested in `PrintSetupTests`.

## What was checked

### Skia objects freed by the garbage collector (step 2)

SkiaSharp's drawing calls (`SKCanvas.DrawImage` and others) pass the native handle and don't use `GC.KeepAlive`. So
if the only reference to a picture is the argument being drawn, the garbage collector can finalize it on its own
thread *while Skia is drawing it*. The finalizer releases Skia's reference, the memory is freed under the draw, and
the program crashes. Every place that makes or keeps Skia objects was checked against this:

- `EffectRaster`, `EffectNodes`, `Noise`, `ColourShaders`: every surface and in-between picture is disposed with the
  raster or by `using`. The compiled shaders live for the whole run on purpose, and the sRGB colour space is
  SkiaSharp's shared one. **Safe.**
- **`LookPictures`, the kept looks: a real risk, fixed.** Pictures dropped from the cache were deliberately left to
  the garbage collector, and `SkiaRenderer.DrawThrough` drew the cached picture straight from `Get(...)` without
  holding on to it. A picture dropped while a drawing used it (the cache passing 256 MB, being cleared, or the whole
  project closing during a thumbnail) could be freed mid-draw. Now `Get` lends the picture out
  (`LookPictures.Lease`). A dropped picture is freed at once if no drawing holds it, otherwise when the last one
  lets go. When the project closes, its kept looks are freed (`LookPictures.Dispose`). Tested in
  `LookDrawingTests`.
- `PictureCache`, `ShrunkPictures`, `ScreenProof`: their pictures are held by each drawing's `CardSources` for as long
  as the drawing runs, so they can't be finalized under it. `Pictures.Draw` now also holds the picture until it's
  drawn (`GC.KeepAlive`), so this no longer depends on what callers keep.
- `TextEngine`'s Skia typefaces are made from copied font data and kept as long as the engine. **Safe.**

### A background drawing outliving its project

- **`SetThumbnails`, the gallery worker: a real risk, fixed.** When a project closed, the worker got only 2 s to
  finish the card it was drawing. Then the project went on to free the soft proof's colour profile (LittleCMS
  transforms, native memory) and its kept looks. A thumbnail still being drawn after that would use freed memory
  in LittleCMS: a segmentation fault. Closing now waits for the card being drawn (`SetThumbnails.StopAsync`,
  awaited in `ProjectViewModel.DisposeAsync`) before freeing anything. Tested in `GalleryTests`.

### Avalonia's headless platform

The App tests use `UseHeadless` with its default `UseHeadlessDrawing = true`, so Avalonia itself draws nothing with
Skia in the tests: `CardCanvas`'s render-thread drawing (`DrawCard`) doesn't run there. The Skia work in the App
tests is the gallery thumbnails, the node editor's wire pictures, exports and printing, all of it drawn explicitly.

### Reproducing on Linux (step 3)

None of these reproduced the crash:

- 20 runs of the App tests before the fixes, each with `HAMMOCK_TEST_COLLECT=1` (`GC.Collect()`,
  `WaitForPendingFinalizers()`, `GC.Collect()` after every test) and `DOTNET_GCgen0size=0x40000` (a small first
  generation, so collections are constant), with crash dumps on. All 197 tests passed every time, with no dump.
- 10 more runs the same way after the fixes, to check they bring no new trouble.
- `DOTNET_GCStress` (a collection at every allocation, `0x1`, or also at every switch between .NET and native code,
  `0x3`) works with the release runtime but is far too slow for these suites: a single Rendering test didn't get
  past discovery in 4 minutes. It gave no answer either way.

So the cause is either specific to macOS on arm64 or rarer than these runs could reach. A finalizer racing a draw
should be no more likely on macOS than on Linux, which points a little away from the Skia lifetimes and towards
something macOS-specific (see below). The two fixes are worth having either way.

## Still open: where to look if it comes back

Read the crash report first. It names the crashing thread and the native library:

- **`libSkiaSharp` with `GC.RunFinalizers` on the stack:** a Skia object freed by a finalizer. Find what still held
  it, using the progress log's test.
- **`liblcms2` (LittleCMS):** a proof profile used after it was freed. Look for a drawing that outlives its project
  other than the gallery: PDF and set export, print pages.
- **`libgit2`:** snapshot history (LibGit2Sharp) used from two threads, or after its repository was disposed.
- **Main thread or a thread in CoreServices/FSEvents:** `FileSystemWatcher` on macOS. Each project has watchers that
  are made and disposed as tests open and close projects in quick succession.
- **A test that started and never ended, with no stack in our code:** report it upstream (Avalonia, SkiaSharp or the
  runtime) with the dump.

A risk outside the tests, not fixed here: in the real app, Avalonia's render thread may still be drawing the last
frame of a closing project's canvas with its proof. The proof's profile is freed when the project closes, and the
canvas's drawing doesn't wait for that the way the gallery now does.
