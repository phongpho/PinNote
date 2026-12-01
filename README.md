# PinNote

An ultra-lightweight Windows desktop utility for pinning **lossless image notes** and **minimalist rich-text notes** anywhere on your screen. Built with C# and `.NET 10` WPF for minimal CPU/RAM overhead and crisp Per-Monitor DPI rendering.

---

## Features

### Image Notes
- **Lossless 1:1 Quality**: Dropped or opened image files (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.webp`, `.gif`, `.tif`, `.tiff`) are copied directly without re-compression; clipboard screenshots (`Win + Shift + S`) are stored as lossless `.png`.
- **1:1 Original Sizing**: Notes automatically open at the image's exact 1:1 DPI-adjusted pixel dimensions (proportionally scaled only if larger than 85% of the screen work area).
- **Aspect-Locked Resize**: Scroll the mouse wheel over an image note or drag the bottom-right corner grip to resize while preserving the aspect ratio, or reset back to `1:1 Original Size` from the context menu.
- **Opacity Presets**: Adjust note transparency (`100%`, `85%`, `70%`, `50%`).

### Rich-Text Notes (Minimalist Editor)
- **Word-like Formatting**: Mix formatted text and inline images inside a minimalist `RichTextBox` note.
- **Auto-Hiding Formatting Bar**: Appears on hover or focus with font family selector (`Segoe UI`, `Arial`, `Calibri`, `Times New Roman`, `Georgia`, `Consolas`, `Verdana`, `Tahoma`), font size (`11`–`28`), **Bold** (`Ctrl+B`), *Italic* (`Ctrl+I`), <u>Underline</u> (`Ctrl+U`), inline image insertion, and **Black / White** theme toggle (`◐`).
- **Interactive Inline Images**: Click any image inside a text note to **freely resize** its width/height or **crop** a selected region (`✂ Cắt`) via `CropWindow`.
- **Drag & Drop / Paste**: Drag image files or paste (`Ctrl+V`) screenshots directly into text notes.

### Desktop Layer & Management
- **Desktop Widget Mode + Always on Top**: Notes sit cleanly on the desktop layer (`HWND_BOTTOM`, hidden from `Alt+Tab` and Taskbar) by default, with a per-note **Always on Top** (`📌`) toggle.
- **Note Manager (`ManagerWindow`)**: Opens on manual app launch and when clicking the System Tray icon. View thumbnails/previews, toggle visibility, pin/unpin, reset 1:1 size, or delete notes.
- **Start with Windows (`--minimized`)**: Enabling auto-start restores your pinned notes silently on the desktop without opening the Manager window.
- **Persistent State**: Positions, sizes, pin states, themes, and rich documents are saved automatically under `%LocalAppData%\PinNote\`.

---

## Shortcuts & Controls

| Action | Shortcut / Gesture |
| --- | --- |
| New note from clipboard | `Ctrl + Alt + N` (global hotkey) |
| Paste image/text into focused note | `Ctrl + V` |
| Move note | Left-click and drag image or top strip |
| Resize image note (aspect-locked) | Mouse wheel or bottom-right grip |
| Resize inline image (free) | Click image -> drag edge/corner handles |
| Crop inline image | Click image -> click `✂ Cắt` -> drag region -> `Enter` |
| Open Note Manager | Left-click / double-click System Tray icon |

---

## Resource Footprint

Measured on Windows (4 cores, `.NET 10` Release build):
- **Private Memory**: ~40–45 MB
- **Idle CPU**: < 1% (event-driven, no background polling loops)

---

## Build & Run

### Prerequisites
- Windows 10 / 11
- [.NET 10 SDK](https://dotnet.microsoft.com/) (or .NET 10 Desktop Runtime to run the built binary)

### Build from Source
```powershell
git clone https://github.com/phongpho/PinNote.git
cd PinNote
dotnet build -c Release
```

The compiled executable will be at:
```text
bin\Release\net10.0-windows\PinNote.exe
```

### Command-Line Flags
- `--minimized`: Restores saved notes on the desktop and starts silently in the System Tray without opening `ManagerWindow` (used automatically by the **Start with Windows** registry entry).

---

## Project Structure

```text
PinNote/
├── App.xaml / App.xaml.cs         # Single-instance mutex, global hotkey, startup flow
├── Interop/Win32Interop.cs        # Z-order desktop pinning, Alt+Tab hiding, RegisterHotKey
├── Models/NoteItem.cs             # Note state model
├── Services/
│   ├── NoteManager.cs             # Note lifecycle & debounced persistence
│   ├── StartupService.cs          # HKCU Run registry auto-start (--minimized)
│   ├── StorageService.cs          # Lossless image, XamlPackage doc & JSON storage
│   └── TrayService.cs             # System Tray icon & menu
└── Views/
    ├── ManagerWindow.xaml(.cs)    # Note Manager dashboard
    ├── NoteWindow.xaml(.cs)       # Borderless image & rich-text note window
    ├── InlineImageAdorner.cs      # Resize handles & crop trigger for inline images
    └── CropWindow.xaml(.cs)       # Interactive lossless image cropper
```
