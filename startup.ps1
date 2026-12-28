param(
    [switch]$Enable,
    [switch]$Disable,
    [switch]$Status
)

$ErrorActionPreference = 'Stop'

if (($Enable -and $Disable) -or ($Enable -and $Status) -or ($Disable -and $Status)) {
    throw 'Please specify only one of -Enable, -Disable, or -Status.'
}

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$exePath = Join-Path $projectDir 'AI-Quota-Taskbar.exe'
$startupDir = [Environment]::GetFolderPath('Startup')
$shortcutPath = Join-Path $startupDir 'AI Quota Taskbar.lnk'

if ($Enable) {
    if (-not (Test-Path -LiteralPath $exePath)) {
        throw "AI-Quota-Taskbar.exe was not found at $exePath. Run .\build.ps1 first."
    }
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = $exePath
        $shortcut.WorkingDirectory = $projectDir
        $shortcut.IconLocation = "$exePath,0"
        $shortcut.Description = 'AI Quota Taskbar'
        $shortcut.Save()
    }
    finally {
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null
    }
    Start-Sleep -Milliseconds 300
    if (-not (Test-Path -LiteralPath $shortcutPath)) {
        throw "Shortcut was not created at $shortcutPath (it may have been blocked by security software). Retry after allowing it, or add a shortcut manually via the tray menu."
    }
    Write-Output "Startup enabled: $shortcutPath -> $exePath"
    exit 0
}

if ($Disable) {
    if (Test-Path -LiteralPath $shortcutPath) {
        Remove-Item -LiteralPath $shortcutPath -Force
        Write-Output "Startup disabled (removed $shortcutPath)."
    }
    else {
        Write-Output 'Startup is already disabled.'
    }
    exit 0
}

if (Test-Path -LiteralPath $shortcutPath) {
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        Write-Output "Startup enabled: $shortcutPath -> $($shortcut.TargetPath)"
    }
    finally {
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null
    }
}
else {
    Write-Output 'Startup disabled. Use .\startup.ps1 -Enable to add a Startup folder shortcut.'
}
