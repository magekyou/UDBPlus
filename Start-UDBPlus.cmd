@echo off
setlocal
cd /d "%~dp0Build" || exit /b 1
if exist "BuilderModes.pending" (
    powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; [IO.File]::Replace([IO.Path]::GetFullPath('BuilderModes.pending'),[IO.Path]::GetFullPath('Plugins\BuilderModes.dll'),[IO.Path]::GetFullPath('BuilderModes.previous'))"
    if errorlevel 1 (
        echo Close the running UDBPlus editor after saving your map, then retry. The pending build could not be installed.
        pause
        exit /b 1
    )
)
start "" "Builder.exe" -portable
