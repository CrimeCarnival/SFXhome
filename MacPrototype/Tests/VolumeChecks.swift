import AppKit

// This observer never mounts, ejects or modifies any drive. Test with an isolated disposable volume.
@main @MainActor
struct VolumeChecks {
    static func wait(_ ready: () -> Bool) async throws {
        let limit = Date().addingTimeInterval(45)
        while !ready() {
            try await Task.sleep(nanoseconds:100_000_000)
            if Date() > limit { throw AudioProblem("timeout") }
        }
    }

    static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.prohibited)
        let args = CommandLine.arguments
        guard args.count == 3, args[1].hasPrefix("/Volumes/SFXhome-Test-") else { exit(2) }
        Task {
            do {
                let db = LibraryIndex(location:URL(fileURLWithPath:args[2]))
                let root = try LibraryScan.resolve(URL(fileURLWithPath:args[1], isDirectory:true))
                _ = try await LibraryScan.run(root,index:db)
                let studio = Studio(index:db)
                studio.openLibrary()
                await studio.restoreJob?.value
                await studio.checkJob?.value
                await studio.pageJob?.value
                guard studio.total > 0 && studio.unavailable.isEmpty else { throw AudioProblem("initial read") }
                let started = studio.sources[0].lastOK
                let count = studio.total
                print("READY \(count)"); fflush(stdout)
                try await wait { studio.unavailable.contains(root.path) }
                studio.search = "test"
                await studio.pageJob?.value
                guard studio.total == count, let url = studio.files.first else { throw AudioProblem("offline lookup") }
                studio.select(url,autoplay:true)
                guard !studio.playing, !studio.loading, !studio.saveAllowed else { throw AudioProblem("offline read attempted") }
                print("OFFLINE \(studio.total)"); fflush(stdout)
                try await wait { !studio.scanning && studio.unavailable.isEmpty && (studio.sources.first?.lastOK ?? 0) > started }
                guard studio.total == count, studio.warning == nil else { throw AudioProblem("recovery") }
                print("PASS auto-reconnected \(studio.total) \(studio.summary)")
                exit(0)
            } catch {
                print("FAIL \(error.localizedDescription)")
                exit(1)
            }
        }
        app.run()
    }
}
