import AVFoundation

// Own a single player. An old completion callback must never advance a new selection.
final class Audition {
    private let engine = AVAudioEngine()
    private let player = AVAudioPlayerNode()
    private var file: AVAudioFile?
    private var token = 0
    private var segment: Range<Int64> = 0..<0
    var volume: Float {
        get { player.volume }
        set { player.volume = min(1, max(newValue, 0)) }
    }
    var playhead: Int64 {
        guard let time = player.lastRenderTime, let t = player.playerTime(forNodeTime: time) else { return segment.lowerBound }
        return min(segment.upperBound, segment.lowerBound + max(0, t.sampleTime))
    }

    init() {
        engine.attach(player)
        volume = 0.65
    }

    func stop() {
        token += 1
        player.stop()
        if engine.isRunning { engine.stop() }
        file = nil
    }

    static func prepare(_ clip: Clip) throws -> AVAudioFile {
        try clip.verify()
        return try AVAudioFile(forReading: clip.pcmURL)
    }

    func play(_ clip: Clip, frames: Range<Int64>, prepared: AVAudioFile? = nil, finished: @escaping () -> Void) throws {
        stop()
        guard !frames.isEmpty, frames.lowerBound >= 0, frames.upperBound <= clip.frames else {
            throw AudioProblem("试听范围无效。")
        }
        let audio = try prepared ?? Self.prepare(clip)
        let output = engine.outputNode.inputFormat(forBus: 0)
        guard output.sampleRate > 0 && output.channelCount > 0 else {
            throw AudioProblem("未找到音频输出设备。请检查 Mac 的声音设置。")
        }
        engine.connect(player, to: engine.mainMixerNode, format: audio.processingFormat)
        engine.prepare()
        try engine.start()
        segment = frames
        file = audio
        let expected = token
        player.scheduleSegment(audio, startingFrame: frames.lowerBound, frameCount: UInt32(frames.count),
                               at: nil, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            DispatchQueue.main.async {
                guard let self, self.token == expected else { return }
                self.stop()
                finished()
            }
        }
        player.play()
    }
}
