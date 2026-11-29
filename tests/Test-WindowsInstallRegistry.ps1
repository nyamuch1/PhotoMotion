[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '..\scripts\WindowsInstall.Common.ps1')
$subKey = 'Software\PhotoMotionWallpaper-RegistryTest-' + [Guid]::NewGuid().ToString('N')
try {
    $key = Open-PhotoMotionWritableRegistryKey $subKey -Create
    try {
        $key.SetValue('DisplayName', 'PhotoMotion Registry Test')
        $key.SetValue('NoModify', 1)
    } finally {
        $key.Close()
    }

    $key = Open-PhotoMotionWritableRegistryKey $subKey
    try {
        if ($key.GetValue('DisplayName') -ne 'PhotoMotion Registry Test' -or
            $key.GetValueKind('NoModify') -ne [Microsoft.Win32.RegistryValueKind]::DWord) {
            throw 'The uninstall entry was not written with the expected values.'
        }

        $key.SetValue('DisplayName', 'Restored test name', [Microsoft.Win32.RegistryValueKind]::String)
        $key.DeleteValue('NoModify', $false)
        if ($key.GetValue('DisplayName') -ne 'Restored test name' -or $null -ne $key.GetValue('NoModify')) {
            throw 'The registry entry could not be restored through a writable key.'
        }
    } finally {
        $key.Close()
    }
    Write-Host 'Writable uninstall registry key creation and restoration passed.'
} finally {
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($subKey, $false)
}
