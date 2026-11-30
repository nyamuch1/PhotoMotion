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

    $payload = Join-Path $PSScriptRoot 'App'
    $package = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'package.json') -Raw | ConvertFrom-Json
    if (-not (Test-Path -LiteralPath (Join-Path $payload 'PhotoMotion.exe') -PathType Leaf)) {
        throw 'Extract the complete PhotoMotion package before installing.'
    }
    Assert-PlainDirectoryTree $payload
    [void][IO.Directory]::CreateDirectory($paths.Parent)
    if (([IO.File]::GetAttributes($paths.Parent) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'The per-user Programs directory is a reparse point.'
    }
    $hadInstall = Test-Path -LiteralPath $paths.Root
    if ($hadInstall) { Assert-PhotoMotionInstallOwned $paths.Root }
    $hadShortcut = Test-Path -LiteralPath $paths.Shortcut -PathType Leaf
    if ($hadShortcut) {
        $target = Get-PhotoMotionShortcutTarget $paths.Shortcut
        if ($target -ne $paths.Exe -and -not ($hadInstall -and $target -eq $paths.LegacyExe)) {
            throw 'A shortcut with the same name points to a different program.'
        }
    }

    $id = [Guid]::NewGuid().ToString('N')
    $stage = Join-Path $paths.Parent ".photomotion-stage-$id"
    $backup = Join-Path $paths.Parent ".photomotion-backup-$id"
    $shortcutBackup = $paths.Shortcut + ".backup-$id"
    $swapped = $false
    $completed = $false
    $registryTaken = $false
    $runMigrated = $false
    $legacyRunCommand = '"' + $paths.LegacyExe + '" --background'
    $runCommand = '"' + $paths.Exe + '" --background'
    $oldValues = @{}
    $hadKey = Test-Path -LiteralPath $paths.UninstallKey
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $uninstall = Join-Path $paths.Root 'Uninstall-PhotoMotion.ps1'
    $properties = [ordered]@{
        DisplayName = 'PhotoMotion Wallpaper'
        DisplayVersion = [string]$package.version
        DisplayIcon = $paths.Exe
        InstallLocation = $paths.Root
        UninstallString = "`"$ps`" -NoProfile -ExecutionPolicy Bypass -File `"$uninstall`""
        NoModify = 1
        NoRepair = 1
    }
    try {
        if ($hadKey) {
            $oldRegistry = Get-Item -LiteralPath $paths.UninstallKey
            try {
                foreach ($name in $properties.Keys) {
                    if ($oldRegistry.GetValueNames() -contains $name) {
                        $oldValues[$name] = @($oldRegistry.GetValue($name), $oldRegistry.GetValueKind($name))
                    }
                }
            } finally { $oldRegistry.Close() }
        }
        [void][IO.Directory]::CreateDirectory($stage)
        Copy-Item -LiteralPath $payload -Destination (Join-Path $stage 'App') -Recurse
        foreach ($name in @('Uninstall-PhotoMotion.ps1', 'WindowsInstall.Common.ps1')) {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $stage
        }
        @{
            product = 'PhotoMotionWallpaper'
            version = $package.version
            runtime = $package.runtime
            files = @(Get-PhotoMotionInstallFiles $stage)
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $stage '.photomotion-install.json') -Encoding UTF8
        if (-not (Test-Path -LiteralPath (Join-Path $stage 'App\PhotoMotion.exe') -PathType Leaf)) {
            throw 'The staged installation is incomplete.'
        }

        if ($hadInstall) { [IO.Directory]::Move($paths.Root, $backup) }
        [IO.Directory]::Move($stage, $paths.Root)
        $swapped = $true

        if ($hadShortcut) { [IO.File]::Move($paths.Shortcut, $shortcutBackup) }
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($paths.Shortcut)
        $shortcut.TargetPath = $paths.Exe
        $shortcut.Arguments = '--configure'
        $shortcut.WorkingDirectory = Split-Path $paths.Exe
        $shortcut.Description = 'PhotoMotion Wallpaper'
        $shortcut.Save()

        $newRegistry = Open-PhotoMotionWritableRegistryKey $paths.UninstallSubKey -Create:(-not $hadKey)
        $registryTaken = $true
        try {
            foreach ($name in $properties.Keys) { $newRegistry.SetValue($name, $properties[$name]) }
        } finally { $newRegistry.Close() }

        if ($hadInstall -and (Test-Path -LiteralPath $paths.RunKey)) {
            $runRegistry = Get-Item -LiteralPath $paths.RunKey
            try { $existing = $runRegistry.GetValue($paths.RunName) } finally { $runRegistry.Close() }
            if ($existing -is [string] -and $existing -eq $legacyRunCommand) {
                Set-ItemProperty -LiteralPath $paths.RunKey -Name $paths.RunName -Value $runCommand
                $runMigrated = $true
            }
        }
        $completed = $true
        Write-Host 'Installed. Open PhotoMotion Wallpaper from the Start menu.'
    } catch {
        Invoke-PhotoMotionRollbackStep "Restoring the installation from '$backup'" {
            if ($swapped) { [IO.Directory]::Delete($paths.Root, $true) }
            if ([IO.Directory]::Exists($backup)) { [IO.Directory]::Move($backup, $paths.Root) }
        }
        if ($swapped -and (!$hadShortcut -or [IO.File]::Exists($shortcutBackup))) {
            Invoke-PhotoMotionRollbackStep "Restoring the Start menu shortcut from '$shortcutBackup'" {
                if ([IO.File]::Exists($paths.Shortcut)) { [IO.File]::Delete($paths.Shortcut) }
                if ([IO.File]::Exists($shortcutBackup)) { [IO.File]::Move($shortcutBackup, $paths.Shortcut) }
            }
        }
        if ($runMigrated) {
            Invoke-PhotoMotionRollbackStep 'Restoring the startup registration' {
                Set-ItemProperty -LiteralPath $paths.RunKey -Name $paths.RunName -Value $legacyRunCommand
            }
        }
        if ($registryTaken) {
            Invoke-PhotoMotionRollbackStep 'Restoring the app-list registration' {
                if ($hadKey) {
                    $restoreKey = Open-PhotoMotionWritableRegistryKey $paths.UninstallSubKey
                    try {
                        foreach ($name in $properties.Keys) {
                            if ($oldValues.ContainsKey($name)) {
                                $restoreKey.SetValue($name, $oldValues[$name][0], $oldValues[$name][1])
                            } else { $restoreKey.DeleteValue($name, $false) }
                        }
                    } finally { $restoreKey.Close() }
                } else { Remove-Item -LiteralPath $paths.UninstallKey }
            }
        }
        throw
    } finally {
        try {
            if ([IO.Directory]::Exists($stage)) { [IO.Directory]::Delete($stage, $true) }
            if ($completed) {
                if ([IO.File]::Exists($shortcutBackup)) { [IO.File]::Delete($shortcutBackup) }
                if ([IO.Directory]::Exists($backup)) { [IO.Directory]::Delete($backup, $true) }
            }
        } catch {
            Write-Warning "Installer cleanup was incomplete. Check '$stage', '$backup', and '$shortcutBackup'."
        }
    }
} finally {
    $operationLock.ReleaseMutex()
    $operationLock.Dispose()
}
