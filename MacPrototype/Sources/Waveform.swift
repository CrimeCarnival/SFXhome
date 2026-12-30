import SwiftUI
import AppKit

struct Waveform: View {
    @ObservedObject var studio: Studio
    let clip: Clip
    private var visible: Range<Int64> { studio.zoom ?? 0..<clip.frames }

    var body: some View {
        GeometryReader { proxy in
            let width = proxy.size.width
            let height = proxy.size.height
            let span = visible
            let position = { (frame: Int64) in
                CGFloat(frame - span.lowerBound) / CGFloat(span.count) * width
            }
            let a = studio.selection.first
            let b = studio.selection.last
            ZStack(alignment: .topLeading) {
                RoundedRectangle(cornerRadius: 9).fill(Color.primary.opacity(0.05))
                if let a, let b {
                    Rectangle().fill(Color.blue.opacity(0.20))
                        .frame(width: max(1, position(b) - position(a))).offset(x: position(a))
                }
                Canvas { context, size in
                    guard !clip.peaks.isEmpty else { return }
                    let mid = size.height / 2
                    let bars = max(1, Int(size.width / 2))
                    let scale = Double(clip.peaks.count) / Double(clip.frames)
                    let f = Double(span.count) / Double(bars)
                    var base = Path()
                    var cut = Path()
                    for index in 0..<bars {
                        let instant = Double(span.lowerBound) + Double(index) * f
                        let start = min(clip.peaks.count - 1, Int(instant * scale))
                        let end = min(clip.peaks.count, max(start + 1, Int(((instant + f) * scale).rounded(.up))))
                        let peak = CGFloat(clip.peaks[start..<end].max() ?? 0)
                        let half = max(0.7, mid * min(1, peak) * 0.96)
                        let x = (CGFloat(index) + 0.5) * size.width / CGFloat(bars)
                        let rect = CGRect(x: x - 0.75, y: mid - half, width: 1.5, height: 2 * half)
                        if let a, let b, instant >= Double(a), instant < Double(b) { cut.addRect(rect) }
                        else { base.addRect(rect) }
                    }
                    context.fill(base, with: .color(.secondary.opacity(0.8)))
                    context.fill(cut, with: .color(.blue))
                }
                .equatableCanvas(url: clip.url, stamp: clip.stamp, span: span, cut: studio.selection)
                .id(clip.peaks.count)
                if studio.preparingWave {
                    Text(clip.peaks.isEmpty ? "正在绘制波形，可先试听" : "正在细化波形")
                        .font(.caption).foregroundStyle(.secondary)
                        .padding(6).background(.regularMaterial,in:RoundedRectangle(cornerRadius:5))
                        .padding(5).allowsHitTesting(false)
                }
                Rectangle().fill(.orange).frame(width: 1.5).offset(x: position(studio.cursor))
                if let a, a >= span.lowerBound, a <= span.upperBound { marker("I", position(a), width, height) }
                if let b, b >= span.lowerBound, b <= span.upperBound { marker("O", position(b), width, height) }
            }
            .clipShape(RoundedRectangle(cornerRadius: 9))
            .overlay { WaveInput(studio:studio, source:clip.pcmURL, span:span) }
            .accessibilityLabel("波形，单击定位，拖动选段")
        }
    }

    private func marker(_ title: String, _ x: CGFloat, _ w: CGFloat, _ h: CGFloat) -> some View {
        ZStack(alignment: .topLeading) {
            Rectangle().fill(Color.blue).frame(width: 2, height: h).offset(x: x-1)
            Text(title).font(.system(size: 10, weight: .bold, design: .monospaced))
                .foregroundStyle(.white).frame(width: 15, height: 16).background(.blue, in: RoundedRectangle(cornerRadius: 3))
                .offset(x: min(w-15, max(0, x-7.5)))
        }
    }
}

// Keep the same mouse target while the preview is replaced by detailed peaks.
private struct WaveInput: NSViewRepresentable {
    let studio: Studio
    let source: URL
    let span: Range<Int64>

    func makeNSView(context: Context) -> Surface { Surface() }
    func updateNSView(_ view: Surface, context: Context) {
        view.studio = studio
        if view.source != source || view.span != span { view.start = nil }
        view.source = source
        view.span = span
    }

