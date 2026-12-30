import SwiftUI

struct LibraryBar: View {
    @ObservedObject var studio: Studio

    private var rangeTitle: String {
        guard let path = studio.scope else { return "全部位置" }
        return (path as NSString).lastPathComponent
    }

    private var reach: String {
        guard studio.total > 0 else { return "0 条" }
        if studio.total <= SoundPage.size { return "\(studio.total.formatted()) 条" }
        return "\(studio.offset + 1)–\(studio.offset + studio.files.count) / \(studio.total.formatted())"
    }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 9) {
                Menu {
                    Button("全部音效") { studio.chooseScope(nil) }
                    Divider()
                    ForEach(studio.scopes, id: \.path) { group in
                        Button(group.title) { studio.chooseScope(group.path) }.help(group.path)
                    }
                } label: {
                    Text(rangeTitle).lineLimit(1).truncationMode(.middle)
                }
                .frame(minWidth: 80, maxWidth: 150)
                .disabled(studio.scopes.isEmpty || studio.saving)
                .help(studio.scope ?? "按资料库或一级文件夹筛选")
                Spacer(minLength: 0)
                Text(reach).font(.callout).monospacedDigit().foregroundStyle(.secondary)
                    .lineLimit(1).fixedSize().help("每页 200 条，空格试听，上下键切换")
                Button { studio.turnPage(-1) } label: { Image(systemName: "chevron.left") }
                    .disabled(studio.offset == 0 || studio.querying || studio.saving).help("上一页")
                Button { studio.turnPage(1) } label: { Image(systemName: "chevron.right") }
                    .disabled(studio.offset + studio.files.count >= studio.total || studio.querying || studio.saving).help("下一页")
                Divider().frame(height: 15)
                if studio.scanning {
                    Button("暂停") { studio.cancelScan() }
                } else if studio.paused {
                    Button("继续") { studio.resumeScan() }
                } else {
                    Button { studio.rescan() } label: { Image(systemName: "arrow.clockwise") }
                        .disabled(studio.sources.isEmpty)
                        .help(studio.summary.isEmpty ? "刷新音效库  ⌘R" : "刷新音效库  ⌘R\n" + studio.summary)
                }
            }
            .controlSize(.small).padding(.horizontal, 16).frame(height: 36)
            if studio.scanning || studio.paused {
                HStack(spacing: 8) {
                    if studio.scanning { ProgressView().controlSize(.small) }
                    Text(studio.paused ? studio.summary : studio.scanTitle).lineLimit(1).truncationMode(.middle)
                    Spacer()
                    Text("检查 \(studio.progress.directories) 个目录  ·  更新 \(studio.progress.changed) 条")
                        .monospacedDigit().fixedSize()
                }.padding(.horizontal, 18).padding(.bottom, 8).font(.caption).foregroundStyle(.secondary)
            }
            if !studio.unavailable.isEmpty {
                HStack {
                    Image(systemName: "externaldrive.badge.xmark").foregroundStyle(.orange)
                    Text("\(studio.unavailable.count) 个位置离线，仍可搜索本机索引").lineLimit(1)
                    Spacer()
                    Button(studio.checkPending ? "检查中…" : "重连") { studio.checkAvailability(refresh: true) }
                        .buttonStyle(.link).disabled(studio.checkPending)
                        .help("先在访达连接原共享盘，再检查并刷新索引")
                }.font(.callout).padding(.horizontal, 16).frame(height: 31).background(Color.orange.opacity(0.09))
                    .help(studio.unavailable.sorted().prefix(5).joined(separator: "\n"))
            }
            Divider()
        }
    }
}
