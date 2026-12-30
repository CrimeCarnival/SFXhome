# SFXhome

> [SFXhome for Mac 0.3.2](../MacPrototype/README.md) 分开筛选音乐和音效，[本地 Agent](../MacPrototype/Agent/README.md) 使用同一套[分类与复核规则](../MacPrototype/音乐与音效标签.md)。列表波形、快速试听、增量扫描和离线检索继续可用。可查阅[波形与加载实测](../MacPrototype/波形与加载验证.md)、[大库验证](../MacPrototype/大型音效库验证.md)、[格式验证](../MacPrototype/格式验证.md)和[首轮 FCP 实测](../MacPrototype/验证记录.md)。

SFXhome 是一个 Windows 音频管理软件，现在项目主技术栈已改为 C# / WPF / .NET 8。

当前封装版本：v1.2。

## 当前功能

- 添加一个或多个音效库目录。
- 添加音频库后自动扫描，也可手动重扫。默认支持 `wav`、`mp3`、`flac`、`aiff`、`aif` 文件。
- 列表中直接显示每个音频的小波形。
- 底部显示当前音频的路径、大波形和播放控制。默认单击选中，双击或按空格试听，按 P 停止。
- 在波形上用 I、O 标记入点和出点，可将选区另存为新 WAV 文件，或拖到剪辑软件。
- 支持创建标签、给音频添加标签、按标签筛选。
- 点击星标收藏，顶部可切换“只看收藏”。目录、标签、收藏和文件名搜索可以一起使用。Ctrl+F 定位搜索框，Esc 清空关键词，“清除筛选”回到全部目录。
- 标签数据可导出为 JSON。
- 数据保存在本机用户目录。扫描、试听、标注和从索引移除目录都保留原文件。使用右键菜单中的“重命名磁盘文件”或“重命名磁盘目录”会更改实际路径。
- 磁盘离线时保留索引和标注，重连后重新扫描即可恢复。读取索引失败时暂停写入，解决占用或损坏问题后点击“重试读取”。

## 运行方式

在仓库根目录执行：

```powershell
dotnet run --project CSharp-WPF\SFXhome.csproj
```

如果遇到临时目录权限问题，可以先运行：

```powershell
New-Item -ItemType Directory -Force .tmp | Out-Null
$env:TEMP=(Resolve-Path .tmp).Path
$env:TMP=(Resolve-Path .tmp).Path
dotnet run --project CSharp-WPF\SFXhome.csproj
```

## 编译

```powershell
dotnet build CSharp-WPF\SFXhome.csproj
```

运行隔离检查（使用临时测试库和测试 WAV，不播放声音）：

```powershell
dotnet run --project tests\SFXhome.Checks\SFXhome.Checks.csproj -c Release
```

## 封装发布

v1.2 发布产物位于仓库根目录的 `publish\SFXhome-v1.2`，压缩包为 `publish\SFXhome-v1.2.zip`。

2026-07-14 重新封装了 Windows x64 自包含分发包，位置为 `publish\SFXhome-v1.2.0-20260714`，压缩包为 `publish\SFXhome-v1.2.0-20260714.zip`。这个包包含 .NET 运行时，目标电脑通常不需要单独安装 .NET 8。

重新生成同类发布包可在仓库根目录执行：

```powershell
$env:TEMP=(Resolve-Path .tmp).Path
$env:TMP=(Resolve-Path .tmp).Path
dotnet publish CSharp-WPF\SFXhome.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish\SFXhome-v1.2.0-20260714
```

如需生成 Windows 安装包，可在仓库根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package-installer.ps1
```

安装包输出为 `publish\SFXhome-v1.2.0-20260714-Setup.exe`。运行安装包后，程序会安装到当前用户的 `%LocalAppData%\Programs\SFXhome`，并创建开始菜单和桌面快捷方式。

## 说明

旧的 Tauri/前端文件暂时保留在仓库根目录，没有删除。当前可运行的主项目是 `CSharp-WPF\SFXhome.csproj`。`installer/` 是用于生成安装包的小型安装器项目，不参与主程序功能。
