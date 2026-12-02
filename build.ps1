param(
    # 預設用系統內建的舊版 csc（只支援 C# 5）；要可重現建置時改指 Roslyn 的 csc.exe。
    [string]$Compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
    # 帶 /deterministic 與 /pathmap，只有新版 Roslyn 支援。
    [switch]$Deterministic,
    # 帶 /define:DEBUG，開啟 --render-test 與 --debug-background。
    [switch]$DebugBuild
)
# player\ 不由這支腳本更新：那裡只放 GitHub Actions 建出、附出處證明的發布版（見 .github\workflows\release.yml）。

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceFile = Join-Path $projectRoot 'src\DesktopPet.cs'
$distDirectory = Join-Path $projectRoot 'dist'
$outputFile = Join-Path $distDirectory 'DesktopPet.exe'
$frameworkDirectory = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$legacyCompiler = Join-Path $frameworkDirectory 'csc.exe'
$compiler = $Compiler
$iconFile = Join-Path $projectRoot 'assets\app.ico'
$netstandardAssembly = Join-Path $frameworkDirectory 'netstandard.dll'
$audioLibraryDirectory = Join-Path $projectRoot 'lib\naudio\2.3.0'
$audioLibraries = @(
    (Join-Path $audioLibraryDirectory 'NAudio.Core.dll'),
    (Join-Path $audioLibraryDirectory 'NAudio.Wasapi.dll')
)
# 與 src\DesktopPet.cs 裡啟動時核對的值相同。
$expectedAudioHashes = @{
    'NAudio.Core.dll'   = '4f8d8c4140146674b103c8a3c46fbc4c768a86c0012a167168e3f7da2b3e5c09'
    'NAudio.Wasapi.dll' = 'a05e371abf96195770ac4f84653d987d63731fed528e98c7fe0d10ce66e37d7e'
}

if (-not (Test-Path -LiteralPath $compiler)) {
    throw "找不到 C# 編譯器：$compiler"
}
$isLegacyCompiler = [string]::Equals(
    [IO.Path]::GetFullPath($compiler), [IO.Path]::GetFullPath($legacyCompiler),
    [StringComparison]::OrdinalIgnoreCase)
if ($Deterministic -and $isLegacyCompiler) {
    throw '系統舊版 csc 不支援 /deterministic，請用 -Compiler 指定 Roslyn 的 csc.exe。'
}
if (-not (Test-Path -LiteralPath $sourceFile)) {
    throw "找不到原始碼：$sourceFile"
}
if (-not (Test-Path -LiteralPath $iconFile)) {
    throw "找不到程式圖示：$iconFile"
}
foreach ($audioLibrary in $audioLibraries) {
    if (-not (Test-Path -LiteralPath $audioLibrary)) {
        throw "找不到音訊組件：$audioLibrary"
    }
    $name = Split-Path -Leaf $audioLibrary
    $actual = (Get-FileHash -LiteralPath $audioLibrary -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expectedAudioHashes[$name]) {
        throw "音訊組件的 SHA-256 不符：$name（實際 $actual）"
    }
}

New-Item -ItemType Directory -Force -Path $distDirectory | Out-Null

$wpfDirectory = Join-Path $frameworkDirectory 'WPF'
$references = @(
    (Join-Path $frameworkDirectory 'System.dll'),
    (Join-Path $frameworkDirectory 'System.Core.dll'),
    (Join-Path $frameworkDirectory 'System.Drawing.dll'),
    (Join-Path $frameworkDirectory 'System.Xaml.dll'),
    (Join-Path $frameworkDirectory 'System.Windows.Forms.dll'),
    (Join-Path $wpfDirectory 'WindowsBase.dll'),
    (Join-Path $wpfDirectory 'PresentationCore.dll'),
    (Join-Path $wpfDirectory 'PresentationFramework.dll'),
    $netstandardAssembly
) + $audioLibraries

$referenceArguments = $references | ForEach-Object {
    if (-not (Test-Path -LiteralPath $_)) {
        throw "找不到參考組件：$_"
    }
    "/reference:$_"
}

$arguments = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/highentropyva+',
    '/warn:4',
    "/win32icon:$iconFile",
    "/out:$outputFile"
)
if ($DebugBuild) {
    $arguments += '/define:DEBUG'
}
if ($Deterministic) {
    $arguments += @('/deterministic', "/pathmap:$projectRoot=.")
}
$arguments = $arguments + $referenceArguments + @($sourceFile)

& $compiler $arguments
if ($LASTEXITCODE -ne 0) {
    throw "編譯失敗，csc 結束碼：$LASTEXITCODE"
}

foreach ($audioLibrary in $audioLibraries) {
    Copy-Item -LiteralPath $audioLibrary -Destination $distDirectory -Force
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') `
    -Destination $distDirectory -Force

Write-Output "Build completed: $outputFile"
