@echo off
cd /d %~dp0
start "" http://localhost:8090/
py app.py 2>nul || python app.py
pause
