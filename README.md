# Script Recorder (solveyourscreen)

**Website:** https://ganeshparajuli11.github.io/solveyourscreen-/

**Download:** [ScriptRecorder.dmg](https://github.com/ganeshparajuli11/solveyourscreen-/releases/latest/download/ScriptRecorder.dmg) (latest version, from the [Releases page](https://github.com/ganeshparajuli11/solveyourscreen-/releases/latest)). Requires macOS 15 or newer. Free and open source (MIT).

**Windows:** [ScriptRecorder-Windows-Setup.exe](https://github.com/ganeshparajuli11/solveyourscreen-/releases/download/win-1.0/ScriptRecorder-Windows-Setup.exe) (installer) or [portable zip](https://github.com/ganeshparajuli11/solveyourscreen-/releases/download/win-1.0/ScriptRecorder-Windows-Portable.zip). Windows 10 (version 2004 or newer) or Windows 11, 64-bit. See [Windows](#windows) below.

A clean Mac screen recorder for demos and walkthroughs. While you record, you can read from a
teleprompter **Script** and keep **Notes**. Neither ever appears in the video. A camera bubble
and eye tracking help you keep eye contact with your viewers.

## Features

- **Record your entire screen, one window, or an area** you drag out. Pick it from three big
  tiles; windows are shown as a list with app icons. Clear labeled switches for Camera,
  Microphone, Computer audio, Eye tracking, Script and Countdown.
- **Pause and resume**: while recording, a small pill (never recorded) shows the timer with
  Pause, Stop and Script buttons. Paused parts are left out and everything is saved as one video.
- **Quits cleanly**: ⌘Q, Dock → Quit and the menu bar icon always work. If you quit while
  recording, the video is saved first. The × button only hides the window; click the Dock icon
  to bring it back.
- **Welcome guide** on first launch (permissions → script → record), also in Help.
- **Camera bubble** (like Loom): your front camera in a circle or rounded rectangle, small,
  medium or large. Drag it anywhere. Right-click it to change shape or size. It **is** in the
  video. When recording starts, it moves inside the recorded area if it was outside.
- **Script (teleprompter)**: a minimal dark panel that sits right under your camera, so your
  eyes stay near the lens. Auto-scrolls; you can change the speed and text size. Press Space or
  click the text to pause, and drag to scroll by hand. **Never recorded.**
- **Eye tracking** (uses Apple's Vision framework, all on your Mac):
  - *Gaze-aware pacing*: the script scrolls while you look at the camera or script, and
    pauses smoothly when you look away (for example down at your demo), then picks up again
    when you look back.
  - *Eye-contact indicator*: green = looking at the camera, amber = reading the script,
    hollow = looking away, grey = no face. It's shown in the control bar and script panel and
    is never recorded.
  - Optional 5-second calibration (Settings → Eye Tracking). It works without calibration,
    but less precisely.
  - Works with the camera bubble hidden, too.
  - This gives you feedback and pacing. It does **not** alter or "correct" your eyes in the video.
- **Notes panel**: free-form notes, saved automatically. **Never recorded.**
- **3-2-1 countdown** before capture (never recorded). Microphone and computer sound are optional.
- **After saving**, a small toast offers *Show in Finder*, *Copy* (the file, ready to paste) and *Open*.
- Shortcuts: **⇧⌘R** starts or stops (or cancels the countdown), **⌘,** opens Settings, and a
  menu bar icon is always there.
- Videos are `.mov`, hardware-encoded H.264 (or HEVC for half the size), 60 or 30 fps, 1080p or
  full resolution, saved to `Movies/Script Recorder/` (change all of this in Settings).

## Install (from the DMG)

1. Open `ScriptRecorder.dmg` and drag **Script Recorder** onto **Applications**
   (replace the old copy if asked).
2. The first time only, right-click the app in Applications, choose **Open**, then **Open**.
   (The app isn't notarized by Apple yet. If macOS still blocks it, go to System Settings →
   Privacy & Security and click **Open Anyway**.)

## Permissions

| Permission | Why | When it's asked |
|---|---|---|
| Screen & System Audio Recording | to record the screen | at first launch; reopen the app after allowing it |
| Camera | camera bubble and eye tracking | when you turn either on |
| Microphone | your voice | the first time you record with the mic on |

If something is denied, the control bar shows a short message with **Open Settings** and
**Reopen** buttons. macOS only applies a new Screen Recording permission after the app restarts,
which is what **Reopen** does.

### "I allowed it, but it keeps asking"

Before 2.1 the app was signed differently on every build, so macOS saw each install as a new
app. The old entry still showed as "on" but no longer matched the app. Version 2.1 is signed
with a fixed certificate, so the permission sticks across updates. Fix it once:

1. Open System Settings → Privacy & Security → Screen & System Audio Recording.
2. Select every **Script Recorder** entry and remove it with **−**.
3. Open Script Recorder, allow it when asked, and click **Reopen**.

Or, in Terminal (this resets only this app's entries):

```bash
tccutil reset ScreenCapture local.scriptrecorder.app
tccutil reset ScreenCapture io.github.ganeshparajuli11.scriptrecorder
```

## How the script and notes stay out of the video

Recording uses Apple's ScreenCaptureKit with a filter that leaves out every window of this
app, including the control bar, script, notes, countdown, toast and area outline. The camera
bubble is the one window added back in on purpose. In Window mode, only the chosen window
(plus the bubble) is captured, so nothing floating over it gets in.

This only applies to recordings made **by this app**. If you also share your screen in
Zoom, Meet or Teams, those apps may still show the panels.

## Build from source

You need macOS 15 or newer and Xcode 16+ or the Command Line Tools.

```bash
./build-app.sh      # builds build/Script Recorder.app
./make-dmg.sh       # builds the app, then build/ScriptRecorder.dmg
./run-tests.sh      # unit tests for the eye-tracking maths
```

Project layout:

- `Sources/ScriptRecorder/`: the app (SwiftUI and AppKit).
  - `Recorder.swift`: ScreenCaptureKit capture and filters.
  - `Camera.swift`: camera session, Vision face analysis and gaze state.
  - `CameraBubble.swift`, `ControlBar.swift`, `ScriptView.swift`, `SettingsView.swift`, `Overlays.swift`.
- `Sources/GazeCore/`: pure eye-tracking maths (pupil offset, smoothing, hysteresis,
  classification), unit-tested in `Tests/GazeCoreTests/`.
- `Tools/make-icon.swift`: draws the app icon (`Support/AppIcon.icns`).

## Signing

macOS remembers permissions by the app's code signature, so `build-app.sh` signs with a
certificate from your keychain (set `SIGN_IDENTITY` to choose one). If there's none, it falls
back to ad-hoc signing, and then macOS asks for permissions again after every rebuild.

A free self-signed certificate is enough for your own builds: open Keychain Access →
Certificate Assistant → Create a Certificate…, give it a name such as
`Script Recorder Self-Signed`, set Certificate Type to **Code Signing**, then build again.

### Notarized releases (recommended)

Release builds are self-signed, so Gatekeeper shows a warning the first time. For a
warning-free download:

1. Join the Apple Developer Program and create a **Developer ID Application** certificate.
2. Build with `SIGN_IDENTITY="Developer ID Application: …" ./make-dmg.sh`. This also turns on
   the hardened runtime.
3. Sign the DMG as well, then **notarize** it
   (`xcrun notarytool submit ScriptRecorder.dmg --keychain-profile … --wait`) and
   **staple** it (`xcrun stapler staple ScriptRecorder.dmg`).
4. Add a privacy note saying that camera frames are processed on the device and never stored or uploaded.

## Known limits

- No pause/resume while recording. ScreenCaptureKit's file output has no pause, and doing it
  properly means writing the file ourselves; that's planned for later.
- In Window mode with the camera on, the recording is cropped to where the window was when
  recording started. If you move the window during the recording, the crop doesn't follow it.
- Eye tracking estimates gaze from head angle and pupil position with a normal webcam. It's
  good at "looking at the top of the screen vs. looking away", not pixel-precise gaze.
  Glasses that reflect light, and dim rooms, reduce accuracy. Calibrating helps.

## Windows

Script Recorder for Windows (1.1) is in [`windows/`](windows). It has the same idea and most features:

- Record the **entire screen**, **one window** or an **area** (three big tiles, a window list with icons).
- **Script** (teleprompter under your webcam) and **Notes**, never in the video. Windows hides them
  from every screen capture itself (`SetWindowDisplayAffinity` with `WDA_EXCLUDEFROMCAPTURE`).
- **Round camera bubble** that *is* in the video. Drag it; right-click for size.
- Microphone and computer audio, **pause/resume**, 3-2-1 countdown, a small pill with timer/Pause/Stop,
  **Ctrl+Shift+R** from anywhere, a tray icon, and a welcome guide.
- Hardware-encoded H.264 `.mp4`, 60 or 30 fps, 1080p or full resolution, saved to `Videos\Script Recorder`.
- Closing the window (or Quit in the tray) always quits; a running recording is saved first.

Not on Windows yet: eye tracking (gaze-aware pacing).

**Install:** run `ScriptRecorder-Windows-Setup.exe` (installs for your user only, no admin needed) or unzip the
portable version and run `ScriptRecorder.exe`. The app isn't code-signed yet, so Windows SmartScreen may
say "Windows protected your PC": click **More info → Run anyway**.

**Build:** `dotnet build windows/ScriptRecorder.Windows/ScriptRecorder.Windows.csproj -c Release -p:Platform=x64`
(works on Windows, and also compiles on a Mac or Linux with the .NET SDK). The
[GitHub workflow](.github/workflows/windows.yml) builds it on Windows, records a test video, checks
that it launches and quits, and makes the installer (Inno Setup) and portable zip. It uses
[ScreenRecorderLib](https://github.com/sskodje/ScreenRecorderLib) (MIT) for capture and encoding and
[FlashCap](https://github.com/kekyo/FlashCap) (Apache-2.0) for the camera preview.

## Privacy

Camera frames are used only for the bubble preview and, if you turn it on, on-device eye
tracking. Nothing is uploaded, and nothing is collected or sent anywhere. Recordings are saved
only to the folder you choose.

## License

MIT. See [LICENSE](LICENSE).
