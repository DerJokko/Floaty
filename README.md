# Floaty

Floaty is a lightweight, always-on-top viewer for images and PDFs on Windows. Keep reference material in a small floating window, open multiple files in tabs, and move or resize the window as needed.

## Download

Download the latest release:

- [Installer](https://github.com/DerJokko/Floaty/releases/latest/download/Floaty-Setup.exe) - installs Floaty for your Windows user and can create a desktop shortcut.
- [Portable version](https://github.com/DerJokko/Floaty/releases/latest/download/Floaty-Portable.exe) - run the single executable without installing.

Floaty is currently available for 64-bit Windows 10 and 11. The installer adds Floaty to Windows' “Open with” list without changing your default apps.

## What you can do

- View JPG/JPEG, PNG, BMP, GIF, TIFF, WebP, and PDF files.
- Keep Floaty above other windows, grab an empty area of the top title bar and drag to move it, and resize it from the window edges.
- Open several files in tabs, drag files or folders into the window, and quickly switch between tabs. The File menu keeps the 10 most recently opened files handy; closing a tab returns to the most recently used tab.
- Fit images or PDF pages to the available width, zoom, and pan. For images, `Ctrl`+mouse wheel zooms in and `Shift`+mouse wheel pans horizontally.
- Read PDFs with continuous scrolling, page navigation, text selection and copying. The single chevrons scroll by an overlapping viewport; the double chevrons jump by a full page. Pages visible in the viewer and the immediately adjacent pages are rendered at full resolution; other nearby pages use improved-resolution previews to reduce memory use.
- Use a touchscreen to pan and zoom with gestures. A one-finger scroll continues with inertia after you lift your finger; two fingers can scroll diagonally and pinch to zoom.
- Capture a selected screen area or copy the visible viewer content.
- Switch between dark and light themes and show or hide the floating toolbars. Compact mode hides the title bar and tabs; a drag handle, tab picker, and combined File/View menu remain available.

## Settings

The **Datei** and **Ansicht** menus provide quick toggles for compact mode, theme, window behavior, PDF position memory, and touch controls. Open **Alle Einstellungen** for the same options arranged by window, appearance, startup files, PDF, and interaction; the app language can be switched between German and English.

Window size, position, and preferences are stored locally in `%LOCALAPPDATA%\Floaty\settings.json`.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl+O` | Open files |
| `Ctrl+W` | Close the current tab |
| `Ctrl+Shift+W` | Close all tabs |
| `Ctrl+C` | Copy the PDF selection, current PDF page, or visible image |
| `Ctrl+Shift+C` | Copy the visible viewer content |
| `Ctrl+Shift+S` | Start an area capture |
| `Esc` | Cancel an area capture |

## Release notes

See [RELEASE_NOTES.md](./RELEASE_NOTES.md) for the latest release notes.
