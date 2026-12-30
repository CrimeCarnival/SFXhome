# SFXhome mac 复现方案

> Mac 0.3.2 增加「音乐」和「音效」两个筛选菜单。两套标签已用于现有本地 Agent，普通目录和 Eagle 来源都保留。见[完整标签表与复核范围](MacPrototype/音乐与音效标签.md)及[查询示例](MacPrototype/Agent/README.md)。

> Mac 0.3.1 在列表中显示小波形和时长。常用格式可以先试听，详细波形在后台读取。[波形与加载实测](MacPrototype/波形与加载验证.md)记录了真实共享盘文件的分段计时、缓存策略和适用范围。

> Mac 0.3.0 延续现有 Swift 原型，加入本机 SQLite 索引、可暂停的分批扫描、分页检索和素材盘掉线保护。[大库验证](MacPrototype/大型音效库验证.md)记录了普通库与两个 Eagle 库的不同收录规则。[Agent 查询](MacPrototype/Agent/README.md)可按情绪、风格、动作、音色组合选材。

> Mac 0.2.2 增加了 MP3、FLAC、M4A、AAC、CAF 和 MP4、M4V、MOV 的音轨读取及切换。参见[当前操作说明](MacPrototype/README.md)与[格式测试结果](MacPrototype/格式验证.md)。

> 2026-12-30 进展。按 [Mac 产品计划](SFXhome-Mac产品计划.md) 开发的首轮原生音频原型位于 [MacPrototype](MacPrototype/README.md)。在本机 Final Cut Pro 11.0 测过两种导入方式，详见 [验证记录](MacPrototype/验证记录.md)。下文保留此前的迁移方案供参考。

## 1. 文档目标

这份文档用于指导把当前 C# + WPF 版 SFXhome 在 macOS 上复现出来。这里的“复现”不是简单换一套界面，而是要尽量保留 Windows 版已有的功能、数据结构、操作习惯和使用逻辑。

当前 Windows 主版本已经整理到 `CSharp-WPF/` 目录，基于 `CSharp-WPF/SFXhome.csproj`、`MainWindow.xaml`、`MainWindow.xaml.cs`、`Models/` 和 `Services/` 实现。WPF 本身不能直接在 macOS 上运行，所以 mac 版需要换跨平台外壳和音频底层。

## 2. 推荐技术路线

建议优先使用 Tauri 2 + Web 前端 + Rust 后端复现 mac 版。

原因：

- 仓库里已经有 `Tauri/` 目录，包含前端页面、Rust 命令、SQLite 数据库、扫描、波形和播放相关雏形。
- Tauri 可以同时支持 macOS 和 Windows，后续如果需要也能继续做跨平台版本。
- Rust 后端适合处理文件扫描、SQLite、音频元数据、波形计算和导出这类本地任务。
- Web 前端更容易在 macOS 上复刻 WPF 的列表、标签、波形、弹窗和右键菜单。

不建议继续尝试让 WPF 直接跑在 macOS 上，因为 WPF 依赖 Windows 桌面技术。除非改成 Avalonia、Uno Platform 或 MAUI，否则 C# 界面层无法原样跨平台。

可选方案对比：

| 方案 | 适合程度 | 说明 |
| --- | --- | --- |
| Tauri 2 + Rust + Web | 推荐 | 仓库已有基础，体积轻，适合本地音频管理软件 |
| Avalonia + C# | 可选 | 更接近 WPF 思路，但需要重写 XAML 和替换 NAudio |
| Electron + Node | 可选 | 开发快，但体积较大，不符合当前轻量方向 |
| .NET MAUI | 不优先 | 桌面复杂列表和波形交互不如 Tauri/Avalonia 灵活 |

## 3. mac 版需要保留的功能范围

mac 版应以当前 WPF 版为功能基准，至少保留以下能力。

### 3.1 音频库管理

需要支持：

