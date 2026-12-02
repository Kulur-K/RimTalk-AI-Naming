$ErrorActionPreference = "Stop"

# Builds the DLL for the installed game version into <version>\Assemblies and deploys the MOD to the game's Mods folder.
# RimTalk.dll and 0Harmony.dll are compile references only. They are taken from refs\ or, if missing there, from the Workshop folder.
$rimworldRoot = "C:\Program Files (x86)\Steam\steamapps\common\RimWorld"
$workshopRoot = "C:\Program Files (x86)\Steam\steamapps\workshop\content\294100"
$deployDirectory = Join-Path $rimworldRoot "Mods\RimTalkAINaming"
$distributionItems = @("About", "Languages", "1.6", "1.7", "LICENSE")

$compilerCandidates = @(
    "C:\Program Files\Microsoft Visual Studio\18\Insiders\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
)
$compilerPath = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($null -eq $compilerPath) { throw "Roslyn csc.exe not found." }

$gameVersion = ((Get-Content -LiteralPath (Join-Path $rimworldRoot "Version.txt") -TotalCount 1) -split "\.")[0..1] -join "."
Write-Host "Installed RimWorld: $gameVersion" -ForegroundColor Cyan

switch ($gameVersion) {
    "1.6" {
        $referenceDirectory = Join-Path $rimworldRoot "RimWorldWin64_Data\Managed"
        $referenceNames = @("mscorlib", "netstandard", "System", "System.Core", "System.Xml", "System.Xml.Linq",
            "System.Runtime.Serialization", "Assembly-CSharp",
            "UnityEngine.CoreModule", "UnityEngine.IMGUIModule", "UnityEngine.TextRenderingModule")
    }
    "1.7" {
        $referenceDirectory = $rimworldRoot
        $referenceNames = @("System.Private.CoreLib", "System.Runtime", "System.Collections", "System.Linq",
            "System.Threading", "System.Threading.Tasks", "System.Runtime.Serialization", "System.Runtime.Serialization.Primitives",
            "System.Private.DataContractSerialization", "System.Reflection", "System.Reflection.Primitives", "System.Reflection.Emit.ILGeneration", "System.Runtime.Extensions", "System.Text.RegularExpressions",
            "mscorlib", "netstandard", "System", "System.Core", "Assembly-CSharp", "UnityStubs", "Waylith")
    }
    default { throw "Unsupported RimWorld version for building: $gameVersion. Add its references to build.ps1." }
}

function Find-ModDll([string]$fileName, [string]$workshopId) {
    $local = Join-Path $PSScriptRoot "refs\$gameVersion\$fileName"
    if (Test-Path -LiteralPath $local) { return $local }
    $local = Join-Path $PSScriptRoot "refs\$fileName"
    if (Test-Path -LiteralPath $local) { return $local }
    $modRoot = Join-Path $workshopRoot $workshopId
    # Prefer the folder for the installed version, else the newest version folder. Skip archived copies (e.g. RimTalk's LastVersion\).
    $found = Get-ChildItem -LiteralPath $modRoot -Recurse -Filter $fileName -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName.Substring($modRoot.Length) -notmatch '\\LastVersion\\' } |
        Sort-Object @{ Expression = { if ($_.FullName -like "*\$gameVersion\*") { 0 } else { 1 } } },
            @{ Expression = { if ($_.FullName -match '\\(\d+\.\d+)\\') { [version]$matches[1] } else { [version]"0.0" } }; Descending = $true } |
        Select-Object -First 1
    if ($null -eq $found) { throw "$fileName not found. Put it in refs\ or subscribe to Workshop $workshopId." }
    return $found.FullName
}

$references = @()
foreach ($name in $referenceNames) {
    $path = Join-Path $referenceDirectory ($name + ".dll")
    if (Test-Path -LiteralPath $path) { $references += "/r:$path" } else { Write-Host "skip missing reference: $name" -ForegroundColor DarkGray }
}
$references += "/r:" + (Find-ModDll "RimTalk.dll" "3551203752")
$references += "/r:" + (Find-ModDll "0Harmony.dll" "2009463077")
$references | ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }

$output = Join-Path $PSScriptRoot "$gameVersion\Assemblies\RimTalkAINaming.dll"
New-Item -ItemType Directory -Path (Split-Path $output) -Force | Out-Null
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "Source") -Recurse -Filter "*.cs" | Select-Object -ExpandProperty FullName
& $compilerPath /nologo /nostdlib /noconfig /target:library /optimize+ /langversion:latest /nowarn:1701,1702 "/out:$output" @references @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "BUILD SUCCESS: $output" -ForegroundColor Green

if (Test-Path -LiteralPath $deployDirectory) {
    foreach ($dll in Get-ChildItem -LiteralPath $deployDirectory -Recurse -Filter "*.dll") {
        try { $s = [IO.File]::Open($dll.FullName, "Open", "ReadWrite", "None"); $s.Close() }
        catch { throw "Deploy aborted: $($dll.Name) is in use. Close RimWorld and run again." }
    }
}
New-Item -ItemType Directory -Path $deployDirectory -Force | Out-Null
foreach ($item in $distributionItems) {
    $source = Join-Path $PSScriptRoot $item
    if (-not (Test-Path -LiteralPath $source)) { continue }
    $dest = Join-Path $deployDirectory $item
    if (Test-Path -LiteralPath $dest -PathType Container) { [IO.Directory]::Delete($dest, $true) }
    elseif (Test-Path -LiteralPath $dest -PathType Leaf) { [IO.File]::Delete($dest) }
    Copy-Item -LiteralPath $source -Destination $dest -Recurse -Force
}
Write-Host "DEPLOYED: $deployDirectory" -ForegroundColor Green
