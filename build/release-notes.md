<!-- Release notes template used by .github/workflows/release.yml: {{VERSION}} is replaced by the version.
     Update the "New in" section before tagging a new version. -->

**Free, open-source screenshots, annotations and screen recording for Windows and Linux. 100% offline.**

## New in 1.3

### Editor
- **Rotate and flip**: a new **Rotate** menu turns the image a quarter turn left or right, or flips it horizontally or vertically. Annotations follow the image (text and stamps stay upright), and one Ctrl+Z undoes it.
- **Duplicate, copy and reorder annotations**: **Ctrl+D** duplicates the selected annotation, **Ctrl+C / Ctrl+V** copy and paste it (an image on the clipboard is still pasted as an image), **Ctrl+Shift+↑ / ↓** bring it to the front or send it to the back. A **right-click menu** on an annotation offers the same actions and Delete.

### Captures and workspaces
- **File name template**: name your captures with `{date}`, `{time}`, `{year}`, `{month}`, `{day}`, `{counter}` (001, 002… following the files already there) and `{workspace}`, in Settings › General › File name. Click a token to insert it; a live example shows the result. The default keeps the names of earlier versions.
- **Search and sort the gallery**: a search box (Ctrl+F; Esc clears it) in the workspace window finds captures by name, case and accents ignored, and the captures can be sorted newest first, oldest first, by name (2 before 10) or largest first. The order is remembered.
- **Opening many files**: Edit and Open no longer skip files past the tenth without a word: Snaplume says only the first 10 will open, and you can cancel.

### Tray menu and shortcuts
- **Tray menu**: **Capture the active window** (the window you were working in, not the taskbar), **Pause / Resume** during a recording, and a **timer** submenu with every delay of the settings, the chosen one checked.
- **New global shortcuts**, none set by default: read a QR code, scrolling capture, pause / resume the recording, show / hide "My screenshots".
- **A shortcut used twice** is now named in the warning, with every action that uses it.

### Other changes
- **Settings › About**: the author, links to the GitHub repository, release notes, bug reports and license, and a button that copies the system information for a bug report.
- **Command line**: `snaplume --help` lists every option in the language of the interface, and `snaplume --version` prints the version.
- **Languages**: changing the language no longer switches the interface halfway: Snaplume asks to restart, in the new language, only when the language really changes. Arabic now uses its dual and plural forms (2, 3–10, 11–99), and error messages are shown in your language instead of French.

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
