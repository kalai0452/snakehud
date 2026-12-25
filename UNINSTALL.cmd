@echo off
call "%~dp0STOP.cmd"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0autostart.ps1" off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0autostart.ps1" nomenu
python "%~dp0hooks.py" remove
echo Done. You can now delete this folder.
pause
