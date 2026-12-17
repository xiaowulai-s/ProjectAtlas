param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root "artifacts\publish\win-x64"
$zipPath = Join-Path $root "artifacts\ProjectAtlas-portable-win-x64.zip"

if (-not $SkipTests) {
    dotnet test (Join-Path $root "ProjectAtlas.sln") -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Tests failed."
    }
}

if (Test-Path $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

New-Item -ItemType Directory -Path $publishDir -Force | Out-Null

dotnet publish (Join-Path $root "src\ProjectAtlas.App\ProjectAtlas.App.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishReadyToRun=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "Publish failed."
}

if (Test-Path $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
Write-Host "Portable build: $zipPath"
