import SwiftUI

struct NotesView: View {
    @ObservedObject var store: TextStore

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("Saved automatically. Never recorded.")
                .font(.caption)
                .foregroundStyle(.secondary)
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
            Divider()
            TextEditor(text: $store.notes)
                .font(.system(size: 15))
                .padding(6)
        }
        .frame(minWidth: 220, minHeight: 200)
    }
}
