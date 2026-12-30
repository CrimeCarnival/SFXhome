# SFXhome

SFXhome 是一个 Windows 音频管理软件，现在项目主技术栈已改为 C# / WPF / .NET 8。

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

```powershell
dotnet run --project SFXhome.csproj
```

如果遇到临时目录权限问题，可以先运行：

```powershell
New-Item -ItemType Directory -Force .tmp | Out-Null
$env:TEMP=(Resolve-Path .tmp).Path
$env:TMP=(Resolve-Path .tmp).Path
dotnet run --project SFXhome.csproj
```

## 编译

```powershell
dotnet build SFXhome.csproj
```

## 说明

旧的 Tauri/前端文件暂时保留，没有删除。当前可运行的主项目是 `SFXhome.csproj`。
