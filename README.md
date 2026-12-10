<p align="center">
  <img src="iwakssh/Assets/iwak-logo.png" alt="SSH iwak Logo" width="128" />
</p>

<h1 align="center">SSH iwak</h1>

<p align="center">
  <strong>Connect. Manage. Control.</strong><br />
  Modern Windows 11 SSH Client &amp; Linux VPS System Monitor built with C# (.NET 8), WPF, WPF-UI, and SSH.NET — featuring Apple Liquid Glass aesthetics, 60fps spring physics, and encrypted credential persistence.
</p>

---

## ✨ Features

- **Async Linux SSH Terminal (`SSH.NET`)**
  - Interactive `ShellStream` (`xterm-256color`) with real-time ANSI/VT100 color rendering (`FlowDocument`).
  - Supports **Password** and **SSH Private Key** (`.pem` / `id_rsa` / `id_ed25519` + optional passphrase).
  - Multi-tab sessions, Split View (Saved Profiles & Quick Linux Commands), Copy/Paste, Command History (`Up`/`Down`), and `Ctrl+C` (`SIGINT`).
- **Encrypted VPS Profile Persistence (Windows DPAPI)**
  - Saved VPS profiles, passwords, and key passphrases are encrypted locally per Windows user via `CryptProtectData` / `CryptUnprotectData` (`%AppData%\SshIwak\profiles.json`).
  - Profiles automatically reload as tabs on restart without re-entering passwords.
- **Server System Monitor (Task Manager)**
  - Real-time **CPU** (total, User/Sys breakdown, vCPU count, load average, live history chart), **Memory (RAM & Swap)**, and **Storage Mounts** (`df`).
  - **Running Processes** table with search/filter, sorting (`CPU`, `RAM`, `PID`), 2-second auto-refresh, and **End Process** (`kill -15` over SSH).
- **60fps Liquid Glass UI & Physics**
  - **Native Windows 11 DWM Acrylic** & unblurred **DWM Glass** (via `FluentWindow` and Win32 `DwmSetWindowAttribute`).
  - **60fps Interruptible Spring Engine** (`CompositionTarget.Rendering`), **Gliding Liquid Glass Lens** pills on sidebar & tabs, **Elastic Rubber-Banding Scroll**, **Mesh Gradients**, **Dynamic Specular Highlight & Rim Refraction**, **Ambient Glow**, and **Dynamic Island** notifications.
- **6 Glassmorphism Themes**
  1. **Liquid Glass (Tahoe 26)** — Frosted iridescent glass + animated mesh gradient orbs.
  2. **Clear Acrylic (Low Blur)** — Sheer acrylic letting your desktop wallpaper show through.
  3. **Red Acrylic** — Ruby/crimson frosted acrylic palette.
  4. **Bubble Oil (No Acrylic)** — Zero acrylic blur (`DWMSBT_NONE`); crisp desktop visible behind a shimmering soap-bubble oil film.
  5. **Frosted Dark** — Classic dark frosted acrylic.
  6. **Frosted Light** — Brighter translucent periwinkle glass.

---

## 📦 Tech Stack & NuGet Packages

| Package | Version | Purpose |
| --- | --- | --- |
| `WPF-UI` | `4.3.0` | `FluentWindow` & Windows 11 native backdrop integration |
| `SSH.NET` | `2026.0.1` | Async SSH `ShellStream`, `SshClient`, key & password auth |
| `CommunityToolkit.Mvvm` | `8.4.2` | MVVM `ObservableObject` & `[RelayCommand]` |

---

## 🛠️ Build & Run

### Prerequisites
- Windows 10 / Windows 11 (`net8.0-windows`)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or .NET 9 SDK) / Visual Studio 2022

### Run in Visual Studio 2022
1. Open `iwakssh.sln` in Visual Studio 2022.
2. Set `iwakssh` as the startup project and press **F5**.

### Build Single-File Self-Contained `.exe`
Run the included batch script:
```bat
publish-single-exe.bat
```
Or via CLI:
```powershell
dotnet publish iwakssh\iwakssh.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
The standalone executable will be generated at `publish\SshIwak.exe`.

---

## 📁 Project Structure

```text
├── iwakssh.sln
├── publish-single-exe.bat
├── README.md
└── iwakssh/
    ├── App.xaml / App.xaml.cs
    ├── MainWindow.xaml / MainWindow.xaml.cs
    ├── Assets/
    │   ├── iwak.ico
    │   └── iwak-logo.png
    ├── Helpers/
    │   ├── DwmGlassHelper.cs
    │   └── MotionPhysics.cs
    ├── Models/
    │   ├── ConnectionHistoryItem.cs
    │   ├── SshProfile.cs
    │   ├── SshTabSession.cs
    │   └── SystemMonitorModels.cs
    ├── Resources/
    │   └── GlassStyles.xaml
    ├── Services/
    │   ├── AnsiTerminalParser.cs
    │   ├── ProfileStorageService.cs
    │   ├── ServerMonitorService.cs
    │   └── SshSessionService.cs
    ├── ViewModels/
    │   └── MainViewModel.cs
    └── Views/
        └── ConnectionDialog.xaml / ConnectionDialog.xaml.cs
```
