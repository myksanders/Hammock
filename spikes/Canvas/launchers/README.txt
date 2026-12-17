HAMMOCK CANVAS BENCHMARK (version 2)
====================================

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

The runs (double-click each, one at a time)
  1 - Normal.cmd
        Your PC as it is: full screen, with the graphics card.

  2 - Integrated graphics, laptop-sized window.cmd
        Closer to a mid-range laptop: the processor's built-in graphics, in a
        1920 x 1080 window. First tell Windows to use the built-in graphics
        for this app (you need to do this again for a new download, because
        Windows remembers the setting per file location):
          Settings > System > Display > Graphics
          > "Add desktop app" > Browse > choose HammockCanvasBenchmark.exe
          > click it > Options (or the drop-down) > "Power saving" > Save
        Then run "2 - ...". The report's "Graphics:" line names the chip used,
        so we can see whether the switch worked.
        Afterwards set it back to "Let Windows decide" before runs 1 and 4.

  3 - No graphics card, 4 threads, laptop-sized window.cmd
        The harshest laptop-like test: the processor draws everything,
        using only 4 threads, in a 1920 x 1080 window.

  4 - Check, old graphics memory setting.cmd
        Same as Normal, with the setting the first version used. If this one
        stutters and Normal doesn't, we've found the cause.

When you're done
  Send the .md files from the "results" folder back to Claude. The -frames.csv
  files are raw measurements, and last-run-log.txt shows the last run's progress.
  The reports describe the processor, graphics chip and screen; nothing personal.
