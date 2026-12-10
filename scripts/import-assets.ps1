param([Parameter(Mandatory=$true)][string]$Path,[string]$Destination)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if (!$Destination) {if (Test-Path -LiteralPath (Join-Path $root 'src')) {$Destination=Join-Path $root 'local-assets\assets'} else {$Destination=Join-Path $root 'assets'}}
$source=(Resolve-Path -LiteralPath $Path).Path
$manifest=Get-Content -LiteralPath (Join-Path $root 'assets.manifest.json') -Raw | ConvertFrom-Json
$zip=$null
$embedded=$null
if ([IO.Path]::GetExtension($source) -eq '.zip') {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::OpenRead($source)
} elseif (Test-Path -LiteralPath (Join-Path $source 'assets')) {
    $rules=Join-Path $source 'TaskbarHeroItemRules.dll'
    if (Test-Path -LiteralPath $rules) { $embedded=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($rules)) }
    $source=Join-Path $source 'assets'
}
$verified=@{}
try {
    foreach ($entry in $manifest.files) {
        if ([IO.Path]::GetFileName($entry.name) -ne $entry.name) {throw 'Invalid asset name in manifest.'}
        [byte[]]$bytes=$null
        if ($zip) {
            $item=$zip.GetEntry('assets/'+$entry.name)
            if (!$item) {throw ('Missing archive asset: '+$entry.name)}
            if ($item.Length -ne $entry.bytes) {throw ('Asset size mismatch: '+$entry.name)}
            $stream=$item.Open();$buffer=[IO.MemoryStream]::new()
            try {$stream.CopyTo($buffer);$bytes=$buffer.ToArray()} finally {$stream.Dispose();$buffer.Dispose()}
        } else {
            $file=Join-Path $source $entry.name
            if (Test-Path -LiteralPath $file) {$bytes=[IO.File]::ReadAllBytes($file)}
            elseif ($embedded -and $entry.name -in @('corrosion-tooltip-labels.png','corrosion-pollution-counter.png')) {
                $resource=if($entry.name -eq 'corrosion-tooltip-labels.png'){'CorrosionTooltipLabels.png'}else{'CorrosionPollutionCounter.png'}
                $stream=$embedded.GetManifestResourceStream($resource)
                if ($stream) {$buffer=[IO.MemoryStream]::new();try {$stream.CopyTo($buffer);$bytes=$buffer.ToArray()}finally{$stream.Dispose();$buffer.Dispose()}}
            }
        }
        if (!$bytes) {throw ('Missing asset: '+$entry.name)}
        $sha=[Security.Cryptography.SHA256]::Create()
        try {$hash=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
        if ($hash -ne $entry.sha256) {throw ('Asset version/hash mismatch: '+$entry.name)}
        $verified[$entry.name]=$bytes
    }
    New-Item -ItemType Directory -Force $Destination | Out-Null
    $destinationPath=(Resolve-Path -LiteralPath $Destination).Path
    foreach ($entry in $manifest.files) {[IO.File]::WriteAllBytes((Join-Path $destinationPath $entry.name),$verified[$entry.name])}
    [IO.File]::WriteAllLines((Join-Path $destinationPath 'required-files.txt'),[string[]]$verified.Keys,[Text.UTF8Encoding]::new($false))
    Write-Output ('Imported '+$verified.Count+' verified assets to '+$destinationPath)
} finally {if($zip){$zip.Dispose()}}
