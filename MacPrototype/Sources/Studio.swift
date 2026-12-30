import AppKit
import SwiftUI
import UniformTypeIdentifiers

func clockText(_ seconds: Double) -> String {
    let ms = Int((seconds * 1000).rounded())
    return String(format: "%02d:%02d.%03d", ms / 60000, ms / 1000 % 60, ms % 1000)
}

@MainActor
final class Studio: ObservableObject {
    @Published var files: [URL] = []
    @Published var labels: [String:String] = [:]
    @Published var versions: [String:WaveVersion] = [:]
    @Published private(set) var preparingWave = false
    @Published var hasStyles = false
    @Published var tagSections: [TagSection] = []
    @Published var total = 0
    @Published var offset = 0
    @Published var querying = false
    @Published var sources: [LibraryRoot] = []
    @Published var scopes: [LibraryScope] = []
    @Published var scope: String?
    @Published var unavailable = Set<String>()
    @Published var paused = false
    @Published var progress = ScanProgress()
    @Published var scanTitle = ""
    @Published var summary = ""
    @Published var checkPending = false
    @Published private(set) var selected: URL?
    @Published private(set) var clip: Clip?
    @Published private(set) var trackIndex = 0
    @Published private(set) var trackCount = 0
    @Published private(set) var selection = Region()
    @Published private(set) var cursor: Int64 = 0
    @Published private(set) var playing = false
    @Published private(set) var saving = false
    @Published private(set) var loading = false
    @Published var scanning = false
    @Published private(set) var saved: Delivery?
    @Published private(set) var project: URL?
    @Published private(set) var zoom: Range<Int64>?
    @Published var repeatOn = false
    @Published var volume = 0.65 { didSet { output?.volume = Float(volume) } }
    @Published var warning: String?
    static let offlineHint = "素材盘离线，仍可搜索本机索引。连接磁盘后点“重连”。"
    @Published var search = "" { didSet { if search != oldValue { requestPage(0, typing: true) } } }
    @Published var showEditor = false
    @Published var focusSearch = false
    // Indexing and offline search don't need a working audio device.
    private var output: Audition?
    private var audio: Audition {
        if let output { return output }
        let player = Audition()
        player.volume = Float(volume)
        output = player
        return player
    }
    let index: LibraryIndex
    let waves: WaveCache
    var pageJob: Task<Void, Never>?
    var scanJob: Task<Void, Never>?
    var checkJob: Task<Void, Never>?
    var restoreJob: Task<Void, Never>?
    var queuedRoots: [LibraryRoot] = []
    var requestedFiles: [URL] = []
    var fullCheck = false
    var watchers: [NSObjectProtocol] = []
    var accessTimer: Timer?
    private var loadJob: Task<Void, Never>?
    private var waveJob: Task<Void, Never>?
    private var playJob: Task<Void, Never>?
    init(index: LibraryIndex = LibraryIndex()) {
        self.index = index
        self.waves = WaveCache(index:index.location)
    }
    private var shouldPlay = false
    private var monitor: Any?
    private var timer: Timer?

    // The editor may have switched FCP projects between launches.
    // Only keep the chosen folder for this session.
    var projectHint: String {
        guard let project else { return "首次保存时选择项目文件夹" }
        if project.path.hasPrefix("/Volumes/") {
            return "请保持项目盘在线"
        }
        return "存放在 SFXhome Audio"
    }

    var region: Range<Int64>? { clip.flatMap { selection.range(in: $0) } }
    var saveAllowed: Bool { !saving && !querying && region != nil && saved == nil && !(selected.map(isOffline) ?? true) }
    var saveLabel: String {
        if saving { return "正在写入项目…" }
        guard let clip else { return "存到项目" }
        guard let range = region else { return selection.first == nil ? "请设置入点" : "请设置出点" }
        return "存到项目 · " + (selection.empty ? "整条 " : "选区 ") + String(format: "%.3f 秒", Double(range.count) / clip.rate)
    }

    func chooseSource() {
        guard !saving else { return }
        let panel = NSOpenPanel()
        panel.title = "打开音频、视频或文件夹"
        panel.prompt = "添加"
        panel.canChooseFiles = true
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = true
        panel.allowedContentTypes = MediaSource.extensions.compactMap { UTType(filenameExtension: $0) }
        if panel.runModal() == .OK { add(panel.urls) }
    }

    func clear() {
        stopWave()
        loadJob?.cancel()
        loadJob = nil
        loading = false
        stop()
        selected = nil
        clip = nil
        trackIndex = 0
        trackCount = 0
        saved = nil
        selection = Region()
        cursor = 0
        zoom = nil
        warning = nil
    }

