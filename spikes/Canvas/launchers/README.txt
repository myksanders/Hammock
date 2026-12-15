HAMMOCK CANVAS BENCHMARK
========================

What it does
  Opens a window with 300 live card thumbnails and pans and zooms them on a fixed
  script for about 30 seconds, while a card on screen is edited every 0.2 seconds.
  It measures every frame and writes a report into the "results" folder next to
  this file. Please don't touch the mouse or keyboard while it runs.

Before you start
  - Close games, video and other heavy apps.
  - Plug the PC in / use a normal power plan.
  - Windows may say "Windows protected your PC" because this test app is not
    signed. Click "More info", then "Run anyway".

The three runs (double-click each, one at a time)
  1 - Normal.cmd
        Your PC as it is, with the graphics card.

  2 - Integrated graphics.cmd
        Closer to a mid-range laptop. Only possible if your processor has built-in
        graphics (Intel without an "F" in the model name, or AMD Ryzen 7000 or newer).
        First tell Windows to use the built-in graphics for this app:
          Settings > System > Display > Graphics
          > "Add desktop app" > Browse > choose HammockCanvasBenchmark.exe
          > click it > Options (or the drop-down) > "Power saving" > Save
        Then run "2 - Integrated graphics.cmd".
        Afterwards you can set it back to "Let Windows decide".
        (Alternative: plug the monitor into the motherboard's video port.)

  3 - No graphics card, 4 threads.cmd
        The harshest test: drawing with the processor only, limited to 4 threads.
        If this one is smooth, a laptop will be fine.

When you're done
  Send the .md files from the "results" folder back to Claude (paste them or
  attach them). The -frames.csv files are the raw measurements, in case they're
  needed. The reports describe the processor and screen, nothing personal.