- 添加一个或多个本地文件夹作为音频库。
- 显示音频库名称、路径、创建时间和最后扫描时间。
- 重新扫描全部音频库。
- 重新扫描某一个选中的目录。
- 从索引中删除目录，但不删除用户原始音频文件。
- 在 Finder 中打开目录。

对应 Windows 版逻辑：

- `Models/LibraryFolder.cs`
- `Services/AudioScanner.cs`
- `MainWindow.xaml.cs` 中的添加、扫描、目录树刷新、目录右键菜单逻辑

mac 版实现建议：

- 后端用 Rust `walkdir` 递归扫描目录。
- 前端通过 Tauri `dialog` 插件选择文件夹。
- 打开目录使用 Tauri opener 或 macOS `open` 等价能力。
- 删除目录时只删除索引和关联音频记录，不碰原文件。

### 3.2 音频文件扫描与索引

需要支持：

- 默认识别 `.wav`、`.mp3`、`.flac`、`.aiff`、`.aif`。
- 支持在设置里增加或删除可识别的音频后缀。
- 扫描时读取文件名、路径、格式、大小、修改时间、时长、采样率、声道数和状态。
- 文件不存在时标记为丢失或从当前扫描结果中清理。
- 扫描完成后显示新增、更新、删除或丢失、错误数量。

对应 Windows 版逻辑：

- `Services/AudioScanner.cs`
- `Services/WaveformService.cs`
- `Models/AudioItem.cs`
- `Models/AppSettings.cs`

mac 版实现建议：

- 使用 Rust `symphonia` 读取音频元数据和解码波形。
- 数据库存储建议使用 SQLite，比 JSON 更适合大量音频索引和搜索。
- 需要保留和 Windows 版一致的状态语义：`available` 表示可用，`missing` 表示丢失。
- 路径比较在 macOS 上要注意大小写文件系统差异，不要简单假定所有路径都大小写敏感。

### 3.3 目录树与文件列表

需要支持：

- 左侧目录树按音频库和子文件夹展示。
- 目录树节点显示该目录下音频数量。
- 中间音频列表显示序号、收藏、标题、波形、格式、时长、文件大小和状态。
- 选择目录后只显示该目录下的音频。
- 文件列表支持分页或虚拟滚动，避免大量音频时卡顿。
- 双击或点击播放音频。
- 右键菜单支持打开文件位置、重命名音频文件、添加标签、移除标签、显示列开关。

对应 Windows 版逻辑：

- `Models/DirectoryNode.cs`
- `MainWindow.xaml`
- `MainWindow.xaml.cs` 中的 `RebuildDirectoryTree`、`ApplyFilter`、文件列表和右键菜单逻辑

mac 版实现建议：

- 目录树可以在前端根据音频路径动态生成，也可以由后端返回树结构。
- 文件列表建议使用虚拟列表，列表行内小波形用 `canvas` 绘制。
- 重命名音频文件是会影响用户原文件的操作，必须弹确认，并同步更新索引路径。

### 3.4 搜索、筛选和分页

需要支持：

- 按关键词搜索音频名称或路径。
- 按标签筛选。
- 支持只看收藏。
- 搜索、标签、目录和收藏筛选可以同时生效。
- 保留分页或等价的大列表性能处理。

对应 Windows 版逻辑：

- `MainWindow.xaml.cs` 中的 `ApplyFilter`、`CommitSearch`、分页按钮逻辑
- `Models/TagItem.cs`
- `Models/AudioItem.cs`

mac 版实现建议：

- SQLite 中建立音频名称、路径、标签关系表。
- 搜索接口统一接收 `query`、`directoryPath`、`tagId`、`favoriteOnly`、`limit`、`offset`。
- 前端搜索框做短延迟防抖，避免每输入一个字都高频请求。

### 3.5 标签管理

需要支持：

- 新建标签。
- 标签名称和颜色保存。
- 双击或右键重命名标签。
- 删除标签。
- 给一个或多个选中音频添加标签。
- 从音频上移除标签。
- 标签列表点击后筛选音频。
- 记录最近使用标签，用于右键菜单快速打标签。
- 导出所有音频标签数据为 JSON。

