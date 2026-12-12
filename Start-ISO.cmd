@echo off
setlocal
set "root=%~dp0"
cd /d "%root%GIT_Build\ISO" || exit /b 1
if exist "BuilderModes.pending" (
    powershell.exe -NoProfile -NonInteractive -Command "$ErrorActionPreference='Stop'; [IO.File]::Replace([IO.Path]::GetFullPath('BuilderModes.pending'),[IO.Path]::GetFullPath('Plugins\BuilderModes.dll'),[IO.Path]::GetFullPath('BuilderModes.previous'))"
    if errorlevel 1 (
        echo Close the running UDBPlus editor after saving your map, then retry. The pending build could not be installed.
        pause
        exit /b 1
    )
)
set "iwad=%ProgramFiles(x86)%\Steam\steamapps\common\Ultimate Doom\base\doom2\DOOM2.WAD"
if not exist "OrbitDemo.wad" copy /b "%root%Examples\Overlook.wad" "OrbitDemo.wad" >nul
if exist "%iwad%" if exist "OrbitDemo.wad" (
    start "" "Builder.exe" -portable -map MAP01 -cfg GZDoom_DoomUDMF.cfg -scriptconfig zdoom_acs.cfg -resource wad "%iwad%" "%CD%\OrbitDemo.wad"
    exit /b
)
start "" "Builder.exe" -portable
