@echo off
rem Run once, so phones and other PCs on the hotel network can open the calendar.
rem Asks for administrator permission.
set PORT=8080
net session >nul 2>&1
if %errorlevel% neq 0 goto elevate
netsh http add urlacl url=http://+:%PORT%/ sddl="D:(A;;GX;;;WD)"
netsh advfirewall firewall add rule name="Casa Lili board" dir=in action=allow protocol=TCP localport=%PORT% profile=private
echo.
echo Done. Now start run.bat.
pause
exit /b 0
:elevate
powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
exit /b 0