对应 Windows 版逻辑：

- `Models/TagItem.cs`
- `Services/AppStore.cs` 的 `ExportTags`
- `MainWindow.xaml.cs` 中的标签列表、标签右键菜单、最近标签和导出逻辑

mac 版实现建议：

- 使用三张表：`tags`、`audio_files`、`audio_tags`。
- 删除标签时只删除标签关系，不删除音频文件。
- 导出 JSON 字段建议继续保留 `path`、`tag`、`color`，便于和 Windows 版互通。

### 3.6 收藏功能

需要支持：

- 每个音频可以切换收藏状态。
- 收藏状态持久保存。
- 文件列表和详情面板都能看到收藏状态。
- 支持“只看收藏”筛选。

对应 Windows 版逻辑：

- `Models/AudioItem.cs` 的 `IsFavorite`
- `MainWindow.xaml.cs` 中的收藏切换和筛选逻辑

mac 版实现建议：

- SQLite `audio_files` 表加入 `is_favorite` 字段。
- 前端用星标按钮展示，点击后只更新这一条记录并刷新当前筛选结果。

### 3.7 播放控制

需要支持：

- 播放当前选中音频。
- 暂停、继续、停止。
- 进度显示和拖动定位。
- 音量调节。
- 循环播放。
- 播放结束后按循环设置决定是否重播。
- 空格键播放或暂停，`P` 停止。

对应 Windows 版逻辑：

- `Services/PlaybackService.cs`
- `MainWindow.xaml` 底部播放控制栏
- `MainWindow.xaml.cs` 中的播放、暂停、停止、进度、音量、循环和快捷键逻辑

mac 版实现建议：

- 优先用前端 `HTMLAudioElement` 播放本地文件，后端只负责把文件路径转成 Tauri 可访问 URL。
- 如果需要更稳定的原生音频输出，再考虑 Rust `rodio` 或 `cpal`。
- macOS 沙盒打包后要确认文件访问权限，用户添加过的音频库路径需要持久授权或由 Tauri 权限配置支持。

### 3.8 波形显示与缓存

需要支持：

- 文件列表显示小波形。
- 播放器区域显示大波形。
- 波形按需异步生成，不阻塞界面。
- 波形数据缓存，避免重复读取大文件。
- 设置里可以清理波形缓存。

对应 Windows 版逻辑：

- `Services/WaveformService.cs`
- `Services/WaveformCacheService.cs`
- `Models/AudioItem.cs`
- `MainWindow.xaml.cs` 中的可见行波形和播放器波形生成逻辑

mac 版实现建议：

- Rust 后端返回峰值数组，例如 `Vec<f32>`。
- 前端用 `canvas` 绘制小波形和大波形。
- 缓存可以存在 SQLite，也可以存在应用缓存目录里的 JSON 或二进制文件。
- 缓存键应包含文件路径、修改时间、文件大小和目标点数，避免文件更新后仍显示旧波形。

### 3.9 入点、出点与片段导出

需要支持：

- 在大波形区域点击或右键设置入点和出点。
- 鼠标拖拽选择片段。
- 显示入点、出点和选中区域。
- `I` 设置入点，`O` 设置出点。
- 清除入点和出点。
- 导出选中片段为 `.wav`。
- 导出文件保存到应用缓存或用户指定目录的 `segments` 文件夹。

对应 Windows 版逻辑：

- `Services/AudioSegmentExporter.cs`
- `MainWindow.xaml` 的波形右键菜单
- `MainWindow.xaml.cs` 中的波形点击、拖拽、快捷键和导出逻辑

mac 版实现建议：

- 片段导出由 Rust 后端完成，避免前端处理大音频。
- 可用 `symphonia` 解码，再用 `hound` 或其他 WAV 写入库输出 `.wav`。
- 文件名继续使用“原文件名_入点-出点.wav”的规则，并清理非法文件名字符。

