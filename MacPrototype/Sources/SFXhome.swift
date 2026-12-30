import SwiftUI
import AppKit
import UniformTypeIdentifiers

@main
struct SFXhomeMac: App {
    @StateObject private var studio = Studio()
    var body: some Scene {
        Window("SFXhome", id: "studio") {
            Workspace(studio: studio)
                .frame(minWidth: 440, minHeight: 550)
                .onAppear { studio.install() }
                .onDisappear { studio.stop() }
                .onOpenURL { studio.add([$0]) }
        }
        .defaultSize(width: 660, height: 630)
        .commands {
            CommandGroup(replacing: .newItem) {
                Button("打开音频、视频或文件夹…") { studio.chooseSource() }.keyboardShortcut("o")
                Button("刷新音效库") { studio.rescan() }.keyboardShortcut("r")
                    .disabled(studio.sources.isEmpty || studio.scanning || studio.paused)
                Button("完整核对文件属性") { studio.rescan(deep: true) }
                    .disabled(studio.sources.isEmpty || studio.scanning || studio.paused)
                Button("选择项目文件夹…") { studio.chooseProject() }.keyboardShortcut("o", modifiers: [.command,.shift])
                Button("存到项目") { studio.save() }.keyboardShortcut("s").disabled(!studio.saveAllowed)
                Button("在访达中显示已存 WAV") { studio.reveal() }
                    .keyboardShortcut("r", modifiers: [.command,.shift]).disabled(studio.saved == nil)
            }
            CommandMenu("试听") {
                Button("查找音效") { studio.focusSearch = true }.keyboardShortcut("f")
                Button("精确选段…") { studio.showEditor = true }.keyboardShortcut("t").disabled(studio.clip == nil || studio.saving)
                Button("清除选区") { studio.setRange(Region()) }.disabled(studio.selection.empty)
                Button("播放 / 暂停") { studio.toggle() }.disabled(studio.clip == nil)
                Button("停止") { studio.stop() }
                Divider()
                Button("并排剪辑") { Workspace.compact() }.keyboardShortcut("1")
            }
        }
    }
}

struct Workspace: View {
    @ObservedObject var studio: Studio
    @FocusState private var typing: Bool
    @State private var dropping = false

    static func compact() {
        guard let w = NSApp.mainWindow, let frame = w.screen?.visibleFrame else { return }
        let rect = NSRect(x: frame.minX + 8, y: frame.midY - 320, width: 456, height: 640)
        w.setFrame(rect, display: true, animate: false)
    }

    var body: some View {
        VStack(spacing: 0) {
            toolbar
            Divider()
            LibraryBar(studio: studio)
            browser
            Divider()
            if studio.trackCount > 1 || studio.loading || (studio.clip?.preview?.sourceChannels ?? 0) > 2 {
                HStack(spacing: 10) {
                    if studio.trackCount > 1 {
                        Menu("音轨 \(studio.trackIndex + 1) / \(studio.trackCount)") {
                            ForEach(0..<studio.trackCount, id: \.self) { index in
                                Button("音轨 \(index + 1)") { studio.changeTrack(index) }
                            }
                        }.fixedSize().disabled(studio.saving)
                    }
                    if studio.loading {
                        ProgressView().controlSize(.small)
                        Text("正在读取声音…")
                        Spacer()
                        Button("取消读取") { studio.cancelLoading() }.buttonStyle(.link)
                    } else {
                        if let channels = studio.clip?.preview?.sourceChannels, channels > 2 {
                            Text("\(channels) 声道已混为立体声")
                        }
                        Spacer()
                        if studio.clip != nil { Text("仅保存当前音轨") }
                    }
                }.font(.callout).padding(.horizontal, 17).frame(height: 32)
            }
            if let clip = studio.clip {
                Deck(studio: studio, clip: clip)
                    .id(clip.pcmURL)
                    .sheet(isPresented: $studio.showEditor) { RangeEditor(studio: studio, clip: clip) }
            }
            if let message = studio.warning {
                HStack {
                    Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
                    Text(message).font(.callout).lineLimit(3).textSelection(.enabled)
                    Spacer()
                    Button("关闭") { studio.warning = nil }.buttonStyle(.link)
                }.padding(12).background(.orange.opacity(0.08))
            }
            Divider()
            projectBar
        }
        .background(Color(nsColor: .windowBackgroundColor))
        .overlay { if dropping { RoundedRectangle(cornerRadius: 10).stroke(Color.accentColor, lineWidth: 4) } }
        .onDrop(of: [.fileURL], isTargeted: $dropping) { providers in
            guard !studio.saving else { return false }
            let urls = providers.filter { $0.canLoadObject(ofClass: URL.self) }
            Task {
                var items: [URL] = []
                for provider in urls {
                    let url: URL? = await withCheckedContinuation { result in
                        _ = provider.loadObject(ofClass: URL.self) { value, _ in result.resume(returning: value) }
                    }
                    if let url, url.isFileURL { items.append(url) }
                }
                studio.add(items)
            }
            return !urls.isEmpty
        }
        .onChange(of: studio.focusSearch) { requested in
            if requested { typing = true; studio.focusSearch = false }
        }
        .onChange(of: studio.selected) { file in if file != nil { typing = false } }
    }

