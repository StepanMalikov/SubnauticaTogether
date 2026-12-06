param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$gamePath = (Resolve-Path -LiteralPath $GameDir).Path

$requiredFiles = @(
    (Join-Path $gamePath "Subnautica.exe"),
    (Join-Path $gamePath "BepInEx\core\BepInEx.dll"),
    (Join-Path $gamePath "Subnautica_Data\Managed\UnityEngine.CoreModule.dll"),
    (Join-Path $gamePath "Subnautica_Data\Managed\UnityEngine.PhysicsModule.dll")
)

foreach ($file in $requiredFiles) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "Required file not found: $file. Check the game folder and install BepInEx 5."
    }
}

Push-Location $repoRoot
try {
    dotnet restore ".\SubnauticaTogether.sln"
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }

    dotnet build ".\SubnauticaTogether.sln" --configuration Release "-p:GameDir=$gamePath"
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

    Write-Host ""
    Write-Host "Build completed. Plugin files should be in:"
    Write-Host (Join-Path $gamePath "BepInEx\plugins\SubnauticaTogether")
}
finally {
    Pop-Location
}
