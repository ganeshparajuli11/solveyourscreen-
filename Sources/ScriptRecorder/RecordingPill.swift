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
        let size = NSSize(width: 300, height: 48)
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
            .frame(width: 58, alignment: .leading)

            if settings.eyeTrackingEnabled {
                GazeIndicator(size: 9)
            }

            Spacer(minLength: 0)

            PillButton(symbol: "text.alignleft", help: "Show the script") {
                PanelController.shared.showScript()
            }
            PillButton(symbol: recorder.isPaused ? "play.fill" : "pause.fill",
                       help: recorder.isPaused ? "Resume recording" : "Pause recording") {
                Task { recorder.isPaused ? await recorder.resume() : await recorder.pause() }
            }
            .disabled(recorder.isBusy)

            Button {
                Task { await recorder.stop() }
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: "stop.fill").font(.system(size: 10))
                    Text("Stop").font(.callout.weight(.semibold))
                }
                .foregroundStyle(.white)
                .padding(.horizontal, 12)
                .frame(height: 30)
                .background(Capsule().fill(Color.red))
                .contentShape(Capsule())
            }
            .buttonStyle(.plain)
            .disabled(recorder.isBusy)
            .help("Stop and save (⇧⌘R)")
        }
        .padding(.leading, 14)
        .padding(.trailing, 9)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(.regularMaterial, in: Capsule())
        .overlay(Capsule().strokeBorder(.primary.opacity(0.1)))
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
