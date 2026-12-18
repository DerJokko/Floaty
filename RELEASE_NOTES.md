# Floaty 1.3.0 - Compact Mode, Touch Scrolling, and Updates

**Release tag:** `v1.3.0`

Floaty 1.3.0 adds a compact workspace, improves PDF navigation and touch handling, and can notify you when a newer release is available.

## What's new

- **Compact mode:** Hide the title bar and tabs while keeping window controls, a drag handle, a tab picker, and a combined File/View menu available.
- **Update notifications:** Check for newer stable GitHub releases at startup. Open the release page, snooze the notification for today, or skip that release until a newer one is published. Update checks can be disabled in All Settings.
- **German and English:** Switch the app language in All Settings.
- **PDF section navigation:** Scroll by an overlapping viewport or jump directly to the previous or next page.
- **Remember reading position:** Restore the saved PDF position for each document, including the scroll position within a page.

## Improvements and fixes

- Refined touch panning and inertia while preserving pinch-to-zoom and PDF text selection.
- Improved PDF page pre-rendering and resolution management to keep scrolling responsive while limiting unnecessary high-resolution work.
- Reorganized less frequently used options under All Settings and refined compact-mode controls and layout.

## Downloads

- [Floaty installer](https://github.com/DerJokko/Floaty/releases/latest/download/Floaty-Setup.exe)
- [Portable Floaty](https://github.com/DerJokko/Floaty/releases/latest/download/Floaty-Portable.exe)

---

# Floaty 1.2.0 — PDF Performance and Reading Improvements

**Release tag:** `v1.2.0`

Floaty 1.2.0 improves PDF reading performance and makes it easier to resume where you left off.

## What's new

- **Remember PDF pages:** Optionally restore the last page opened for each PDF.
- **Smarter tab closing:** Closing the active tab returns to the most recently used tab that is still open.

## Improvements and fixes

- **Lower PDF memory use:** High-resolution rendering is focused on the active page; surrounding pages use lower-resolution previews and are virtualized.
- **More accurate Fit:** PDF Fit now accounts for the space occupied by the vertical scrollbar.
- **Smoother touch scrolling:** Improved touch scrolling and inertia for a more fluid reading experience.