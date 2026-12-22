param([string]$NativeCompiler, [switch]$ManagedOnly, [switch]$WithAnalytics, [string]$AssetDirectory = (Join-Path $PSScriptRoot 'local-assets\assets'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw '.NET Framework 4.8 x64 compiler is required.' }
$bin = Join-Path $PSScriptRoot 'build\app'
New-Item -ItemType Directory -Force $bin | Out-Null
function Compile([string[]]$Arguments) {
    & $csc /nologo /optimize+ /platform:x64 /langversion:5 $Arguments
    if ($LASTEXITCODE) { throw 'Managed compilation failed.' }
}
Push-Location $PSScriptRoot
try {
    & (Join-Path $PSScriptRoot "scripts\restore.ps1") -WithAnalytics:$WithAnalytics
    $winrefs = @('System.Runtime.WindowsRuntime.dll','System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.ObjectModel.dll') | ForEach-Object { '/r:'+(Join-Path (Split-Path $csc) $_) }
    $winrefs += @('Windows.Foundation','Windows.Globalization','Windows.Graphics','Windows.Media','Windows.Storage') | ForEach-Object { '/r:'+(Join-Path $env:WINDIR ('System32\WinMetadata\'+$_+'.winmd')) }
    Copy-Item -LiteralPath '.cache\AntdUI.dll' -Destination $bin -Force
    Compile (@('/target:library','/out:build\app\TaskbarHeroAnalytics.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:Microsoft.VisualBasic.dll','/resource:src\Analytics\wave-health-1.3.2.tsv,WaveHealth.tsv') + (Get-ChildItem 'src\Analytics\*.cs').FullName)
    Compile (@('/target:library','/out:build\app\TaskbarHeroItemRules.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:.cache\AntdUI.dll','/resource:src\Rules\equipment-category.tsv,EquipmentCategory.tsv') + (Get-ChildItem 'src\Rules\*.cs').FullName)
    Compile (@('/target:library','/out:build\app\FrameCapture.dll','/r:System.Drawing.dll') + (Get-ChildItem 'src\Capture\*.cs').FullName)
    Compile @('/target:winexe','/main:WatchProgram','/out:build\app\TaskbarHeroWatch.exe','/r:build\app\FrameCapture.dll','src\App\SessionWatch.cs','src\Watch\Program.cs')
    Compile (@('/target:winexe','/unsafe','/main:AssistantV2','/out:build\app\TaskbarHeroAssistant.exe','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll','/r:System.Runtime.Serialization.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:Microsoft.VisualBasic.dll','/r:build\app\AntdUI.dll','/r:build\app\TaskbarHeroAnalytics.dll','/r:build\app\TaskbarHeroItemRules.dll','/r:build\app\FrameCapture.dll') + $winrefs + (Get-ChildItem 'src\App' -Recurse -Filter '*.cs').FullName)
    Move-Item -LiteralPath 'build\app\TaskbarHeroAssistant.exe' -Destination 'build\app\TaskbarHero挂机助手.exe' -Force
    if (Test-Path -LiteralPath $AssetDirectory) { Copy-Item -LiteralPath $AssetDirectory -Destination $bin -Force -Recurse }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE'),(Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.md'),(Join-Path $PSScriptRoot 'README.md'),(Join-Path $PSScriptRoot 'CONTRIBUTING.md'),(Join-Path $PSScriptRoot 'CHANGELOG.md') -Destination $bin -Force
    foreach ($folder in 'docs','licenses') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $folder) -Destination $bin -Recurse -Force }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets.manifest.json'),(Join-Path $PSScriptRoot 'dependencies.lock.json') -Destination $bin -Force
    New-Item -ItemType Directory -Force (Join-Path $bin 'scripts') | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'scripts\import-assets.ps1'),(Join-Path $PSScriptRoot 'scripts\install-analysis.ps1') -Destination (Join-Path $bin 'scripts') -Force
    if (!$ManagedOnly) { & (Join-Path $PSScriptRoot 'native\build.ps1') -Compiler $NativeCompiler -OutputDirectory (Join-Path $bin 'native\bin') }
    Write-Output ('Build complete: '+$bin)
} finally { Pop-Location }
