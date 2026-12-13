# Real desktop test on a CI runner: index, open, browse, favorite, apply, settings. Saves screenshots.
param([string]$Exe, [string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
New-Item -ItemType Directory -Force $Out | Out-Null
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null } catch { Write-Host "resolution unchanged: $_" }

$walls = "$env:USERPROFILE\Pictures\wallpapers"
New-Item -ItemType Directory -Force $walls | Out-Null
$photos = @{
  'mountain-lake' = '1465056836041-7f43ac27dcb5'; 'new-york-night' = '1506606401543-2e73709cebb4'
  'pink-ridges' = '1500964757637-c85e8a162699'; 'harbour-lights' = '1611416457332-946853cc75d6'
  'winding-valley' = '1768409234914-96f61529b7e2'; 'warm-layers' = '1604223190546-a43e4c7f29d7'
  'summer-sunset' = '1612441804231-77a36b284856'; 'city-reflections' = '1766034813208-84fadbd24eba'
  'first-light' = '1760301269447-fbc82b5a8d14'
}
foreach ($p in $photos.GetEnumerator()) {
  Invoke-WebRequest "https://images.unsplash.com/photo-$($p.Value)?fm=jpg&q=85&w=1920" -OutFile "$walls\$($p.Key).jpg"
}
# a cut-off file must be skipped, not shown as a black card
$bytes = [IO.File]::ReadAllBytes("$walls\first-light.jpg")
[IO.File]::WriteAllBytes("$walls\zz-damaged.jpg", $bytes[0..20000])

function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save("$Out\$name.png"); $g.Dispose(); $bmp.Dispose()
}
function Keys($k, $wait = 2) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep $wait }
function Check($ok, $what) { if ($ok) { Write-Host "PASS $what" } else { Write-Host "FAIL $what"; $script:failed = $true } }

$app = Start-Process $Exe -PassThru
Start-Sleep 15
Check (-not $app.HasExited) 'app stays running in the tray'
Keys '%w' 1
Shot '1a-opening'
Start-Sleep 8
Shot '1-picker'
Start-Sleep 6
Shot '1b-later'
Keys '{UP}' 4
Shot '1c-all'
Keys '{DOWN}' 3
Keys '{RIGHT}'
Keys '^f'
Shot '2-favorite'
$fav = "$env:APPDATA\wallpick\favorites"
Check ((Test-Path $fav) -and (Get-Content $fav)) 'hotkey opened the picker and ctrl+f saved a favorite'
$before = (Get-ItemProperty 'HKCU:\Control Panel\Desktop').Wallpaper
Keys '{ENTER}' 5
$after = (Get-ItemProperty 'HKCU:\Control Panel\Desktop').Wallpaper
Check ($after -like "$walls\*" -and $after -ne $before) "enter set the wallpaper ($after)"
Shot '3-applied'
$log = "$env:LOCALAPPDATA\wallpick\log.txt"
Check ((Test-Path $log) -and (Select-String -Path $log -Pattern 'damaged image, skipped')) 'damaged file skipped'

Stop-Process $app -Force; Start-Sleep 2
$app = Start-Process $Exe -ArgumentList '--settings' -PassThru
Start-Sleep 10
Shot '4-settings'
Check (-not $app.HasExited) 'settings window opens'
Stop-Process $app -Force

if (Test-Path $log) { Copy-Item $log $Out; Get-Content $log }
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error' } -MaxEvents 5 -ErrorAction SilentlyContinue |
  ForEach-Object { $_.Message }
if ($failed) { exit 1 }
