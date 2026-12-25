@echo off
cd /d "%~dp0"
where python >nul 2>nul || (echo Python is needed. Get it from https://www.python.org/downloads/ and tick "Add to PATH". & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File snake\build.ps1 || (echo Build failed, see the message above. & pause & exit /b 1)
call "%~dp0STOP.cmd"
python hooks.py || (echo Could not add the Claude Code hooks. & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File run-hud.ps1 || (echo Could not start. & pause & exit /b 1)
echo.
echo SnakeHUD is running. Ctrl+Alt+Shift+H opens the panel; its icon by the clock has Quit.
set AUTO=n
set /p AUTO=Start SnakeHUD when Windows starts? (y/N) 
if /i "%AUTO%"=="y" powershell -NoProfile -ExecutionPolicy Bypass -File autostart.ps1 on
pause
