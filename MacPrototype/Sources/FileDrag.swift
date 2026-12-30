import AppKit
import SwiftUI

struct DragHandle: NSViewRepresentable {
    let studio: Studio
    let file: URL

    func makeNSView(context: Context) -> DragSource {
        let view = DragSource()
        view.studio = studio
        return view
    }
    func updateNSView(_ view: DragSource, context: Context) {
        view.file = file
        view.toolTip = "拖到时间线，或单击在访达中显示\n" + file.path
        view.setAccessibilityLabel("拖出已存 WAV，" + file.lastPathComponent)
    }
}

final class DragSource: NSView, NSDraggingSource {
    weak var studio: Studio?
    var file: URL?
    private var start: NSPoint?

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .openHand) }
    override func mouseDown(with event: NSEvent) { start = event.locationInWindow }
    override func mouseUp(with event: NSEvent) {
        if start != nil { studio?.reveal() }
        start = nil
    }
    override func mouseDragged(with event: NSEvent) {
        guard let start, hypot(start.x-event.locationInWindow.x, start.y-event.locationInWindow.y) > 2,
              let studio, let url = studio.verifiedFile(), url == file else { return }
        self.start = nil
        studio.stop()
        // Hand AppKit a real file URL, never a promise, Data blob or the source recording.
        let item = NSDraggingItem(pasteboardWriter: url as NSURL)
        let icon = NSWorkspace.shared.icon(forFile: url.path)
        let p = convert(event.locationInWindow, from: nil)
        item.setDraggingFrame(NSRect(x:p.x-20, y:p.y-20, width:40, height:40), contents: icon)
        beginDraggingSession(with: [item], event: event, source: self)
    }
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        context == .outsideApplication ? .copy : []
    }
}
