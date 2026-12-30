# 由本地 Agent 查找配乐和音效

在本次测试 Mac 上，Codex 的 **sfxhome-local** 技能和命令行脚本共用本机标签快照。新会话可用 `$sfxhome-local` 指定技能，其他有本机权限的 Agent 可以直接运行脚本。无需启动 SFXhome、联网或登录。查询工具只用 Python 3 标准库。

给制作 Agent 的示例需求可以是“在 SFXhome 找 5 条古风、悬疑的铺底配乐，再找木板脚步、远雷和雨声。查重，列出来源和在线路径，把需要复核的单列”。

```bash
tool="$HOME/Library/Application Support/SFXhome-Mac/sfxhome.py"
python3 "$tool" --stats
python3 "$tool" --kind BGM --list-tags
python3 "$tool" --kind SFX --list-tags
python3 "$tool" --kind BGM --tag 古风 --tag 悬疑 --playable --limit 5
python3 "$tool" --kind SFX --tag footsteps --tag 木质 --tag 运动鞋 --playable --no-review --limit 5 --check
python3 "$tool" --kind SFX --tag 环境 --query "雨" --source eagle --limit 5
python3 "$tool" --kind SFX --tag 编号素材 --review --all-copies --limit 5
```

| 需求 | 参数和返回值 |
| --- | --- |
| 先选类型 | 音乐用 `--kind BGM`，音效用 `--kind SFX`。加 `--list-tags` 查看该类的分组、正式标签和路径数。省略类型可列出两套标签 |
| 在同一类型内组合标签 | 重复 `--tag`，或用 `--tag "古风 悬疑"`。支持中英文别名。比如 `--tag piano` 在音乐中查钢琴，在音效中查键盘采样。要搜原标签、曲目说明、抽测词、文件名和目录可用 `--query`，多个词都须命中 |
| 限定来源 | `--source ordinary`、`eagle`、`eagle-bgm`、`eagle-sfx`。来源指存储位置，实际类型按 `--kind BGM` 或 `--kind SFX` 筛选 |
| 翻页和候选复查 | `--limit 10 --offset 10`，每次最多 200 条。默认折叠疑似重复，`--all-copies` 展开。可用 `--no-review` 排除待复核项，或 `--review` 集中复查 |
| 检查文件 | 默认完全离线，`--check` 才会查询候选及副本在原盘上的大小和时间，返回 available、changed 或 unavailable。网络磁盘无响应时此选项可能需要等待 |
| 适配播放器 | `--playable` 限定 Mac 支持的扩展名，并排除抽测已知不可读的条目。文件实际能否解码仍以试听为准。WMA、OGG、APE 只在 Agent 清单收录 |
| 读取时长 | `seconds` 是 Eagle 有记录的完整时长，未知为空。`--min-seconds` 会排除未知时长。`measurement.seconds` 仅为抽测区间时长 |

**如何判断候选。** `path` 是本地工具可打开的原路径。`kind` 表示音乐或音效，`tags` 只列该类的正式标签，`tag_groups` 按菜单类别展示。`original_tags` 和 `folders` 保留 Eagle 中的线索，`description` 可包含光盘曲目说明。`basis` 列出分类依据，`quality` 表示主要线索或待确认原因。`review` 为真时请先试听。原路径变动时，检查 `copies` 后核实，避免自动替换剪辑项目已用文件。所有原件保持只读，交付 FCP 时仍存独立 WAV。

**证据和边界。** 音乐按情绪、题材、曲风和乐器等筛选。音效按声源、动作、材质和场所等筛选。制作素材中的鼓点循环和单音采样通常归 SFX。整盘只有综合说明时使用保守分类，标为待复核。来源和复核状态是独立条件。可查阅[完整标签表与实测结果](../音乐与音效标签.md)。`credit_hint` 为真表示目录有署名提示。没有提示时同样要核对许可。

