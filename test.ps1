param([string]$BinaryDirectory = (Join-Path $PSScriptRoot 'build\app'), [switch]$Visual, [switch]$Native, [string]$NativeCompiler)
$ErrorActionPreference='Stop'
$release=(Resolve-Path -LiteralPath $BinaryDirectory).Path
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fixtures=Join-Path $PSScriptRoot 'local-assets\fixtures'
$testRoot=Join-Path $PSScriptRoot ('build\tests\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $testRoot | Out-Null
function Case([string]$Name,[string[]]$ExtraSources=@(),[string[]]$Arguments=@(),[switch]$Forms,[switch]$Cecil,[switch]$AppArgument) {
    $test=Join-Path $testRoot $Name
    New-Item -ItemType Directory -Force $test | Out-Null
    foreach ($binaryName in 'TaskbarHero挂机助手.exe','TaskbarHeroItemRules.dll','TaskbarHeroAnalytics.dll','FrameCapture.dll','AntdUI.dll') { Copy-Item -LiteralPath (Join-Path $release $binaryName) -Destination $test }
    if ($Name -notin 'AssetRequirementsTests','LiveDpsRegression' -and (Test-Path -LiteralPath (Join-Path $release 'assets'))) { Copy-Item -LiteralPath (Join-Path $release 'assets') -Destination $test -Recurse }
    $compile=@('/nologo','/platform:x64','/r:System.Drawing.dll',('/out:'+(Join-Path $test ($Name+'.exe'))))
    if ($Forms) { $compile+='/r:System.Windows.Forms.dll' }
    if ($Cecil) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot '.cache\Mono.Cecil.dll') -Destination $test
        $compile+='/r:'+(Join-Path $test 'Mono.Cecil.dll')
    }
    if ($Name -eq "RecoveryTests") { $compile+="/r:"+(Join-Path $test "FrameCapture.dll") }
    $compile+=Join-Path $PSScriptRoot ('tests\'+$Name+'.cs')
    $compile+=$ExtraSources | ForEach-Object {Join-Path $PSScriptRoot $_}
    & $csc $compile
    if ($LASTEXITCODE) {throw "Compile failed: $Name"}
    if ($AppArgument) { $Arguments=@((Join-Path $test 'TaskbarHero挂机助手.exe')) + $Arguments }
    & (Join-Path $test ($Name+'.exe')) @Arguments
    if ($LASTEXITCODE) {throw "Check failed: $Name"}
}
Case SettingsRegression @('src\Rules\WarehouseSettings.cs','src\Rules\WarehouseTabs.cs') -Forms
Case RecoveryTests -Forms -AppArgument
Case LiveDpsRegression @('integrations\WarmBedBridge\DamagePolicy.cs')
Case CorrosionRulesRegression -AppArgument
if ($Visual) { Case CorrosionIdentityRegression -AppArgument -Arguments @($fixtures) }
else { Case CorrosionIdentityRegression -AppArgument }
Case WatchRegression -Arguments @($release) -Cecil
Case AssetRequirementsTests @('src\Rules\RecognitionAssets.cs')
if ($Visual) {
    if (!(Test-Path -LiteralPath $fixtures)) { throw 'Import local test fixtures before visual verification; see docs/ASSETS.md.' }
    Case WarehouseLoopRegression -Arguments @($release,(Join-Path $fixtures 'warehouse')) -Cecil
    Case TabsRegression @('src\Rules\WarehouseTabs.cs') @((Join-Path $fixtures 'warehouse'))
    Case ChestRegressionTests -Arguments @((Join-Path $fixtures 'chests')) -AppArgument
    Case PlagueCapacityRegression -Arguments @((Join-Path $fixtures 'chests\v140-plague-full.png')) -Cecil -AppArgument
    Case CorrosionReceiptRegression -Arguments @((Join-Path $fixtures 'synthesis')) -Cecil -AppArgument
    Case InventoryScanRegression -Cecil -AppArgument
    Case BossChestRegression @('src\App\ActBossAssets.cs') -AppArgument
    Case CubeRegression -Arguments @((Join-Path $fixtures 'synthesis'),'fixed') -AppArgument
    Case CubeMenuOcrRegression -Arguments @((Join-Path $fixtures 'synthesis\equipment-menu-live.png')) -AppArgument
    Case CubePreparationRegression -Arguments @($release) -Cecil
    Case MaterialPreparationRegression -Arguments @((Join-Path $fixtures 'synthesis')) -Cecil -AppArgument
    Case MaterialSynthesisRegression -Arguments @((Join-Path $fixtures 'synthesis')) -Cecil -AppArgument
    Case AccessorySynthesisRegression -Arguments @((Join-Path $fixtures 'synthesis')) -Cecil -AppArgument
    Case HeroToolbarRegression -Arguments @((Join-Path $fixtures 'synthesis')) -Cecil -AppArgument
    Case PreviewLayouts -Arguments @($testRoot) -Forms -AppArgument
}
if ($Native) { & (Join-Path $PSScriptRoot 'scripts\test-native.ps1') -Compiler $NativeCompiler -BinaryDirectory $release }
Write-Output ('PASS verification complete; no game input. Evidence: '+$testRoot)
