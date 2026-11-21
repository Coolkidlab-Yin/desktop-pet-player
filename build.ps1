$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceFile = Join-Path $projectRoot 'src\DesktopPet.cs'
$distDirectory = Join-Path $projectRoot 'dist'
$outputFile = Join-Path $distDirectory 'DesktopPet.exe'
$frameworkDirectory = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $frameworkDirectory 'csc.exe'
$iconFile = Join-Path $projectRoot 'assets\app.ico'
$netstandardAssembly = Join-Path $frameworkDirectory 'netstandard.dll'
$audioLibraryDirectory = Join-Path $projectRoot 'lib\naudio\2.3.0'
$audioLibraries = @(
    (Join-Path $audioLibraryDirectory 'NAudio.Core.dll'),
    (Join-Path $audioLibraryDirectory 'NAudio.Wasapi.dll')
)

if (-not (Test-Path -LiteralPath $compiler)) {
    throw "找不到 C# 編譯器：$compiler"
}
if (-not (Test-Path -LiteralPath $sourceFile)) {
    throw "找不到原始碼：$sourceFile"
}
if (-not (Test-Path -LiteralPath $iconFile)) {
    throw "找不到程式圖示：$iconFile"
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
    '/warn:4',
    "/win32icon:$iconFile",
    "/out:$outputFile"
) + $referenceArguments + @($sourceFile)

& $compiler $arguments
if ($LASTEXITCODE -ne 0) {
    throw "編譯失敗，csc 結束碼：$LASTEXITCODE"
}

foreach ($audioLibrary in $audioLibraries) {
    Copy-Item -LiteralPath $audioLibrary -Destination $distDirectory -Force
}
Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') `
    -Destination $distDirectory -Force

# 對外發布的四個檔放 player\，切圖網頁會從 GitHub 上的這個資料夾抓
$webPlayerDirectory = Join-Path $projectRoot 'player'
New-Item -ItemType Directory -Force -Path $webPlayerDirectory | Out-Null
foreach ($name in @('DesktopPet.exe', 'NAudio.Core.dll', 'NAudio.Wasapi.dll', 'THIRD-PARTY-NOTICES.md')) {
    Copy-Item -LiteralPath (Join-Path $distDirectory $name) -Destination $webPlayerDirectory -Force
}

Write-Output "Build completed: $outputFile"