    private var toolbar: some View {
        HStack(spacing: 12) {
            Button { typing = false; studio.chooseSource() } label: {
                Label("添加", systemImage: "folder.badge.plus")
            }.help("打开音频、视频或文件夹  ⌘O")
            HStack(spacing: 7) {
                Image(systemName: "magnifyingglass").foregroundStyle(.secondary)
                TextField(studio.hasStyles ? "搜名称、目录或 #标签" : "搜索名称或目录，空格组合关键词", text: $studio.search)
                    .textFieldStyle(.plain).focused($typing).onSubmit { typing = false }
                    .onExitCommand { studio.search = ""; typing = false }
                if !studio.search.isEmpty {
                    Button { studio.search = "" } label: { Image(systemName: "xmark.circle.fill") }
                        .buttonStyle(.plain).foregroundStyle(.secondary)
                }
            }
            .padding(.horizontal, 10).frame(height: 30)
            .background(Color.primary.opacity(0.065), in: RoundedRectangle(cornerRadius: 8))
            if studio.hasStyles {
                HStack(spacing:6) {
                    tagMenu("BGM","音乐","music.note")
                    tagMenu("SFX","音效","waveform")
                }.fixedSize()
            }
            Button { Self.compact() } label: { Image(systemName: "rectangle.leadinghalf.inset.filled") }
                .help("靠左并排剪辑  ⌘1")
        }.padding(.horizontal, 16).padding(.vertical, 11).disabled(studio.saving)
    }

    private func tagMenu(_ kind:String, _ title:String, _ icon:String) -> some View {
        let sections = studio.tagSections.filter { $0.kind == kind }
        let chosen = studio.search.split(whereSeparator:\.isWhitespace).map { $0.lowercased() }
        let active = chosen.contains("#"+kind.lowercased())
        return Menu {
            Button("全部" + title) { studio.search = "#" + kind }
            Divider()
            if sections.isEmpty {
                ForEach(kind == "BGM" ? ["古风","悬疑","温暖","安静","钢琴"] : ["环境","脚步","木质","转场","雨声","冲击"],id:\.self) { tag in
                    tagItem(tag,kind,chosen)
                }
            } else {
                ForEach(sections,id:\.title) { section in
                    Menu(section.title) {
                        ForEach(section.tags,id:\.self) { tag in tagItem(tag,kind,chosen) }
                    }
                }
            }
            Divider()
            tagItem("Eagle",kind,chosen)
            tagItem("待复核",kind,chosen)
        } label: {
            Label(title,systemImage:icon).labelStyle(.titleAndIcon)
        }
        .tint(active ? .accentColor : nil)
        .help("按"+title+"标签筛选。可叠加选择，再点一次移除。包含 Eagle，默认折叠疑似副本。")
    }

    private func tagItem(_ tag:String, _ kind:String, _ chosen:[String]) -> some View {
        let checked = chosen.contains("#"+tag.lowercased())
        return Button {
            studio.search = TagSection.toggling(tag,kind:kind,in:studio.search,sections:studio.tagSections)
        } label: {
            if checked { Label(tag,systemImage:"checkmark") }
            else { Text(tag) }
        }
    }

