param([string]$Version='0.1.0-rc1')
$ErrorActionPreference='Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') {throw 'Invalid version.'}
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
function ZipFiles([string]$ArchivePath,[string]$Base,[string[]]$Files) {
    if (Test-Path -LiteralPath $ArchivePath) {throw ('Package exists; choose a new -Version or move the previous artifact: '+$ArchivePath)}
    $zip=[IO.Compression.ZipFile]::Open($ArchivePath,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in ($Files | Sort-Object -Unique)) {
            $full=[IO.Path]::GetFullPath((Join-Path $Base $file))
            if (!$full.StartsWith($Base.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Path outside package root.'}
            if (!(Test-Path -LiteralPath $full -PathType Leaf)) {throw ('Missing package file: '+$file)}
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$full,$file.Replace('\','/'),[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally {$zip.Dispose()}
    Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256 | Select-Object Hash,Path
}
$source=@('LICENSE','README.md','CONTRIBUTING.md','CHANGELOG.md','THIRD_PARTY_NOTICES.md','.gitignore','.gitattributes','dependencies.lock.json','assets.manifest.json','build.ps1','test.ps1')
$extensions=@('.cs','.cpp','.c','.h','.ps1','.md','.txt','.json','.tsv','.yml','.yaml','.go','.mod','.sum')
foreach ($folder in 'src','native','tests','scripts','docs','licenses','integrations','.github') {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root $folder) -Recurse -File -Force) {
        $relative=$file.FullName.Substring($root.Length+1)
        if ($relative -match '(^|\\)(bin|obj|build|\.cache|\.git|validation|local-assets)(\\|$)') {continue}
        if ($relative -like 'native\vendor\minhook\*' -and $relative -notmatch '^native\\vendor\\minhook\\(src|include)\\' -and $file.Name -notin @('LICENSE.txt','AUTHORS.txt','README.md')) {continue}
        if ($file.Extension -in $extensions -or $file.Name -eq 'LICENSE' -or $relative -eq 'docs\overview.png') {$source+=$relative}
    }
}
ZipFiles (Join-Path $dist ('TaskbarHeroAssistant-source-'+$Version+'.zip')) $root $source
$bin=Join-Path $root 'build\app'
$runtime=@('TaskbarHero挂机助手.exe','TaskbarHeroItemRules.dll','FrameCapture.dll','TaskbarHeroAnalytics.dll','AntdUI.dll','native\bin\TaskbarHeroInputBridge.dll','native\bin\TaskbarHeroInputFrameBridge.dll','LICENSE','README.md','CONTRIBUTING.md','CHANGELOG.md','THIRD_PARTY_NOTICES.md','assets.manifest.json','scripts\import-assets.ps1','scripts\install-analysis.ps1','dependencies.lock.json')
$runtime += 'TaskbarHeroWatch.exe'
foreach ($folder in 'docs','licenses') {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $bin $folder) -Recurse -File) {$runtime+=$file.FullName.Substring($bin.Length+1)}
}
ZipFiles (Join-Path $dist ('TaskbarHeroAssistant-windows-x64-'+$Version+'.zip')) $bin $runtime
Get-ChildItem -LiteralPath $dist -Filter '*.zip' | Get-FileHash -Algorithm SHA256 | ForEach-Object {$_.Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($_.Path)} | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII
