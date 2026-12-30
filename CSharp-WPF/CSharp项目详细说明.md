# SFXhome C# 项目详细说明

> [SFXhome for Mac 0.3.2](../MacPrototype/README.md) 使用独立的 Swift 工程。第 12 到 16 节介绍 Mac 版的试听、交付、格式、大型音效库、列表波形和[音乐与音效标签](../MacPrototype/音乐与音效标签.md)。

## 1. 项目定位

SFXhome 是一款 Windows 本地音频管理软件，当前主项目使用 C#、WPF 和 .NET 8 实现。它的核心目标是帮助用户整理本机音效库、音乐素材和其他音频文件，让用户可以快速扫描、查看、试听、打标签、收藏和导出音频片段。

项目当前可运行入口是 `CSharp-WPF/SFXhome.csproj`。旧的 Tauri 前端、Rust 后端文件和旧版本归档保留在仓库根目录，不是当前主运行版本。

当前封装版本为 v1.2，对应项目版本号 `1.2.0`。

## 2. 技术组成

- 主界面：WPF，主要文件是 `MainWindow.xaml` 和 `MainWindow.xaml.cs`。
- 应用入口：`App.xaml` 和 `App.xaml.cs`。
- 目标框架：`.NET 8`，目标平台是 Windows。
- 音频处理：使用 `NAudio 2.2.1`。
- 数据保存：使用 JSON 文件保存在本机用户数据目录。
- UI 资源：图标和图片资源保存在 `image/` 目录。
- 主题皮肤：皮肤配置保存在 `skin/` 目录，支持读取自定义 JSON 皮肤。

## 3. 主要功能

### 3.1 音频库管理

用户可以添加一个或多个本地文件夹作为音频库。添加后，软件会记录音频库路径、名称、创建时间和最后扫描时间。

相关实现：

- `Models/LibraryFolder.cs`：保存音频库信息。
- `Services/AudioScanner.cs`：负责扫描音频库目录。
- `MainWindow.xaml.cs`：处理添加文件夹、重新扫描、目录树刷新等界面操作。

### 3.2 音频文件扫描

软件会递归扫描音频库目录中的音频文件，并将结果加入本地索引。当前默认支持以下格式：

- `.wav`
- `.mp3`
- `.flac`
- `.aiff`
- `.aif`

扫描时会读取文件名、路径、格式、大小、修改时间、时长、采样率、声道数和可用状态。添加目录后自动扫描。扫描期间暂停重复扫描和编辑，完成后显示新增、更新、移出索引、暂不可用和读取失败的数量。

扫描以完整目录为边界。只扫描 `FX` 不影响 `FX2`。父子目录重叠时，同一路径只收录一次，重扫时合并旧索引中重复路径的标签和收藏。目录断开或无法读取时保留记录，暂时从可用列表隐藏。目录可访问但文件已消失或格式被禁用时，带有标签或收藏的记录也会保留，其他失效条目移出索引。恢复文件或重新启用格式后，重新扫描原路径即可恢复。主动从索引移除目录仍会移除其记录和标注。

相关实现：

- `Services/AudioScanner.cs`：递归扫描目录、识别支持格式、更新索引。
- `Services/WaveformService.cs`：读取音频基础信息。
- `Models/AudioItem.cs`：保存单个音频文件的元数据。
- `Models/AppSettings.cs`：保存用户配置的支持格式列表。

### 3.3 目录树与文件列表

界面左侧显示音频库目录树，中间显示音频文件列表。目录树可以按文件夹层级展示音频数量，文件列表可以显示文件名、波形、格式、时长、大小和状态。

用户可以：

- 选择目录查看该目录下的音频。
- 在资源管理器中打开目录。
- 更新所选目录。
- 从索引中移除所选目录，保留硬盘文件。右键菜单中的重命名操作则会修改磁盘路径。
- 在列表中双击音频播放。
- 通过右键菜单为音频添加标签或打开文件位置。

相关实现：

- `Models/DirectoryNode.cs`：目录树节点数据。
- `MainWindow.xaml`：目录树、文件列表、右键菜单和布局。
- `MainWindow.xaml.cs`：目录树构建、筛选、右键菜单操作。

### 3.4 搜索与筛选

