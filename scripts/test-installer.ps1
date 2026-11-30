#Requires -Version 7.0

param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-beta\.[1-9][0-9]*)?$')]
    [string] $Version,
    [ValidateSet('win', 'beta')]
    [string] $Channel = 'win'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$setup = Join-Path $repo "artifacts/releases/$Version/FlexTFTP-$Channel-Setup.exe"
$install = Join-Path $env:LOCALAPPDATA "FlexTFTP-Test-$([Guid]::NewGuid().ToString('N'))"
$app = Join-Path $install 'current/FlexTFTP.exe'
$updater = Join-Path $install 'Update.exe'

try {
    $result = Start-Process -FilePath $setup -ArgumentList '--silent', '--installto', ('"{0}"' -f $install) -Wait -PassThru
    if ($result.ExitCode -ne 0 -or -not (Test-Path $app) -or -not (Test-Path $updater)) {
        throw "The installer failed with exit code $($result.ExitCode)."
    }

    [xml] $manifest = Get-Content -LiteralPath (Join-Path $install 'current/sq.version') -Raw
    if ($manifest.package.metadata.id -ne 'FlexTFTP.Desktop' -or
        $manifest.package.metadata.version -ne $Version -or $manifest.package.metadata.channel -ne $Channel) {
        throw 'The installed application has an unexpected version or channel.'
    }

    # The lifecycle entry point must exit without displaying the main window.
    $hook = Start-Process -FilePath $app -ArgumentList '--veloapp-install', $Version -PassThru
    if (-not $hook.WaitForExit(10000)) {
        $hook.Kill()
        throw 'The installed application did not handle the Velopack lifecycle hook.'
    }
    if ($hook.ExitCode -ne 0) {
        throw "The installed application failed to start with exit code $($hook.ExitCode)."
    }
}
finally {
    if (Test-Path -LiteralPath $updater) {
        $result = Start-Process -FilePath $updater -ArgumentList 'uninstall', '--silent' -Wait -PassThru
        if ($result.ExitCode -ne 0) {
            throw "The installer could not be removed (exit code $($result.ExitCode))."
        }
    }
}
