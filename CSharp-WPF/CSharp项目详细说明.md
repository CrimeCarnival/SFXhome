# SFXhome C# 项目详细说明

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

扫描时会读取文件名、路径、格式、大小、修改时间、时长、采样率、声道数和可用状态。如果文件不存在或目录被排除，软件会把对应索引标记为不可用，并从当前扫描结果中清理。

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
- 从索引中删除所选目录。
- 在列表中双击音频播放。
- 通过右键菜单为音频添加标签或打开文件位置。

相关实现：

- `Models/DirectoryNode.cs`：目录树节点数据。
- `MainWindow.xaml`：目录树、文件列表、右键菜单和布局。
- `MainWindow.xaml.cs`：目录树构建、筛选、右键菜单操作。

### 3.4 搜索与筛选

软件支持按关键词搜索音频，也支持按标签筛选。搜索和标签筛选会共同作用于文件列表，方便用户在大量素材中快速定位目标音频。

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

每个音频都可以被标记为收藏。收藏状态保存在本地数据文件中，重新打开软件后仍然保留。

相关实现：

- `Models/AudioItem.cs`：`IsFavorite` 保存收藏状态。
- `MainWindow.xaml.cs`：处理列表显示和收藏状态变化。

### 3.7 音频播放

软件底部提供播放控制栏，可以播放当前选中的音频。支持播放、暂停、继续、停止、进度定位、音量调节和循环播放。

相关实现：

- `Services/PlaybackService.cs`：基于 NAudio 的播放服务。
- `MainWindow.xaml`：底部播放控制栏。
- `MainWindow.xaml.cs`：播放按钮、暂停按钮、停止按钮、进度条、音量和循环播放逻辑。

### 3.8 波形显示

软件会为音频生成波形图。文件列表中显示小波形，播放区域显示更大的波形。波形用于帮助用户直观看到音频强弱变化，也用于播放区域的定位和片段选择。

相关实现：

- `Services/WaveformService.cs`：读取音频峰值并生成 WPF 几何图形。
- `Services/WaveformCacheService.cs`：缓存波形数据，避免重复计算。
- `Models/AudioItem.cs`：保存小波形和大波形的临时显示数据。
- `MainWindow.xaml.cs`：异步生成可见行波形和播放器波形。

### 3.9 入点、出点与片段导出

用户可以在播放器波形区域设置入点和出点，用来选中音频片段。软件可以将选中的片段导出为 `.wav` 文件，保存到应用数据目录下的 `segments` 文件夹。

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
- 打开数据文件夹。
- 清理临时波形缓存。
- 是否显示标题、时长、格式、波形、文件大小、状态和列表分隔线。
- 自定义识别的音频文件后缀。

相关实现：

- `Models/AppSettings.cs`：保存设置。
- `Models/SkinDefinition.cs`：自定义皮肤结构。
- `MainWindow.xaml`：设置弹窗界面。
- `MainWindow.xaml.cs`：设置读取、保存、应用和皮肤加载。

### 3.11 本地数据保存

SFXhome 不会修改、移动或重命名用户的原始音频文件。软件只保存自己的索引数据、标签、收藏、音频库列表、设置和最近标签。

默认数据保存位置：

- `%LocalAppData%/SFXhome/sfxhome-data.json`

如果用户目录不可写，软件会退回到当前项目目录下的 `data/` 文件夹。

数据写入时会先写入临时文件，再覆盖正式数据文件，减少保存过程中数据损坏的风险。如果读取 JSON 失败，软件会备份损坏数据文件，并重新创建空数据。

相关实现：

- `Services/AppStore.cs`：加载、保存、损坏备份、标签导出。
- `Models/AppData.cs`：整个应用数据结构。

## 4. 目录结构说明

```text
SFXhome/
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
