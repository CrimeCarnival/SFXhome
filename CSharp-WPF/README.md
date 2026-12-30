# SFXhome

SFXhome 是一个 Windows 音频管理软件，现在项目主技术栈已改为 C# / WPF / .NET 8。

当前封装版本：v1.2。

## 当前功能

- 添加一个或多个音效库目录。
- 手动扫描 `wav`、`mp3`、`flac`、`aiff`、`aif` 文件。
- 列表中直接显示每个音频的小波形。
- 右侧显示选中音频的详情和大波形。
- 底部横条提供播放、暂停、停止控制。
- 支持创建标签、给音频添加标签、按标签筛选。
- 支持收藏音频、只看收藏。
- 标签数据可导出为 JSON。
- 数据保存在本机用户目录，不会移动、重命名或修改原始音频文件。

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
