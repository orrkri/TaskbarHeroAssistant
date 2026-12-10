param([string]$Compiler, [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\build\app\native\bin'))
$ErrorActionPreference='Stop'
if (!$Compiler) {
    $command=Get-Command g++.exe -ErrorAction SilentlyContinue
    if ($command) { $Compiler=$command.Source }
    else { throw 'Install an x64 MinGW-w64 compiler and add its bin directory to PATH, or pass -NativeCompiler.' }
}
$compilerPath=(Resolve-Path -LiteralPath $Compiler).Path
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$OutputDirectory=(Resolve-Path -LiteralPath $OutputDirectory).Path
$previousPath=$env:PATH
$env:PATH=(Split-Path $compilerPath)+';'+$previousPath
Push-Location $PSScriptRoot
try {
    $common=@('-std=c++17','-shared','-O2','-Wall','-Wextra','-Wno-cast-function-type','-static','-static-libgcc','-static-libstdc++')
    $minhook=@('vendor/minhook/src/buffer.c','vendor/minhook/src/hook.c','vendor/minhook/src/trampoline.c','vendor/minhook/src/hde/hde64.c')
    & $compilerPath @common '-o' (Join-Path $OutputDirectory 'TaskbarHeroInputBridge.dll') 'InputBridge.cpp' @minhook
    if ($LASTEXITCODE) { throw 'Input bridge build failed.' }
    & $compilerPath @common '-o' (Join-Path $OutputDirectory 'TaskbarHeroInputFrameBridge.dll') 'FrameBridge.cpp' @minhook '-ld3d11' '-ldxgi' '-lgdi32'
    if ($LASTEXITCODE) { throw 'Frame bridge build failed.' }
} finally { Pop-Location; $env:PATH=$previousPath }
