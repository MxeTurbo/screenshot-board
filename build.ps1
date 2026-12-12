# Builds dist\ScreenshotBoard.exe and dist\ScreenshotBoard-Setup.exe (uses the C# compiler that ships with Windows).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force dist | Out-Null

# icon
Add-Type -AssemblyName System.Drawing
$bmp = New-Object Drawing.Bitmap 48, 48
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$g.Clear([Drawing.Color]::Transparent)
$g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(40, 44, 52))), 2, 8, 44, 34)
$g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(110, 168, 255))), 6, 12, 36, 26)
$g.FillPolygon([Drawing.Brushes]::White, @((New-Object Drawing.Point 6, 38), (New-Object Drawing.Point 18, 22), (New-Object Drawing.Point 26, 31), (New-Object Drawing.Point 32, 25), (New-Object Drawing.Point 42, 38)))
$g.Dispose()
$ico = [Drawing.Icon]::FromHandle($bmp.GetHicon())
$fs = [IO.File]::Create("$PSScriptRoot\dist\app.ico"); $ico.Save($fs); $fs.Close()

$refs = '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'
& $csc /nologo /target:winexe /optimize "/win32icon:dist\app.ico" "/out:dist\ScreenshotBoard.exe" @refs src\ScreenshotBoard.cs
if ($LASTEXITCODE) { throw 'app build failed' }
& $csc /nologo /target:winexe /optimize "/win32icon:dist\app.ico" "/out:dist\ScreenshotBoard-Setup.exe" "/resource:dist\ScreenshotBoard.exe,ScreenshotBoard.exe" @refs src\Setup.cs
if ($LASTEXITCODE) { throw 'setup build failed' }
Get-ChildItem dist\*.exe | Select-Object Name, Length