目录、标签、收藏和文件名关键词共同筛选，只保留符合全部条件的条目。按 Ctrl+F 聚焦并选中搜索文字。停止输入约 250 毫秒后自动搜索，Enter 立即搜索，搜索框的 × 或 Esc 只清除关键词。“清除筛选”同时重置四种条件并回到第一页。

列表上方显示结果数、当前范围和清除入口。每页最多 300 条，多页时才显示翻页按钮。长路径可悬停查看，窄窗自动压缩默认列宽。首次使用、扫描中、没有匹配结果和索引读取失败有不同的提示和操作。

相关实现：

- `MainWindow.xaml.cs` 中的筛选逻辑。
- `Models/TagItem.cs`：标签数据结构。
- `Models/AudioItem.cs`：每个音频保存自己的标签列表。

### 3.5 标签管理

用户可以创建标签，并把标签添加到一个或多个音频文件上。标签带有名称和颜色。软件还会记录最近使用过的标签，方便右键菜单快速操作。

支持的标签操作包括：

- 新建标签。
- 双击或右键重命名标签。
- 删除标签。
- 给选中的音频添加标签。
- 从音频上移除标签。
- 按标签筛选音频。
- 导出所有音频的标签数据。

相关实现：

- `Models/TagItem.cs`：标签名称、颜色、创建时间。
- `Services/AppStore.cs`：导出标签 JSON。
- `MainWindow.xaml.cs`：标签列表、标签菜单、标签筛选和标签导出。

### 3.6 收藏功能

点击列表左侧星标可添加或取消收藏，顶部“只看收藏”可切换显示范围。收藏状态保存在原有的 `IsFavorite` 字段中，重新打开软件后仍然保留。只看收藏时取消星标会立即移出当前列表，保留文件和标签。

相关实现：

- `Models/AudioItem.cs`：`IsFavorite` 保存收藏状态。
- `MainWindow.xaml.cs`：处理列表显示和收藏状态变化。

### 3.7 音频播放

软件底部显示当前音频、路径、大波形、播放时间和音量。默认单击选中，移出列表仍保留选择。双击或按空格试听，按 P 停止。右键菜单仍可打开“鼠标悬停预选”。不足一秒的短音效按真实时长定位并显示毫秒。更换播放栏实际显示的音频时重置选区，筛选后仍选中同一音频时保留选区。

相关实现：

- `Services/PlaybackService.cs`：基于 NAudio 的播放服务。
- `MainWindow.xaml`：底部播放控制栏。
- `MainWindow.xaml.cs`：播放按钮、暂停按钮、停止按钮、进度条、音量和循环播放逻辑。

### 3.8 波形显示

软件会为音频生成波形图。文件列表中显示小波形，播放区域显示更大的波形。波形用于帮助用户直观看到音频强弱变化，也用于播放区域的定位和片段选择。

两种波形按完整音频时长分组，将最后一帧纳入末组。使用固定的振幅范围，安静段不会被拉伸成满格。新版使用单独的波形缓存键，浏览或选中音频时按需生成，原有音频索引和旧波形文件保留。

相关实现：

- `Services/WaveformService.cs`：读取音频峰值并生成 WPF 几何图形。
- `Services/WaveformCacheService.cs`：缓存波形数据，避免重复计算。
- `Models/AudioItem.cs`：保存小波形和大波形的临时显示数据。
- `MainWindow.xaml.cs`：异步生成可见行波形和播放器波形。

### 3.9 入点、出点与片段导出

在底部波形上按 I、O 或使用右键菜单设置入点和出点。选区有效后，“另存片段为 WAV…”可把选区写入自选位置的新文件，遇到已有文件会要求换名。拖拽选区会在缓存根目录的 `segments/SFXhome/` 下生成带唯一标识的临时 WAV。未选区时拖拽使用原文件路径。

默认缓存根目录是系统临时目录下的 `SFXhome`，可以在设置中更改。清理片段缓存前会询问确认，仅匹配专用目录内带新版标识的文件。旧版 `segments/` 下的文件保留。剪辑工程如需长期引用片段，请使用另存功能保存到项目目录。

相关实现：

