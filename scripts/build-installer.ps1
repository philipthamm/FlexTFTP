#Requires -Version 5.1

param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-beta\.[1-9][0-9]*)?$')]
    [string] $Version,
    [ValidateSet('win', 'beta')]
    [string] $Channel = 'win'
)

$ErrorActionPreference = 'Stop'
if (($Channel -eq 'beta') -ne ($Version -match '-beta\.')) {
    throw 'The version and release channel must match.'
}

$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'FlexTFTP/FlexTFTP.csproj'
$icon = Join-Path $repo 'FlexTFTP/cow_ufo_v5.ico'
$staging = Join-Path $repo "artifacts/staging/$([Guid]::NewGuid().ToString('N'))"
$publish = Join-Path $staging 'publish'
$packages = Join-Path $staging 'packages'
$output = Join-Path $repo "artifacts/releases/$Version"

Push-Location $repo
try {
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'Could not restore Velopack.' }

    & dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish `
        "-p:Version=$Version" -p:PublishSingleFile=false -p:EnableWindowsTargeting=true -p:ContinuousIntegrationBuild=true
    if ($LASTEXITCODE -ne 0) { throw 'The Windows build failed.' }

    $packArgs = @('vpk')
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        $packArgs += '[win]'
    }
    # Keep the application directory separate from the existing FlexTFTP user data directory.
    $packageId = 'FlexTFTP.Desktop'
    $packArgs += @(
        'pack', '--packId', $packageId, '--packTitle', 'FlexTFTP', '--packVersion', $Version,
        '--packDir', $publish, '--mainExe', 'FlexTFTP.exe', '--runtime', 'win10-x64', '--channel', $Channel,
        '--icon', $icon, '--shortcuts', 'StartMenuRoot', '--aumid', 'FlexTFTP', '--delta', 'None', '--outputDir', $packages
    )
    & dotnet @packArgs
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the installer.' }

    $suffix = if ($Channel -eq 'beta') { '-beta' } else { '' }
    $package = "$packageId-$Version$suffix-full.nupkg"
    $feed = "releases.$Channel.json"
    $setup = "$packageId-$Channel-Setup.exe"
    foreach ($file in @($setup, $package, $feed)) {
        if (-not (Test-Path -LiteralPath (Join-Path $packages $file) -PathType Leaf)) {
            throw "Missing release file $file."
        }
    }

    $feedAsset = (Get-Content -LiteralPath (Join-Path $packages $feed) -Raw | ConvertFrom-Json).Assets
    $packageFile = Get-Item -LiteralPath (Join-Path $packages $package)
    $hash = (Get-FileHash -LiteralPath $packageFile.FullName -Algorithm SHA256).Hash
    if (@($feedAsset).Count -ne 1 -or $feedAsset.PackageId -ne $packageId -or
        $feedAsset.Type -ne 'Full' -or $feedAsset.Version -ne $Version -or
        $feedAsset.FileName -ne $package -or $feedAsset.Size -ne $packageFile.Length -or $feedAsset.SHA256 -ne $hash) {
        throw 'The update feed does not match the packaged release.'
    }

    New-Item -ItemType Directory -Path $output -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $packages $setup) -Destination (Join-Path $output "FlexTFTP-$Channel-Setup.exe") -Force
    Copy-Item -LiteralPath $packageFile.FullName, (Join-Path $packages $feed) -Destination $output -Force
    Write-Output $output
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
