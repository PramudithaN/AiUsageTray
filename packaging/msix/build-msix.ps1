param(
    [Parameter(Mandatory = $false)]
    [string]$Version = "1.1.1",

    [Parameter(Mandatory = $false)]
    [string[]]$Rids = @("win-x64", "win-arm64")
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must be in X.Y.Z format (got '$Version')."
}

$msixVersion = "$Version.0"
$repoRoot = (Resolve-Path "$PSScriptRoot\..\..").Path
$csproj = Join-Path $repoRoot "AiUsageTray.csproj"
$manifestTemplate = Join-Path $PSScriptRoot "Package.appxmanifest"
$assetsDir = Join-Path $PSScriptRoot "Assets"
$stageRoot = Join-Path $PSScriptRoot "stage"
$bundleDir = Join-Path $stageRoot "bundle"
$distDir = Join-Path $repoRoot "dist"

function Find-MakeAppx {
    $cmd = Get-Command makeappx.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $kitRoots = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin",
        "${env:ProgramFiles}\Windows Kits\10\bin"
    )
    foreach ($root in $kitRoots) {
        if (Test-Path $root) {
            $found = Get-ChildItem -Path $root -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }

    throw "makeappx.exe not found. Install the Windows 10/11 SDK or run this script on GitHub Actions (windows-latest)."
}

$makeAppx = Find-MakeAppx
Write-Host "Using makeappx: $makeAppx"

if (Test-Path $stageRoot) { Remove-Item $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $bundleDir, $distDir | Out-Null

$archMap = @{
    "win-x64"   = "x64"
    "win-arm64" = "arm64"
}

foreach ($rid in $Rids) {
    if (-not $archMap.ContainsKey($rid)) {
        throw "Unsupported RID '$rid'. Expected win-x64 or win-arm64."
    }
    $arch = $archMap[$rid]
    $stageDir = Join-Path $stageRoot $rid

    Write-Host "Publishing $rid ($msixVersion)..."
    dotnet publish $csproj `
        -c Release `
        -r $rid `
        --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -p:Version=$Version `
        -p:AssemblyVersion=$msixVersion `
        -p:FileVersion=$msixVersion `
        -o $stageDir

    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    Copy-Item -Path $assetsDir -Destination (Join-Path $stageDir "Assets") -Recurse -Force

    $manifestContent = (Get-Content -Path $manifestTemplate -Raw) `
        -replace '__VERSION__', $msixVersion `
        -replace '__ARCH__', $arch
    Set-Content -Path (Join-Path $stageDir "AppxManifest.xml") -Value $manifestContent -Encoding UTF8

    $msixPath = Join-Path $bundleDir "AiUsageTray-$rid.msix"
    & $makeAppx pack /d $stageDir /p $msixPath /o
    if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed for $rid" }
}

$msixOutDir = Join-Path $distDir "msix"
New-Item -ItemType Directory -Force -Path $msixOutDir | Out-Null
$bundlePath = Join-Path $msixOutDir "AiUsageTray-$Version.msixbundle"
& $makeAppx bundle /d $bundleDir /p $bundlePath /o
if ($LASTEXITCODE -ne 0) { throw "makeappx bundle failed" }

Write-Host "Created MSIX bundle: $bundlePath"
