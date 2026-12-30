import AppKit
import Foundation

@MainActor
extension Studio {
    func openLibrary() {
        requestPage(0)
        restoreJob = Task {
            do {
                try await reloadRoots()
                checkAvailability(refresh: true)
            } catch { warning = error.localizedDescription }
        }
        let center = NSWorkspace.shared.notificationCenter
        for event in [NSWorkspace.didMountNotification, NSWorkspace.didUnmountNotification, NSWorkspace.didWakeNotification] {
            watchers.append(center.addObserver(forName: event, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.checkAvailability(refresh: true) }
            })
        }
        accessTimer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkAvailability() }
        }
    }

    func reloadRoots() async throws {
        let roots = try await index.roots()
        let groups = try await index.scopes()
        hasStyles = await index.hasStyles()
        if hasStyles && tagSections.isEmpty { tagSections = (try? await index.tagSections()) ?? [] }
        try Task.checkCancellation()
        sources = roots
        scopes = groups
        unavailable.formIntersection(roots.map(\.path))
        if let scope, !groups.contains(where: { $0.path == scope }) { self.scope = nil }
    }

    func isOffline(_ url: URL) -> Bool {
        !unavailable.isEmpty && unavailable.contains { url.path == $0 || url.path.hasPrefix($0 + "/") }
    }

    private func markOffline(_ paths: Set<String>) {
        unavailable = paths
        if let selected, isOffline(selected) {
            stopWave()
            if loading { cancelLoading() }
            if playing { stop() }
        } else if warning == Self.offlineHint {
            warning = nil
        }
    }

    // The index can open and answer queries while a server sleeps or the mount check blocks.
    func checkAvailability(refresh: Bool = false) {
        guard !sources.isEmpty, !checkPending else { return }
        checkPending = true
        let roots = sources
        let volumes = Dictionary(grouping: roots) { root -> String in
            guard root.path.hasPrefix("/Volumes/") else { return "/" }
            return (root.path as NSString).pathComponents.prefix(3).joined(separator: "/")
        }
        checkJob = Task {
            // One slow share must not mark other connected drives offline.
            await withTaskGroup(of: Void.self) { group in
                for batch in volumes.values {
                    group.addTask { [weak self] in await self?.checkVolume(batch, refresh: refresh) }
                }
            }
            checkPending = false
        }
    }

    private func checkVolume(_ roots: [LibraryRoot], refresh: Bool) async {
        let paths = Set(roots.map(\.path))
        let stalled = Task { @MainActor in
            guard roots.first?.path.hasPrefix("/Volumes/") == true else { return }
            try? await Task.sleep(nanoseconds: 4_000_000_000)
            if !Task.isCancelled {
                markOffline(unavailable.union(paths.intersection(sources.map(\.path))))
            }
        }
        let offline = await Task.detached(priority: .utility) {
            Set(roots.filter { !LibraryScan.available($0) }.map(\.path))
        }.value
        stalled.cancel()
        guard !Task.isCancelled else { return }
        let present = Set(sources.map(\.path))
        let previous = unavailable
        markOffline(unavailable.subtracting(paths).union(offline.intersection(present)))
        guard !paused else { return }
        var queued = Set(queuedRoots.map(\.path))
        for root in sources where paths.contains(root.path) && !offline.contains(root.path) {
            let stale = root.pending || Date().timeIntervalSince1970 - root.lastOK > 900
            if (previous.contains(root.path) || (refresh && stale)) && queued.insert(root.path).inserted {
                queuedRoots.append(root)
            }
        }
        if !queuedRoots.isEmpty && !scanning { runQueue() }
    }

    func requestPage(_ start: Int, typing: Bool = false, edge: Int = 0, autoplay: Bool = false, background: Bool = false) {
        guard !background || !querying else { return }
        pageJob?.cancel()
        let text = search
        let group = scope
        let current = selected
        if !background { querying = true }
        pageJob = Task {
            do {
                if typing { try await Task.sleep(nanoseconds: 70_000_000) }
                try Task.checkCancellation()
                let result = try await index.page(text, scope: group, offset: start, selected: current?.path)
                try Task.checkCancellation()
                guard search == text, scope == group else { return }
                if current == selected && !result.keepsSelection && !saving { clear() }
                if files != result.urls { files = result.urls }
                if labels != result.labels { labels = result.labels }
                if versions != result.versions { versions = result.versions }
                total = result.count
                offset = result.offset
                if !background { querying = false }
                if edge != 0, let file = edge > 0 ? files.first : files.last {
                    select(file, autoplay: autoplay)
                }
            } catch {
                guard !Task.isCancelled else { return }
                querying = false
                warning = error.localizedDescription
            }
        }
    }

    func turnPage(_ direction: Int, autoplay: Bool? = nil) {
        guard !querying && !saving else { return }
        let target = offset + direction * SoundPage.size
        guard target >= 0 && target < total else { return }
        requestPage(target, edge: autoplay == nil ? 0 : direction, autoplay: autoplay ?? false)
    }

    func chooseScope(_ group: String?) {
        guard !saving else { return }
        scope = group
        requestPage(0)
    }

    func add(_ urls: [URL]) {
        guard !saving, !urls.isEmpty else { return }
        requestedFiles.append(contentsOf: urls)
        if !scanning { runQueue() }
    }

    func rescan(deep: Bool = false) {
        guard !scanning && !sources.isEmpty else { return }
        queuedRoots = sources
        fullCheck = deep
        runQueue()
    }

    func cancelScan() {
        guard scanning else { return }
        paused = true
        scanJob?.cancel()
        scanning = false
        summary = "已暂停，已写入的记录可搜索"
    }

    func resumeScan() {
        if !scanning { runQueue() }
    }

    private func runQueue() {
        let previous = scanJob
        paused = false
        scanning = true
        warning = nil
        summary = ""
        scanTitle = "准备目录"
        progress = ScanProgress()
        scanJob = Task {
            await previous?.value
            guard !Task.isCancelled else { return }
            var success = 0
            var failures = 0
            var updates = 0
            var hidden = 0
            var lastError: String?
            while !requestedFiles.isEmpty || !queuedRoots.isEmpty {
                if !requestedFiles.isEmpty {
                    let inputs = requestedFiles
                    let resolved = await Task.detached(priority: .utility) {
                        inputs.map { url in Result { try LibraryScan.resolve(url) } }
                    }.value
                    guard !Task.isCancelled else { return }
                    requestedFiles.removeFirst(inputs.count)
                    var batch: [LibraryRoot] = []
                    for item in resolved {
                        switch item {
                        case .success(let root): batch.append(root)
                        case .failure(let error): lastError = error.localizedDescription; failures += 1
                        }
                    }
                    let directories = batch.filter { !$0.single }.sorted { $0.path.count < $1.path.count }
                    var seen = Set(queuedRoots.map(\.path))
                    for root in batch where seen.insert(root.path).inserted {
                        if directories.contains(where: { $0.path != root.path && $0.contains(root.path) }) { continue }
                        queuedRoots.append(root)
                    }
                    if !batch.isEmpty && !playing && !saving {
                        scope = nil
                        if !search.isEmpty { search = "" }
                    }
                }
                guard let root = queuedRoots.first else { break }
                scanTitle = root.label
                progress = ScanProgress()
                do {
                    let info = try await LibraryScan.run(root, index: index, deep: fullCheck) { [weak self] value in
                        await self?.accept(value)
                    }
                    try Task.checkCancellation()
                    unavailable.remove(root.path)
                    success += 1
                    updates += info.changed
                    hidden += info.hidden
                    if root.single && queuedRoots.count == 1 && !playing && !saving {
                        select(URL(fileURLWithPath: root.path, isDirectory: false))
                    }
                } catch {
                    guard !Task.isCancelled else { return }
                    failures += 1
                    lastError = error.localizedDescription
                    if !(await Task.detached(priority: .utility) { LibraryScan.available(root) }.value) {
                        markOffline(unavailable.union([root.path]))
                    }
                }
                guard !Task.isCancelled else { return }
                queuedRoots.removeFirst()
            }
            do { try await reloadRoots() } catch { lastError = error.localizedDescription }
            guard !Task.isCancelled else { return }
            fullCheck = false
            summary = failures > 0 ? "\(failures) 个位置未完成，保留已有索引" :
                "已检查 \(success) 个位置，更新 \(updates) 条，标记缺失 \(hidden) 条"
            if let lastError { warning = lastError }
            if querying { await pageJob?.value }
            guard !Task.isCancelled else { return }
            requestPage(offset, background: true)
            await pageJob?.value
            guard !Task.isCancelled else { return }
            scanning = false
            if !requestedFiles.isEmpty || !queuedRoots.isEmpty { runQueue() }
        }
    }

    private func accept(_ value: ScanProgress) {
        guard !Task.isCancelled, scanning else { return }
        let altered = value.changed != progress.changed
        progress = value
        if altered && !saving { requestPage(offset, background: true) }
    }
}
