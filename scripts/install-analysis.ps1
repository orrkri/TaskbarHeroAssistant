param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$lock=Get-Content -LiteralPath (Join-Path $root 'dependencies.lock.json') -Raw | ConvertFrom-Json
$package=$lock.optimizer
$app=if(Test-Path -LiteralPath (Join-Path $root 'src')){Join-Path $root 'build\app'}else{$root}
$directory=Join-Path $app 'integrations\TBH-Optimizer-core\bin'
New-Item -ItemType Directory -Force $directory | Out-Null
$path=Join-Path $directory 'optimizer.exe'
if (Test-Path -LiteralPath $path) {
    if ((Get-FileHash -LiteralPath $path).Hash -eq $package.sha256) {Write-Output 'Pinned analysis component is already installed.';return}
    throw 'A different optimizer.exe already exists. Preserve or move it before installing this pinned version.'
}
$temp=Join-Path $directory ('optimizer-'+[Guid]::NewGuid().ToString('N')+'.tmp')
try {
    Invoke-WebRequest -Uri $package.url -OutFile $temp -UseBasicParsing
    if ((Get-FileHash -LiteralPath $temp).Hash -ne $package.sha256) {throw 'Analysis component checksum mismatch.'}
    Move-Item -LiteralPath $temp -Destination $path
} finally {if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp}}
Write-Output 'Analysis component installed and verified; no program was started.'
