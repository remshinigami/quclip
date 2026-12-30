<p align="center">
  <img src="assets/cat_logo.png" width="132" alt="quclip cat logo">
</p>

<h1 align="center">quclip</h1>

<p align="center">
  <b>A tiny, creamy-looking screen recorder for Windows 10 &amp; 11.</b><br>
  Full screen + microphone + system audio. Name it. Save it. That's it.
</p>

<p align="center">
  <a href="https://github.com/remshinigami/quclip/releases/latest/download/quclip-setup.exe"><img alt="Download for Windows" src="https://img.shields.io/badge/Download-quclip--setup.exe-58A6FF?style=for-the-badge&logo=windows11&logoColor=white"></a>
  <img alt="Windows 10 1903+ / 11" src="https://img.shields.io/badge/Windows-10%201903%2B%20%7C%2011-3FB950?style=for-the-badge&logo=windows&logoColor=white">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-8B949E?style=for-the-badge">
  <img alt="MIT license" src="https://img.shields.io/badge/License-MIT-8B949E?style=for-the-badge">
</p>

<p align="center">
  <img src="docs/screenshot.png" alt="quclip UI: idle, settings and recording states" width="100%">
</p>

---

## Install

1. Download **[quclip-setup.exe](https://github.com/remshinigami/quclip/releases/latest/download/quclip-setup.exe)** from the latest release.
2. Run it. No admin rights needed: quclip installs per-user in `%LOCALAPPDATA%\Programs\quclip`.
3. It creates a **Desktop shortcut** and a Start Menu entry, and can optionally launch at sign-in.
   You can pick the shortcuts on the setup's task page.

> The installer is not code-signed yet, so Windows SmartScreen may show a warning the first time:
> click **More info → Run anyway**. You can also grab the portable `quclip` folder and run `quclip.exe`
> directly (keep `ffmpeg.exe` and the two `NAudio*.dll` files next to it).

**Requirements:** Windows 10 (1903 or newer) or Windows 11, x64 or Arm64. Nothing else to install —
the .NET Framework 4.8 is already part of Windows.

## How it works

| | |
|---|---|
| 1. **Name it** *(optional)* | Type a title, e.g. `ranked clutch 1v1`. |
| 2. **Pick audio** | Toggle the `Microphone` and `System audio` chips — both on by default. |
| 3. **Tune quality** | Open the ⚙ gear: **Resolution** `720p` / `1080p`, **Frame rate** `30 fps` / `60 fps`. The choice is remembered in `%APPDATA%\quclip\settings.txt`. |
| 4. **Record** | Click **Record** (or press Enter). quclip captures the full screen. |
| 5. **Save** | Click **Save clip** (or press Enter). With a title the finished video lands in `Desktop\quclip.clips\ranked_clutch_1v1.mp4` in a fraction of a second, even for a 3-minute clip. Without a title nothing is saved and the recording keeps going — the title box shakes and tells you why. |

- **Instant saving:** the MP4 is assembled *while* you record, so Save only stops the encoder and moves the finished file — no re-encoding, no copying long recordings.
- **Discard** with the round trash button next to Save; the temporary files are removed.
- After saving, **Open folder** shows the clip in Explorer.
- `Desktop\quclip.clips` is created the first time you save a clip.
- Spaces and symbols become `_`, everything is lowercase, accents are normalized
  (`Città di Notte!` → `citta_di_notte.mp4`). If the name already exists, `_2`, `_3`, … is appended.
- quclip is full screen, so the window itself gets recorded too. Minimize it while recording and
  restore it from the taskbar when you are done.

### What `720p` / `1080p` means

Resolution is a **maximum height**: quclip keeps your monitor's aspect ratio (16:9, 16:10, 21:9, …)
and never upscales above the native resolution. On a 1920×1200 screen, `1080p` gives 1728×1080;
on a 1366×768 laptop, `1080p` stays at 1366×768. `30 fps` / `60 fps` are real capture rates
(frames are duplicated by the capture API if the display refreshes slower).

## Features

- **Lightweight:** native WPF app on .NET Framework 4.8, no runtime to install, no Electron.
- **Screen + audio:** full screen, default microphone and system audio (WASAPI loopback),
  mixed live into a single MP4.
- **Instant saving:** one-pass live muxing — clicking Save finalizes and moves a finished MP4,
  so long clips save in under a second instead of being re-encoded.
- **Quality in one click:** 720p / 1080p and 30 / 60 fps, persisted between sessions.
- **Title-first saving:** the clip filename comes from your title; a missing title
  never loses your recording.
- **Hardware-friendly capture:** ffmpeg `ddagrab` (Desktop Duplication) with automatic fallback
  to `gdigrab`, H.264 `libx264` ultrafast CRF 20, keyframe every 2 seconds, AAC 160 kbps.
- **Creamy clay UI:** GitHub blue-grey palette, puffy clay controls and a cat logo — of course.

## Files quclip uses

| Path | What |
|---|---|
| `%LOCALAPPDATA%\Programs\quclip\` | Installed app (`quclip.exe`, `ffmpeg.exe`, NAudio DLLs) |
| `Desktop\quclip.clips\*.mp4` | Your saved clips |
| `%APPDATA%\quclip\settings.txt` | Saved `height=` and `fps=` |
| `%TEMP%\quclip\rec_*` | Temporary MP4 while recording, cleaned on save/discard/startup |

## Build from source

**Prerequisites:** .NET 8 SDK (only the SDK is needed to compile; the app targets net48),
[Inno Setup 7](https://jrsoftware.org/isdl.php) for the installer, and `ffmpeg.exe`
(a Gyan "essentials" build with `ddagrab` and `libx264`; release builds use ffmpeg 9.1).
The published folder expects `ffmpeg.exe` next to `quclip.exe`.

```powershell
# 1. Build the portable folder -> dist\quclip
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -FfmpegPath C:\path\to\ffmpeg.exe

# 2. Build the installer -> dist\quclip-setup.exe (Inno Setup 7 required)
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1

# Optional: regenerate the cat logo / app icon / installer artwork
powershell -ExecutionPolicy Bypass -File tools\make-assets.ps1
powershell -ExecutionPolicy Bypass -File tools\make-installer-assets.ps1

# Dev helper: render the UI states to PNG without recording
dist\quclip\quclip.exe --render C:\temp\quclip-preview
```

Pushing a `v*` tag runs the GitHub Actions workflow, which builds the app and the installer and
attaches `quclip-setup.exe` to the release.

## Project layout

```
Quclip.csproj              WPF app, net48, AnyCPU
App.xaml / App.xaml.cs     startup, error dialog, --render dev helper
MainWindow.xaml / .cs      clay UI, recording flow, settings panel
assets/
  cat_original.png         original cat artwork
  cat_logo.png             cropped transparent 256×256 cat logo used in the UI
quclip.ico                 transparent cat app icon (multi-size)
Recording/
  Ffmpeg.cs                ffmpeg lookup + process helpers
  ScreenRecorder.cs        ddagrab / gdigrab capture, live H.264 + AAC mux into MP4
  AudioRecorder.cs         WASAPI loopback + microphone mixed live to 48 kHz PCM over a pipe
  RecordingOptions.cs      720p/1080p, 30/60 fps persisted in %APPDATA%\quclip
  ClipSaver.cs             title slug, Desktop\quclip.clips, instant move of the finished MP4
installer/
  quclip.iss               Inno Setup script (per-user install, shortcuts, uninstaller)
  wizard-side.png          setup artwork
  wizard-small.png         setup cat tile
tools/
  build.ps1                build + assemble dist\quclip
  build-installer.ps1      compile installer\quclip.iss -> dist\quclip-setup.exe
  make-assets.ps1          rebuild logo + .ico from the cat source
  make-installer-assets.ps1 rebuild setup artwork
docs/screenshot.png        README hero image
```

## How the MP4 is made

- **One live pass:** while you record, a single ffmpeg process captures the screen and writes
  the actual MP4 being saved — there is no second encoding or remux step.
- **Video:** ffmpeg captures `ddagrab=output_idx=0:framerate=<fps>` (fallback `gdigrab`),
  scales with `scale=-2:'min(ih,<height>)':flags=bicubic`, encodes H.264 `libx264` ultrafast CRF 20.
- **Audio:** NAudio captures system loopback and the default microphone, mixes them in real time
  to 48 kHz stereo float PCM and streams the samples to ffmpeg through a named pipe, aligned with
  video frame 0. ffmpeg encodes AAC 160 kbps (silence is fed when a source has no data, e.g. muted output).
- **Save:** quclip closes the audio pipe, asks ffmpeg to stop (`q`), and waits a few hundred
  milliseconds for the MP4 index to be written. Freshly finalized, the file is simply moved into
  `Desktop\quclip.clips` with its title-derived name; the title lives in the filename only.
- **Container:** plain MP4 (index at the end) with full duration metadata, seekable and compatible
  with Explorer, browsers and players. If capture is interrupted (for example a display or driver
  error), the MP4 cannot be finalized: quclip tells you so instead of saving a broken file.

## Credits & license

- Code and artwork: [remshinigami](https://github.com/remshinigami) — [MIT License](LICENSE).
- Bundles [ffmpeg](https://ffmpeg.org/) (unmodified GPL build; ffmpeg is a trademark of Fabrice Bellard)
  and [NAudio](https://github.com/naudio/NAudio) (MIT).