- `Services/AudioSegmentExporter.cs`：根据入点和出点导出音频片段。
- `MainWindow.xaml`：波形区域右键菜单。
- `MainWindow.xaml.cs`：入点、出点、选择区显示和导出调用。

### 3.10 设置与显示选项

软件提供设置弹窗，支持调整常用偏好。

目前包括：

- 语言选项。
- 默认循环播放。
- 皮肤选择。
- 文件列表显示样式。
- 选择或打开缓存文件夹。
- 清理临时波形缓存、片段缓存。
- 是否显示标题、时长、格式、波形、文件大小、状态和列表分隔线。
- 自定义识别的音频文件后缀。

相关实现：

- `Models/AppSettings.cs`：保存设置。
- `Models/SkinDefinition.cs`：自定义皮肤结构。
- `MainWindow.xaml`：设置弹窗界面。
- `MainWindow.xaml.cs`：设置读取、保存、应用和皮肤加载。

### 3.11 本地数据保存

SFXhome 将索引、标签、收藏、音频库列表、设置和最近标签保存在本机。普通扫描、标注、试听和导出不会修改原始音频。主动重命名会更改磁盘上的文件或目录名称，可能影响其他工程引用。

默认数据保存位置：

- `%LocalAppData%/SFXhome/sfxhome-data.json`

如果用户目录不可写，软件会退回到当前项目目录下的 `data/` 文件夹。

数据写入时先写临时文件，再替换正式数据文件。仅在索引文件不存在时初始化空库。文件被占用或格式损坏时保留原件并暂停写入，格式异常时还会尝试另存损坏副本和日志。解除占用或从有效备份恢复后，点击“重试读取”。

相关实现：

- `Services/AppStore.cs`：加载、保存、损坏备份、标签导出。
- `Models/AppData.cs`：整个应用数据结构。

## 4. 目录结构说明

```text
SFXhome/
  .codex/agents/product_manager.toml
    项目产品经理的审查职责与验收方法
  tests/SFXhome.Checks/
    音频库、片段导出与 WPF 界面回归检查
  CSharp-WPF/
    App.xaml
    App.xaml.cs
    MainWindow.xaml
    MainWindow.xaml.cs
    SFXhome.csproj
    Models/
      AppData.cs
      AppSettings.cs
      AudioItem.cs
      DirectoryNode.cs
      LibraryFolder.cs
      SkinDefinition.cs
      TagItem.cs
    Services/
      AppStore.cs
      AudioScanner.cs
      AudioSegmentExporter.cs
      CachePathService.cs
      PlaybackService.cs
      WaveformCacheService.cs
      WaveformService.cs
    image/
      图标和图片资源
    skin/
      皮肤 JSON 文件
  data/
    根目录备用数据目录，保留用户数据，不随主项目移动
  Tauri/
    归档的旧 Tauri 项目文件
  V1.0/
    旧版本归档
  promo/
    静态宣传网页，包含软件功能介绍、真实界面样图和页面样式
  installer/
    用于生成 Windows exe 安装包的小型安装器项目
  scripts/
    打包脚本
  Mac复现方案.md
    macOS 复现和迁移说明
```

## 5. 运行方式

在仓库根目录执行：

```powershell
dotnet run --project CSharp-WPF\SFXhome.csproj
```

如果遇到临时目录权限问题，可以先指定本地临时目录：

```powershell
New-Item -ItemType Directory -Force .tmp | Out-Null
$env:TEMP=(Resolve-Path .tmp).Path
$env:TMP=(Resolve-Path .tmp).Path
dotnet run --project CSharp-WPF\SFXhome.csproj
```

## 6. 编译方式

```powershell
dotnet build CSharp-WPF\SFXhome.csproj
```

在 Windows 上运行下列命令，可使用临时生成的 WAV 和独立索引验证扫描、断开重连、损坏索引保护、片段另存、收藏、组合筛选、分页和选区。检查会离屏渲染标准窗口和窄窗深色界面，预览图写到测试程序的输出目录。它不会连接个人音频库，也不验证声卡出声、系统文件对话框和跨应用拖拽。

```powershell
dotnet run --project tests\SFXhome.Checks\SFXhome.Checks.csproj -c Release
```

## 7. 封装发布

