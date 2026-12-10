<div align="center">

<img src="docs/branding/snaplume.svg" alt="Snaplume logo" width="112" height="112" />

# Snaplume

**Free, open-source screenshots, annotations and screen recording for Windows and Linux. 100% offline.**

[![License: MIT](https://img.shields.io/badge/license-MIT-7C3AED)](LICENSE)
[![Platform: Windows 10 | 11 · Linux](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20%C2%B7%20Linux-2563EB)](#download)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Latest release](https://img.shields.io/github/v/release/MrDDream/Snaplume?sort=semver&label=release&color=16A34A)](https://github.com/MrDDream/Snaplume/releases/latest)
[![Languages: 6](https://img.shields.io/badge/languages-6-F59E0B)](#languages-and-themes)

English | [Français](README.fr.md)

[**Download**](https://mrddream.github.io/Snaplume/#download) · [Website](https://mrddream.github.io/Snaplume/) · [Features](#features) · [Shortcuts](#default-shortcuts) · [Build from source](#build-from-source)

<img src="docs/assets/hero.svg" alt="The Snaplume editor with an annotated screenshot, and the dark My screenshots panel in front of it" width="100%" />

</div>

## Why Snaplume

- **One small app for the whole job.** Capture, annotate, record, organize and share without juggling three tools, on Windows and Linux.
- **Fast by default.** Press <kbd>Print Screen</kbd>, click a window or drag a region, and the capture is already saved, named and in your gallery.
- **Annotations stay editable.** Reopen a capture tomorrow and move that arrow, fix that typo or renumber those steps.
- **Private by design.** No account, no cloud, no telemetry, no ads. Your screenshots never leave your PC.
- **Free forever.** MIT licensed, built in the open with C# / .NET 10 / Avalonia.

## Features

### Capture

- **Smart region selection**: the cursor becomes a crosshair, windows and controls (buttons, panels, menus…) are detected under the mouse. Drag for a free region, click for the hovered element, scroll the wheel to go up to the parent element.
- **Magnifier** with pixel coordinates and the color under the cursor (`#RRGGBB`); arrow keys move the crosshair pixel by pixel for an exact selection.
- **Full screen, all screens, active window**, and **repeat last region** in one keystroke.
- **Timer** (1 to 15 s from the menus, plus the delay of the timer hotkey, set in Settings) to catch context menus and tooltips.
- **Ratio and fixed size**: while selecting, <kbd>R</kbd> switches between free, 16:9, 4:3, 1:1 and **your own ratios** (Settings › Capture); <kbd>S</kbd> then a size such as `800x600` gives a frame of that size that follows the mouse. The last choice is remembered.
- **Interval captures**: one capture every N seconds, M times (a region is chosen once), from the tray, a hotkey or `--interval N --count M`.
- **Clipboard only** (option): captures are copied, not saved; the notification still offers to save, pin or edit them.
- **Scrolling capture**: Snaplume scrolls the window for you and stitches a single tall image.
- **Text capture (OCR)**: select an area and its text goes to the clipboard, using the offline OCR engine of Windows (Tesseract on Linux).
- **QR code and barcode reading**, offline, from the screen or from any capture.
- **Screen color picker**: click a pixel to copy its color as HEX, RGB or HSL.
- **Pin to screen**: a capture stays above every window, without a frame. Drag it to move it, scroll to zoom (10 to 400 %), <kbd>Ctrl</kbd>+scroll to change its opacity, double-click to edit it.
- **Notification after a capture** with buttons to copy, pin or open the folder (on Linux when the notification server supports buttons, elsewhere a small Snaplume pop-up): when nothing else shows the capture, always or never.
- **Optional capture sound**, and a **shorter tray menu** with "More captures", "Video" and "Last capture" submenus and "Open clipboard image".
- **Win+Shift+S for Snaplume** (option): the Windows shortcut opens Snaplume's region capture instead of the Snipping Tool.
- Multi-monitor and high-DPI aware (Per-Monitor v2): captures are pixel-exact on every screen.

### Editor

- **Shapes**: arrows (single head, double head or no head), lines, rectangles, ellipses, freehand pen. <kbd>Shift</kbd> snaps to 45°, squares and circles.
- **Text** in any installed font, bold or italic, aligned to the start, center or end (right-to-left text too), with a readability halo, an outline of the color you choose or a solid background.
- **Curved arrows and lines**: a middle handle bends them; double-click or "Straighten" makes them straight again.
- **Speech bubbles**: a text option with a tail you can move.
- **Step numbers**: each click adds the next number or letter, in five styles (circle, circle with leader, bubble, pin, dark); deleting a step renumbers the next ones.
- **54 vector stamps**: symbols (approved, rejected, warning, bug…), text stamps (APPROVED, CONFIDENTIAL, DRAFT…) and mouse cursors, plus **My stamps**, your own PNG, JPEG or WebP pictures (kept in the document, so it opens anywhere).
- **Highlighter, spotlight, magnifier** to guide the eye, and **pixelate, blur or a solid box** to hide what must stay private; the hidden area is burnt into the saved image.
- **Find sensitive data**: one click reads the image and hides e-mail addresses, card numbers, IBANs and phone numbers (one <kbd>Ctrl</kbd>+<kbd>Z</kbd> removes them all). Dates, amounts and order numbers are left alone; it is a suggestion, so check the result.
- **Opacity** of shapes, arrows, lines, drawings, text, highlights and steps, from 10 to 100 %, and a color dialog with the **last 10 colors** and an **eyedropper** to pick a color from the image.
- **Insert images, like in Paint**: paste (<kbd>Ctrl</kbd>+<kbd>V</kbd>), open a file, drag and drop, or take a new capture of an area, then move and resize it before it is placed. Drop it beside the capture and the capture grows to hold both.
- **Crop** with a ratio (free, original, 16:9, 4:3, 1:1, 9:16 and your own), **trim edges** (plain margins removed in one step), **resize** (pixels or percent), **rotate and flip** (the whole capture, annotations included), **borders** in one click (black outline, white frame, shadow, rounded corners, torn edges, with a preview of your capture) and finer **effects**. Rounded corners, torn edges and shadows stay **transparent** in PNG and WebP.
- **Showcase backdrop** (margin, solid color or gradient, ratio) and **image adjustments** (brightness, contrast, black and white, invert) on the whole image or an area.
- **Watermark** (Settings › General): text or image, position, size and opacity, added to saved, copied, exported, printed and dragged images.
- **Presets per tool**: one click on a tool offers its saved styles; add your own. **Copy the style** of an annotation and paste it on others (<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> / <kbd>V</kbd>).
- **Multiple selection**: drag a frame, <kbd>Shift</kbd>+click or <kbd>Ctrl</kbd>+<kbd>A</kbd>, then move, delete, cut, copy, restyle or reorder them together. **Alignment guides** snap edges and centers to the other annotations and to the image (hold <kbd>Alt</kbd> to turn them off), and the right-click menu can **align** and **distribute** them.
- Undo / redo (up to 100 steps), and annotations that **stay editable** after saving: duplicate, copy and paste them, bring them to the front or send them to the back (right-click menu or keyboard).
- Export to **PNG, JPEG, WebP, BMP or GIF**, **print**, **send by e-mail** through your local mail client, **pin** the image on the screen, **drag it** into another application from its handle, or **copy it as a file**.
- **Copy as** a path, a Markdown link, an HTML tag or a data URI, and **Open with** the image editors you choose (Settings › General); Snaplume offers to reload the image when they save it.
- Photos from phones and cameras are shown **upright** (EXIF orientation), here and everywhere else in Snaplume.

### Video

- **Recording** of a region (or the area of a window) or a full screen. Before recording, a bar lets you choose the **microphone**, the **system sound**, the **webcam** (device, corner, size), **zoom on clicks** (the video zooms in briefly where you click) and the **size of the area** (1280 × 720, 1920 × 1080…) with a frame you can move; then a 3-second countdown, pause and resume, and a **microphone meter** while recording.
- **Click highlighting**, a **webcam overlay**, and the **mouse pointer** shown or hidden (Settings › Video); the floating bars and the red frame are kept out of the video.
- **Keys on screen**: the shortcuts you press (or every key) appear as keycaps at the bottom of the video. Shortcuts only by default, so typed passwords never show. Windows and X11.
- **Format and compression of recordings** (Settings › Video): MP4 H.264, or H.265 recorded directly when the PC has an encoder; AV1 and WebM are converted right after the recording; a quality preset or a **maximum file size** (Discord 10 MB, e-mail 20 MB, your own size).
- **Built-in player** inspired by mpv: minimal black window, on-screen messages, keyboard-driven.
- **Trim** (in / out points) and export the extract to MP4, **cut passages** out (<kbd>X</kbd>), turn a video or an extract into an animated **GIF** (frame rate, size, speed, loop), or save the current **frame** as a screenshot.
- **Export / compress** (<kbd>C</kbd> in the player): MP4 H.264, H.265, AV1, WebM or animated WebP, under a maximum size, without the cut passages, **without sound** or at another **speed** (0.5× to 2×): Snaplume lowers the resolution and frame rate rather than blurring the picture, and tells you in advance when a video is too long for that size.
- **Optional ffmpeg module** for the web formats: downloaded on demand from Settings › Video (about 81 MB, LGPL build), checked against a SHA-256 written in Snaplume before it is installed; an ffmpeg already in the PATH is used as is. On Linux, the system's ffmpeg is used.

### Organize and share

- **"My screenshots" panel** docked against the taskbar in the corner of the screen, with the **workspaces in a side panel**, and a full **workspace window**.
- **Workspaces** are folders: sub-folders of the captures folder by default, or **any folder you choose** (another drive, a project folder, a network share). Create, rename, change the folder, remove, and move captures between them by drag and drop; removing a workspace with its own folder never deletes your files.
- Drag captures straight into mail, chat or documents; drop images in to import them.
- **Document generator**: turn a selection of captures into a **PDF, Word (DOCX), HTML or Markdown** document, in the order you choose.
- **Combine** 2 to 30 captures side by side or stacked, and **Convert** a selection to another format or a smaller size (new files, never overwritten).
- **Print** a selection (one capture per page, each page in the orientation of its image) or **e-mail** it through your mail client.
- **Search, filter and sort** the gallery: search by name, by **tags and notes**, and by the **text inside the images** (when OCR is available); show all captures, images, videos, **favorites** (<kbd>F</kbd> adds a star) or one tag; sort by date, name or size, and choose small, medium or large thumbnails.
- **Tags and a note** on each capture (<kbd>T</kbd>), shown on the thumbnail.
- **Clean-up** (option, Settings › General): captures older than 7, 30, 90 or 365 days go to the trash, only those Snaplume made and never favorites.
- **File names from a template** (Settings › General): `{date}`, `{time}`, `{year}`, `{month}`, `{day}`, `{counter}`, `{workspace}`, `{window}`, `{app}`, `{width}`, `{height}`; PNG, JPEG or WebP, configurable folder (default: `Pictures\Snaplume`).
- **Updates**: Snaplume can check for a new version, then download and install it (installer, MSI, portable copy, .deb or .rpm), the file being checked before use.

### Languages and themes

- **6 languages**: English, French, German, Spanish, Italian and Arabic (with a right-to-left interface).
- **Light, dark or automatic** theme, following the system even while the app is running, and the Windows or desktop **high contrast** colors.
- **Accessible**: every control has a name for screen readers; in the editor, <kbd>F6</kbd> moves between the toolbar and the image and <kbd>Tab</kbd> selects the next annotation.
- **Portable mode**, **installer** (start with Windows checked by default), **Linux packages**, tray icon (capture the active window, pause a recording, timer), configurable global hotkeys, keyboard navigation, and a scriptable **command line**.
- **Backup of the settings**: export, import or reset them in Settings › General (an imported file is checked and only applied when you save; a reset keeps your capture folder and workspaces).

## Screenshots

> The pictures below are vector mockups drawn from the real interface (colors, layout and labels), so they stay sharp in any size and theme.

<table>
  <tr>
    <td width="50%"><img src="docs/assets/quick-panel.svg" alt="The dark My screenshots panel with the Capture region menu open, the Record video button, Edit, Text and Copy actions and a gallery of thumbnails" /></td>
    <td width="50%"><img src="docs/assets/editor.svg" alt="The editor in the light theme with an annotated screenshot: arrow, numbered steps, highlighter, pixelated e-mail, magnifier and an APPROVED stamp" /></td>
  </tr>
  <tr>
    <td align="center"><b>Quick panel</b>: capture, record, edit, read text, copy.</td>
    <td align="center"><b>Editor</b>: arrows, steps, stamps, pixelate, magnifier…</td>
  </tr>
  <tr>
    <td><img src="docs/assets/workspace.svg" alt="The workspace window with the workspaces sidebar (Base, Project Atlas, Bug reports, Documentation…) and two captures being dragged onto a workspace" /></td>
    <td><img src="docs/assets/player.svg" alt="The built-in video player with a trim selection on the timeline and Trim, GIF and Frame export buttons" /></td>
  </tr>
  <tr>
    <td align="center"><b>Workspaces</b>: one sub-folder per project, drag and drop.</td>
    <td align="center"><b>Player</b>: trim, GIF and frame export.</td>
  </tr>
  <tr>
    <td colspan="2"><img src="docs/assets/themes.svg" alt="The Settings window split diagonally between the light theme and the dark theme" /></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><b>Light and dark themes</b>, or automatic like Windows.</td>
  </tr>
</table>

## Download

The easiest way: open the [**download page**](https://mrddream.github.io/Snaplume/#download). It picks the right file for your system and walks you through the installation in three steps.

All files are also on the [Releases page](https://github.com/MrDDream/Snaplume/releases/latest):

| Package | File | Best for |
|---|---|---|
| **Installer** | `Snaplume-Setup-<version>.exe` | Most users: classic setup with a Start menu shortcut and an uninstaller. |
| **Portable** | `Snaplume-<version>-portable.zip` | USB sticks and locked-down PCs: unzip anywhere and run `Snaplume.exe`; settings stay in the folder. |
| **MSI** | `Snaplume-<version>-x64.msi` | IT departments: all-users installation in `Program Files`, for Intune, Group Policy or `msiexec /i Snaplume-<version>-x64.msi /qn` (`DESKTOPSHORTCUT=1` adds a desktop shortcut). |
| **Linux (Debian, Ubuntu…)** | `snaplume_<version>-1_amd64.deb` (or `arm64`) | `sudo apt install ./snaplume_<version>-1_amd64.deb`: the dependencies (GStreamer, ffmpeg, Tesseract…) come with it. |
| **Linux (Fedora…)** | `snaplume-<version>-1.x86_64.rpm` (or `aarch64`) | `sudo dnf install ./snaplume-<version>-1.x86_64.rpm`. |

All are self-contained: **no .NET installation needed**. Each release also ships `SHA256SUMS.txt` (Windows) and `SHA256SUMS-linux.txt` to verify the downloads.

**Requirements**: Windows 10 version 2004 (May 2020 Update) or later, or Windows 11, 64-bit (x64); or a recent Linux distribution (X11 or Wayland session), x64 or arm64.

> [!NOTE]
> **Linux under Wayland** (the default of Ubuntu and Fedora): screenshots, the scrolling capture and recordings go through the system's portals, which ask for your permission the first time. Windows are not detected under the mouse (drag to select), clicks cannot be highlighted in videos, and global shortcuts need KDE or GNOME 48+ (elsewhere, bind a system shortcut to `snaplume --capture region`). Under GNOME, the tray icon needs the AppIndicator extension. An X11 session has every feature.

> [!NOTE]
> The builds are not code-signed yet, so Windows SmartScreen may show *"Windows protected your PC"* the first time. Click **More info › Run anyway**. You can check the file against `SHA256SUMS.txt`, or [build it yourself](#build-from-source).

**Portable mode**: an empty file named `portable` next to `Snaplume.exe` (already included in the zip) keeps the settings in that folder instead of `%APPDATA%\Snaplume`.

## Default shortcuts

### Global (configurable in Settings › Hotkeys)

| Action | Shortcut |
|---|---|
| Region, window or element | <kbd>Print Screen</kbd> |
| Full screen (under the mouse) | <kbd>Shift</kbd> + <kbd>Print Screen</kbd> |
| Active window | <kbd>Alt</kbd> + <kbd>Print Screen</kbd> |
| Repeat last region | <kbd>Ctrl</kbd> + <kbd>Print Screen</kbd> |
| Region with timer | <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Print Screen</kbd> |
| Start / stop video recording | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Print Screen</kbd> |
| Capture text (OCR) | none by default, set it in Settings |
| QR code, scrolling capture, color picker, capture and pin, interval captures, edit or copy the last capture, open the clipboard image, pause / resume recording, My screenshots panel | none by default, set them in Settings (Settings › Hotkeys groups them in cards, with a Clear button and **Restore the default shortcuts**) |

> [!TIP]
> A hotkey can belong to only one application. If another tool (Windows Snipping Tool, OneDrive, Dropbox…) already uses <kbd>Print Screen</kbd>, Snaplume tells you. On Windows 11, also turn off *Settings › Accessibility › Keyboard › Use the Print screen key to open screen capture*. To use <kbd>Win</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd> for Snaplume, turn on the option in Settings › Hotkeys.

### While selecting a region

<kbd>Drag</kbd> free region · <kbd>Click</kbd> or <kbd>Enter</kbd> hovered window or element · <kbd>Wheel</kbd> parent / child element · <kbd>F</kbd> full screen · <kbd>A</kbd> all screens · <kbd>R</kbd> ratio (free, 16:9, 4:3, 1:1, your own) · <kbd>S</kbd> fixed size (type `800x600`, then <kbd>Enter</kbd>) · <kbd>Arrows</kbd> move the crosshair by 1 px (<kbd>Shift</kbd> 10 px) · <kbd>Esc</kbd> or right click cancel

### Editor

| Tool | Key | Tool | Key | Tool | Key |
|---|---|---|---|---|---|
| Select | <kbd>V</kbd> | Text | <kbd>T</kbd> | Spotlight | <kbd>O</kbd> |
| Arrow | <kbd>A</kbd> | Step numbers | <kbd>N</kbd> | Pixelate | <kbd>B</kbd> |
| Line | <kbd>L</kbd> | Stamps | <kbd>S</kbd> | Magnifier | <kbd>M</kbd> |
| Rectangle | <kbd>R</kbd> | Pen | <kbd>P</kbd> | Crop | <kbd>C</kbd> |
| Ellipse | <kbd>E</kbd> | Highlighter | <kbd>H</kbd> | | |

<kbd>Ctrl</kbd>+<kbd>S</kbd> save · <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd> export · <kbd>Ctrl</kbd>+<kbd>C</kbd> copy (the selected annotations, or the image) · <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd> copy as a file · <kbd>Ctrl</kbd>+<kbd>X</kbd> cut · <kbd>Ctrl</kbd>+<kbd>V</kbd> paste · <kbd>Ctrl</kbd>+<kbd>D</kbd> duplicate · <kbd>Ctrl</kbd>+<kbd>A</kbd> select all · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> / <kbd>V</kbd> copy / paste the style · <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>X</kbd> trim edges · <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>↑</kbd> / <kbd>↓</kbd> bring to front / send to back · <kbd>Ctrl</kbd>+<kbd>P</kbd> print · <kbd>Ctrl</kbd>+<kbd>R</kbd> resize · <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> (or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd>) undo / redo · <kbd>Ctrl</kbd>+<kbd>Wheel</kbd>, <kbd>Ctrl</kbd>+<kbd>+</kbd> / <kbd>Ctrl</kbd>+<kbd>-</kbd> zoom · <kbd>Ctrl</kbd>+<kbd>0</kbd> 100 % · <kbd>Arrows</kbd> move the selection by 1 px (<kbd>Shift</kbd> 10 px) · <kbd>Del</kbd> delete · <kbd>Esc</kbd> cancel the text being typed (<kbd>Ctrl</kbd>+<kbd>Enter</kbd> confirms it) · <kbd>F6</kbd> toolbar / image · <kbd>Tab</kbd> next annotation

### Video player

<kbd>Space</kbd> or <kbd>P</kbd> play / pause · <kbd>←</kbd> <kbd>→</kbd> ±5 s (<kbd>Shift</kbd> ±1 s) · <kbd>↑</kbd> <kbd>↓</kbd> ±1 min · <kbd>Home</kbd> back to the start · <kbd>,</kbd> <kbd>.</kbd> previous / next frame · <kbd>[</kbd> <kbd>]</kbd> speed (<kbd>Shift</kbd> halve / double) · <kbd>Backspace</kbd> normal speed · <kbd>9</kbd> <kbd>0</kbd> volume · <kbd>M</kbd> mute · <kbd>L</kbd> loop · <kbd>F</kbd> or <kbd>Enter</kbd> full screen · <kbd>Esc</kbd> leave full screen, cancel an export, or close

<kbd>I</kbd> / <kbd>O</kbd> start / end of the extract (<kbd>Shift</kbd>+<kbd>I</kbd> / <kbd>Shift</kbd>+<kbd>O</kbd> clear) · <kbd>X</kbd> cut the passage between them (<kbd>Shift</kbd>+<kbd>X</kbd> restore) · <kbd>E</kbd> export the extract (MP4) · <kbd>C</kbd> export / compress (H.264, H.265, AV1, WebM, WebP, maximum size) · <kbd>G</kbd> make a GIF · <kbd>S</kbd> save the frame · <kbd>Ctrl</kbd>+<kbd>O</kbd> open in the default player · <kbd>F1</kbd> help · <kbd>Q</kbd> close

Mouse: click play / pause · double-click full screen · <kbd>Wheel</kbd> ±10 s · <kbd>Ctrl</kbd>+<kbd>Wheel</kbd> volume

### Pinned capture

<kbd>Drag</kbd> move · <kbd>Wheel</kbd> or <kbd>+</kbd> / <kbd>-</kbd> zoom (10 to 400 %) · <kbd>Ctrl</kbd>+<kbd>Wheel</kbd> opacity · <kbd>0</kbd> 100 % · double-click edit · <kbd>Ctrl</kbd>+<kbd>C</kbd> copy · <kbd>Esc</kbd> close · right click for more

### Gallery

<kbd>F</kbd> add to / remove from favorites · <kbd>T</kbd> tags and note · <kbd>Del</kbd> move to the recycle bin

## Command line

```text
Snaplume.exe [--tray] [--capture region|screen|all|window|repeat|text|scrolling|qr|color|pin] [--delay N]
             [--region X,Y,W,H] [--output file|folder] [--format png|jpeg|webp] [--clipboard]
             [--interval N] [--count N] [--workspace name] [--record region|screen] [--duration N] [--exit]
             [--settings] [--window] [file]
Snaplume.exe --help | --version
```

| Option | Effect |
|---|---|
| `--tray` | Start quietly in the notification area. |
| `--capture <mode>` | Capture right away: `region`, `screen`, `all` screens, active `window`, `repeat` last region, `text` (OCR), `scrolling`, `qr` code, `color` (copies the color of a pixel), `pin` (pins a region on the screen). |
| `--delay N` | Wait N seconds before capturing. |
| `--region X,Y,W,H` | Capture this area (desktop pixels) without selecting it. |
| `--output file\|folder` | Save the capture to this file (replaced if it exists) or into this folder, instead of the workspace. |
| `--format png\|jpeg\|webp` | Image format (otherwise the extension of `--output`, otherwise the settings). |
| `--clipboard` | Copy the capture to the clipboard only, without a file. |
| `--interval N` / `--count N` | Take a capture every N seconds / this many times. |
| `--workspace name` | Save into this workspace (created if needed). |
| `--record region\|screen` | Start a video recording. |
| `--duration N` | Stop the recording after N seconds. |
| `--exit` | Quit once the capture or recording is done. |
| `--settings` / `--window` | Open the settings / the workspace window. |
| `file` | Open an image in the editor or a video in the player. |
| `--help` / `--version` | List the options / show the version, then quit. |

If Snaplume is already running, the command is handed to the running instance (through a channel reserved to the current user). A wrong option or an area off the screens shows an error and the exit code is 2.

```powershell
Snaplume.exe --capture screen --exit                              # one screenshot, then quit
Snaplume.exe --capture region --delay 5 --workspace "Bug reports" # region after 5 s, in a workspace
Snaplume.exe --record screen --duration 30 --exit                 # 30-second screen video
Snaplume.exe --region 0,0,1280,720 --output shots\home.png --exit  # a fixed area into a file
Snaplume.exe --capture window --clipboard --exit                  # active window, clipboard only
```

## Privacy

Snaplume works **100% offline**:

- no account, no sign-in, no cloud upload, no telemetry, no analytics, no ads;
- the network is used only when you ask for it, and only with GitHub:
  - the **update check** (Settings › About, or its daily check, off by default) asks for the latest version and sends nothing else;
  - "Download and install" fetches the package that fits your installation (installer, MSI, portable zip, .deb or .rpm) from the project's releases, into a folder of your own, and checks its SHA-256 against the published list, again right before installing it;
  - the optional **ffmpeg module** is downloaded only when you click Install, and checked against a SHA-256 written in Snaplume;
- OCR uses the text recognition engine built into Windows (Tesseract on Linux), QR codes are decoded locally;
- e-mail goes through **your** mail client, and the document generator writes local files;
- captures are plain files in a folder you choose (default `Pictures\Snaplume`), settings are a JSON file in `%APPDATA%\Snaplume` (or next to the app in portable mode).

## Build from source

Requirements: the [.NET 10 SDK](https://dotnet.microsoft.com/download). The interface is [Avalonia](https://avaloniaui.net/): the same code runs on Windows and Linux.

```powershell
git clone https://github.com/MrDDream/Snaplume.git
cd Snaplume
dotnet build Snaplume.slnx
dotnet test tests/Snaplume.Tests
# Windows
dotnet run --project src/Snaplume.App -f net10.0-windows10.0.19041.0
# Linux
dotnet run --project src/Snaplume.App -f net10.0
```

Release packages (portable zip, installer, MSI and `SHA256SUMS.txt` in `artifacts/`):

```powershell
pwsh build/build-release.ps1
# or, with Windows PowerShell 5.1:
powershell -ExecutionPolicy Bypass -File build\build-release.ps1
```

The installer step needs [Inno Setup 6](https://jrsoftware.org/isinfo.php) and the MSI step needs [WiX Toolset 5](https://wixtoolset.org/) (`dotnet tool install --global wix --version 5.0.2`); each is skipped when its tool is not installed. The MSI also needs the Visual C++ runtime DLLs from a Visual Studio installation (app-local). Video recording relies on the Microsoft Visual C++ 2015-2022 x64 runtime, which the release script bundles. The app icon is generated by `tools/make-icon.ps1`.

Linux packages (`.deb` and `.rpm`, x64 and arm64, in `artifacts/linux/`), from Windows or Linux with [nfpm](https://nfpm.goreleaser.com/):

```powershell
pwsh build/build-linux.ps1
```

See [packaging/linux/README.md](packaging/linux/README.md) for the dependencies.

## Project structure

```text
Snaplume.slnx
src/Snaplume.Core/              code shared by every system (net10.0)
  Editor/       annotation model, rendering, effects and borders, magnifier, stamps, presets, undo/redo
  Capturing/    scrolling capture and stitcher, selection model and geometry
  Player/       video export: GIF, web formats, maximum size, ffmpeg module, recording formats
  Recording/    zoom on clicks, GIF encoder
  Export/       document generator (PDF, Word, HTML)
  Imaging/      images in memory, image files, text outlines (SkiaSharp, HarfBuzz)
  Platform/     interfaces of the services each system provides
  Languages/    interface translations, one JSON file per language
  Core/         settings, workspaces, translations, files, command line, update check
src/Snaplume.App/               the Avalonia interface (Windows and Linux builds)
  Editor/ Capturing/ Recording/ Player/ Workspace/ Preferences/ Ocr/ Qr/ Export/ Themes/ Ui/
src/Snaplume.Platform.Windows/  Win32, WinRT (OCR, video), ScreenRecorderLib, MAPI, printing
src/Snaplume.Platform.Linux/    X11, Wayland portals (D-Bus), GStreamer, ffmpeg, Tesseract
tests/Snaplume.Tests/           xUnit tests, Avalonia headless rendering
build/          release scripts (Windows: zip, Inno Setup, MSI; Linux: .deb/.rpm), checksums
packaging/linux/                nfpm configuration, .desktop file, AppStream metadata, icons
packaging/winget/               winget manifests and how to submit them
docs/           website (GitHub Pages), mockups and branding
tools/          icon generator
```

## Roadmap

Version 1.5 brings everything listed above (see [what is new](https://github.com/MrDDream/Snaplume/releases/tag/v1.5.0)). Ideas for later, contributions welcome:

- [x] Linux version (.deb and .rpm, x64 and ARM64)
- [ ] winget package (manifests ready in `packaging/winget`) and Scoop
- [ ] Code-signed builds (no more SmartScreen warning)
- [ ] More interface languages
- [ ] Windows ARM64 build

Online services (upload, sharing links, accounts) are **intentionally out of scope**.

## Contributing

Bug reports, translations and pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). To add a language, copy `src/Snaplume.Core/Languages/en.json`, translate the values, register the language in `src/Snaplume.Core/Core/Loc.cs` and in `build/build-release.ps1`, and open a pull request (details in CONTRIBUTING.md).

## Credits

Snaplume stands on the shoulders of these open-source projects:

| Project | Used for | License |
|---|---|---|
| [Avalonia](https://avaloniaui.net/) | Interface on Windows and Linux | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) and HarfBuzzSharp | Image files, drawing, text shaping | MIT |
| [ScreenRecorderLib](https://github.com/sskodje/ScreenRecorderLib) | Screen recording on Windows (Media Foundation) | MIT |
| [GStreamer](https://gstreamer.freedesktop.org/) | Screen recording and playback on Linux (system packages) | LGPL |
| [FFmpeg](https://ffmpeg.org/) | Web formats and compression (optional module, [BtbN LGPL build](https://github.com/BtbN/FFmpeg-Builds) on Windows; system package on Linux) | LGPL |
| [Tesseract](https://github.com/tesseract-ocr/tesseract) | Text recognition on Linux (system package) | Apache-2.0 |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) | Desktop portals and notifications on Linux | MIT |
| [ZXing.Net](https://github.com/micjahn/ZXing.Net) | QR code and barcode reading | Apache-2.0 |
| [Open XML SDK](https://github.com/dotnet/Open-XML-SDK) | DOCX document generation | MIT |
| [Inno Setup](https://jrsoftware.org/isinfo.php) | Windows installer | Inno Setup License |
| [WiX Toolset](https://wixtoolset.org/) | MSI package | MS-RL |
| [nfpm](https://nfpm.goreleaser.com/) | .deb and .rpm packages | MIT |

PDF files are written by Snaplume's own PDF writer, and text recognition uses the OCR engine built into Windows (`Windows.Media.Ocr`) or Tesseract on Linux. The feature set is inspired by Screenpresso; Snaplume is an independent project with no affiliation.

## License

[MIT](LICENSE) © Snaplume contributors. Free for personal and commercial use.
