# 0009. The canvas draws cached multi-resolution thumbnails, rendered in the background

- **Status:** Accepted — round 2 on the project lead's PC judged responsive by the lead (see `spikes/README.md`)
- **Date:** 2026-12-15

## Context
The set view shows hundreds of cards at once, and designers pan and zoom constantly. Laying out and
drawing a whole card (rules text, symbols, art) takes a few milliseconds, so drawing 300 cards from
scratch each frame cannot hold 60 fps. Edits must still appear on screen almost immediately.

## Decision
- Each card is rendered on background threads into images at several resolutions (64 to 2,048 px
  wide). The canvas, drawing on Avalonia's render thread, picks the resolution that matches the card's
  size on screen and draws the best image that is ready. Movement never waits for rendering.
- Requests are prioritised: a card the user just edited first, then what is on screen now, smaller
  resolutions before larger ones. Requests for cards that have scrolled away are dropped.
- Card layout (Route A, ADR 0003) runs on those background threads, not on the UI thread.
- A memory budget evicts the least recently drawn large images. The two smallest sizes (64 and 128 px)
  are kept for every card, so no card is ever blank.
- With a graphics card, cards wider than 1,024 px on screen are drawn from their vectors each frame.
  Without one (software drawing), the largest image size (2,048 px) is used instead.
- Hammock sets Skia's graphics-card image memory explicitly (Avalonia's default, 28 MB, is far too small
  for a thumbnail grid), matched to the thumbnail budget.

## Consequences
- Pan and zoom cost depends on the number of cards visible, not on how complex each card is.
- After an edit, the old image stays visible for a frame or two until the new one is ready.
- While zooming, cards can briefly appear slightly soft until the sharper image arrives.
- Thumbnail memory needs a budget that suits the machine; the spike used up to ~430 MB.
- Background scheduling needs a proper work queue; the spike found that "one wake-up per request" loses work.
- Remaining hitches happen while zooming, when new image sizes are uploaded mid-frame; a per-frame upload
  limit is the planned polish.