v1.2 原有发布产物位于仓库根目录：

```text
publish/
  SFXhome-v1.2/
    可直接运行的发布文件
  SFXhome-v1.2.zip
    v1.2 压缩包
```

2026-07-14 重新封装了 Windows x64 自包含分发包：

```text
publish/
  SFXhome-v1.2.0-20260714/
    包含 .NET 运行时的 Windows x64 发布目录
  SFXhome-v1.2.0-20260714.zip
    可直接分发给 Windows x64 用户的压缩包
```

该自包含包使用 Release 配置和 `win-x64` 运行时生成，目标电脑通常不需要单独安装 .NET 8。项目文件已配置发布时复制 `image/icon.ico` 和 `skin/*.json`，避免发布包缺少基础图标和示例皮肤文件。

复现命令：

```powershell
$env:TEMP=(Resolve-Path .tmp).Path
$env:TMP=(Resolve-Path .tmp).Path
dotnet publish CSharp-WPF\SFXhome.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish\SFXhome-v1.2.0-20260714
Compress-Archive -Path publish\SFXhome-v1.2.0-20260714 -DestinationPath publish\SFXhome-v1.2.0-20260714.zip
```

2026-07-14 追加生成 Windows `.exe` 安装包：

```text
publish/
  SFXhome-v1.2.0-20260714-Setup.exe
    当前用户安装包
```

安装包由 `installer/` 下的小型安装器项目生成，不需要安装 Inno Setup、NSIS 或 WiX。运行后会把程序安装到当前用户目录 `%LocalAppData%\Programs\SFXhome`，并创建开始菜单和桌面快捷方式，不需要管理员权限，也不会修改、移动或删除用户的原始音频文件。