### 3.10 设置、皮肤和显示选项

需要支持：

- 语言选项。
- 默认循环播放。
- 皮肤选择。
- 文件列表显示样式。
- 自定义缓存目录。
- 打开数据文件夹。
- 清理临时波形缓存。
- 清理片段导出缓存。
- 控制标题、时长、格式、波形、文件大小、状态、分隔线等列是否显示。
- 自定义识别的音频后缀。

对应 Windows 版逻辑：

- `Models/AppSettings.cs`
- `Models/SkinDefinition.cs`
- `skin/` 目录
- `MainWindow.xaml.cs` 中的设置弹窗、皮肤读取和应用逻辑

mac 版实现建议：

- 设置存入 SQLite 的 `settings` 表，或独立 JSON 文件。
- 皮肤 JSON 可以继续沿用 `skin/` 目录的结构，但前端需要把颜色映射成 CSS 变量。
- 列显示状态存在前端状态和持久设置里，启动时恢复。

### 3.11 本地数据保存与兼容

Windows 版目前使用 JSON：

- `%LocalAppData%/SFXhome/sfxhome-data.json`

mac 版建议使用：

- `~/Library/Application Support/SFXhome/sfxhome.db`
- `~/Library/Caches/SFXhome/waveforms/`
- `~/Library/Caches/SFXhome/segments/`

需要注意：

- mac 版不要修改、移动或删除用户原始音频文件，除非用户明确执行重命名操作并确认。
- 保存时要有备份或事务，避免异常退出导致索引损坏。
- 如果需要从 Windows 版导入数据，应提供 JSON 导入逻辑，把 `Libraries`、`Tags`、`AudioFiles`、`RecentTagNames` 和 `Settings` 转入 SQLite。

## 4. 建议的数据模型

SQLite 表建议如下：

```sql
libraries(
  id INTEGER PRIMARY KEY,
  name TEXT NOT NULL,
  path TEXT NOT NULL UNIQUE,
  created_at TEXT NOT NULL,
  last_scanned_at TEXT
);

audio_files(
  id INTEGER PRIMARY KEY,
  library_id INTEGER,
  path TEXT NOT NULL UNIQUE,
  name TEXT NOT NULL,
  format TEXT NOT NULL,
  size_bytes INTEGER NOT NULL,
  modified_at TEXT NOT NULL,
  duration_seconds REAL,
  sample_rate INTEGER,
  channels INTEGER,
  status TEXT NOT NULL,
  is_favorite INTEGER NOT NULL DEFAULT 0
);

tags(
  id INTEGER PRIMARY KEY,
  name TEXT NOT NULL UNIQUE,
  color TEXT NOT NULL,
  created_at TEXT NOT NULL
);

audio_tags(
  audio_id INTEGER NOT NULL,
  tag_id INTEGER NOT NULL,
  PRIMARY KEY(audio_id, tag_id)
);

recent_tags(
  tag_id INTEGER NOT NULL,
  used_at TEXT NOT NULL
);

waveform_cache(
  audio_id INTEGER NOT NULL,
  point_count INTEGER NOT NULL,
  file_size INTEGER NOT NULL,
  modified_at TEXT NOT NULL,
  peaks_json TEXT NOT NULL,
  PRIMARY KEY(audio_id, point_count)
);

settings(
  key TEXT PRIMARY KEY,
  value_json TEXT NOT NULL
);

excluded_directories(
  path TEXT PRIMARY KEY
);
```

## 5. Tauri 命令接口建议

mac 版前端不应该直接读写数据库。所有核心操作通过 Tauri 命令进入后端。

建议接口：

