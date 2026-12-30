@echo off
rem Double-click to install or update Open Computer Use Guard.
if exist "%~dp0install.ps1" (powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1") else (echo Extract the whole zip first, then run install.cmd from the extracted folder.)
pause
