import Foundation

// Optional catalog pass. Keep the playback scanner isolated from Eagle internals.
// List directory entries and cached attributes only. Never resolve or follow library symlinks.
struct Entry: Encodable {
    let path: String
    let bytes: Int
    let modified: Double
}

let formats: Set<String> = ["wav","wave","bwf","aif","aiff","aifc","mp3","flac","m4a","aac","caf","mp4","m4v","mov",
                           "ogg","oga","opus","wma","ape","wv","ac3","m4b","au","snd","aiffl","alac","amr","mp2","mka","mpc","dsf","dff","tta"]
let fm = FileManager.default
guard CommandLine.arguments.count == 3 else { print("Inventory SOURCE NEW_DIRECTORY"); exit(2) }
let base = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
let dest = URL(fileURLWithPath: CommandLine.arguments[2], isDirectory: true)
try fm.createDirectory(at:dest,withIntermediateDirectories:false)
let keys: Set<URLResourceKey> = [.isSymbolicLinkKey,.isDirectoryKey,.isRegularFileKey,.fileSizeKey,.contentModificationDateKey]

func list(_ url: URL) throws -> [URL] {
    try fm.contentsOfDirectory(at:url,includingPropertiesForKeys:Array(keys),options:.skipsHiddenFiles)
}

let eagle = base.appendingPathComponent("Eagle",isDirectory:true)
var libraries: [String:[String]] = [:]
if fm.fileExists(atPath:eagle.path), try eagle.resourceValues(forKeys:keys).isSymbolicLink != true {
    for lib in try list(eagle) where lib.pathExtension.lowercased() == "library" {
        let v = try lib.resourceValues(forKeys:keys)
        guard v.isDirectory == true, v.isSymbolicLink != true else { continue }
        let images = lib.appendingPathComponent("images",isDirectory:true)
        guard try images.resourceValues(forKeys:keys).isSymbolicLink != true else { continue }
        var ids = Set<String>()
        for item in try list(images) where item.pathExtension == "info" {
            let info = try item.resourceValues(forKeys:keys)
            if info.isDirectory == true && info.isSymbolicLink != true {
                ids.insert(item.deletingPathExtension().lastPathComponent)
            }
        }
        print(lib.lastPathComponent,ids.count); fflush(stdout)
        libraries[lib.path] = ids.sorted()
    }
}
let encoder = JSONEncoder()
try encoder.encode(libraries).write(to:dest.appendingPathComponent("libraries.json"), options:.withoutOverwriting)
var media = [Entry]()
var other: [String:Int] = [:]
var pending = [base]
while let dir = pending.popLast() {
    try autoreleasepool {
        for child in try list(dir) {
            let v = try child.resourceValues(forKeys:keys)
            guard v.isSymbolicLink != true else { continue }
            let ext = child.pathExtension.lowercased()
            if v.isDirectory == true {
                if !["library","app","bundle","framework","fcpbundle","fcpcache","fcpbackup","photoslibrary","band","logicx"].contains(ext)
                    && !["@eadir","#recycle","$recycle.bin"].contains(child.lastPathComponent.lowercased()) {
                    pending.append(child)
                }
            } else if v.isRegularFile == true, formats.contains(ext), let size = v.fileSize, let date = v.contentModificationDate {
                media.append(Entry(path:child.path,bytes:size,modified:date.timeIntervalSince1970))
            } else { other[ext,default:0] += 1 }
        }
    }
}
try encoder.encode(media).write(to:dest.appendingPathComponent("ordinary.json"),options:.withoutOverwriting)
print("ordinary",media.count,"other extensions",other.sorted(by:{$0.value > $1.value}).prefix(40))
