# A test, not a feature

The window behind **Help > 3D test (temporary)**: the shader and maps of `spikes/CardIn3D`, drawn as the canvas draws, to measure whether a graphics
card is quick enough for the 3D window of `docs/plans/finishes.md`. It is compiled only when the build is asked for it (`CardIn3DTest=true`, set in
`.github/workflows/ci.yml` and nowhere else), so no release has it.

With `HAMMOCK_3D_TEST_REPORT` set to a file, Hammock opens the window by itself, measures, writes the numbers there and quits.

**To remove it:** delete this folder, the lines about `CardIn3DTest` in `Hammock.App.csproj`, `ci.yml` and `tests`, and `AddCardIn3DTest` in
`Views/MainWindow.axaml.cs`.
