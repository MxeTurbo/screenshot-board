# Screenshot Board

A small Windows app for keeping reference screenshots on an infinite canvas.

## Install

Download `ScreenshotBoard-Setup.exe` from the latest release and run it. It installs for the current user (no admin rights) and can be removed under Settings > Apps.

The installer is not code-signed, so SmartScreen may warn about an unknown publisher.

`ScreenshotBoard.exe` also runs on its own without installing.

## Use

| Action | How |
| --- | --- |
| Paste a screenshot | Ctrl+V, or "Paste screenshot" |
| Move an image | Drag it |
| Pan | Drag empty space, or right/middle drag |
| Zoom | Mouse wheel |
| Draw | Move/Draw switch, or P (Esc stops) |
| Undo a line | Ctrl+Z |
| Remove an image | Select it, press Delete |

Save writes the images and a `board.txt` with their positions and your drawings into a folder you choose. Load restores it.

## Build

Needs only the C# compiler that ships with Windows (.NET Framework 4):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The output goes to `dist\`.
