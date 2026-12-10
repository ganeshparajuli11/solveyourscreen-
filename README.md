# Script Recorder (first version)

A Mac screen recorder with a teleprompter **Script** panel and a **Notes** panel.
You can see both while you record, but they never appear in the video.

## What it does

- Record the **full screen**, **one window**, or **part of the screen** (drag a box).
- Optional microphone and computer sound.
- **Script panel** (teleprompter): auto-scrolls, adjustable speed and text size,
  click the text or press Space to pause, drag to move it by hand.
- **Put script under camera**: moves the script to the top-centre of your
  MacBook screen, right below the webcam, so it looks like you're looking at
  the viewer while you read. The reading line is kept near the top for the same reason.
- **Notes panel**: free notes, saved automatically.
- Videos are saved to `Movies/Script Recorder/`.
- Start/stop with the big button, ⇧⌘R, or the menu bar icon.

## How it keeps the script out of the video

The app records with Apple's ScreenCaptureKit and tells it to leave out every
window that belongs to Script Recorder itself (script, notes, control window,
the red area outline). In "One window" mode it records only that window's own
pixels, so anything floating on top of it isn't included either.

Note: this only applies to recordings made **by this app**. If you share your
screen in Zoom/Meet/Teams at the same time, those apps may still show the panels.

## Requirements

- macOS 15 (Sequoia) or newer.
- Xcode 16 or newer **or** the Xcode Command Line Tools
  (install with `xcode-select --install` in Terminal).

## Build and run

Open Terminal in this folder and run:

```bash
./build-app.sh
open "build/Script Recorder.app"
```

You can also drag `build/Script Recorder.app` into your Applications folder.

### First launch: permissions

1. macOS asks for **Screen & System Audio Recording** permission. Allow it in
   System Settings → Privacy & Security → Screen & System Audio Recording,
   then quit and reopen the app. (The app has an "Open Privacy Settings" button.)
2. The first time you record with the microphone on, macOS asks for
   **Microphone** permission. Allow it.

If you rebuild the app later, macOS may ask for the screen permission again,
because the app is signed locally rather than with an Apple developer account.

## Assumptions in this first version

- Video is saved as H.264 `.mov` at your screen's full resolution, up to 60 fps.
- The webcam is assumed to be at the top-centre of the built-in display
  (true for all MacBooks). With an external monitor only, it uses the main screen.
- No webcam overlay, editing, or countdown yet.
