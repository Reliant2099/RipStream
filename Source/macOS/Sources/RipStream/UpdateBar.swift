import RipStreamCore
import SwiftUI

struct UpdateBar: View {
    @State private var checking = false
    @State private var status: MacUpdates.Status?

    var body: some View {
        HStack {
            if checking {
                Text("Checking for updates…")
            } else if let status {
                switch status {
                case .available(let version, let page):
                    Text("RipStream \(version) available")
                    Link("Update", destination: page)
                        .buttonStyle(.borderedProminent)
                        .help("Open the Mac release in your browser")
                case .current:
                    Text("RipStream is up to date.")
                case .unpublished:
                    Text("No Mac release listed.")
                case .failed:
                    Text("Couldn’t check for updates.")
                    Link("View releases", destination: MacUpdates.releases)
                }
            }
            Spacer()
            Button("Check for updates") {
                Task { await check(manual: true) }
            }
            .disabled(checking)
        }
        .task { await check(manual: false) }
    }

    @MainActor
    private func check(manual: Bool) async {
        guard !checking else { return }
        let defaults = UserDefaults.standard
        let lastAttempt = defaults.object(forKey: "macUpdateAttempt") as? Date
        let now = Date()
        // A bare SwiftPM executable has no app bundle metadata.
        let installed = Int(Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "") ?? 2
        guard MacUpdates.shouldCheck(lastAttempt: lastAttempt, now: now, manual: manual) else {
            status = MacUpdates.status(for: defaults.data(forKey: "macUpdateFeed"), installed: installed)
            return
        }

        checking = true
        defer { checking = false }
        defaults.set(now, forKey: "macUpdateAttempt")
        defaults.removeObject(forKey: "macUpdateFeed")
        let data = try? await MacUpdates.fetch()
        let result = MacUpdates.status(for: data, installed: installed)
        if result != .failed { defaults.set(data, forKey: "macUpdateFeed") }
        status = result
    }
}
