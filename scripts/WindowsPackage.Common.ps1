function Publish-PhotoMotionPayload {
    param(
        [Parameter(Mandatory)][string]$ScriptDirectory,
        [Parameter(Mandatory)][string]$Destination,
        [Parameter(Mandatory)][string]$Runtime
    )

    $repository = [IO.Path]::GetDirectoryName($ScriptDirectory)
    $project = Join-Path $repository 'src\PhotoMotion.P0\PhotoMotion.P0.csproj'
    $version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
    if (-not $version) { throw 'The project is missing its package version.' }

    $app = Join-Path $Destination 'App'
    [void][IO.Directory]::CreateDirectory($app)
    & dotnet publish $project -c Release -r $Runtime --self-contained true -o $app
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
    if (-not (Test-Path -LiteralPath (Join-Path $app 'PhotoMotion.P0.exe') -PathType Leaf)) {
        throw 'The Windows executable was not published.'
    }
    Copy-Item -LiteralPath (Join-Path $repository 'LICENSE') -Destination $app

    foreach ($name in @('Install-PhotoMotion.ps1', 'Uninstall-PhotoMotion.ps1', 'WindowsInstall.Common.ps1')) {
        Copy-Item -LiteralPath (Join-Path $ScriptDirectory $name) -Destination $Destination
    }
    @{ version = $version; runtime = $Runtime } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $Destination 'package.json') -Encoding UTF8
}