- 对描述不足的文件，用 FFmpeg 读取开头最多 16 秒的单声道样本。NumPy 计算频谱重心、有效帧响度跨度和节奏周期性。该段的音色和节奏描述单独放在 `measurement.tags`，可用 `--query` 查找。抽测不能替代完整试听或直接确定曲风、情绪和精确速度。流程不保留解码音频。
- 先按字节数找候选。16 KiB 以内读取全文，较大的文件读取开头、内部三处和末尾各 2 KiB，计算 SHA-256。抽样内容过于单一时不合并。`match=sample` 只表示抽样相同，`full` 表示读完了整个文件。组内优先展示符合条件的普通目录文件。同一音效不同编码可能分成多组。索引不会移动、合并或删除文件。
- 本次接入普通目录和两个 Eagle 库。保持原有 Eagle 文件及标签不变。跳过隐藏目录、回收站、符号链接、无媒体条目和已标记删除的条目。压缩包内容不展开。原盘、旧项目、授权文件及 Mac 本地数据库都应自行保留，应用压缩包不包含这些私有数据。

仓库中不含本机私有标签库。可以直接用 `python3 -B MacPrototype/Agent/sfxhome.py --db 数据库路径` 查询自己生成的快照。若只想测试分类规则，可运行 `python3 -B MacPrototype/Tests/check-effects.py`，无需素材盘。

## 重建一份独立快照

仅在需要给新增素材重新分类时运行。普通库的 **⌘R** 只刷新常规索引。重建用 Python 3.9 以上、Swift 命令行工具、FFmpeg 和 NumPy。先把 `root` 改成实际素材目录。从仓库根目录执行以下命令会创建全新的临时工作目录。耗时大头是 NAS 上逐条读取 Eagle 元数据、抽测和比对副本。

```bash
set -e
umask 077
root="/Volumes/Media/SoundLibrary"
dir="$(mktemp -d /private/tmp/SFXhome-tags.XXXXXXXX)"
echo "$dir"
agent=MacPrototype/Agent
swiftc -O -module-cache-path "$dir/modules" "$agent/Inventory.swift" -o "$dir/inventory"
"$dir/inventory" "$root" "$dir/input"
python3 -B "$agent/eagle.py" "$dir/input"
python3 -B "$agent/features.py" "$root" "$dir/input/ordinary.json" "$dir/ordinary-features.jsonl"
python3 -B "$agent/features.py" "$root" "$dir/input/eagle.jsonl" "$dir/eagle-features.jsonl"
python3 -B "$agent/fingerprints.py" "$dir/signatures.jsonl" "$dir/input/ordinary.json" "$dir/input/eagle.jsonl"
python3 -B "$agent/catalog.py" "$dir/Catalog-v2.sqlite3" "$root" "$dir/input/ordinary.json" "$dir/input/eagle.jsonl" \
    --features "$dir/ordinary-features.jsonl" "$dir/eagle-features.jsonl" --fingerprints "$dir/signatures.jsonl"
python3 -B "$agent/sfxhome.py" --db "$dir/Catalog-v2.sqlite3" --stats
# 以下验收针对同时包含两个 Eagle 来源、普通文件、重复副本和指定标签的大型测试库
bash MacPrototype/Tests/check-catalog.sh "$dir"
```

重建后检查 `skipped.jsonl`、来源数量和候选样本。若出现网络错误，先核对遗漏范围，保留旧库。可以用 `--db` 直接试用新快照。以上命令不会替换本机已安装的数据库。

Mac 0.3.2 和现有的 `sfxhome.py` 在 `~/Library/Application Support/SFXhome-Mac/` 下优先读取 `Catalog-v2.sqlite3`，缺少该文件时兼容旧库 `Catalog-v1.sqlite3`。旧库没有两套分组与按类型区分的别名。本机已保留更新前的 `sfxhome-v1.py`。如需对照旧版，可在当前查询后加 `--db "$HOME/Library/Application Support/SFXhome-Mac/Catalog-v1.sqlite3"`。
