param(
    [switch]$Aot,
    [switch]$SkipInstaller,
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$Dotnet = Join-Path $RepoRoot ".dotnet\dotnet.exe"
if (-not (Test-Path $Dotnet)) {
    throw "未找到本地 .NET SDK：$Dotnet"
}
$env:DOTNET_ROOT = Join-Path $RepoRoot ".dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

# 从 Directory.Build.props 读取版本号
[xml]$props = Get-Content (Join-Path $RepoRoot "Directory.Build.props")
$Version = ($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (-not $Version) { $Version = "0.1.0" }

$ArtifactsDir = Join-Path $RepoRoot "artifacts"
$StageDir = Join-Path $ArtifactsDir "stage"

Write-Host "=== [1/4] 清理临时目录 ===" -ForegroundColor Cyan
if (Test-Path $StageDir) { Remove-Item -Recurse -Force $StageDir }
New-Item -ItemType Directory -Force $StageDir | Out-Null

$CommonBuildProps = @(
    "-c", "Release",
    "-r", "win-x64",
    "-m:1", "/nr:false",
    "-p:UseSharedCompilation=false",
    "-p:DebugSymbols=false",
    "-p:DebugType=None"
)
if ($NoRestore) { $CommonBuildProps += "--no-restore" }

if ($Aot) {
    $PublishModeProps = @("-p:PublishAot=true")
    Write-Host "=== [2/4] 发布主程序 (NativeAOT) ===" -ForegroundColor Cyan
} else {
    $PublishModeProps = @(
        "-p:PublishAot=false",
        "-p:SelfContained=true",
        "-p:PublishSingleFile=true",
        "-p:PublishTrimmed=true"
    )
    Write-Host "=== [2/4] 发布主程序 (独立裁剪单文件) ===" -ForegroundColor Cyan
}

& $Dotnet publish (Join-Path $RepoRoot "src\Toolbox.App\Toolbox.App.csproj") @CommonBuildProps @PublishModeProps -o $StageDir
if ($LASTEXITCODE -ne 0) { throw "主程序发布失败" }

Write-Host "=== [3/4] 打包内置 SDK 与示例插件 ===" -ForegroundColor Cyan
# 复制语言 SDK
Copy-Item -Recurse -Force (Join-Path $RepoRoot "sdk") (Join-Path $StageDir "sdk")

# 复制 Python / Lua 示例插件
$StagePlugins = Join-Path $StageDir "plugins"
New-Item -ItemType Directory -Force $StagePlugins | Out-Null
Copy-Item -Recurse -Force (Join-Path $RepoRoot "plugins\hello-python") (Join-Path $StagePlugins "hello-python")
Copy-Item -Recurse -Force (Join-Path $RepoRoot "plugins\hello-lua") (Join-Path $StagePlugins "hello-lua")

# 发布 C# 示例插件（独立运行，无需用户安装 .NET）
$CSharpStage = Join-Path $StagePlugins "hello-csharp"
$CSharpDist = Join-Path $CSharpStage "dist"
New-Item -ItemType Directory -Force $CSharpDist | Out-Null
Copy-Item -Force (Join-Path $RepoRoot "plugins\hello-csharp\plugin.json") $CSharpStage
& $Dotnet publish (Join-Path $RepoRoot "plugins\hello-csharp\HelloCSharp.csproj") @CommonBuildProps @PublishModeProps -o $CSharpDist
if ($LASTEXITCODE -ne 0) { throw "C# 示例插件发布失败" }

# 清理不需要的调试符号与缓存文件
Get-ChildItem -Path $StageDir -Recurse -Include *.pdb,*.xml -File | Remove-Item -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $StageDir -Recurse -Directory -Filter "__pycache__" | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

$StageSizeMB = [math]::Round(((Get-ChildItem -Path $StageDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1MB), 2)
Write-Host "打包内容已就绪：$StageDir（解压后体积：$StageSizeMB MB）" -ForegroundColor Green

if ($SkipInstaller) {
    exit 0
}

Write-Host "=== [4/4] 生成 Windows 安装包 (.exe) ===" -ForegroundColor Cyan
$IsccCandidates = @(
    (Join-Path $RepoRoot ".tools\innosetup\ISCC.exe"),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
)
$Iscc = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $Iscc) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $Iscc = $cmd.Source }
}
if (-not $Iscc) {
    throw "未找到 Inno Setup (ISCC.exe)。请安装 Inno Setup 到 .tools\innosetup 或系统目录。"
}

$IsccArgs = @(
    "/DMyAppVersion=$Version",
    "/DStageDir=$StageDir",
    "/DOutputDir=$ArtifactsDir"
)

# 如果存在简体中文语言包则启用
$IsccDir = Split-Path -Parent $Iscc
$CnIsl = @(
    (Join-Path $IsccDir "Languages\ChineseSimplified.isl"),
    (Join-Path $RepoRoot "build\ChineseSimplified.isl")
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($CnIsl) {
    $IsccArgs += "/DUseChineseIsl=$CnIsl"
}

$IsccArgs += (Join-Path $PSScriptRoot "installer.iss")
& $Iscc @IsccArgs
if ($LASTEXITCODE -ne 0) { throw "Inno Setup 编译安装包失败" }

$SetupExe = Join-Path $ArtifactsDir "Toolbox-Setup-$Version.exe"
$SetupSizeMB = [math]::Round(((Get-Item $SetupExe).Length / 1MB), 2)
Write-Host ""
Write-Host "安装包已生成：$SetupExe（大小：$SetupSizeMB MB）" -ForegroundColor Green