    final class Surface: NSView {
        weak var studio: Studio?
        var source: URL?
        var span: Range<Int64> = 0..<1
        var start: CGFloat?
        private var anchor: Int64 = 0
        private var dragged = false
        override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
        override var mouseDownCanMoveWindow: Bool { false }
        override func resetCursorRects() { addCursorRect(bounds,cursor:.crosshair) }

        private func sample(_ x: CGFloat) -> Int64 {
            let fraction = min(1, max(0, x / max(1, bounds.width)))
            return span.lowerBound + Int64((fraction * CGFloat(span.count)).rounded())
        }
        override func mouseDown(with event: NSEvent) {
            start = nil
            guard let studio, !studio.saving, studio.clip?.pcmURL == source else { return }
            window?.makeFirstResponder(nil)
            let x = convert(event.locationInWindow,from:nil).x
            start = x
            dragged = false
            anchor = sample(x)
            if let a = studio.selection.first, let b = studio.selection.last {
                let scale = bounds.width / CGFloat(span.count)
                let left = abs(x - CGFloat(a-span.lowerBound)*scale)
                let right = abs(x - CGFloat(b-span.lowerBound)*scale)
                if min(left,right) < 7 { anchor = left <= right ? b : a }
            }
        }
        override func mouseDragged(with event: NSEvent) { apply(event,finished:false) }
        override func mouseUp(with event: NSEvent) {
            apply(event,finished:true)
            start = nil
        }
        private func apply(_ event: NSEvent, finished: Bool) {
            guard let start, let studio, !studio.saving, studio.clip?.pcmURL == source else { return }
            let x = convert(event.locationInWindow,from:nil).x
            let frame = sample(x)
            if dragged || abs(x-start) > 2 {
                dragged = true
                if frame != anchor { studio.setRange(Region(first:min(anchor,frame),last:max(anchor,frame))) }
            } else if finished { studio.seek(frame) }
        }
    }
}

// The playhead changes every frame. Redraw the peaks only after a resize or an edit.
private struct PeakLayer<Content: View>: View, Equatable {
    let url: URL
    let stamp: FileStamp
    let span: Range<Int64>
    let cut: Region
    let content: Content
    var body: some View { content }
    static func == (lhs: Self, rhs: Self) -> Bool {
        lhs.url == rhs.url && lhs.stamp == rhs.stamp && lhs.span == rhs.span && lhs.cut == rhs.cut
    }
}
private extension View {
    func equatableCanvas(url: URL, stamp: FileStamp, span: Range<Int64>, cut: Region) -> some View {
        PeakLayer(url: url, stamp: stamp, span: span, cut: cut, content: self).equatable()
    }
}

struct RangeEditor: View {
    @ObservedObject var studio: Studio
    let clip: Clip
    @State private var first = ""
    @State private var last = ""
    @State private var error = false
    @FocusState private var firstFocus: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text("精确选段").font(.title2.bold())
            Text("单位为秒，原音频长 " + clockText(clip.duration)).foregroundStyle(.secondary)
            HStack {
                Text("入点")
                TextField("0.000", text: $first).focused($firstFocus)
                Text("出点")
                TextField("结束时间", text: $last)
            }.textFieldStyle(.roundedBorder).monospacedDigit()
            if error { Text("请确认入点早于出点，且在音频范围内。").foregroundStyle(.red) }
            HStack {
                Spacer()
                Button("取消") { studio.showEditor = false }.keyboardShortcut(.cancelAction)
                Button("应用选区") {
                    guard let a = Double(first), let b = Double(last), a >= 0, b <= clip.duration + 0.0005,
                          a < b, clip.frame(a) < clip.frame(b) else { error = true; return }
                    if let zoom = studio.zoom, clip.frame(a) < zoom.lowerBound || clip.frame(b) > zoom.upperBound {
                        studio.toggleZoom()
                    }
                    studio.setRange(Region(first: clip.frame(a), last: clip.frame(b)))
                    studio.showEditor = false
                }.keyboardShortcut(.defaultAction)
            }
        }.padding(22).frame(width: 370)
        .onAppear {
            first = String(format: "%.3f", Double(studio.selection.first ?? 0) / clip.rate)
            last = String(format: "%.3f", Double(studio.selection.last ?? clip.frames) / clip.rate)
            firstFocus = true
        }
    }
}
