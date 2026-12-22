#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameDir,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GameDir).Path
$references = foreach ($name in @(
    'dotnet\System.Private.CoreLib.dll', 'dotnet\System.Runtime.dll', 'dotnet\netstandard.dll',
    'dotnet\System.Collections.dll', 'dotnet\System.IO.FileSystem.dll', 'dotnet\System.Runtime.InteropServices.dll',
    'dotnet\System.Reflection.dll', 'BepInEx\interop\Assembly-CSharp.dll',
    'BepInEx\core\BepInEx.Core.dll', 'BepInEx\core\BepInEx.Unity.IL2CPP.dll', 'BepInEx\core\MonoMod.RuntimeDetour.dll',
    'BepInEx\core\Il2CppInterop.Runtime.dll', 'BepInEx\core\Il2CppInterop.Common.dll',
    'BepInEx\interop\Il2Cppmscorlib.dll', 'BepInEx\interop\UnityEngine.CoreModule.dll',
    'BepInEx\plugins\TBH.DpsMeter.dll'
)) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Resolve-Path -LiteralPath (Join-Path $game $name)).Path)
}
$syntax = foreach ($file in 'DamageSnapshot.cs','MonsterDamage142.cs','DamagePolicy.cs') {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot $file)))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary
).WithDeterministic($true).WithAllowUnsafe($true).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'TbhHelper.DamageSnapshot', [Microsoft.CodeAnalysis.SyntaxTree[]]@($syntax),
    [Microsoft.CodeAnalysis.MetadataReference[]]$references, $options)
$bytes = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($bytes)
    if (!$result.Success) { throw ($result.Diagnostics -join [Environment]::NewLine) }
    [IO.File]::WriteAllBytes([IO.Path]::GetFullPath($OutputPath), $bytes.ToArray())
} finally { $bytes.Dispose() }