| 命令 | 用途 |
| --- | --- |
| `add_library(name, path)` | 添加音频库 |
| `list_libraries()` | 获取音频库列表 |
| `scan_libraries(library_ids)` | 扫描指定音频库 |
| `scan_directory(path)` | 只扫描指定目录 |
| `delete_directory_from_index(path)` | 从索引删除目录 |
| `rename_directory(old_path, new_path)` | 重命名目录并更新索引 |
| `search_audio(query, directory_path, tag_id, favorite_only, limit, offset)` | 搜索和筛选音频 |
| `get_audio_detail(id)` | 获取音频详情 |
| `rename_audio_file(id, new_name)` | 重命名音频原文件并更新索引 |
| `toggle_favorite(id)` | 切换收藏 |
| `list_tags()` | 获取标签 |
| `create_tag(name, color)` | 新建标签 |
| `rename_tag(id, name)` | 重命名标签 |
| `delete_tag(id)` | 删除标签 |
| `assign_tag_to_audio(audio_ids, tag_id)` | 给音频添加标签 |
| `remove_tag_from_audio(audio_id, tag_id)` | 从音频移除标签 |
| `get_or_create_waveform(audio_id, point_count)` | 获取或生成波形 |
| `export_segment(audio_id, in_seconds, out_seconds)` | 导出片段 |
| `export_tags(path)` | 导出标签 JSON |
| `load_settings()` | 读取设置 |
| `save_settings(settings)` | 保存设置 |
| `clear_waveform_cache()` | 清理波形缓存 |
| `clear_segment_cache()` | 清理片段缓存 |
| `open_path(path)` | 在 Finder 打开文件或目录 |

## 6. 前端页面结构建议

建议 mac 版保持和 WPF 版接近的三栏加底部播放器布局：

```text
顶部工具栏
  添加音频库 | 扫描 | 搜索框 | 设置

左侧栏
  音频库目录树
  标签列表

中间主列表
  音频列表
  分页或虚拟滚动
  行内收藏、标题、小波形、格式、时长、大小、状态

右侧详情
  当前音频名称
  路径
  标签
  元数据
  大波形

底部播放栏
  播放/暂停/停止
  进度
  音量
  循环
  入点/出点/导出
```

交互习惯应保留：

- 双击列表音频播放。
- 右键音频弹出标签和文件操作菜单。
- 右键目录弹出打开、更新、删除索引等菜单。
- 右键大波形可以设置入点和出点。
- 空格控制播放或暂停。
- `P` 停止。
- `I` 设置入点。
- `O` 设置出点。

## 7. 迁移步骤

建议按下面顺序做，不要一次性重写所有功能。

### 第一步：跑通 mac 空壳

- 在 macOS 安装 Node.js、Rust、Tauri 依赖和 Xcode Command Line Tools。
- 确认 `Tauri/` 项目能启动开发窗口。
- 清理或隔离旧 demo 代码，保留可运行入口。

验收标准：

- mac 上能打开 SFXhome 窗口。
- 能显示基础布局。
- 没有依赖 Windows 专属路径和 API。

### 第二步：完成数据层和扫描

- 建立 SQLite 数据库。
- 实现音频库增删查。
- 实现递归扫描。
- 实现音频元数据读取。
- 实现搜索、标签筛选、收藏筛选。

验收标准：

- 添加一个 mac 本地文件夹后可以扫描出音频。
- 重启应用后索引仍然存在。
- 搜索和筛选结果正确。

### 第三步：复现列表、目录树和标签

- 实现目录树。
- 实现文件列表虚拟滚动或分页。
- 实现标签新建、重命名、删除、添加到音频、移除。
- 实现最近标签菜单。
- 实现标签导出。

验收标准：

- 大量音频时界面不卡死。
- 标签操作和 Windows 版逻辑一致。
- 删除标签不影响原始音频文件。

### 第四步：复现播放和波形

- 实现本地音频播放。
- 实现播放、暂停、停止、进度、音量、循环。
- 实现波形生成和缓存。
- 实现小波形和大波形绘制。

验收标准：

- 双击音频能播放。
- 进度条和波形定位正常。
- 关闭再打开后波形可以从缓存加载。

