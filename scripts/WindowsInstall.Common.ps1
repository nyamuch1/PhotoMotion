function Get-PhotoMotionInstallPaths {
    $parent = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs'
    $root = Join-Path $parent 'PhotoMotion Wallpaper'
    $programs = [Environment]::GetFolderPath('Programs')
    $uninstallSubKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\PhotoMotionWallpaper'
    [PSCustomObject]@{
        Parent = $parent
        Root = $root
        Exe = Join-Path $root 'App\PhotoMotion.exe'
        LegacyExe = Join-Path $root 'App\PhotoMotion.P0.exe'
        Shortcut = Join-Path $programs 'PhotoMotion Wallpaper.lnk'
        UninstallKey = 'HKCU:\' + $uninstallSubKey
        UninstallSubKey = $uninstallSubKey
        RunKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
        RunName = 'PhotoMotionWallpaper'
    }
}

function Open-PhotoMotionWritableRegistryKey([string]$SubKey, [switch]$Create) {
    $currentUser = [Microsoft.Win32.Registry]::CurrentUser
    $key = if ($Create) {
        $currentUser.CreateSubKey($SubKey)
    } else {
        $currentUser.OpenSubKey($SubKey, $true)
    }
    if ($null -eq $key) {
        throw "Cannot open the current user's registry key for writing: $SubKey"
    }
    $key
}

function Assert-PhotoMotionStopped {
    if (Get-Process -Name 'PhotoMotion', 'PhotoMotion.P0' -ErrorAction SilentlyContinue) {
        throw 'Close PhotoMotion from its tray menu before continuing.'
    }
}

function Assert-PlainDirectoryTree([string]$Path) {
    $pending = New-Object 'System.Collections.Generic.Stack[string]'
    $pending.Push($Path)
    while ($pending.Count -gt 0) {
        $directory = $pending.Pop()
        if (([IO.File]::GetAttributes($directory) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Unexpected reparse point: $directory"
        }
        foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($directory)) {
            $attributes = [IO.File]::GetAttributes($entry)
            if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Unexpected reparse point: $entry"
            }
            if (($attributes -band [IO.FileAttributes]::Directory) -ne 0) {
                $pending.Push($entry)
            }
        }
    }
}

function Assert-PhotoMotionInstallOwned([string]$Path) {
    $marker = Join-Path $Path '.photomotion-install.json'
    if (-not (Test-Path -LiteralPath $marker -PathType Leaf)) {
        throw "This directory is not owned by the PhotoMotion installer: $Path"
    }
    Assert-PlainDirectoryTree $Path
    $manifest = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    if ($manifest.product -ne 'PhotoMotionWallpaper') {
        throw "Invalid PhotoMotion installation marker: $marker"
    }
    $known = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    [void]$known.Add('.photomotion-install.json')
    foreach ($name in $manifest.files) { [void]$known.Add($name) }
    foreach ($name in (Get-PhotoMotionInstallFiles $Path)) {
        if (-not $known.Contains($name)) {
            throw "The installed directory contains a file outside the installation inventory: $name"
        }
    }
}

function Get-PhotoMotionInstallFiles([string]$Path) {
    Get-ChildItem -LiteralPath $Path -Recurse -File -Force |
        ForEach-Object { $_.FullName.Substring($Path.Length + 1) }
}

function Get-PhotoMotionShortcutTarget([string]$Path) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath
}

function Enter-PhotoMotionInstallOperation {
    $mutex = [Threading.Mutex]::new($false, 'Local\PhotoMotionWallpaper.Install')
    try {
        $owned = $mutex.WaitOne(0)
    } catch [Threading.AbandonedMutexException] {
        $owned = $true
    }
    if (-not $owned) {
        $mutex.Dispose()
        throw 'Another PhotoMotion installation operation is in progress.'
    }
    $mutex
}

function Invoke-PhotoMotionRollbackStep([string]$Description, [scriptblock]$Action) {
    try { & $Action }
    catch { Write-Warning "$Description failed: $($_.Exception.Message)" }
}

function Assert-PhotoMotionRegistryOwned($Paths) {
    if (-not (Test-Path -LiteralPath $Paths.UninstallKey)) { return }
    $key = Get-Item -LiteralPath $Paths.UninstallKey
    try {
        if ($key.GetValue('InstallLocation') -ne $Paths.Root) {
            throw 'The existing app-list entry does not belong to this installation path.'
        }
    } finally { $key.Close() }
}