复现命令：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package-installer.ps1
```

## 8. 当前项目状态

当前主线是 `CSharp-WPF/` 下的 C# / WPF / .NET 8 桌面版本。Tauri 相关文件和 `V1.0/` 已作为旧版本尝试归档，不参与当前 C# 项目的编译和运行。

后续维护时，应优先围绕 `CSharp-WPF/` 主项目继续迭代，避免把旧 Tauri 文件重新混入 C# 主项目目录，保持项目结构清晰。

## 9. 宣传网页

项目根目录新增 `promo/`，用于保存 SFXhome 的静态宣传页。页面入口是 `promo/index.html`，样式文件是 `promo/styles.css`，图片资源放在 `promo/assets/`。

当前宣传页主要介绍音频库扫描、波形预览、搜索筛选、标签收藏、播放控制、片段导出和本地数据保存等功能，并使用项目现有的真实软件界面说明图作为产品样图。该目录不参与 WPF 项目编译，也不会影响主程序运行。

## 10. macOS 复现说明

如果需要在 macOS 上复现当前软件，不建议直接迁移 WPF 界面，因为 WPF 依赖 Windows 桌面技术。推荐把当前 C# / WPF 版本作为功能蓝本，使用 Tauri 2 + Web 前端 + Rust 后端实现 mac 版。

详细迁移范围、功能清单、数据结构、Tauri 命令设计和验收标准见仓库根目录下的 `Mac复现方案.md`。

## 11. 产品审查与版本管理

项目级 Codex 产品经理定义在 `.codex/agents/product_manager.toml`。在本项目中可以直接说“请让 product_manager 审查从查找到试听的操作，给出可复现的问题和验收步骤”。它负责审查和复核，按数据风险、高频障碍、体验细节排序，具体修改和验证由主任务完成。

Git 的初始提交 `62bf9b2` 保存了 v1.2.0 源码、脚本、资源、文档和旧版归档。构建目录、`publish/` 发布包、临时缓存和本地 `data/` 不纳入版本管理。Git 记录不能代替个人音频库和索引的备份。

### 2026-12-30 产品审查

基线的主要风险集中在离线重扫、索引读取失败和片段文件管理。日常使用中，目录与标签范围不一致、收藏缺少入口、移动鼠标时丢失选区，会打断连续查找和试听。本轮沿用 WPF 和现有本地索引格式，先修复数据风险，再改进这些高频操作。

| 优先级 | 场景 | 验收方式 |
| --- | --- | --- |
| P0 | 库离线、目录前缀相同、父子库重叠 | 重连重扫后标注仍在，扫描某个目录不影响同名前缀的相邻目录，父子库只显示一条相同路径的记录。 |
| P0 | 索引被锁定或格式损坏 | 暂停编辑，保留原件。解除锁定后可重新加载。 |
| P0 | 多次导出同一选区 | 拖出的临时文件各自独立，另存不覆盖已有文件，清理临时片段保留普通 WAV。 |
| P1 | 首次使用、组合筛选、窄窗口 | 首页能直接添加音频库，零结果可清除条件。标准窗口列宽填满列表，窄窗深色模式能访问默认七列和翻页按钮。 |
| P1 | 短音效试听与片段选择 | 两种波形保留末尾声音。移出列表或筛选后仍选中同一条目时保留选区，换到其他音频时清空。 |

本次本地试用版在 `publish/SFXhome-20261230-review/SFXhome.exe`，需要 Windows 和 .NET 8 桌面运行时。它沿用原版用户索引，版本号仍为 1.2.0。旧安装包和旧版归档保持原样。后续真机验收可重点检查声卡播放与暂停、跨剪辑软件拖拽、系统另存对话框和大规模网络音频库响应。

## 12. Mac 版可运行原型 0.1.0

本轮按 [Mac 产品计划](../SFXhome-Mac产品计划.md) 的第一阶段开发。入口为 `MacPrototype/Sources/SFXhome.swift`，用 SwiftUI、AppKit 和系统音频组件完成真实波形、选区播放、整条或片段保存和文件拖放。图标沿用 `CSharp-WPF/image/icon.ico`。WPF、Avalonia 和 Tauri 的现有程序及数据没有迁移，共享目录中的 C# 工程也不依赖 Swift。

在 Mac 上从仓库根目录运行 `bash MacPrototype/build.sh` 生成通用应用，运行 `bash MacPrototype/Tests/check.sh` 检查音频处理。见 [使用和构建说明](../MacPrototype/README.md)。

首次保存时选普通项目目录。只允许从已验证写完的 `SFXhome Audio/*.wav` 拖出，选段变化后重新保存。同名文件依次增加版本号，退出不移除项目文件。Final Cut Pro 选择保留原位时，项目 WAV 必须留在可访问的原路径。

本机 Intel Mac 与 Final Cut Pro 11.0 已完成两种导入模式的整条与选段直拖、退出、断开测试原盘和重开回放。测试方法、时间线帧显示与兼容性范围见 [Mac 验证记录](../MacPrototype/验证记录.md)。当前原型不读写 Windows 索引、收藏或标签。

## 13. Mac 0.2.2 音频和视频音轨

本次只扩展 Mac 原型。Windows 和 Avalonia 的读取逻辑保持原样。Mac 支持 MP3、WAV、FLAC、AIFF、M4A、AAC、CAF，以及 MP4、M4V、MOV 的系统可解码音轨。文件选择、文件夹扫描和拖入使用相同格式清单。重复添加同一路径会合并。

`MacPrototype/Sources/Media.swift` 用系统音频组件按需解码。多轨文件可切换音轨，切换时重置旧选区和已存入口。支持的多声道输入混为立体声。原有标准 PCM WAV、AIFF 的读取和精度保留。新增解码路径输出 24 位 WAV，多个音轨的文件名包含轨号。项目 WAV 与临时试听文件独立。

[操作说明](../MacPrototype/README.md) 和 [格式验证记录](../MacPrototype/格式验证.md) 包含适用范围及检查步骤。用 `bash MacPrototype/Tests/check-media.sh --play` 可重做格式与播放检查。仅测试样例的制作需要 FFmpeg，Mac 程序运行不依赖它。

## 14. Mac 0.3.0 大型音效库与本地选材

普通音效库由 `MacPrototype/Sources/LibraryDatabase.swift` 和 `LibraryIndex.swift` 管理。本机 SQLite 文件位于 `~/Library/Application Support/SFXhome-Mac/Library-v1.sqlite3`。按路径去重，用文件名和路径稳定排序，按空格组合中英文搜索，分页返回 200 条。输入新词会取消旧查询。

`LibraryScan.swift` 最多同时列出三个目录，按批提交已读文件，按目录保存进度。即使上层目录没变也会检查下级目录时间。完整核对绕过目录缓存。缺失项须经路径确认和成功扫描后才在本地隐藏，取消、无权访问、清单不完整及异常空库保留上次索引。扫描不修改原文件。`StudioLibrary.swift` 管理搜索、续扫、连接状态与磁盘通知，`BrowserBar.swift` 提供目录筛选、翻页、暂停和重连。

普通扫描跳过软件包。单独的 `MacPrototype/Agent/` 工具为普通文件和两个 Eagle 库建立 `Catalog-v1.sqlite3` 风格快照。Mac 窗口用井号查询已支持格式，Agent 用只读 Python 接口获取更多格式、来源、分类依据及候选副本。自动标签和抽样相似性只供选材，需试听核对。标签不会写回 Eagle、音频或 Windows 数据，常规刷新不重做声音分析。

从仓库根目录运行 `bash MacPrototype/Tests/check-library.sh` 检查索引和掉线保护。装好本机快照后可运行 `bash MacPrototype/Tests/check-catalog.sh` 验证 Swift 与 Agent 查询。[真实库验收记录](../MacPrototype/大型音效库验证.md)和[本地 Agent 使用方法](../MacPrototype/Agent/README.md)说明覆盖范围。WPF、Avalonia、Tauri 程序及各自索引未改变。

## 15. Mac 0.3.1 列表波形和试听提速

`MacPrototype/Sources/RowWave.swift` 在文件名和格式之间显示小波形、时长。普通列表和含 Eagle 的标签结果共用同一控件。`LibraryIndex.swift` 在分页时带回文件大小与修改时间，显示列表无需逐条询问 NAS 文件属性。`LibraryWaves.swift` 管理后台读取及单独的本机缓存，按路径、音轨、大小和修改时间匹配。超过 90 秒或 18 MiB 的文件先抽样显示，旁边有 ≈ 提示。切换到该文件后再计算完整波形。

`Studio.swift` 将试听准备与详细波形分开调度。切换音效或音轨时取消旧任务，刷新波形保留选区。`Waveform.swift` 使用原生鼠标事件定位和拖选。`Media.swift` 和 `Audio.swift` 对系统可以直接读取的常规 PCM、MP3、FLAC、单轨 M4A 省去准备完整试听文件的步骤。多轨视频等保留按轨转换。压缩音频仍以独立的 24 位 WAV 交付到项目目录。

使用 `bash MacPrototype/Tests/check-waves.sh` 验证读取、缓存及切换行为。参见 [波形与加载实测](../MacPrototype/波形与加载验证.md) 和 [使用说明](../MacPrototype/README.md)。本轮不修改 Windows 代码、音频文件、Eagle 原资料或风格快照。

## 16. Mac 0.3.2 音乐和音效分开筛选

`MacPrototype/Sources/SFXhome.swift` 的搜索栏提供「音乐」「音效」两个菜单。`LibraryIndex.swift` 从本机标签库读取分类、处理同义词并组合条件。切换类型时移除上一类的专用标签。支持叠加、取消和重置，保留原有按路径搜索、默认折叠疑似副本及离线查询。

`MacPrototype/Agent/styles.py` 区分配乐与音效，`effect_tags.py` 细分声源、动作、环境、材质与采样，`taxonomy.py` 管理两套词表和别名。`catalog.py` 建立独立的 `Catalog-v2.sqlite3`，将声音抽测、Eagle 原标签与正式标签分开。本机应用和 `sfxhome.py` 使用同一份快照。Agent 可用 `--kind SFX --list-tags` 和 `--kind BGM --list-tags` 分别查看标签。

对已有 144,063 条路径重新分类后，音乐 24,887 条，音效 119,176 条。重新分配了 1,044 条的类型。本轮保留普通索引、旧标签库和旧脚本备份，未改动音频、Eagle、Windows 或 Avalonia 工程代码。从仓库根目录执行 `bash MacPrototype/Tests/check-catalog.sh` 可检查两套词表、查询和分类案例。详见[完整标签表与复核范围](../MacPrototype/音乐与音效标签.md)和[本地 Agent 说明](../MacPrototype/Agent/README.md)。