    func stopWave() {
        waveJob?.cancel()
        waveJob = nil
        preparingWave = false
    }

    private func loadWave(_ item:Clip, track:Int) {
        stopWave()
        preparingWave = true
        waveJob = Task {
            defer { if !Task.isCancelled { preparingWave = false } }
            if let peaks = await waves.detail(item,track:track) {
                guard !Task.isCancelled, selected == item.url, track == trackIndex else { return }
                clip = item.withPeaks(peaks)
                return
            }
            let version = WaveVersion(item.stamp)
            if let mini = await waves.thumbnail(item.url,version:version,track:track) {
                guard !Task.isCancelled, selected == item.url, track == trackIndex else { return }
                clip = item.withPeaks(mini.peaks)
            }
            do {
                // Rapid keyboard navigation should not start an entire read for every visited track.
                try await Task.sleep(nanoseconds:90_000_000)
                let job = Task.detached(priority:.utility) { try item.detailedPeaks() }
                let peaks = try await withTaskCancellationHandler(operation:{try await job.value},onCancel:{job.cancel()})
                guard !Task.isCancelled, selected == item.url, track == trackIndex else { return }
                clip = item.withPeaks(peaks)
                let mini = MiniWave.reduced(peaks,seconds:item.duration)
                await waves.store(mini,url:item.url,version:version,track:track,detail:peaks)
            } catch {
                guard !Task.isCancelled, selected == item.url, track == trackIndex else { return }
                warning = "详细波形读取失败。\(error.localizedDescription)"
                checkAvailability()
            }
        }
    }

    func cancelLoading() {
        if loading { clear() }
    }

    func changeTrack(_ track: Int) {
        guard let selected, !saving, (0..<trackCount).contains(track), track != trackIndex else { return }
        select(selected, autoplay: playing || shouldPlay, track: track)
    }

    func select(_ url: URL, autoplay: Bool = false, track: Int? = nil) {
        guard !saving else { return }
        if isOffline(url) {
            clear()
            selected = url
            warning = Self.offlineHint
            return
        }
        if url == selected, track == nil, loading {
            if autoplay { shouldPlay = true }
            return
        }
        if url == selected, track == nil, clip != nil, warning == nil {
            if autoplay { stop(); start() }
            return
        }
        let index = track ?? (url == selected ? trackIndex : 0)
        clear()
        selected = url
        trackIndex = index
        loading = true
        shouldPlay = autoplay
        loadJob = Task {
            do {
                let source = try await MediaSource(url)
                try Task.checkCancellation()
                trackCount = source.trackCount
                let worker = Task.detached(priority: .userInitiated) { try await source.clip(track:index,waveform:false) }
                let decoded = try await withTaskCancellationHandler(operation: { try await worker.value }, onCancel: { worker.cancel() })
                guard !Task.isCancelled, url == selected, trackIndex == index else { return }
                clip = decoded
                loading = false
                if shouldPlay { start() }
                loadWave(decoded,track:index)
            } catch {
                guard !Task.isCancelled else { return }
                loading = false
                shouldPlay = false
                warning = error.localizedDescription
                checkAvailability()
            }
        }
    }

    func step(_ offset: Int) {
        guard !files.isEmpty, !saving else { return }
        let row = selected.flatMap { files.firstIndex(of: $0) }
        if row == files.count - 1 && offset > 0 && self.offset + files.count < total {
            turnPage(1, autoplay: playing || shouldPlay)
        } else if row == 0 && offset < 0 && self.offset > 0 {
            turnPage(-1, autoplay: playing || shouldPlay)
        } else {
            let next = min(files.count - 1, max(0, (row ?? -1) + offset))
            if selected != files[next] { select(files[next], autoplay: playing || shouldPlay) }
        }
    }

    func start() {
        shouldPlay = false
        guard let clip, !isOffline(clip.url) else { return }
        let span = region ?? 0..<clip.frames
        if !span.contains(cursor) { cursor = span.lowerBound }
        let range = cursor..<span.upperBound
        playJob?.cancel()
        playing = true
        warning = nil
        playJob = Task {
            do {
                // Avoid blocking keyboard, browsing and local search on a sleeping share.
                let input = try await Task.detached(priority: .userInitiated) { try Audition.prepare(clip) }.value
                try Task.checkCancellation()
                playJob = nil
                try audio.play(clip, frames: range, prepared: input) { [weak self] in
                    guard let self else { return }
                    self.playing = false
                    self.cursor = span.lowerBound
                    if self.repeatOn { self.start() }
                }
            } catch {
                guard !Task.isCancelled else { return }
                playJob = nil
                playing = false
                warning = error.localizedDescription
                checkAvailability()
            }
        }
    }

