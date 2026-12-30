using System.IO;
using NAudio.Wave;
using SFXhome.Models;
using SFXhome.Services;

var temp = Directory.CreateTempSubdirectory("SFXhome-checks-");
Environment.SetEnvironmentVariable("TEMP", temp.FullName);
Environment.SetEnvironmentVariable("TMP", temp.FullName);
Console.WriteLine($"临时测试目录 {temp.FullName}");
var fx = new LibraryFolder { Path = temp.CreateSubdirectory("FX").FullName };
var fx2 = new LibraryFolder { Path = temp.CreateSubdirectory("FX2").FullName };
var child = new LibraryFolder { Path = temp.CreateSubdirectory(@"FX\雨").FullName };
var offline = new LibraryFolder { Path = Path.Combine(temp.FullName, "offline") };
var wav = Path.Combine(child.Path, "雨声.wav");
using (var writer = new WaveFileWriter(wav, new WaveFormat(8000, 16, 1)))
{
    writer.Write(new byte[8000], 0, 8000);
}
var scanner = new AudioScanner();
var failures = 0;
void Check(bool pass, string name)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass) failures++;
}

var tailPath = Path.Combine(temp.FullName, "末尾脉冲.wav");
using (var writer = new WaveFileWriter(tailPath, new WaveFormat(8000, 16, 1)))
{
    writer.Write(new byte[7998], 0, 7998);
    writer.WriteSample(0.9f);
}
var thumbnail = WaveformService.ReadPeaks(tailPath, 300);
var detailed = WaveformService.ReadPeaks(tailPath, 900);
Check(thumbnail.Count == 300 && detailed.Count == 900 && thumbnail[^1] > 0.85f && detailed[^1] > 0.85f,
    "列表和播放栏均包含不足整组的最后一帧");
var entries = new List<AudioItem>();
scanner.Scan([fx, child], entries);
Check(entries.Count == 1, "父子目录只收录一次");
if (entries.Count == 1)
{
    scanner.Scan([child, fx], entries);
    Check(entries.Count == 1 && entries[0].DurationSeconds == 0.5, "反序重扫并读取短音效时长");
    Check(entries[0].DurationText == "0:00.500" && AudioItem.FormatTime(3661) == "1:01:01", "短音效保留毫秒，长素材显示小时");
}

var sibling = new AudioItem { Path = Path.Combine(fx2.Path, "wind.wav") };
var saved = new AudioItem { Path = Path.Combine(offline.Path, "wind.wav"), IsFavorite = true, Tags = [new() { Name = "风" }] };
entries = [sibling, saved];
scanner.Scan([fx, offline], entries);
Check(entries.Contains(sibling) && sibling.Status == "available", "扫描 FX 不影响 FX2");
Check(entries.Contains(saved) && saved.Status == "missing" && saved.IsFavorite && saved.Tags.Single().Name == "风", "离线保留标签和收藏");
Directory.CreateDirectory(offline.Path);
File.Copy(wav, saved.Path);
scanner.Scan([offline], entries);
var restored = entries.Single(item => item.Path == saved.Path);
Check(restored.Status == "available" && restored.IsFavorite && restored.Tags.Count == 1, "重新连接后恢复可用且保留标注");
entries.Add(new AudioItem { Path = saved.Path.ToUpperInvariant(), Tags = [new() { Name = "场景" }] });
scanner.Scan([offline], entries);
Check(entries.Count(e => e.Path.Equals(saved.Path, StringComparison.OrdinalIgnoreCase)) == 1
    && restored.Tags.Count == 2 && restored.IsFavorite, "修复旧版重复路径并合并标注");

var exporter = new AudioSegmentExporter(temp.FullName);
var clip1 = exporter.ExportSelection(wav, 0.1, 0.2);
var clip2 = exporter.ExportSelection(saved.Path, 0.1, 0.3);
var clip3 = exporter.ExportSelection(wav, 0.1, 0.2);
var permanent = Path.Combine(temp.FullName, "选取片段.wav");
exporter.ExportSelection(wav, 0.1, 0.3, permanent);
bool refusedOverwrite = false;
try { exporter.ExportSelection(wav, 0, 0.5, permanent); } catch (IOException) { refusedOverwrite = true; }
using (var reader = new WaveFileReader(permanent))
    Check(refusedOverwrite && Math.Abs(reader.TotalTime.TotalSeconds - 0.2) < 0.001, "另存选区时长正确且同名文件不被覆盖");
Check(new[] { clip1, clip2, clip3 }.Distinct().Count() == 3 && File.Exists(clip1) && File.Exists(clip2) && File.Exists(clip3),
    "同一秒内反复导出片段不覆盖");
var unrelated = Path.Combine(exporter.SegmentFolder, "wind_sfx-original.wav");
var legacy = Path.Combine(temp.FullName, "segments", "wind.wav");
File.Copy(wav, unrelated);
File.Copy(wav, legacy);
Check(exporter.ClearCache() == 3 && File.Exists(legacy) && File.Exists(unrelated) && File.Exists(wav)
    && File.Exists(permanent), "仅清理本次测试生成的临时片段");

var corruptStore = new AppStore(temp.CreateSubdirectory("corrupt").FullName);
var corruptPath = Path.Combine(corruptStore.DataFolder, "sfxhome-data.json");
File.WriteAllText(corruptPath, "{broken");
bool rejected = false, blocked = false;
try { corruptStore.Load(); } catch (InvalidDataException) { rejected = true; }
try { corruptStore.Save(new AppData()); } catch (InvalidOperationException) { blocked = true; }
Check(rejected && blocked && File.ReadAllText(corruptPath) == "{broken", "损坏索引保留原文并阻止写入");

var ui = new Thread(() => WindowChecks.Run(temp, Check));
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();
return failures == 0 ? 0 : 1;
