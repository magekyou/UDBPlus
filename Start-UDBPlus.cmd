@echo off
setlocal
cd /d "%~dp0Build" || exit /b 1
start "" "Builder.exe" -portable