### 第五步：复现入点、出点和片段导出

- 实现大波形点击、右键和拖拽选择。
- 实现 `I`、`O`、`P`、空格快捷键。
- 实现片段导出 `.wav`。

验收标准：

- 可选中一个片段并导出。
- 导出文件能被系统播放器正常播放。
- 无效入点和出点会提示用户。

### 第六步：复现设置、皮肤和打包

- 实现设置弹窗。
- 实现显示列开关。
- 实现支持格式配置。
- 实现皮肤 JSON 到 CSS 变量的映射。
- 配置 macOS 打包、图标、权限和签名。

验收标准：

- 设置重启后仍然生效。
- 皮肤切换不影响核心功能。
- 能生成 `.app` 或 `.dmg`。

## 8. 已有 Tauri 目录的现状

当前 `Tauri/` 目录已经有一些可复用基础：

- `Tauri/app/main.js`：已有音频库、标签、搜索、列表、波形 canvas 和播放按钮雏形。
- `Tauri/src-tauri/src/commands.rs`：已有添加音频库、扫描、搜索、标签、收藏、波形、播放、导出标签等命令。
- `Tauri/src-tauri/src/db.rs`：已有 SQLite 数据访问雏形。
- `Tauri/src-tauri/src/scanner.rs`：已有扫描雏形。
- `Tauri/src-tauri/src/audio.rs`：已有基于 `symphonia` 的音频元数据和波形雏形。

但它还不是完整 mac 复现版本，缺少或不完整的重点包括：

- 和当前 WPF 版完全一致的目录树交互。
- 音频右键菜单的完整逻辑。
- 标签重命名、最近标签、批量打标签等细节。
- 大波形入点、出点、拖拽选择和片段导出。
- 设置弹窗、皮肤、显示列开关和自定义格式。
- macOS 权限、文件访问、打包和签名配置。

## 9. 需要特别注意的 macOS 差异

- Finder 打开文件位置和 Windows 资源管理器不同，需要单独实现。
- macOS 应用打包后访问用户文件夹会受权限影响，添加音频库时要保存用户授权后的路径。
- 路径分隔符是 `/`，不要把 Windows 的 `\` 写死进逻辑。
- 文件系统可能大小写不敏感，也可能大小写敏感，路径比较要谨慎。
- NAudio 主要面向 Windows，mac 版不能继续依赖 NAudio。
- WPF 的 `Geometry` 不能复用到 Web 前端，波形需要改成峰值数组加 canvas 绘制。
- Windows 的 `%LocalAppData%` 要换成 macOS 的 `Application Support` 和 `Caches`。

## 10. 功能验收清单

mac 版达到可替代 Windows 版前，至少检查：

- 可以添加、扫描、更新和删除索引目录。
- 不会误删或移动用户原始音频文件。
- 支持默认音频格式和自定义格式。
- 可以搜索、按目录筛选、按标签筛选、只看收藏。
- 可以创建、重命名、删除、导出标签。
- 可以给单个或多个音频添加和移除标签。
- 收藏状态能保存。
- 音频能播放、暂停、继续、停止、拖动进度和调节音量。
- 循环播放设置有效。
- 小波形和大波形能生成、显示、缓存和清理。
- 入点、出点、拖拽选择和片段导出可用。
- 设置项重启后仍然生效。
- 皮肤切换不影响扫描、播放、标签、索引缓存等核心功能。
- macOS 打包后的 `.app` 可以在普通用户目录中正常使用。

## 11. 推荐结论

如果目标是“在 mac 上完整复现当前软件”，建议不要继续围绕 WPF 做兼容尝试，而是把当前 C# 项目当作功能蓝本，把 `Tauri/` 当作跨平台起点。

实际开发时应先复现数据、扫描、搜索、标签和播放这些核心流程，再补波形、片段导出、设置和皮肤。这样每一步都能验证，风险比一次性重写完整界面低。
