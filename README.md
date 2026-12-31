<p align="center">
  <img src="docs/banner.png" alt="quclip - a bold, blood-red screen recorder for Windows 10 & 11" width="100%">
</p>

<p align="center">
  <b>A tiny, blood-red screen recorder for Windows 10 &amp; 11.</b><br>
  Full screen + microphone + system audio. Bold Poppins type, tactile 3D buttons, and a bare blood-eye logo that never stops spinning.
</p>

<p align="center">
  <a href="https://github.com/remshinigami/quclip/releases/latest/download/quclip-setup.exe"><img alt="Download for Windows" src="https://img.shields.io/badge/Download-quclip--setup.exe-EF4444?style=for-the-badge&amp;labelColor=18181B&amp;logo=windows11&amp;logoColor=FAFAFA"></a>
  <img alt="Windows 10 1903+ / 11" src="https://img.shields.io/badge/Windows-10%201903%2B%20%7C%2011-27272A?style=for-the-badge&amp;labelColor=18181B&amp;logo=windows&amp;logoColor=EF4444">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-27272A?style=for-the-badge&amp;labelColor=18181B">
  <img alt="MIT license" src="https://img.shields.io/badge/License-MIT-EF4444?style=for-the-badge&amp;labelColor=18181B">
</p>

<p align="center">
  <img src="docs/screenshot.png" alt="quclip dark blood-red UI: idle, settings, recording and clip naming popup" width="100%">
</p>

---

## Install