    func stop() {
        playJob?.cancel()
        playJob = nil
        shouldPlay = false
        output?.stop()
        playing = false
        cursor = selection.first ?? 0
    }

    func toggle() {
        if playing {
            if playJob == nil { cursor = audio.playhead }
            playJob?.cancel()
            playJob = nil
            playing = false
            output?.stop()
        } else if loading { shouldPlay.toggle() }
        else { start() }
    }

    func seek(_ frame: Int64) {
        guard let clip else { return }
        let resume = playing
        stop()
        cursor = max(0, min(frame, clip.frames))
        if resume { start() }
    }

    func setRange(_ next: Region) {
        guard !saving, let clip, next != selection else { return }
        let point = cursor
        stop()
        selection = next
        saved = nil
        cursor = next.range(in: clip)?.lowerBound ?? point
        warning = nil
    }

    func mark(_ isIn: Bool) {
        guard let clip, !saving else { return }
        let keepPlaying = playing && isIn
        let frame = playing && playJob == nil ? audio.playhead : cursor
        var s = selection
        if isIn {
            s.first = min(frame, clip.frames - 1)
            if let end = s.last, end <= s.first! { s.last = nil }
        } else {
            guard frame > 0, frame > (s.first ?? -1) else { warning = "请在入点后设置出点。"; return }
            s.last = frame
        }
        setRange(s)
        if keepPlaying && !playing { start() }
    }

    func toggleZoom() {
        guard let clip else { return }
        if zoom != nil { zoom = nil; return }
        let center = selection.empty ? cursor : ((selection.first ?? cursor) + (selection.last ?? cursor)) / 2
        let count = selection.empty ? 0 : (region?.count ?? 0)
        let width = min(clip.frames, max(Int64(clip.rate), Int64(count) * 2, clip.frames / 32))
        let left = max(0, min(clip.frames - width, center - width / 2))
        zoom = left..<(left + width)
    }

    @discardableResult
    func chooseProject() -> Bool {
        guard !saving else { return false }
        let panel = NSOpenPanel()
        panel.title = "选择项目文件夹"
        panel.message = "WAV 将存入 SFXhome Audio。若要拔掉素材盘，请选择另一块保持在线的磁盘。"
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "选择项目"
        if let project { panel.directoryURL = project }
        guard panel.runModal() == .OK, let url = panel.url else { return false }
        if url.pathComponents.contains(where: { $0.lowercased().hasSuffix(".fcpbundle") }) {
            warning = "请选择普通项目文件夹，不能写入 FCP 资源库包。"
            return false
        }
        if project != url { saved = nil }
        project = url
        warning = nil
        return true
    }

    func save() {
        guard saveAllowed else { return }
        stop()
        if project == nil && !chooseProject() { return }
        guard let project, let clip, saveAllowed else { return }
        let cut = selection
        saving = true
        warning = nil
        Task {
            do {
                let result = try await Task.detached(priority: .userInitiated) {
                    try ProjectAudio.save(clip, selection: cut, project: project)
                }.value
                if selected == clip.url, cut == selection, project == self.project { saved = result }
            } catch { warning = error.localizedDescription }
            saving = false
        }
    }

    func verifiedFile() -> URL? {
        guard let saved else { return nil }
        do {
            try saved.verify()
            return saved.url
        } catch {
            self.saved = nil
            warning = "已存 WAV 更改或离线。请检查项目磁盘，或重新保存。"
            return nil
        }
    }

    func reveal() {
        if let file = verifiedFile() { NSWorkspace.shared.activateFileViewerSelecting([file]) }
    }

    func install() {
        guard monitor == nil else { return }
        openLibrary()
        timer = Timer.scheduledTimer(withTimeInterval: 1.0 / 30, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.playing, self.playJob == nil else { return }
                self.cursor = self.audio.playhead
            }
        }
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self, NSApp.isActive, NSApp.modalWindow == nil, !self.showEditor,
                  NSApp.keyWindow?.firstResponder is NSTextView == false,
                  event.modifierFlags.intersection([.command,.control,.option]).isEmpty
            else { return event }
            switch event.keyCode {
            case 125: self.step(1)
            case 126: self.step(-1)
            default:
                switch event.charactersIgnoringModifiers?.lowercased() {
                case " ": if !event.isARepeat { self.toggle() }
                case "p": self.stop()
                case "i": self.mark(true)
                case "o": self.mark(false)
                default: return event
                }
            }
            return nil
        }
    }
}
