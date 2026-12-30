import SwiftUI

// Isolate the row state so a decoded thumbnail never invalidates the whole 200-row page.
struct RowWave: View, Equatable {
    let url: URL
    let version: WaveVersion?
    let cache: WaveCache
    let active: Bool
    let offline: Bool
    let deferRead: Bool
    let track: Int
    let clip: Clip?
    let width: CGFloat

    @State private var wave: MiniWave?
    @State private var failed = false

    private struct Request: Equatable {
        let url: URL
        let version: WaveVersion?
        let active: Bool
        let offline: Bool
        let paused: Bool
        let track: Int
        let count: Int
    }

    private var request: Request {
        Request(url:url,version:clip.map { WaveVersion($0.stamp) } ?? version,active:active,offline:offline,
                paused:deferRead,track:track,count:clip?.peaks.count ?? 0)
    }

    static func ==(lhs: Self, rhs: Self) -> Bool {
        lhs.request == rhs.request && lhs.width == rhs.width
    }

    private var length: String {
        guard let seconds = clip?.duration ?? wave?.seconds else { return "—" }
        if seconds >= 60 {
            let total = Int(seconds.rounded())
            return String(format:"%d:%02d",total/60,total%60)
        }
        return String(format:seconds < 1 ? "%.2f s" : "%.1f s",seconds)
    }

    private var hint: String {
        if let wave { return wave.sampled ? "抽样波形，选择后读取完整波形" : "整条音频的峰值波形" }
        if offline { return "离线，尚无可用波形" }
        return failed ? "无法生成小波形，点选文件查看详情" : "正在准备波形"
    }

    var body: some View {
        HStack(spacing: 9) {
            ZStack {
                if let wave {
                    Canvas { context,size in
                        let bars = max(1,min(wave.peaks.count,Int(size.width / 2)))
                        let step = size.width / CGFloat(bars)
                        let center = size.height / 2
                        let maximum = max(0.03,wave.peaks.max() ?? 0)
                        var path = Path()
                        for b in 0..<bars {
                            let lo = b * wave.peaks.count / bars
                            let hi = (b+1) * wave.peaks.count / bars
                            let value = wave.peaks[lo..<hi].max() ?? 0
                            let h = max(0.55,CGFloat(pow(value / maximum,0.72)) * (center-1))
                            let x = (CGFloat(b) + 0.5) * step
                            path.addRect(CGRect(x:x-0.7,y:center-h,width:1.4,height:h*2))
                        }
                        let ink = active ? Color.white : offline ? Color.secondary : Color.accentColor
                        context.fill(path,with:.color(ink.opacity(active ? 1 : 0.82)))
                    }
                } else if failed {
                    Image(systemName:"waveform.slash").foregroundStyle(.secondary)
                } else {
                    Capsule().fill((active ? Color.white : .secondary).opacity(0.2)).frame(height:1)
                }
            }
            .frame(width:width,height:30).help(hint)
            Text((wave?.sampled == true ? "≈ " : "") + length)
                .font(.system(size:11,weight:.medium).monospacedDigit())
                .foregroundStyle(active ? Color.white : .secondary)
                .frame(width:45,alignment:.trailing).lineLimit(1).minimumScaleFactor(0.8)
                .help(hint)
        }
        .accessibilityElement(children:.ignore)
        .accessibilityLabel("\(hint)，\(length)")
        .task(id:request,priority:.utility) { await fill(request) }
    }

    @MainActor private func fill(_ item: Request) async {
        failed = false
        if let clip, !clip.peaks.isEmpty, !deferRead {
            wave = MiniWave.reduced(clip.peaks,seconds:clip.duration)
            return
        }
        guard let version = item.version else { wave = nil; return }
        let local = await cache.thumbnail(url,version:version,track:track)
        guard !Task.isCancelled else { return }
        wave = local
        guard !offline, !deferRead, !active else { return }
        if let local, !local.sampled || MiniWave.needsSampling(seconds:local.seconds, bytes:version.bytes) { return }
        do {
            try await Task.sleep(nanoseconds:220_000_000)
            try Task.checkCancellation()
            let result = try await cache.reader.read(url,version:version)
            try Task.checkCancellation()
            wave = result
            await cache.store(result,url:url,version:version)
        } catch { if !Task.isCancelled, local == nil { failed = true } }
    }
}
