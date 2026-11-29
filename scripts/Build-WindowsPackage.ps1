[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$scriptDirectory = [IO.Path]::GetDirectoryName($PSCommandPath)
$repository = [IO.Path]::GetDirectoryName($scriptDirectory)
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repository 'artifacts'
}
. (Join-Path $scriptDirectory 'WindowsPackage.Common.ps1')

$stage = Join-Path ([IO.Path]::GetTempPath()) ("PhotoMotion-package-" + [Guid]::NewGuid().ToString('N'))
try {
    Publish-PhotoMotionPayload -ScriptDirectory $scriptDirectory -Destination $stage -Runtime $Runtime
    $metadata = Get-Content -LiteralPath (Join-Path $stage 'package.json') -Raw | ConvertFrom-Json

    [void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
    $output = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
    $name = "PhotoMotion-Wallpaper-$($metadata.version)-$Runtime.zip"
    $archive = Join-Path $output $name
    $archiveInputs = @(Get-ChildItem -LiteralPath $stage | ForEach-Object { $_.FullName })
    Compress-Archive -LiteralPath $archiveInputs -DestinationPath $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath ($archive + '.sha256') -Value "$hash  $name" -Encoding ASCII
    Write-Host "Package: $archive"
} finally {
    if ([IO.Directory]::Exists($stage)) { [IO.Directory]::Delete($stage, $true) }
}
