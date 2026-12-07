@echo off
cd /d "%~dp0"
if not exist .venv python -m venv .venv
.venv\Scripts\python -m pip install -q -r requirements.txt
.venv\Scripts\python sender.py --list
set /p MON="Hangi monitor yayinlansin? (sanal monitorun numarasi): "
.venv\Scripts\python sender.py --monitor %MON% %*
pause
