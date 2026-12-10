import SwiftUI
import AppKit
import UniformTypeIdentifiers

/// "Script & Notes": a normal window for writing, pasting or importing your
/// script and notes before you record. Saves automatically, never recorded.
struct EditorView: View {
    enum Tab: String, CaseIterable, Identifiable {
        case script = "Script", notes = "Notes"
        var id: String { rawValue }
    }

    @ObservedObject var store: TextStore
    @State var tab: Tab

    private var text: Binding<String> {
        tab == .script ? $store.script : $store.notes
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Picker("", selection: $tab) {
                    ForEach(Tab.allCases) { Text($0.rawValue).tag($0) }
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .frame(width: 200)

                Spacer()

                Button { openFile() } label: { Label("Open .txt…", systemImage: "doc") }
                Button { paste() } label: { Label("Paste", systemImage: "doc.on.clipboard") }
                Button { clear() } label: { Label("Clear", systemImage: "trash") }
            }
            .controlSize(.regular)
            .padding(.horizontal, 18)
            .padding(.vertical, 12)

            TextEditor(text: text)
                .font(.system(size: tab == .script ? 18 : 15))
                .lineSpacing(tab == .script ? 5 : 3)
                .scrollContentBackground(.hidden)
                .padding(14)
                .background(Color(nsColor: .textBackgroundColor), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.primary.opacity(0.08)))
                .padding(.horizontal, 18)

            HStack(spacing: 10) {
                Text(stats)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                Spacer()
                Text("Saved automatically · never in the video")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                if tab == .script {
                    Button("Preview Script") { PanelController.shared.placeScriptUnderCamera() }
                        .keyboardShortcut(.return, modifiers: .command)
                        .buttonStyle(.borderedProminent)
                } else {
                    Button("Show Notes Panel") { PanelController.shared.showNotes() }
                        .keyboardShortcut(.return, modifiers: .command)
                        .buttonStyle(.borderedProminent)
                }
            }
            .padding(.horizontal, 18)
            .padding(.vertical, 14)
        }
        .frame(minWidth: 520, minHeight: 380)
    }

    private var words: Int {
        text.wrappedValue.split(whereSeparator: { $0.isWhitespace }).count
    }

    private var stats: String {
        let n = words
        if tab == .notes { return "\(n.formatted()) words" }
        if n == 0 { return "Write or paste what you want to say." }
        // About 140 words a minute is a calm presenting pace.
        let seconds = Int((Double(n) / 140 * 60).rounded())
        return "\(n.formatted()) words · about \(seconds / 60):\(String(format: "%02d", seconds % 60)) to say at a calm pace"
    }

    private func openFile() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.plainText, .text]
        panel.allowsMultipleSelection = false
        panel.message = tab == .script ? "Choose a text file with your script" : "Choose a text file with your notes"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            let content = try String(contentsOf: url, encoding: .utf8)
            text.wrappedValue = content.trimmingCharacters(in: .whitespacesAndNewlines)
        } catch {
            let alert = NSAlert()
            alert.messageText = "Couldn't open the file"
            alert.informativeText = error.localizedDescription
            alert.runModal()
        }
    }

    private func paste() {
        guard let pasted = NSPasteboard.general.string(forType: .string) else { return }
        // Paste at the cursor if a text view is focused; otherwise append.
        if let view = NSApp.keyWindow?.firstResponder as? NSTextView {
            view.insertText(pasted, replacementRange: view.selectedRange())
        } else {
            text.wrappedValue += (text.wrappedValue.isEmpty ? "" : "\n\n") + pasted
        }
    }

    private func clear() {
        guard !text.wrappedValue.isEmpty else { return }
        let alert = NSAlert()
        alert.messageText = "Clear all of the \(tab.rawValue.lowercased())?"
        alert.addButton(withTitle: "Clear")
        alert.addButton(withTitle: "Cancel")
        if alert.runModal() == .alertFirstButtonReturn { text.wrappedValue = "" }
    }
}

/// Opens the Script & Notes window.
@MainActor
enum EditorWindow {
    private static var window: NSWindow?

    static func show(notes: Bool = false) {
        if window == nil {
            let w = NSWindow(
                contentRect: NSRect(x: 0, y: 0, width: 760, height: 600),
                styleMask: [.titled, .closable, .resizable, .miniaturizable],
                backing: .buffered,
                defer: false
            )
            w.title = "Script & Notes"
            w.isReleasedWhenClosed = false
            w.sharingType = AppSettings.hiddenFromCapture
            w.setFrameAutosaveName("ScriptNotesEditor")
            if !w.setFrameUsingName("ScriptNotesEditor") { w.center() }
            window = w
        }
        window?.contentView = NSHostingView(rootView: EditorView(store: TextStore.shared, tab: notes ? .notes : .script))
        window?.level = .floating
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }
}
