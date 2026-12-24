@echo off
cd /d "%~dp0"
where python >nul 2>nul || (echo Python is needed. Get it from https://www.python.org/downloads/ and tick "Add to PATH". & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File snake\build.ps1 || (echo Build failed, see the message above. & pause & exit /b 1)
python hooks.py || (echo Could not add the Claude Code hooks. & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File run-hud.ps1 || (echo Could not start. & pause & exit /b 1)
echo.
echo SnakeHUD is running. Press Ctrl+Shift+H for the panel.
pause
