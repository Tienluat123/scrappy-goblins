[CmdletBinding()]
param(
    [string]$OutputDir = "",
    [string]$UnityPath = "",
    [switch]$Development
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$ProjectPath = Join-Path $RepoRoot "ScrappyGoblins"

if ([string]::IsNullOrWhiteSpace($UnityPath)) {
    $UnityPath = $env:UNITY_EDITOR_PATH
}

if ([string]::IsNullOrWhiteSpace($UnityPath)) {
    $preferred = "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe"
    if (Test-Path $preferred) {
        $UnityPath = $preferred
    } else {
        # Sort by numeric patch (6000.3.30f1 > 6000.3.9f1), not by string.
        $found = Get-ChildItem "C:\Program Files\Unity\Hub\Editor\6000.3*\Editor\Unity.exe" -ErrorAction SilentlyContinue |
            Sort-Object { [int]($_.FullName -replace '^.*\\6000\.3\.(\d+)[^\\]*\\Editor\\Unity\.exe$', '$1') } -Descending |
            Select-Object -First 1
        if ($found) {
            $UnityPath = $found.FullName
        }
    }
}

if ([string]::IsNullOrWhiteSpace($UnityPath) -or -not (Test-Path $UnityPath)) {
    Write-Error "Unity 6.3 Editor executable not found. Pass -UnityPath or set UNITY_EDITOR_PATH."
    exit 1
}

$PinnedVersion = "6000.3.30f1"  # Repository baseline; keep in sync with ProjectSettings/ProjectVersion.txt on develop.
if ($UnityPath -notmatch [regex]::Escape($PinnedVersion)) {
    Write-Warning "[NET-002] Using '$UnityPath', not the pinned Unity $PinnedVersion. The build may rewrite ProjectVersion.txt and other ProjectSettings files; do not commit those changes."
}

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $RepoRoot "builds\server\linux-x64"
}

# Resolve relative paths against the caller's directory so Unity (which runs from the project folder) and this script agree.
$OutputDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$LogFile = Join-Path $OutputDir "unity-server-build.log"

$unityArgs = @(
    "-batchmode",
    "-nographics",
    "-quit",
    "-disableDedicatedServerBootstrap",
    "-projectPath", "`"$ProjectPath`"",
    "-executeMethod", "ScrappyGoblins.Online.MatchServer.Editor.DedicatedServerBuildRunner.BuildFromCommandLine",
    "-serverOutput", "`"$OutputDir`"",
    "-logFile", "`"$LogFile`""
)

if ($Development) {
    $unityArgs += "-developmentServerBuild"
}

Write-Host "[NET-002] Building Server_Linux Dedicated Server with '$UnityPath'..."
Write-Host "[NET-002] Build log: $LogFile"

$proc = Start-Process -FilePath $UnityPath -ArgumentList $unityArgs -Wait -PassThru
if ($proc.ExitCode -ne 0) {
    Write-Host "[NET-002][FATAL] Dedicated Server build failed with exit code $($proc.ExitCode). Inspect '$LogFile'." -ForegroundColor Red
    exit $proc.ExitCode
}

Write-Host "[NET-002] Dedicated Server build succeeded in '$OutputDir'."
