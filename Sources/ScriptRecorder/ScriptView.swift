import SwiftUI
import GazeCore

/// Teleprompter. Click the text (or press Space) to start/pause scrolling.
/// Drag the text up or down to move it by hand.
/// With eye tracking on, it pauses smoothly while you look away.
struct ScriptView: View {
    @ObservedObject var store: TextStore
    @ObservedObject private var settings = AppSettings.shared
    @ObservedObject private var gaze = GazeTracker.shared
    @ObservedObject private var camera = CameraController.shared
    @State private var editing = false
    @State private var dragStart: CGFloat?
    /// 0…1 multiplier on the scroll speed; eases in and out instead of jerking.
    @State private var pace: Double = 1

    private let fps: Double = 60
    private let tick = Timer.publish(every: 1.0 / 60.0, on: .main, in: .common).autoconnect()

    /// Where the reading line sits, as a fraction of the panel height.
    /// Kept near the top so your eyes stay close to the camera.
    private let readingLine: CGFloat = 0.18

    private var pacingActive: Bool {
        settings.eyeTrackingEnabled && settings.eyePacingEnabled && camera.isRunning
    }

    private var pausedByGaze: Bool {
        pacingActive && store.isScrolling && !gaze.output.lookingAtScriptArea
    }

    var body: some View {
        VStack(spacing: 0) {
            toolbar
            if editing {
                TextEditor(text: $store.script)
                    .font(.system(size: 15))
                    .scrollContentBackground(.hidden)
                    .padding(8)
                    .background(Color(white: 0.08))
            } else {
                prompter
            }
        }
        .frame(minWidth: 460, minHeight: 180)
        .background(Color.black)
        .ignoresSafeArea() // the toolbar sits in the title bar row, next to the close button
        .environment(\.colorScheme, .dark)
        .onReceive(tick) { _ in advance() }
    }

    private func advance() {
        guard store.isScrolling, !editing else {
            pace = 1
            return
        }
        let target: Double = pacingActive ? (gaze.output.lookingAtScriptArea ? 1 : 0) : 1
        // About a quarter-second ease at 60 fps.
        pace += (target - pace) * 0.12
        store.scrollOffset += store.speed / fps * pace
    }

    private var toolbar: some View {
        HStack(spacing: 10) {
            Button {
                store.isScrolling.toggle()
            } label: {
                Image(systemName: store.isScrolling ? "pause.fill" : "play.fill")
                    .frame(width: 18)
            }
            .keyboardShortcut(editing ? nil : KeyboardShortcut(.space, modifiers: []))
            .help("Start / pause scrolling (Space)")
            .disabled(editing)

            Button {
                store.isScrolling = false
                store.scrollOffset = 0
            } label: {
                Image(systemName: "backward.end.fill")
            }
            .help("Back to the start")

            HStack(spacing: 4) {
                Image(systemName: "tortoise.fill").font(.caption2)
                Slider(value: $store.speed, in: 5...200).frame(width: 80)
                Image(systemName: "hare.fill").font(.caption2)
            }
            .foregroundStyle(.secondary)
            .help("Scroll speed")

            HStack(spacing: 4) {
                Image(systemName: "textformat.size.smaller").font(.caption2)
                Slider(value: $store.fontSize, in: 14...72).frame(width: 64)
                Image(systemName: "textformat.size.larger").font(.caption2)
            }
            .foregroundStyle(.secondary)
            .help("Text size")

            Spacer(minLength: 4)

            Button {
                if settings.eyeTrackingEnabled && settings.eyePacingEnabled {
                    settings.eyePacingEnabled = false
                } else {
                    settings.eyeTrackingEnabled = true
                    settings.eyePacingEnabled = true
                }
            } label: {
                Image(systemName: pacingOn ? "eye.fill" : "eye")
                    .foregroundStyle(pacingOn ? Color.accentColor : Color.secondary)
            }
            .help(pacingOn ? "Eye-tracking pace is on: pauses while you look away" : "Turn on eye-tracking pace")

            if settings.eyeTrackingEnabled {
                GazeIndicator(size: 10)
            }

            Button {
                PanelController.shared.placeScriptUnderCamera()
            } label: {
                Image(systemName: "web.camera")
            }
            .help("Move this panel right under the camera")

            Toggle("Edit", isOn: $editing)
                .toggleStyle(.button)
                .help("Edit the script text")
        }
        .buttonStyle(.borderless)
        .controlSize(.small)
        .padding(.leading, 30) // room for the panel's close button
        .padding(.trailing, 10)
        .frame(height: 30)
        .background(Color(white: 0.1))
    }

    private var pacingOn: Bool { settings.eyeTrackingEnabled && settings.eyePacingEnabled }

    private var prompter: some View {
        GeometryReader { geo in
            let lineY = geo.size.height * readingLine
            ZStack(alignment: .topLeading) {
                Color.black

                Text(store.script.isEmpty ? "Your script is empty. Click Edit to write it." : store.script)
                    .font(.system(size: store.fontSize, weight: .semibold))
                    .foregroundColor(.white)
                    .lineSpacing(store.fontSize * 0.3)
                    .multilineTextAlignment(.center)
                    .frame(width: max(geo.size.width - 48, 50), alignment: .center)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.horizontal, 24)
                    .offset(y: lineY - store.scrollOffset)

                // Reading line: read the words inside this band.
                Rectangle()
                    .fill(Color.white.opacity(0.07))
                    .frame(width: geo.size.width, height: store.fontSize * 1.4)
                    .overlay(alignment: .leading) {
                        Image(systemName: "arrowtriangle.right.fill")
                            .font(.system(size: 9))
                            .foregroundStyle(.red.opacity(0.8))
                            .padding(.leading, 6)
                    }
                    .offset(y: lineY - store.fontSize * 0.15)
                    .allowsHitTesting(false)

                // Fade the bottom so the eye stays on the reading line.
                LinearGradient(colors: [.clear, .black], startPoint: .top, endPoint: .bottom)
                    .frame(height: geo.size.height * 0.35)
                    .offset(y: geo.size.height * 0.65)
                    .allowsHitTesting(false)

                if pausedByGaze {
                    Label("Paused while you look away", systemImage: "eye.slash")
                        .font(.caption.weight(.medium))
                        .padding(.horizontal, 10)
                        .padding(.vertical, 5)
                        .background(.ultraThinMaterial, in: Capsule())
                        .frame(width: geo.size.width, alignment: .center)
                        .offset(y: geo.size.height - 36)
                        .transition(.opacity)
                }
            }
            .clipped()
            .contentShape(Rectangle())
            .onTapGesture { store.isScrolling.toggle() }
            .gesture(
                DragGesture(minimumDistance: 4)
                    .onChanged { value in
                        if dragStart == nil { dragStart = store.scrollOffset }
                        store.scrollOffset = max(0, (dragStart ?? 0) - value.translation.height)
                    }
                    .onEnded { _ in dragStart = nil }
            )
            .animation(.easeInOut(duration: 0.25), value: pausedByGaze)
        }
    }
}
