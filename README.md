<div align="center">

# Solin

### Windows Dynamic Island & Crisp Desktop Music Wallpaper Suite

**A sleek Dynamic Island hub for Windows 10 & 11 — featuring 14 zero-blur live desktop lyrics & studio music wallpapers, real-time WASAPI audio spectrum analysis, full Turkish & 7-language UI, desktop widgets, OCR screenshots, and verified in-place updates.**

[![Latest Release](https://img.shields.io/github/v/release/berxikk/solin?label=Download&style=for-the-badge&color=30D158)](https://github.com/berxikk/solin/releases/latest)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0A84FF?style=for-the-badge&logo=windows)
![.NET 10](https://img.shields.io/badge/.NET-10-5E5CE6?style=for-the-badge&logo=dotnet)
[![MIT License](https://img.shields.io/badge/license-MIT-8E8E93?style=for-the-badge)](LICENSE)

</div>

---

## Highlights

- **14 Zero-Blur Desktop Wallpapers (`Settings → Music`)** — Embedded directly behind your desktop icons via native Win32 + WebView2 with crisp native-resolution PNG album artwork and solid flat backgrounds (Pure Black, Dark, or Dynamic Album Tone).
- **Live WASAPI Audio Spectrum** — Real-time 48-band FFT loopback capture with adaptive auto-gain (AGC) and perceptual frequency tilt that reacts tightly to every kick, vocal, and hi-hat.
- **Dynamic Island Pill for Windows** — Floating or docked pill at the top of your screen for media controls, live lyrics, weather, timers/Pomodoro, clipboard history, notes, calendar, AI chat, OCR screenshots, and per-app volume control.
- **Full Turkish + 7 Languages** — Native support for **Türkçe**, English, Русский, Українська, Español, Deutsch, Português, and 中文.
- **Verified In-Place Updates** — Checks GitHub Releases (`berxikk/solin`), notifies you when a new version is available, verifies the installer's SHA-256 digest, and updates silently in-place once you click **Update**.

---

## 14 Desktop Wallpaper Modes

Open **Settings → Music** to toggle the desktop wallpaper, choose your background tone (`Pure Black` / `Dark` / `Album Cover`), adjust lyric scale (`Small` / `Normal` / `Large`), optionally hide desktop icons, and switch between all 14 modes:

### Lyrics Modes (7)
| Mode | Description |
|---|---|
| **Aura** | Crisp side-by-side album card with smooth, centered scrolling lyrics |
| **Kinetic** | Bold word-by-word kinetic typography synced to the active line |
| **Word by Word** | 3-tier stacked typography spotlighting previous, current, and upcoming words |
| **Lens** | Real-time WebGL localized spherical fisheye dome that pulses on word transitions |
| **Spotlight** | Optically dead-centered progressive word highlight with minimal footer |
| **Typewriter** | Monospace terminal-style live character typing with accent cursor |
| **Split** | 42/58 split layout pairing crisp native-scale album art & palette swatches with scrolling lyrics |

### Studio Music Modes (7 — work with or without lyrics)
| Mode | Description |
|---|---|
| **Vinyl** | Technics-inspired turntable with strobe platter, animated tonearm, pitch fader, and tilted sleeve |
| **Sleeve** | Centered native-scale album sleeve with half-exposed spinning vinyl record |
| **Cassette** | Smoked translucent audiophile cassette SVG with tilted crystal J-card, physics-accurate differential tape reels, brass rollers, magnetic tape path, and live 32-segment level strip |
| **CD Case** | Crystal jewel case with glossy reflection and rotating optical disc |
| **Classic** | Retro click-wheel portable music player with live now-playing screen |
| **Poster** | Swiss exhibition gallery print with crop marks, 4 extracted hex swatches, metadata grid, and barcode |
| **Spectrum** | Studio 48-band segmented LED spectrum analyzer driven by live WASAPI loopback FFT + peak-hold caps |

---

## Installation

### Recommended: Windows Installer (Enables One-Click In-Place Updates)
1. Go to the **[Latest Release](https://github.com/berxikk/solin/releases/latest)**.
2. Download **`Solin-<version>-setup.exe`**.
3. Run the installer (no admin rights required — installs per-user into `%LOCALAPPDATA%\Programs\Solin` with optional Windows startup).

### Portable Version
1. Download **`Solin-win-x64.zip`** from the **[Latest Release](https://github.com/berxikk/solin/releases/latest)**.
2. Extract anywhere and run `DynamicIsland.exe`.

> **Note:** On first launch of an unsigned build, Windows SmartScreen may show *"Windows protected your PC"*. Click **More info → Run anyway**.

---

## How Automatic Updates Work

Solin uses GitHub Releases (`berxikk/solin`) with strict integrity verification:

1. Shortly after startup (and every 6 hours), Solin checks `https://api.github.com/repos/berxikk/solin/releases/latest`.
2. When a newer version is found, a notification appears on the island and an **Update** button appears in **Settings**. Nothing is downloaded or installed until you click **Update**.
3. Once you click **Update**:
   - Solin downloads `Solin-<version>-setup.exe` over HTTPS directly from `github.com`.
   - It verifies the file against GitHub's published **SHA-256 digest** (aborts immediately on mismatch).
   - It runs the installer silently (`/SILENT /RELAUNCH=1`), replaces the installed files in-place without deleting your settings, and automatically relaunches the new version.

---

## Publishing a New Release (Maintainer Guide)

GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)) automatically runs all unit tests, publishes the self-contained `win-x64` build, creates both `Solin-<version>-setup.exe` and `Solin-win-x64.zip`, and publishes a GitHub Release whenever a `v*` tag is pushed:

```powershell
# 1. Bump <Version> in DynamicIsland.csproj (e.g., 1.0.0 -> 1.1.0)
# 2. Commit your changes
git add .
git commit -m "Release v1.1.0"
git push origin main

# 3. Tag and push — GitHub Actions builds & publishes the Release automatically
git tag v1.1.0
git push origin v1.1.0
```

Once published, existing Solin installations will automatically detect `v1.1.0` and offer the one-click in-place update.

---

## Build from Source

### Prerequisites
- Windows 10 (19041+) or Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Microsoft Edge WebView2 Runtime (pre-installed on Windows 11)
- *(Optional)* [Inno Setup 6](https://jrsoftware.org/isinfo.php) to build the installer locally

### Commands

```powershell
# Build (Debug)
dotnet build DynamicIsland.csproj

# Run unit tests (280 tests)
dotnet test tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj

# Publish self-contained win-x64 build
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish\DynamicIsland

# Build local Windows installer (requires Inno Setup 6)
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /DAppVer=1.0.0 installer\DynamicIsland.iss
```

---

## Türkçe Özet

**Solin**, Windows 10 ve 11 için geliştirilmiş Dynamic Island arayüzü ve **14 farklı bulanıklıksız (zero-blur) canlı masaüstü müzik & şarkı sözü arkaplanı** sunan masaüstü uygulamasıdır.

- **Ayarlar → Music** sekmesinden 7 şarkı sözü modu (`Aura`, `Kinetic`, `Word by Word`, `Lens`, `Spotlight`, `Typewriter`, `Split`) ve 7 stüdyo müzik modu (`Vinyl`, `Sleeve`, `Cassette`, `CD Case`, `Classic`, `Poster`, `Spectrum`) arasında anında geçiş yapabilirsiniz.
- **Canlı Spectrum** doğrudan Windows WASAPI ses çıkışından gerçek zamanlı FFT analizi yapar ve şarkıya göre anlık tepki verir.
- **Güvenli Güncelleme:** Yeni sürüm yayınlandığında bildirim alırsınız; **Güncelle** butonuna bastığınızda SHA-256 doğrulamalı güncelleme doğrudan kurulu programın üzerine sessizce kurulur ve yeniden başlar.

---

## Privacy & Security

- Zero telemetry, zero ads, 100% local audio/OCR/clipboard processing.
- See [PRIVACY.md](PRIVACY.md) and [SECURITY.md](SECURITY.md) for full details.

## License

MIT License — see [LICENSE](LICENSE). Built upon open-source Dynamic Island for Windows foundations and independently evolved as **Solin**.
