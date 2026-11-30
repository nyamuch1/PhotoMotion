[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [string]$OutputDirectory,
    [string]$PackagePath,
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$scriptDirectory = [IO.Path]::GetDirectoryName($PSCommandPath)
$repository = [IO.Path]::GetDirectoryName($scriptDirectory)
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repository 'artifacts'
}

if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    $command = Get-Command makensis.exe -CommandType Application -ErrorAction SilentlyContinue
    if ($command) {
        $CompilerPath = $command.Source
    } else {
        $roots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'))
        $CompilerPath = $roots | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'NSIS\makensis.exe' } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if ([string]::IsNullOrWhiteSpace($CompilerPath) -or -not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'NSIS compiler not found. Install it with: winget install --id NSIS.NSIS --exact'
}
$compiler = (Resolve-Path -LiteralPath $CompilerPath).ProviderPath
$compilerVersion = (& $compiler /VERSION | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot read the NSIS compiler version.' }
$compilerRelease = [regex]::Match($compilerVersion, '^v?3\.(\d+)')
if (-not $compilerRelease.Success -or [int]$compilerRelease.Groups[1].Value -lt 11) {
    throw "NSIS 3.11 or newer in the 3.x series is required; found '$compilerVersion'."
}
Write-Host "Compiler: NSIS $compilerVersion"

$stage = Join-Path ([IO.Path]::GetTempPath()) ("PhotoMotion-setup-" + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    $payload = Join-Path $stage 'payload'
    if ([string]::IsNullOrWhiteSpace($PackagePath)) {
        . (Join-Path $scriptDirectory 'WindowsPackage.Common.ps1')
        Publish-PhotoMotionPayload -ScriptDirectory $scriptDirectory -Destination $payload -Runtime $Runtime
    } else {
        if (-not (Test-Path -LiteralPath $PackagePath -PathType Leaf)) {
            throw "Optional source ZIP not found: $PackagePath. Omit -PackagePath to build Setup.exe from source."
        }
        $archive = (Resolve-Path -LiteralPath $PackagePath).ProviderPath
        $hashFile = $archive + '.sha256'
        if (Test-Path -LiteralPath $hashFile -PathType Leaf) {
            $expected = ((Get-Content -LiteralPath $hashFile -Raw).Trim() -split '\s+')[0]
            if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
                throw 'The source ZIP did not match its SHA-256 checksum.'
            }
        }
        Expand-Archive -LiteralPath $archive -DestinationPath $payload
    }
    $exeName = 'PhotoMotion.exe'
    if ($PackagePath -and -not (Test-Path -LiteralPath (Join-Path $payload "App\$exeName") -PathType Leaf)) {
        $exeName = 'PhotoMotion.P0.exe'
    }
    foreach ($name in @(
        "App\$exeName", 'App\hostfxr.dll', 'App\coreclr.dll',
        'Install-PhotoMotion.ps1', 'Uninstall-PhotoMotion.ps1', 'WindowsInstall.Common.ps1', 'package.json'
    )) {
        if (-not (Test-Path -LiteralPath (Join-Path $payload $name) -PathType Leaf)) {
            throw "The installer payload is missing $name."
        }
    }

    $metadata = Get-Content -LiteralPath (Join-Path $payload 'package.json') -Raw | ConvertFrom-Json
    if ($metadata.version -notmatch '^\d+\.\d+\.\d+$' -or $metadata.runtime -notin @('win-x64', 'win-arm64')) {
        throw 'The installer payload metadata is invalid.'
    }
    if ($PSBoundParameters.ContainsKey('Runtime') -and $metadata.runtime -ne $Runtime) {
        throw "The source package runtime does not match $Runtime."
    }

    $name = "PhotoMotion-Wallpaper-$($metadata.version)-$($metadata.runtime)-Setup.exe"
    $setup = Join-Path $stage $name
    $definition = Join-Path $scriptDirectory 'PhotoMotionSetup.nsi'
    $icon = Join-Path $repository 'src\PhotoMotion.P0\Assets\PhotoMotion.ico'
    & $compiler /V3 "/DPM_PAYLOAD=$payload" "/DPM_SETUP=$setup" "/DPM_ICON=$icon" "/DPM_EXE=$exeName" "/DPM_VERSION=$($metadata.version)" "/DPM_RUNTIME=$($metadata.runtime)" $definition
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $setup -PathType Leaf)) {
        throw "NSIS did not produce the installer ($LASTEXITCODE)."
    }

    [void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
    $output = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
    $destination = Join-Path $output $name
    Copy-Item -LiteralPath $setup -Destination $destination -Force
    $hash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath ($destination + '.sha256') -Value "$hash  $name" -Encoding ASCII
    @{
        artifact = $name
        sha256 = $hash
        nsis = $compilerVersion
        package = $metadata
    } | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath ($destination + '.build.json') -Encoding UTF8
    Write-Host "Installer: $destination"
} finally {
    [IO.Directory]::Delete($stage, $true)
}
