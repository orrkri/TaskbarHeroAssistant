param([switch]$WithAnalytics)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$cache=Join-Path $root '.cache'
New-Item -ItemType Directory -Force $cache | Out-Null
$lock=Get-Content -LiteralPath (Join-Path $root 'dependencies.lock.json') -Raw | ConvertFrom-Json
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Fetch($package) {
    $path=Join-Path $cache $package.file
    if (!(Test-Path -LiteralPath $path)) {
        $temp=$path+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
        try {
            Invoke-WebRequest -Uri $package.url -OutFile $temp -UseBasicParsing
            if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $package.sha256) {throw ('Download checksum mismatch: '+$package.name)}
            Move-Item -LiteralPath $temp -Destination $path
        } finally {if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp}}
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $package.sha256) {throw ('Cached dependency checksum mismatch: '+$package.name)}
    return $path
}
foreach ($package in $lock.packages) {
    $path=Fetch $package
    $archive=[IO.Compression.ZipFile]::OpenRead($path)
    try {
        $entry=$archive.GetEntry($package.entry)
        if (!$entry) {throw ('Missing dependency entry: '+$package.entry)}
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $cache $package.output),$true)
    } finally {$archive.Dispose()}
}
if ($WithAnalytics) {
    $path=Fetch $lock.optimizer
    $destination=Join-Path $root 'build\app\integrations\TBH-Optimizer-core\bin'
    New-Item -ItemType Directory -Force $destination | Out-Null
    Copy-Item -LiteralPath $path -Destination (Join-Path $destination 'optimizer.exe') -Force
}
Write-Output 'Verified pinned dependencies.'
