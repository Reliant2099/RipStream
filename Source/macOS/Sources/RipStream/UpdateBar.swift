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
                    Link("View downloads", destination: MacUpdates.releases)
                }
            }
            Spacer()
            Button(status == .failed ? "Retry update check" : "Check for updates") {
                Task { await check(manual: true) }
            }
            .disabled(checking)
        }
        .task { await check(manual: false) }
    }

    @MainActor
    private func check(manual: Bool) async {
        guard !checking else { return }
        // A bare SwiftPM executable has no app bundle metadata.
        let installed = Int(Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "") ?? 4
        checking = true
        defer { checking = false }
        status = await MacUpdates.check(installed: installed, manual: manual)
    }
}
