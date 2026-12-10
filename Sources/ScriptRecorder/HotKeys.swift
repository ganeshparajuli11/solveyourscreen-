import AppKit
import Carbon.HIToolbox

/// System-wide shortcuts that work while you're in any app (Terminal, a browser…):
/// ⇧⌘R starts or stops recording, ⌥⌘P pauses or resumes.
/// Uses Carbon hot keys, which need no extra permission.
@MainActor
final class HotKeys {
    static let shared = HotKeys()

    private var refs: [EventHotKeyRef?] = []
    private var handler: EventHandlerRef?
    private var actions: [UInt32: () -> Void] = [:]

    func install(recorder: Recorder) {
        guard handler == nil else { return }
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                              nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            let key = id.id
            DispatchQueue.main.async { MainActor.assumeIsolated { HotKeys.shared.actions[key]?() } }
            return noErr
        }, 1, &spec, nil, &handler)

        register(1, keyCode: UInt32(kVK_ANSI_R), modifiers: UInt32(cmdKey | shiftKey)) { [weak recorder] in
            guard let recorder else { return }
            Task { await recorder.toggle() }
        }
        register(2, keyCode: UInt32(kVK_ANSI_P), modifiers: UInt32(cmdKey | optionKey)) { [weak recorder] in
            guard let recorder, recorder.isRecording else { return }
            Task { recorder.isPaused ? await recorder.resume() : await recorder.pause() }
        }
    }

    private func register(_ id: UInt32, keyCode: UInt32, modifiers: UInt32, action: @escaping () -> Void) {
        actions[id] = action
        var ref: EventHotKeyRef?
        let hotKeyID = EventHotKeyID(signature: OSType(0x53524543 /* 'SREC' */), id: id)
        RegisterEventHotKey(keyCode, modifiers, hotKeyID, GetApplicationEventTarget(), 0, &ref)
        refs.append(ref)
    }
}
