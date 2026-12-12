@echo off
cd /d "%~dp0Release\Server"
FishArena.Server.exe
if errorlevel 1 pause
