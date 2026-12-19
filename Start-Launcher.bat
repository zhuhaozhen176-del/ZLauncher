@echo off
chcp 65001 >nul
cd /d "%~dp0"
start "" "%~dp0Z启动器-离线版.exe"
if errorlevel 1 pause
