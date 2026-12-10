param([string]$Compiler,[Parameter(Mandatory=$true)][string]$BinaryDirectory)
$ErrorActionPreference='Stop'
if (!$Compiler) { $Compiler=(Get-Command g++.exe -ErrorAction Stop).Source }
$compilerPath=(Resolve-Path -LiteralPath $Compiler).Path
$root=Split-Path -Parent $PSScriptRoot
$output=Join-Path $root 'build\NativeFrameTests.exe'
$previousPath=$env:PATH
$env:PATH=(Split-Path $compilerPath)+';'+$previousPath
try {
    & $compilerPath '-std=c++17' '-O2' '-static' '-municode' '-o' $output (Join-Path $root 'tests\NativeFrameTests.cpp') '-ld3d11' '-ldxgi'
    if ($LASTEXITCODE) { throw 'Native test compilation failed.' }
    & $output (Join-Path $BinaryDirectory 'native\bin\TaskbarHeroInputFrameBridge.dll')
    if ($LASTEXITCODE) { throw 'Native frame tests failed.' }
} finally { $env:PATH=$previousPath }
