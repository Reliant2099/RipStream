import AppKit
import SwiftUI

@MainActor
extension Workspace {
    func confirmStop() -> Bool {
        guard busy, !stopping else { return true }
        let alert = NSAlert()
        alert.messageText = "Stop this job and close RipStream?"
        alert.informativeText = "Completed files will stay in your folder. You’ll need to restart the current recording."
        alert.addButton(withTitle: "Keep working")
        alert.addButton(withTitle: "Stop and close")
        return alert.runModal() == .alertSecondButtonReturn
    }
}

// SwiftUI owns the window. Intercept just the close decision while a job
// is running and preserve SwiftUI's delegate for all other notifications.
@MainActor
struct WindowClose: NSViewRepresentable {
    let workspace: Workspace
    let active: Bool

    final class Observer: NSView, NSWindowDelegate {
        weak var workspace: Workspace?
        weak var previous: NSWindowDelegate?
        var active = false

        func synchronize() {
            guard let window else { return }
            if active && window.delegate !== self {
                previous = window.delegate
                window.delegate = self
            } else if !active && window.delegate === self {
                window.delegate = previous
                previous = nil
            }
        }

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            synchronize()
        }

        func windowShouldClose(_ sender: NSWindow) -> Bool {
            guard workspace?.confirmStop() != false else { return false }
            return previous?.windowShouldClose?(sender) ?? true
        }

        override func responds(to selector: Selector!) -> Bool {
            super.responds(to: selector) || previous?.responds(to: selector) == true
        }

        override func forwardingTarget(for selector: Selector!) -> Any? {
            if previous?.responds(to: selector) == true { return previous }
            return super.forwardingTarget(for: selector)
        }
    }

    func makeNSView(context: Context) -> Observer { Observer(frame: .zero) }

    func updateNSView(_ view: Observer, context: Context) {
        view.workspace = workspace
        view.active = active
        view.synchronize()
    }

    static func dismantleNSView(_ view: Observer, coordinator: ()) {
        view.active = false
        view.synchronize()
    }
}
