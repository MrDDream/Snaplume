<!-- Release notes template used by .github/workflows/release.yml: {{VERSION}} is replaced by the version.
     Update the "New in" section before tagging a new version. -->

**Free, open-source screenshots, annotations and screen recording for Windows and Linux. 100% offline.**

## New in 1.4

### Editor
- **Find sensitive data**: with the Pixelate tool, **Find sensitive data** reads the image and hides e-mail addresses, card numbers, IBANs and phone numbers in one step (one Ctrl+Z removes them all). Dates, amounts and order numbers are left alone. It is a suggestion: check the image, text recognition can miss some. Needs the Windows text recognition languages, or Tesseract on Linux.
- **Blur or solid box**: the Pixelate tool can now also blur an area or cover it with a solid box of any color (**Hide with**). The hidden area is burnt into the saved image, whatever the mode.
- **Opacity** of shapes, arrows, lines, drawings, text, highlights and numbered steps, from 10 to 100 %.
- **Text style**: any installed font, bold, italic, alignment (start, center, end, for right-to-left text too) and the outline of the letters (automatic, none, black, white or any color).
- **Colors**: the color dialog keeps the last 10 colors used and has an **eyedropper** to pick a color from the image.
- **Pin** the edited image on the screen.

### Capture
- **Pin to screen**: a capture stays above every window, without a frame. Drag it to move it, scroll to zoom (10 to 400 %), Ctrl+scroll to change its opacity, double-click to edit it; Esc closes it, Ctrl+C copies it. From the tray (**Capture and pin an area**), the editor, the gallery, an optional shortcut or `snaplume --capture pin`.
- **Screen color picker**: click a pixel to copy its color as HEX, RGB or HSL (the format is chosen next to its shortcut in Settings › Hotkeys). From the tray, an optional shortcut or `snaplume --capture color`.
- **Ratio and fixed size**: while selecting an area, **R** switches between free, 16:9, 4:3 and 1:1, and **S** then a size such as `800x600` and Enter gives a frame of that size that follows the mouse. The last choice is remembered.
- **Notification after a capture** with buttons to copy, pin or open the folder (on Linux when the notification server supports buttons), or a small Snaplume pop-up in the corner that can also open the editor. Settings › Capture › **Notification after a capture**: when nothing else shows the capture (default), always or never.

### Gallery
- **Favorites**: Ctrl+D or the right-click menu marks a capture with a star; the mark follows it when it is renamed or moved.
- **Filter** the captures: all, images, videos or favorites, together with the search.
- **Thumbnail size**: small, medium or large in the workspace window. The size of a capture no longer gets cut on small thumbnails.

### Video
- **Show the mouse pointer** in recordings can now be turned off (Settings › Video).
- **Microphone meter**: the control bar shows the level of the microphone while recording.

### Settings
- **Backup**: export, import and reset in Settings › General. An imported file is checked and only applied when you save; a reset keeps your capture folder and workspaces.

### Fixes
- Photos from phones and cameras are shown **upright** (EXIF orientation) in the editor, the thumbnails, text and QR reading, PDF documents and printing.
- A GIF is saved as a GIF again, instead of a PNG with a .gif name.
- File names never start with a dot (which hid the file on Linux), and long names are cut cleanly, emoji included.
- The gallery keeps watching a folder that was unavailable for a while (network drive, USB stick).
- Settings that cannot be saved are reported once in the tray instead of being lost silently.
- Quitting while an editor asks about unsaved changes goes on once you answer; only keeping the editor open cancels it.
- The timer menus of the panel and the workspace window offer the same delays as the tray.
- Screen readers name every icon-only button, and the last English error messages are translated.
- While recording, the title of the control bar no longer runs into the timer.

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
