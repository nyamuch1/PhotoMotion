[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'WindowsInstall.Common.ps1')
$operationLock = Enter-PhotoMotionInstallOperation
try {
    $paths = Get-PhotoMotionInstallPaths
    Assert-PhotoMotionStopped
    Assert-PhotoMotionRegistryOwned $paths

    $id = [Guid]::NewGuid().ToString('N')
    $retired = Join-Path $paths.Parent ".photomotion-retired-$id"
    $shortcutBackup = $paths.Shortcut + ".retired-$id"
    $runCommand = '"' + $paths.Exe + '" --background'
    $removedRun = $false
    try {
        if (Test-Path -LiteralPath $paths.Root) {
            Assert-PhotoMotionInstallOwned $paths.Root
            [IO.Directory]::Move($paths.Root, $retired)
        }
        if ((Test-Path -LiteralPath $paths.Shortcut -PathType Leaf) -and
            (Get-PhotoMotionShortcutTarget $paths.Shortcut) -eq $paths.Exe) {
            [IO.File]::Move($paths.Shortcut, $shortcutBackup)
        }
        if (Test-Path -LiteralPath $paths.RunKey) {
            $registry = Get-Item -LiteralPath $paths.RunKey
            try { $existing = $registry.GetValue($paths.RunName) } finally { $registry.Close() }
            if ($existing -is [string] -and $existing -eq $runCommand) {
                Remove-ItemProperty -LiteralPath $paths.RunKey -Name $paths.RunName
                $removedRun = $true
            }
        }
        if (Test-Path -LiteralPath $paths.UninstallKey) {
            Remove-Item -LiteralPath $paths.UninstallKey
        }
    } catch {
        Invoke-PhotoMotionRollbackStep "Restoring the installation from '$retired'" {
            if ([IO.Directory]::Exists($retired)) { [IO.Directory]::Move($retired, $paths.Root) }
        }
        Invoke-PhotoMotionRollbackStep "Restoring the Start menu shortcut from '$shortcutBackup'" {
            if ([IO.File]::Exists($shortcutBackup)) { [IO.File]::Move($shortcutBackup, $paths.Shortcut) }
        }
        if ($removedRun) {
            Invoke-PhotoMotionRollbackStep 'Restoring the startup registration' {
                Set-ItemProperty -LiteralPath $paths.RunKey -Name $paths.RunName -Value $runCommand
            }
        }
        throw
    }

    try {
        if ([IO.Directory]::Exists($retired)) { [IO.Directory]::Delete($retired, $true) }
        if ([IO.File]::Exists($shortcutBackup)) { [IO.File]::Delete($shortcutBackup) }
    } catch {
        Write-Warning "Unregistered, but some installer files could not be cleaned: $retired or $shortcutBackup"
    }
    Write-Host 'Uninstalled. Saved settings and original photos were retained.'
} finally {
    $operationLock.ReleaseMutex()
    $operationLock.Dispose()
}
