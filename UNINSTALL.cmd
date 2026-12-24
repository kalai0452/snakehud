@echo off
call "%~dp0STOP.cmd"
python "%~dp0hooks.py" remove
echo Done. You can now delete this folder.
pause
