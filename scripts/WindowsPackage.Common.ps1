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
    if (-not (Test-Path -LiteralPath (Join-Path $app 'PhotoMotion.exe') -PathType Leaf)) {
        throw 'The Windows executable was not published.'
    }
    # SkiaSharp publishes native debug symbols alongside its runtime DLL.
    [IO.File]::Delete((Join-Path $app 'libSkiaSharp.pdb'))
    Copy-Item -LiteralPath (Join-Path $repository 'LICENSE') -Destination $app

    foreach ($name in @('Install-PhotoMotion.ps1', 'Uninstall-PhotoMotion.ps1', 'WindowsInstall.Common.ps1')) {
        Copy-Item -LiteralPath (Join-Path $ScriptDirectory $name) -Destination $Destination
    }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the .NET SDK used for packaging.' }

    $sourceCommit = $null
    $sourceDirty = $null
    $git = Get-Command git -CommandType Application -ErrorAction SilentlyContinue
    if ($git -and (Test-Path -LiteralPath (Join-Path $repository '.git'))) {
        # The source tree may be on WSL, where Windows Git cannot match its owner.
        $gitOptions = @('--no-optional-locks', '-c', "safe.directory=$($repository.Replace('\', '/'))",
            '-c', 'core.fsmonitor=false', '-C', $repository)
        try {
            $revision = & $git.Source @gitOptions rev-parse --verify HEAD 2>$null
            if ($LASTEXITCODE -eq 0 -and $revision -match '^[a-f0-9]{40,64}$') {
                $changes = @(& $git.Source @gitOptions status --porcelain --untracked-files=all 2>$null)
                if ($LASTEXITCODE -eq 0) {
                    $sourceCommit = $revision
                    $sourceDirty = $changes.Count -gt 0
                }
            }
        } catch {
            Write-Warning 'Git provenance is unavailable for this source directory.'
        }
    }

    @{
        version = $version
        runtime = $Runtime
        dotnetSdk = $sdk
        sourceCommit = $sourceCommit
        sourceDirty = $sourceDirty
    } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $Destination 'package.json') -Encoding UTF8
}
