param(
    [ValidateSet("run", "build", "cli", "package", "package-aot", "publish-aot", "publish-selfcontained")]
    [string]$Action = "run",
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExtraArgs
)

$ErrorActionPreference = "Stop"
$dotnet = Join-Path $PSScriptRoot ".dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) {
    throw "未找到本地 .NET SDK：$dotnet"
}
$env:DOTNET_ROOT = Join-Path $PSScriptRoot ".dotnet"

switch ($Action) {
    "build" {
        & $dotnet build (Join-Path $PSScriptRoot "Toolbox.slnx") -c Release
    }
    "run" {
        & $dotnet build (Join-Path $PSScriptRoot "plugins\hello-csharp\HelloCSharp.csproj") -c Release -v minimal
        & $dotnet run --project (Join-Path $PSScriptRoot "src\Toolbox.App\Toolbox.App.csproj") -c Release -- @ExtraArgs
    }
    "cli" {
        & $dotnet build (Join-Path $PSScriptRoot "Toolbox.slnx") -c Release -v minimal | Out-Null
        $exe = Join-Path $PSScriptRoot "src\Toolbox.App\bin\Release\net10.0-windows\Toolbox.exe"
        & $exe @ExtraArgs | Out-Host
    }
    "package" {
        & (Join-Path $PSScriptRoot "build\package.ps1")
    }
    "package-aot" {
        & (Join-Path $PSScriptRoot "build\package.ps1") -Aot
    }
    "publish-aot" {
        Write-Host "注意：NativeAOT 需要安装 Visual Studio C++ 桌面开发工具链。" -ForegroundColor Cyan
        & $dotnet publish (Join-Path $PSScriptRoot "src\Toolbox.App\Toolbox.App.csproj") -c Release -r win-x64 -o (Join-Path $PSScriptRoot "artifacts\aot")
    }
    "publish-selfcontained" {
        & $dotnet publish (Join-Path $PSScriptRoot "src\Toolbox.App\Toolbox.App.csproj") -c Release -r win-x64 `
            -p:PublishAot=false -p:PublishSingleFile=true -p:SelfContained=true -p:PublishTrimmed=true `
            -o (Join-Path $PSScriptRoot "artifacts\singlefile")
    }
}
