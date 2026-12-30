import Foundation

private func now() -> Double { ProcessInfo.processInfo.systemUptime }
private func report(_ line: String) { print(line); fflush(stdout) }

private actor Measurements {
    var first = true
    var last: Double = 0
    func track(_ counts: ScanProgress, since: Double, index: LibraryIndex) async {
        let elapsed = now()-since
        if first && counts.inspected > 0 {
            first = false
            if let page = try? await index.page() {
                report("first available \(page.count) records at \(now()-since) seconds")
            }
        }
        if elapsed - last >= 12 {
            last = elapsed
            let then = now()
            let matches = try? await index.page("雨")
            report("t=\(Int(elapsed)) folders=\(counts.directories) visited=\(counts.inspected) changed=\(counts.changed) cached=\(counts.reused) rainHits=\(matches?.count ?? -1) queryMs=\(Int(1000*(now()-then)))")
        }
    }
}

@main
struct LibraryBench {
    static func main() async {
        let args = CommandLine.arguments
        guard args.count >= 3 else { print("LibraryBench DB_PATH DIRECTORY [--deep | --query]"); exit(2) }
        do {
            let start = now()
            let store = LibraryIndex(location: URL(fileURLWithPath: args[1], isDirectory: false))
            let cached = try await store.page()
            report("local open \(cached.count) results, first \(cached.urls.count) rows in \(1000*(now()-start))ms")
            if !args.contains("--query") {
                let root = try LibraryScan.resolve(URL(fileURLWithPath: args[2],isDirectory:true))
                let samples = Measurements()
                let begin = now()
                let result = try await LibraryScan.run(root, index:store, deep:args.contains("--deep")) { stats in
                    await samples.track(stats, since:begin,index:store)
                }
                report("scan \(now()-begin) seconds \(result)")
            }
            let page = try await store.page()
            report("total \(page.count), shown \(page.urls.count)")
            for scope in try await store.scopes() {
                let p = try await store.page(scope:scope.path)
                report("scope \(scope.title) \(p.count)")
            }
            let terms = ["转场","脚步","雨","rain","hit","whoosh","鼓","钢琴","古风","悬疑","企业","紧张","落","云","音效","环境","song","fx","门","恐怖"]
            var times = [Double](), hits = [Int]()
            for i in 0..<100 {
                let begin = now()
                let matches = try await store.page(terms[i%terms.count])
                times.append((now()-begin)*1000)
                hits.append(matches.count)
            }
            times.sort()
            report("queries 100 p50=\(times[49])ms p95=\(times[94])ms max=\(times[99])ms. counts \(hits.prefix(20))")
            guard hits.allSatisfy({$0 >= 0}), hits.suffix(20).elementsEqual(hits.prefix(20)) else { exit(1) }
        } catch {
            report("ERROR \(error)")
            exit(1)
        }
    }
}
