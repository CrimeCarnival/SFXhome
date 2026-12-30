import Foundation

// Read-only acceptance checks against a large library snapshot, including both Eagle sources.
@main
struct CatalogChecks {
    static func main() async {
        guard CommandLine.arguments.count == 2 else { exit(2) }
        let folder = URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
        let index = LibraryIndex(location:folder.appendingPathComponent("Library-v1.sqlite3"))
        do {
            guard await index.hasStyles() else { throw AudioProblem("missing catalog") }
            var hits: [String:Int] = [:]
            for term in ["#SFX", "#BGM", "#Eagle", "#古风 #悬疑", "#脚步 #木质", "#footsteps #木质", "#雨声", "#待复核"] {
                let start = ProcessInfo.processInfo.systemUptime
                let page = try await index.page(term)
                hits[term] = page.count
                let ms = 1000*(ProcessInfo.processInfo.systemUptime-start)
                guard page.count > 0, page.urls.count == min(SoundPage.size,page.count),
                      page.labels.count == page.urls.count,
                      page.urls.allSatisfy({MediaSource.extensions.contains($0.pathExtension.lowercased())})
                else { throw AudioProblem("failed tag filter \(term)") }
                print(term,page.count,String(format:"%.1f ms",ms))
            }
            guard hits["#脚步 #木质"] == hits["#footsteps #木质"] else { throw AudioProblem("alias") }
            let sections = try await index.tagSections()
            if !sections.isEmpty {
                let bgm = Set(sections.filter { $0.kind=="BGM" }.flatMap(\.tags))
                let sfx = Set(sections.filter { $0.kind=="SFX" }.flatMap(\.tags))
                guard bgm.isDisjoint(with:sfx), bgm.contains("钢琴"), sfx.isSuperset(of:["脚步","木质","刀剑","转场"]) else {
                    throw AudioProblem("mixed vocabulary")
                }
                var query = TagSection.toggling("脚步",kind:"SFX",in:"#BGM #古风 #悬疑",sections:sections)
                query = TagSection.toggling("木质",kind:"SFX",in:query,sections:sections)
                guard query=="#SFX #脚步 #木质", TagSection.toggling("木质",kind:"SFX",in:query,sections:sections)=="#SFX #脚步"
                else { throw AudioProblem("menu combination") }
                for text in [query, "#SFX #刀剑 #挥动", "#BGM #古风 #悬疑", "#SFX #piano", "#piano #BGM"] {
                    let page = try await index.page(text)
                    let kind = text.contains("#BGM") ? "BGM" : "SFX"
                    guard page.count > 0, page.labels.values.allSatisfy({ $0.contains(kind+" · ") }),
                          page.labels.count == page.urls.count, page.versions.count == page.urls.count else {
                        throw AudioProblem("typed query \(text)")
                    }
                    print(text,page.count)
                }
                for text in ["#BGM #脚步", "#SFX #古风", "#SFX #爵士", "#BGM #SFX"] {
                    guard try await index.page(text).count==0 else { throw AudioProblem("wrong kind \(text)") }
                }
                print("PASS separate menu labels and typed aliases",bgm.count,sfx.count)
            }
            let first = try await index.page("#sfx")
            let second = try await index.page("#SFX",offset:200,selected:first.urls[0].path)
            guard second.keepsSelection, Set(first.urls).isDisjoint(with:second.urls) else { throw AudioProblem("pagination") }
            let candidates = try await index.page("#脚步 #木质")
            guard let sample = candidates.urls.first else { throw AudioProblem("missing scope sample") }
            let root = sample.deletingLastPathComponent().path
            let scoped = try await index.page("#脚步 #木质",scope:root)
            guard !scoped.urls.isEmpty, scoped.urls.allSatisfy({$0.path.hasPrefix(root+"/")}) else {
                throw AudioProblem("folder scope")
            }
            let miss = try await index.page("#nosuchstyle_zz",selected:first.urls[0].path)
            guard miss.count==0, !miss.keepsSelection else { throw AudioProblem("stale label result") }
            print("PASS local style queries, aliases, labels, page continuity and scope")
        } catch {
            print("FAIL \(error.localizedDescription)")
            exit(1)
        }
    }
}
