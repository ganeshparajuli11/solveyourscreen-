import SwiftUI
import AppKit

/// The small floating pill shown while recording: timer, pause, stop, script.
/// It belongs to this app, so it's never in the video. Drag it anywhere.
@MainActor
final class RecordingPill {
    static let shared = RecordingPill()
    private var panel: NSPanel?
    private var hiddenControlWindow = false

    func show(recorder: Recorder) {
        let size = NSSize(width: 400, height: 48)
        let panel = self.panel ?? makeOverlayPanel(size: size, clickThrough: false)
        panel.level = .floating
        panel.isMovableByWindowBackground = true
        panel.contentView = NSHostingView(rootView: RecordingPillView().environmentObject(recorder))
        if self.panel == nil, let v = (NSScreen.main ?? NSScreen.screens.first)?.visibleFrame {
            // Top-right, out of the way of the script under the camera.
            panel.setFrame(NSRect(x: v.maxX - size.width - 20, y: v.maxY - size.height - 12,
                                  width: size.width, height: size.height), display: true)
        }
        panel.orderFrontRegardless()
        self.panel = panel

        if ControlWindow.window?.isVisible == true {
            ControlWindow.hide()
            hiddenControlWindow = true
        }
    }

    func hide() {
        panel?.orderOut(nil)
        if hiddenControlWindow {
            hiddenControlWindow = false
            ControlWindow.show()
        }
    }
}

struct RecordingPillView: View {
    @EnvironmentObject var recorder: Recorder
    @ObservedObject private var settings = AppSettings.shared

    var body: some View {
        HStack(spacing: 10) {
            Circle()
                .fill(recorder.isPaused ? Color.orange : Color.red)
                .frame(width: 9, height: 9)
                .modifier(Pulse())
                .id(recorder.isPaused) // restart the pulse when the state changes

            TimelineView(.periodic(from: .now, by: 0.5)) { context in
                Text(ControlBarView.format(recorder.elapsed(at: context.date)))
                    .font(.system(.body, design: .rounded).monospacedDigit().weight(.semibold))
            }
            .frame(width: 52, alignment: .leading)

            if recorder.isPaused {
                Text("Paused")
                    .font(.callout.weight(.bold))
                    .foregroundStyle(Color.orange)
                    .fixedSize()
            }

            if settings.eyeTrackingEnabled {
                GazeIndicator(size: 9)
            }

            Spacer(minLength: 0)

            PillButton(symbol: "text.alignleft", help: "Show the script") {
                PanelController.shared.showScript()
            }
            Button {
                Task { recorder.isPaused ? await recorder.resume() : await recorder.pause() }
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: recorder.isPaused ? "play.fill" : "pause.fill").font(.system(size: 10))
                    Text(recorder.isPaused ? "Resume" : "Pause").font(.callout.weight(.semibold))
                }
                .fixedSize()
                .foregroundStyle(recorder.isPaused ? Color.white : Color.primary)
                .padding(.horizontal, 12)
                .frame(height: 30)
                .background(Capsule().fill(recorder.isPaused ? Color.green : Color.primary.opacity(0.1)))
                .contentShape(Capsule())
            }
            .buttonStyle(.plain)
            .disabled(recorder.isBusy)
            .help(recorder.isPaused ? "Resume recording (⌥⌘P from any app)" : "Pause recording (⌥⌘P from any app)")

            Button {
                Task { await recorder.stop() }
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: "stop.fill").font(.system(size: 10))
                    Text("Stop").font(.callout.weight(.semibold))
                }
                .fixedSize()
                .foregroundStyle(.white)
                .padding(.horizontal, 12)
                .frame(height: 30)
                .background(Capsule().fill(Color.red))
                .contentShape(Capsule())
            }
            .buttonStyle(.plain)
            .disabled(recorder.isBusy)
            .help("Stop and save (⇧⌘R from any app)")
        }
        .padding(.leading, 14)
        .padding(.trailing, 9)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(.regularMaterial, in: Capsule())
        .background(Capsule().fill(Color.orange.opacity(recorder.isPaused ? 0.22 : 0)))
        .overlay(Capsule().strokeBorder(recorder.isPaused ? Color.orange.opacity(0.8) : Color.primary.opacity(0.1), lineWidth: recorder.isPaused ? 2 : 1))
        .animation(.easeInOut(duration: 0.2), value: recorder.isPaused)
    }
}

private struct PillButton: View {
    let symbol: String
    let help: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.system(size: 12, weight: .semibold))
                .frame(width: 30, height: 30)
                .background(Circle().fill(Color.primary.opacity(0.08)))
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .help(help)
    }
}
