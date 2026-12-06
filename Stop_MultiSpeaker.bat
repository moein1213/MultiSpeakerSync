@echo off
"%~dp0MultiSpeaker.exe" --exit-running >nul 2>&1
for /L %%i in (1,1,6) do (
    tasklist /FI "IMAGENAME eq MultiSpeaker.exe" 2>nul | find /I "MultiSpeaker.exe" >nul
    if errorlevel 1 goto :eof
    ping -n 2 127.0.0.1 >nul
)
tasklist /FI "IMAGENAME eq MultiSpeaker.exe" 2>nul | find /I "MultiSpeaker.exe" >nul
if %errorlevel%==0 taskkill /F /IM MultiSpeaker.exe >nul 2>&1