1. Download **[quclip-setup.exe](https://github.com/remshinigami/quclip/releases/latest/download/quclip-setup.exe)** from the latest release.
2. Run it. No admin rights needed: quclip installs per-user in `%LOCALAPPDATA%\Programs\quclip`.
3. It creates a **Desktop shortcut** and a Start Menu entry, and can optionally launch at sign-in.
   You can pick the shortcuts on the setup's task page.

<p align="center">
  <img src="docs/installer.png" alt="quclip dark blood-red installer wizard" width="72%">
</p>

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
| 3. **Tune quality** | Open the gear: **Resolution** `720p` / `1080p`, **Frame rate** `30 fps` / `60 fps`. The choice is remembered in `%APPDATA%\quclip\settings.txt`. |
| 4. **Record** | Click **Record** (or press Enter). quclip captures the full screen. |
| 5. **Save** | Click **Save clip** (or press Enter). With a title the finished video lands in `Desktop\quclip.clips\clips\ranked_clutch_1v1.mp4` in a fraction of a second, even for a 3-minute clip. Without a title nothing is saved and the recording keeps going — the title box shakes and tells you why. |

- **Instant saving:** the MP4 is assembled *while* you record, so Save only stops the encoder and moves the finished file — no re-encoding, no copying long recordings.
- **Discard** with the trash button next to Save; the temporary files are removed.
- After saving, **Open folder** shows the clip in Explorer.
- Spaces and symbols become `_`, everything is lowercase, accents are normalized
  (`Città di Notte!` → `citta_di_notte.mp4`). If the name already exists, `_2`, `_3`, … is appended.
- quclip captures the full screen, so the window itself gets recorded too. Minimize it while
  recording and restore it from the taskbar when you are done.

### Clip the last 2 or 5 minutes

The **2 min** and **5 min** buttons work *always* — before you press Record, while you are recording,
or while you are just playing a game with quclip open in the background.

- From the moment quclip starts it keeps a **rolling background buffer** of your screen and audio
  in `%TEMP%\quclip\buf_*`. Nothing is written to your clips folder unless you ask for it.
- Click **2 min** or **5 min**. quclip freezes the last 2 or 5 minutes *at the moment you click*
  (so it does not keep growing while you type), then shows a small **Name your clip** popup.
  Type a name and press **Enter** (or **Save**); press **Esc** (or **Cancel**) to throw the clip away.
- The clip is saved as a normal, forward-playing MP4 in `Desktop\quclip.clips\reverse\<name>.mp4`.
  Name collisions get `_2`, `_3`, … as usual.
- The buffer and any ongoing normal recording keep running the whole time: you can clip several
  moments in a row, or clip while recording and save the normal clip later.
- If quclip has only been open for a few seconds, the clip contains all the history buffered so far
  (for example 15 seconds instead of 2 minutes).
- Clips are **stream-copied** from the buffered H.264/AAC segments into an MP4, not re-encoded, so a
  full 5-minute clip is built in just a few seconds.

### What `720p` / `1080p` means

Resolution is a **maximum height**: quclip keeps your monitor's aspect ratio (16:9, 16:10, 21:9, …)
and never upscales above the native resolution. On a 1920×1200 screen, `1080p` gives 1728×1080;
on a 1366×768 laptop, `1080p` stays at 1366×768. `30 fps` / `60 fps` are real capture rates
(frames are duplicated by the capture API if the display refreshes slower). Changing resolution or
frame rate restarts the background buffer with the new settings; toggling Microphone / System audio
restarts it with the new audio sources.

## Features

- **Lightweight:** native WPF app on .NET Framework 4.8, no runtime to install, no Electron.
- **Screen + audio:** full screen, default microphone and system audio (WASAPI loopback),
  mixed live into a single MP4.
- **Instant saving:** one-pass live muxing — clicking Save finalizes and moves a finished MP4,
  so long clips save in under a second instead of being re-encoded.
- **Always-on reverse clips:** a rolling ~5.5-minute buffer lets you save the last 2 or 5 minutes
  at any time, in one click plus a name.
- **Organized folders:** normal clips go to `Desktop\quclip.clips\clips`, retroactive 2/5 min clips
  go to `Desktop\quclip.clips\reverse`.
- **Quality in one click:** 720p / 1080p and 30 / 60 fps, persisted between sessions.
- **Title-first saving:** the clip filename comes from your title; a missing title
  never loses your recording.
- **Hardware-friendly capture:** ffmpeg `ddagrab` (Desktop Duplication) with automatic fallback
  to `gdigrab`, H.264 `libx264` ultrafast CRF 20, keyframe every 2 seconds, AAC 160 kbps.
- **Blood-red dark UI, red only:** a compact 400×312 rounded window in a red-only palette
  (zinc-950 blacks, crimson and blood-red gradients, no orange), set in bundled **Poppins**
  (Medium / SemiBold / ExtraBold / Black) for bold, web-style typography. Every button is a
  tactile 3D keycap with a lit gradient face, depth base, gloss and press travel.
- **Spinning bare-eye logo:** the blood-eye eyeball sits alone in the header (no square tile
  behind it) and rotates continuously, with a soft red glow. The same bare eye is the subtle
  watermark, the multi-size app icon and the installer artwork.
- **Matching blood-red installer:** dark Inno Setup wizard with the bare eye, Poppins wordmark,
  red glows, dot-grid background and no orange accents.

## Files quclip uses

| Path | What |
|---|---|
| `%LOCALAPPDATA%\Programs\quclip\` | Installed app (`quclip.exe`, `ffmpeg.exe`, NAudio DLLs) |
| `Desktop\quclip.clips\clips\*.mp4` | Normal clips saved with **Record → Save clip** |
| `Desktop\quclip.clips\reverse\*.mp4` | Retroactive clips saved with **2 min** / **5 min** |
| `%APPDATA%\quclip\settings.txt` | Saved `height=` and `fps=` |
| `%TEMP%\quclip\rec_*` | Temporary MP4 while recording, cleaned on save/discard/startup |
| `%TEMP%\quclip\buf_*` | Rolling background buffer segments (2 s MPEG-TS chunks, last ~5.5 min), removed on exit/startup |
| `%TEMP%\quclip\snap_*` | Short-lived snapshot while a reverse clip is being exported |

Clips saved by older versions directly in `Desktop\quclip.clips\` stay where they are; new clips go
into the `clips` or `reverse` subfolder. Both folders are created the first time a clip is saved in
them.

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

# Optional: regenerate the bare-eye logo / app icon / installer artwork / README images
powershell -ExecutionPolicy Bypass -File tools\make-assets.ps1
powershell -ExecutionPolicy Bypass -File tools\make-installer-assets.ps1
powershell -ExecutionPolicy Bypass -File tools\make-brand-assets.ps1

# Dev helper: render the UI states (idle, settings, recording, clipname) to PNG without recording
dist\quclip\quclip.exe --render C:\temp\quclip-preview
powershell -ExecutionPolicy Bypass -File tools\make-screenshot.ps1 -RenderDir C:\temp\quclip-preview
```

Pushing a `v*` tag runs the GitHub Actions workflow, which builds the app and the installer and
attaches `quclip-setup.exe` to the release.

## Project layout

```
Quclip.csproj              WPF app, net48, AnyCPU
App.xaml / App.xaml.cs     startup, error dialog, --render dev helper
MainWindow.xaml / .cs      red-only 3D UI with Poppins typography, continuously spinning
                           bare-eye logo, recording flow, settings panel, rolling buffer
                           state, reverse clip naming popup
assets/
  eye_original.png         original blood-eye artwork (1536×1024)
  eye_logo.png             transparent 512×512 bare eyeball logo (no square tile)
  fonts/                   bundled Poppins: Medium, SemiBold, ExtraBold, Black + OFL.txt
quclip.ico                 transparent bare-eye app icon (multi-size 16–256)
Recording/
  Ffmpeg.cs                ffmpeg lookup + process helpers
  ScreenRecorder.cs        ddagrab / gdigrab capture: direct MP4 for normal recording, or
                           2-second MPEG-TS segment mode for the rolling buffer
  AudioRecorder.cs         WASAPI loopback + microphone mixed live to 48 kHz PCM over a pipe
  RollingBuffer.cs         always-on segmented capture, ~5.5 min retention, pinned snapshots
  ClipSnapshot.cs          frozen list of TS segments for one 2/5 min clip request
  ClipExporter.cs          streams TS segments into ffmpeg stdin -> MP4 (stream copy, no re-encode)
  RecordingOptions.cs      720p/1080p, 30/60 fps persisted in %APPDATA%\quclip
  ClipSaver.cs             title slug, clips/reverse folders, instant move of the finished MP4
installer/
  quclip.iss               Inno Setup script (per-user install, shortcuts, uninstaller, dark wizard)
  wizard-side.png          dark blood setup panel with big bare eye + Poppins wordmark
  wizard-small.png         bare blood-eye setup icon (no tile)
  wizard-back.png          dark blood setup page background with red glow + dot grid
tools/
  asset-glow.ps1           shared smooth, dithered radial glow helper for GDI+ artwork
  build.ps1                build + assemble dist\quclip
  build-installer.ps1      compile installer\quclip.iss -> dist\quclip-setup.exe
  make-assets.ps1          rebuild transparent bare-eye logo + multi-size .ico
  make-installer-assets.ps1 rebuild dark wizard artwork and background (bare eye + Poppins)
  make-brand-assets.ps1    rebuild README banner and GitHub social preview (bare eye + Poppins)
  make-screenshot.ps1      compose docs\screenshot.png from a --render preview folder
docs/
  screenshot.png           README app screenshot (dark blood-red UI states)
  banner.png               README blood-red hero banner
  social-preview.png       GitHub social preview card
  installer.png            installer wizard preview
```

## How the MP4s are made

**Normal clips (Record → Save)**

- **One live pass:** while you record, a single ffmpeg process captures the screen and writes
  the actual MP4 being saved — there is no second encoding or remux step.
- **Video:** ffmpeg captures `ddagrab=output_idx=0:framerate=<fps>` (fallback `gdigrab`),
  scales with `scale=-2:'min(ih,<height>)':flags=bicubic`, encodes H.264 `libx264` ultrafast CRF 20,
  keyframe every 2 seconds.
- **Audio:** NAudio captures system loopback and the default microphone, mixes them in real time
  to 48 kHz stereo float PCM and streams the samples to ffmpeg through a named pipe, aligned with
  video frame 0. ffmpeg encodes AAC 160 kbps (silence is fed when a source has no data, e.g. muted output).
- **Save:** quclip closes the audio pipe, asks ffmpeg to stop (`q`), and waits a few hundred
  milliseconds for the MP4 index to be written. Freshly finalized, the file is simply moved into
  `Desktop\quclip.clips\clips` with its title-derived name; the title lives in the filename only.
- **Container:** plain MP4 (index at the end) with full duration metadata, seekable and compatible
  with Explorer, browsers and players. If capture is interrupted (for example a display or driver
  error), the MP4 cannot be finalized: quclip tells you so instead of saving a broken file.

**Reverse clips (2 min / 5 min)**

- **Always-on segmented capture:** a second ffmpeg process captures the screen with the same
  scaling/encoding settings (and its own audio capture) into the same directory as 2-second
  MPEG-TS segments named `seg_00000.ts`, `seg_00001.ts`, …, recording start/end times in
  `segments.csv`. Segments older than ~5.5 minutes are deleted, so the temp folder stays bounded.
- **Snapshot:** clicking 2 min / 5 min selects the newest segments covering the requested time
  (or everything buffered so far) and pins them so cleanup cannot delete them. The segment
  currently being written is copied up to the last complete video frame, so the clip ends at the
  click and never contains a truncated frame. The capture keeps running uninterrupted.
- **Export:** the selected TS files are piped into a fresh ffmpeg process via stdin
  (`-f mpegts -i pipe:0 -c copy -f mp4`), which muxes them into a plain MP4 without re-encoding,
  normalizing timestamps. The finished MP4 is moved into `Desktop\quclip.clips\reverse`; the
  snapshot's pinned segments are released and its temp folder removed.
- **Cleanup:** the buffer temp folder is removed when quclip exits; leftover `quclip\*` temp
  folders from a previous crash are cleaned on the next start.

## Credits & license

- Code and artwork: [remshinigami](https://github.com/remshinigami) — [MIT License](LICENSE).
- Bundles [ffmpeg](https://ffmpeg.org/) (unmodified GPL build; ffmpeg is a trademark of Fabrice Bellard),
  [NAudio](https://github.com/naudio/NAudio) (MIT) and the [Poppins](https://fonts.google.com/specimen/Poppins)
  typeface by the Indian Type Foundry (SIL Open Font License 1.1, see `assets/fonts/OFL.txt`).
