import Foundation

// Uses the actual application model and player, without opening an app window.
// Run explicitly with check-media.sh --play on a Mac with an active audio output.
@main @MainActor
struct PlaybackChecks {
    static func require(_ value: Bool, _ message: String) throws {
        if !value { throw AudioProblem(message) }
    }

    static func waitFor(_ message: String, _ ready: () -> Bool) async throws {
        let limit = Date().addingTimeInterval(12)
        while !ready() {
            if Date() > limit { throw AudioProblem("Timeout: \(message)") }
            try await Task.sleep(nanoseconds: 10_000_000)
        }
    }

    static func play(_ studio: Studio, _ start: Double) async throws {
        guard let clip = studio.clip else { throw AudioProblem(studio.warning ?? "missing clip") }
        let range = Region(first: clip.frame(start), last: clip.frame(start + 0.4))
        studio.setRange(range)
        let began = Date()
        studio.toggle()
        try require(studio.playing, studio.warning ?? "playback unavailable")
        try await waitFor("audio completion") { !studio.playing }
        try require(studio.cursor == range.first && Date().timeIntervalSince(began) >= 0.32, "did not play range")
        print("PASS dataPlayedBack \(clip.url.lastPathComponent) T\(studio.trackIndex+1) \(clip.channels)ch")
    }

    static func main() async {
        do {
            let dir = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
            let database = dir.deletingLastPathComponent().appendingPathComponent("Playback.sqlite3")
            let studio = Studio(index: LibraryIndex(location: database))
            studio.volume = 0.15
            studio.add([dir, dir.appendingPathComponent("02 Variable.MP3")])
            try await waitFor("library") { !studio.scanning && !studio.loading }
            try require(studio.files.count == 18, "format scan / deduplication (got \(studio.files.count))")
            for number in [1,2,3,10,11,13,16] {
                let file = studio.files[number - 1]
                studio.select(file)
                try await waitFor("load \(number)") { !studio.loading }
                try require(studio.clip?.url == file, studio.warning ?? "wrong file")
                try await play(studio, 0.35)
                if number == 13 {
                    try require(studio.trackCount == 2, "multitrack")
                    studio.changeTrack(1)
                    try require(studio.selection.empty && !studio.saveAllowed && studio.saved == nil, "stale selection")
                    try await waitFor("second track") { !studio.loading }
                    try require(studio.trackIndex == 1 && studio.clip?.channels == 1, "second track not active")
                    try await play(studio, 4.03)
                }
            }
            studio.select(studio.files[8])
            try await waitFor("no audio") { !studio.loading }
            try require(studio.clip == nil && !studio.saveAllowed && studio.warning?.contains("没有找到音轨") == true, "silent video")
            for n in [2,10,13,11,3,2] { studio.select(studio.files[n-1]) }
            try await waitFor("rapid changes") { !studio.loading }
            try require(studio.clip?.url == studio.files[1] && !studio.playing, "stale load")
            studio.search = "Lossless.flac"
            try await waitFor("filter") { !studio.querying }
            try require(studio.files.count == 1 && studio.clip == nil && studio.selection.empty, "filter")
            studio.select(studio.files[0])
            studio.cancelLoading()
            try require(studio.selected == nil && !studio.loading && !studio.saveAllowed, "cancel")
            print("PASS scan, track switch, no-audio error, rapid selection, filter and cancel")
        } catch {
            print("FAIL \(error.localizedDescription)")
            exit(1)
        }
    }
}
