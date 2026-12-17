<!-- Release notes template used by .github/workflows/release.yml: {{VERSION}} is replaced by the version.
     Update the "New in" section before tagging a new version. -->

**Free, open-source screenshots, annotations and screen recording for Windows and Linux. 100% offline.**

## New in 1.5.1

- **Print Screen for Snaplume, in one click** (Windows 11): when the Snipping Tool takes the key, Settings › Hotkeys offers "Use Print Screen for Snaplume", which turns the Windows option off for you. Snaplume now also notices it on Windows 11 23H2 and later when the option was never changed. If the Snipping Tool still opens, sign out of Windows and back in.
- **Deleting captures**: Yes is now the default answer, so Delete then Enter is enough. Captures still go to the trash.

## New in 1.5

### Editor
- **Multiple selection**: drag a frame on the empty canvas, Shift or Ctrl+click, or Ctrl+A. Move, delete, duplicate, cut (Ctrl+X), copy, paste, reorder and restyle them all at once, in one undo step.
- **Alignment guides**: edges and centers snap to the other annotations and to the image while you move, resize or draw (hold Alt to turn it off). With two annotations or more, the right-click menu offers **Align** and **Distribute**.
- **Copy and paste the style** (Ctrl+Alt+C, Ctrl+Alt+V): color, width, opacity, font, outline and arrow style.
- **My stamps**: import your own PNG, JPEG or WebP pictures as stamps; they are kept in the document, so it opens anywhere.
- **Curved arrows and lines** (a middle handle bends them), **speech bubbles** with a movable tail, and **Renumber steps**.
- **Showcase backdrop** (margin, solid color or gradient, ratio), **image adjustments** (brightness, contrast, black and white, invert), **Trim edges** (Ctrl+Shift+X) and **crop ratios** (free, original, 16:9, 4:3, 1:1, 9:16 and your own).
- **Watermark**: text or image, added to saved, copied, exported, printed and dragged images.
- **Drag the image** into other applications from its handle, and **Copy as file** (Ctrl+Shift+C).
- Esc now cancels the text being typed; Ctrl+Enter or a click outside confirms it.

### Capture
- **Interval captures**: one capture every N seconds, M times, from the tray, a hotkey or `--interval N --count M`.
- **Clipboard only**: captures are copied, not saved; the notification offers Save, Pin and Edit.
- **Custom ratios** (Settings › Capture), used by the R key and by crop.
- New file name tokens: `{window}`, `{app}`, `{width}` and `{height}` (window title and program on Windows and X11).
- An optional **capture sound**, and "Capture the window" under Wayland through the system's window picker.
- A **shorter tray menu**, with "More captures", "Video" and "Last capture" submenus, and "Open clipboard image".

### Video
- **Keys on screen** while recording: shortcuts only by default (typed passwords never show), every key, or off. Windows and X11.
- **Cut passages** in the player (X), then export without them, **without sound** or at another **speed** (0.5× to 2×), through ffmpeg.

### Gallery
- **Tags and a note** on each capture (T); the search finds them and the filter menu lists the tags.
- **Search the text inside images** when OCR is available.
- **Combine** 2 to 30 images side by side or stacked, and **Convert** a selection to another format or size.
- **Copy as** a path, Markdown link, HTML tag or data URI, and **Open with** the programs you choose (Settings › General). The document generator also writes **Markdown**.
- **Clean-up** (optional): captures older than 7, 30, 90 or 365 days go to the trash, only those Snaplume made and never favorites.
- Favorites now use **F** (Ctrl+D still works).

### Command line and settings
- `--output FILE|FOLDER`, `--clipboard`, `--region X,Y,W,H` and `--format png|jpeg|webp`. A wrong option is an error with exit code 2.
- Settings › Hotkeys groups the shortcuts in cards, with a Clear button per row and **Restore the default shortcuts**.

### Accessibility
- Every settings field has an accessible name; F6 moves between the editor's toolbar and the image, and Tab selects the next annotation.
- Windows and desktop **high contrast** is followed.

### Fixes
- The clean-up never deletes for good on Windows, and only ever touches files Snaplume made.
- The OCR text and thumbnails of a capture go away when it is edited or deleted.
- On Linux, saving no longer sets an old modification date, and texts say Trash instead of Recycle Bin.
- Blur and pixelate are faster and work only around their area; gallery thumbnails are cached on disk.
- Many smaller fixes in the editor, the watermark, the notifications and the command line.

## Download

### Windows

| Package | File | Best for |
|---|---|---|
| **Installer** | [`Snaplume-Setup-{{VERSION}}.exe`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/Snaplume-Setup-{{VERSION}}.exe) | Most users: per-user setup (no administrator rights needed, all-users install available), Start menu shortcut, start with Windows (checked by default), optional desktop shortcut, uninstaller. |
| **Portable** | [`Snaplume-{{VERSION}}-portable.zip`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/Snaplume-{{VERSION}}-portable.zip) | USB sticks and locked-down PCs: unzip the `Snaplume` folder anywhere and run `Snaplume.exe`; settings stay in the folder. |
| **MSI** | [`Snaplume-{{VERSION}}-x64.msi`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/Snaplume-{{VERSION}}-x64.msi) | IT departments: all-users installation in `Program Files` for Intune, Group Policy, SCCM or `msiexec /i Snaplume-{{VERSION}}-x64.msi /qn` (add `DESKTOPSHORTCUT=1` for a desktop shortcut). Administrator rights required. |

**Requirements**: Windows 10 version 2004 (May 2020 Update) or later, or Windows 11, 64-bit (x64). Also available with `winget install MrDDream.Snaplume` once the package is published there.

> [!NOTE]
> The executables are **not code-signed** yet, so Windows SmartScreen may show *"Windows protected your PC"* the first time. Click **More info › Run anyway**.

### Linux

| Package | x64 | ARM64 |
|---|---|---|
| **Debian, Ubuntu, Mint…** | [`snaplume_{{VERSION}}-1_amd64.deb`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/snaplume_{{VERSION}}-1_amd64.deb) | [`snaplume_{{VERSION}}-1_arm64.deb`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/snaplume_{{VERSION}}-1_arm64.deb) |
| **Fedora, openSUSE…** | [`snaplume-{{VERSION}}-1.x86_64.rpm`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/snaplume-{{VERSION}}-1.x86_64.rpm) | [`snaplume-{{VERSION}}-1.aarch64.rpm`](https://github.com/MrDDream/Snaplume/releases/download/v{{VERSION}}/snaplume-{{VERSION}}-1.aarch64.rpm) |

Install with `sudo apt install ./snaplume_{{VERSION}}-1_amd64.deb` or `sudo dnf install ./snaplume-{{VERSION}}-1.x86_64.rpm`. Under Wayland, windows are not detected under the mouse (select by dragging), the desktop asks for permission the first time, and global shortcuts need KDE or GNOME 48+. On GNOME, the tray icon needs the AppIndicator extension.

All packages are self-contained: **no .NET installation needed**.

**Checksums**: `SHA256SUMS.txt` (Windows) and `SHA256SUMS-linux.txt` list the SHA-256 of each file. Check a download with `Get-FileHash .\Snaplume-Setup-{{VERSION}}.exe -Algorithm SHA256` in PowerShell, or `sha256sum -c SHA256SUMS-linux.txt --ignore-missing` on Linux.