    @ViewBuilder private var browser: some View {
        if studio.files.isEmpty {
            VStack(spacing: 14) {
                Image(systemName: "waveform").font(.system(size: 41)).foregroundStyle(Color.accentColor)
                if studio.querying || studio.scanning {
                    Text(studio.scanning ? "正在查找音效…" : "正在查询本机索引…").font(.headline)
                } else if studio.paused {
                    Text("扫描已暂停").font(.headline)
                } else if studio.search.isEmpty && studio.scope == nil {
                    Text(studio.sources.isEmpty ? "打开你的第一条声音" : "暂未找到支持的文件").font(.title2.bold())
                    Text("WAV、MP3、FLAC、AIFF、M4A、AAC、CAF\n也可拖入 MP4、M4V、MOV 提取音轨")
                        .multilineTextAlignment(.center).lineSpacing(4).foregroundStyle(.secondary)
                    Button("打开音频、视频或文件夹…") { studio.chooseSource() }.controlSize(.large).buttonStyle(.borderedProminent)
                } else {
                    Text("没有匹配的音效").font(.title2.bold())
                    Button("查看全部音效") { studio.search = ""; studio.chooseScope(nil) }
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            VStack(spacing: 0) {
                ScrollViewReader { reader in
                    GeometryReader { geometry in
                        let width = max(72,min(220,geometry.size.width * 0.27 - 44))
                        ScrollView {
                            LazyVStack(spacing: 2) {
                                ForEach(studio.files, id: \.self) { file in
                                    row(file,width:width).id(file)
                                }
                            }.padding(.horizontal, 9).padding(.bottom, 6)
                        }
                    }
                    .onChange(of: studio.selected) { value in if let value { reader.scrollTo(value) } }
                    .onChange(of: studio.files.first) { first in
                        if let first { reader.scrollTo(first, anchor: .top) }
                    }
                    // The deck takes space back from the list once the waveform is ready.
                    .onChange(of: studio.clip?.pcmURL) { loaded in
                        guard let loaded, let selected = studio.selected else { return }
                        DispatchQueue.main.async {
                            if studio.clip?.pcmURL == loaded { reader.scrollTo(selected, anchor: .center) }
                        }
                    }
                }
            }.background(Color(nsColor: .textBackgroundColor))
        }
    }

    private func row(_ url: URL, width:CGFloat) -> some View {
        let active = studio.selected == url
        let offline = studio.isOffline(url)
        return HStack(spacing: 8) {
            Image(systemName: offline ? "externaldrive.badge.xmark" : active && studio.playing ? "speaker.wave.2.fill" :
                    MediaSource.movies.contains(url.pathExtension.lowercased()) ? "film" : "waveform")
                .frame(width: 20).foregroundStyle(active ? Color.white : offline ? .secondary : .accentColor)
            VStack(alignment: .leading, spacing: 3) {
                Text(url.lastPathComponent).fontWeight(.medium).lineLimit(1).truncationMode(.middle)
                Text(subtitle(url)).font(.caption)
                    .foregroundStyle(active ? Color.white.opacity(0.82) : .secondary).lineLimit(1)
            }
            Spacer(minLength: 4)
            if offline { Text("离线").font(.caption).fixedSize() }
            RowWave(url:url, version:studio.versions[url.path],cache:studio.waves,active:active,offline:offline,
                    deferRead:studio.loading || studio.preparingWave || studio.querying,
                    track:active ? studio.trackIndex : 0,clip:active ? studio.clip : nil,width:width)
                .equatable()
            Text(url.pathExtension.uppercased()).font(.caption.weight(.semibold)).frame(width: 36)
        }
        .padding(.horizontal, 12).frame(height: 47)
        .foregroundStyle(active ? Color.white : .primary)
        .background(active ? Color.accentColor : .clear, in: RoundedRectangle(cornerRadius: 7))
        .contentShape(Rectangle()).help(url.path)
        .onTapGesture { typing = false; studio.select(url) }
        .simultaneousGesture(TapGesture(count:2).onEnded { typing = false; studio.select(url,autoplay:true) })
        .contextMenu {
            Button("在访达中显示原件") { NSWorkspace.shared.activateFileViewerSelecting([url]) }.disabled(offline)
        }
    }

    private func subtitle(_ url: URL) -> String {
        let folder = url.deletingLastPathComponent().lastPathComponent
        guard let tags = studio.labels[url.path] else { return folder }
        return folder.hasSuffix(".info") ? tags : tags + "   /   " + folder
    }

    private var projectBar: some View {
        HStack(spacing: 9) {
            Button { typing = false; studio.chooseProject() } label: {
                Label(studio.project?.lastPathComponent ?? "选择项目", systemImage: "folder")
                    .lineLimit(1).truncationMode(.middle)
            }.disabled(studio.saving).help(studio.project?.path ?? "选择一个普通项目文件夹")
            if let saved = studio.saved {
                Text(saved.url.lastPathComponent).lineLimit(1).truncationMode(.middle)
                    .font(.caption).help(saved.url.path)
                Spacer(minLength: 0)
                Button("在访达中显示") { studio.reveal() }.buttonStyle(.link)
            } else {
                Spacer(minLength: 0)
                Text(studio.projectHint)
                    .font(.caption).foregroundStyle(.secondary).lineLimit(1)
            }
        }.padding(.horizontal, 16).frame(height: 42)
    }
}

struct Deck: View {
    @ObservedObject var studio: Studio
    let clip: Clip

    private func stamp(_ f: Int64?) -> String {
        f.map { clockText(Double($0) / clip.rate) } ?? "--:--.---"
    }

    var body: some View {
        VStack(spacing: 12) {
            HStack(spacing: 12) {
                Button { studio.toggle() } label: {
                    Image(systemName: studio.playing ? "pause.circle.fill" : "play.circle.fill")
                        .font(.system(size: 34)).foregroundStyle(Color.accentColor)
                }.buttonStyle(.plain).help("播放或暂停  空格")
                VStack(alignment: .leading, spacing: 2) {
                    Text(clip.url.lastPathComponent).font(.headline).lineLimit(1).truncationMode(.middle)
                    Text("\(Int(clip.rate)) Hz · " + (clip.channels == 1 ? "单声道" : "立体声") + " · WAV \(clip.bits) bit")
                        .font(.caption).foregroundStyle(.secondary).lineLimit(1)
                        .help("保存格式为 WAV，位深指输出文件")
                }
                Spacer(minLength: 0)
                Button { studio.stop() } label: { Image(systemName: "stop.fill") }.help("停止  P")
                Toggle(isOn: $studio.repeatOn) { Image(systemName: "repeat") }.toggleStyle(.button).help("循环试听")
                Button { studio.toggleZoom() } label: {
                    Image(systemName: studio.zoom == nil ? "plus.magnifyingglass" : "minus.magnifyingglass")
                }.help("放大选区或恢复全图")
            }
            Waveform(studio: studio, clip: clip).frame(height: 104)
                .help("单击定位，拖动选择片段。拖动入点和出点可调整范围。")
            HStack(spacing: 7) {
                Button("I") { studio.mark(true) }.help("标记入点")
                Text(stamp(studio.selection.first))
                Spacer(minLength: 1)
                Text(stamp(studio.cursor)).foregroundStyle(.orange).fontWeight(.semibold)
                Spacer(minLength: 1)
                Text(stamp(studio.selection.last))
                Button("O") { studio.mark(false) }.help("标记出点")
            }.font(.system(size: 12, design: .monospaced))
            HStack {
                Image(systemName: "speaker.wave.2").foregroundStyle(.secondary)
                Slider(value: $studio.volume, in: 0...1).frame(width: 87).help("仅调节试听音量")
                Spacer()
                Button("精确选段…") { studio.showEditor = true }.disabled(studio.saving).help("输入起止秒数  ⌘T")
                Button("清除选区") { studio.setRange(Region()) }.disabled(studio.selection.empty || studio.saving)
            }
            if let file = studio.saved {
                HStack {
                    Image(systemName: "arrow.up.and.down.and.arrow.left.and.right")
                    Text("拖出已存 WAV · " + String(format: "%.3f 秒", Double(file.frames) / file.rate))
                }.font(.headline).frame(maxWidth: .infinity).frame(height: 36)
                    .foregroundStyle(.white).background(Color.accentColor, in: RoundedRectangle(cornerRadius: 9))
                    .overlay { DragHandle(studio: studio, file: file.url) }
            } else {
                Button { studio.save() } label: {
                    Label(studio.saveLabel, systemImage: "square.and.arrow.down")
                        .font(.headline).frame(maxWidth: .infinity).frame(height: 22)
                }.controlSize(.large).buttonStyle(.borderedProminent)
                    .disabled(!studio.saveAllowed).help("保存独立 WAV 到当前项目  ⌘S")
            }
        }.padding(.horizontal, 17).padding(.vertical, 15)
    }
}
