// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "RipStream",
    platforms: [.macOS(.v13)],
    products: [.executable(name: "RipStream", targets: ["RipStream"])],
    targets: [
        .target(name: "RipStreamCore"),
        .executableTarget(name: "RipStream", dependencies: ["RipStreamCore"]),
        .testTarget(name: "RipStreamCoreTests", dependencies: ["RipStreamCore"]),
        .testTarget(name: "RipStreamTests", dependencies: ["RipStream", "RipStreamCore"])
    ]
)
