import SwiftUI

/// Teleprompter. Click the text (or press Space) to start/pause scrolling.
/// Drag the text up or down to move it by hand.
struct ScriptView: View {
    @ObservedObject var store: TextStore
    @State private var editing = false
    @State private var dragStart: CGFloat?

    private let fps: Double = 60
    private let tick = Timer.publish(every: 1.0 / 60.0, on: .main, in: .common).autoconnect()

    /// Where the reading line sits, as a fraction of the panel height.
    /// Kept near the top so your eyes stay close to the camera.
    private let readingLine: CGFloat = 0.18

    var body: some View {
        VStack(spacing: 0) {
            toolbar
            Divider()
            if editing {
                TextEditor(text: $store.script)
                    .font(.system(size: 15))
                    .padding(8)
            } else {
                prompter
            }
        }
        .frame(minWidth: 420, minHeight: 180)
        .onReceive(tick) { _ in
            if store.isScrolling && !editing {
                store.scrollOffset += store.speed / fps
            }
        }
    }

    private var toolbar: some View {
        HStack(spacing: 8) {
            Button {
                store.isScrolling.toggle()
            } label: {
                Image(systemName: store.isScrolling ? "pause.fill" : "play.fill")
                    .frame(width: 16)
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

            Image(systemName: "tortoise").foregroundStyle(.secondary)
            Slider(value: $store.speed, in: 5...200).frame(width: 80)
            Image(systemName: "hare").foregroundStyle(.secondary)

            Image(systemName: "textformat.size").foregroundStyle(.secondary)
            Slider(value: $store.fontSize, in: 14...72).frame(width: 70)

            Spacer(minLength: 4)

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
        .padding(8)
    }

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
                    .frame(width: max(geo.size.width - 40, 50), alignment: .center)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.horizontal, 20)
                    .offset(y: lineY - store.scrollOffset)

                // Reading line: read the words inside this band.
                Rectangle()
                    .fill(Color.yellow.opacity(0.15))
                    .frame(width: geo.size.width, height: store.fontSize * 1.4)
                    .offset(y: lineY - store.fontSize * 0.15)
                    .allowsHitTesting(false)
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
        }
    }
}
