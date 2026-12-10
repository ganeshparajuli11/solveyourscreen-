# Script Recorder 2.0

A clean Mac screen recorder for demos and walkthroughs. While you record, you can read from a
teleprompter **Script** and keep **Notes**. Neither ever appears in the video. A camera bubble
and eye tracking help you keep eye contact with your viewers.

## Features

- **Record a display, a window, or an area** you drag out, with a compact floating control bar.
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
- Videos are H.264 `.mov` at full resolution, up to 60 fps, saved to `Movies/Script Recorder/`
  (you can change the folder in Settings).

## Install (from the DMG)

1. Open `ScriptRecorder-2.0.dmg` and drag **Script Recorder** onto **Applications**.
2. The first time only, right-click the app in Applications, choose **Open**, then **Open**.
   (The app isn't notarized by Apple yet. See "Before publishing publicly" below.)

## Permissions

| Permission | Why | When it's asked |
|---|---|---|
| Screen & System Audio Recording | to record the screen | at first launch; reopen the app after allowing it |
| Camera | camera bubble and eye tracking | when you turn either on |
| Microphone | your voice | the first time you record with the mic on |

If something is denied, the control bar shows a short message with an **Open Settings** button.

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

## Before publishing publicly

The DMG made by `make-dmg.sh` is **ad-hoc signed**. That's fine on your own Mac, but on other
people's Macs Gatekeeper will warn that the app is from an unidentified developer, and macOS
may forget permissions after each update. To publish:

1. Join the Apple Developer Program and create a **Developer ID Application** certificate.
2. Change `CFBundleIdentifier` in `Support/Info.plist` to your own reverse-DNS ID
   (for example `com.yourname.scriptrecorder`).
3. Sign with the hardened runtime:
   `codesign --force --deep --options runtime --sign "Developer ID Application: …" "build/Script Recorder.app"`
4. Build the DMG, sign it as well, then **notarize** it
   (`xcrun notarytool submit ScriptRecorder.dmg --keychain-profile … --wait`) and
   **staple** it (`xcrun stapler staple ScriptRecorder.dmg`).
5. Add a privacy note saying that camera frames are processed on the device and never stored or uploaded.

## Known limits

- No pause/resume while recording. ScreenCaptureKit's file output has no pause, and doing it
  properly means writing the file ourselves; that's planned for later.
- In Window mode with the camera on, the recording is cropped to where the window was when
  recording started. If you move the window during the recording, the crop doesn't follow it.
- Eye tracking estimates gaze from head angle and pupil position with a normal webcam. It's
  good at "looking at the top of the screen vs. looking away", not pixel-precise gaze.
  Glasses that reflect light, and dim rooms, reduce accuracy. Calibrating helps.
