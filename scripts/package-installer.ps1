param(
    [string]$PackageName = "SFXhome-v1.2.0-20260714"
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$publishRoot = Join-Path $repoRoot "publish"
$tempRoot = Join-Path $repoRoot ".tmp"
$appDir = Join-Path $publishRoot $PackageName
$buildDir = Join-Path $publishRoot "installer-build\$PackageName"
$payloadZip = Join-Path $buildDir "SFXhome-app.zip"
$outputDir = Join-Path $buildDir "output"
$installerProject = Join-Path $repoRoot "installer\SFXhomeInstaller.csproj"
$installerPath = Join-Path $publishRoot "$PackageName-Setup.exe"

if (!(Test-Path -LiteralPath $appDir)) {
    throw "Published app directory was not found: $appDir"
}

if (!(Test-Path -LiteralPath $installerProject)) {
    throw "Installer project was not found: $installerProject"
}

if (Test-Path -LiteralPath $buildDir) {
    Remove-Item -LiteralPath $buildDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null

Compress-Archive -Path (Join-Path $appDir "*") -DestinationPath $payloadZip -Force

$env:TEMP = (Resolve-Path $tempRoot).Path
$env:TMP = (Resolve-Path $tempRoot).Path

dotnet publish $installerProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    "-p:PayloadZip=$payloadZip" `
    -o $outputDir

if ($LASTEXITCODE -ne 0) {
    throw "Installer project publish failed with exit code $LASTEXITCODE."
}

$builtInstaller = Join-Path $outputDir "SFXhomeInstaller.exe"
if (!(Test-Path -LiteralPath $builtInstaller)) {
    throw "Installer build output was not found: $builtInstaller"
}

Copy-Item -LiteralPath $builtInstaller -Destination $installerPath -Force

Get-Item -LiteralPath $installerPath
