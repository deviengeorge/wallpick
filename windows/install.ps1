# irm https://raw.githubusercontent.com/deviengeorge/wallpick/main/windows/install.ps1 | iex
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Programs\wallpick"
$zip = "$env:TEMP\wallpick-win-x64.zip"
Invoke-WebRequest 'https://github.com/deviengeorge/wallpick/releases/latest/download/wallpick-win-x64.zip' -OutFile $zip -UseBasicParsing
Get-Process wallpick -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
Expand-Archive $zip $dir -Force
Remove-Item $zip
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\wallpick.lnk")
$shortcut.TargetPath = "$dir\wallpick.exe"
$shortcut.Arguments = '--show'
$shortcut.Save()
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' wallpick "`"$dir\wallpick.exe`""
New-Item -ItemType Directory -Force "$env:USERPROFILE\Pictures\wallpapers" | Out-Null
Start-Process "$dir\wallpick.exe"
Write-Host 'Installed. Put images in Pictures\wallpapers, then press Alt+W.'
