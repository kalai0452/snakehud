@echo off
cd /d "%~dp0"
echo.
echo   1  Claude watcher: rests until a Claude Code session needs you (needs Python)
echo   2  Just a pet: a snake on your screen. No Python, no Claude, nothing read or changed
echo.
set MODE=1
set /p MODE=Choose 1 or 2 (Enter = 1): 
powershell -NoProfile -ExecutionPolicy Bypass -File snake\build.ps1 || (echo Build failed, see the message above. & pause & exit /b 1)
call "%~dp0STOP.cmd"
if "%MODE%"=="2" goto pet

where python >nul 2>nul || (echo Python is needed for the watcher. Get it from https://www.python.org/downloads/ and tick "Add to PATH", or run this again and choose 2. & pause & exit /b 1)
python hooks.py || (echo Could not add the Claude Code hooks. & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File mode.ps1 watch || (echo Could not save the choice. & pause & exit /b 1)
goto start

:pet
rem someone who had the watcher gets its hooks taken out again
if exist "%LOCALAPPDATA%\SnakeHUD" python hooks.py remove
powershell -NoProfile -ExecutionPolicy Bypass -File mode.ps1 pet || (echo Could not save the choice. & pause & exit /b 1)

:start
powershell -NoProfile -ExecutionPolicy Bypass -File run-hud.ps1 || (echo Could not start. & pause & exit /b 1)
echo.
echo SnakeHUD is running. Ctrl+Shift+H opens the panel; its icon by the clock has Quit.
powershell -NoProfile -ExecutionPolicy Bypass -File autostart.ps1 menu
set AUTO=n
set /p AUTO=Start SnakeHUD when Windows starts? (y/N) 
if /i "%AUTO%"=="y" powershell -NoProfile -ExecutionPolicy Bypass -File autostart.ps1 on
pause
