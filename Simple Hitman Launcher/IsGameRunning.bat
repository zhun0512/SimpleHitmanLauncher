@echo off
:loop
SET "EXE_NAME=HITMAN3.exe"

C:
cd C:\Windows\System32
tasklist /FI "IMAGENAME eq %EXE_NAME%" | findstr /I "%EXE_NAME%" >nul

IF %ERRORLEVEL% NEQ 0 (
    echo HITMAN 3 is not running, closing Peacock Patcher and Server...
    taskkill /F /IM "PeacockPatcher.exe" >nul
    taskkill /F /IM "node.exe" >nul
    taskkill /F /IM "cmd.exe" >nul
) ELSE (
    echo HITMAN 3 is running....
    timeout /t 5 >nul
    CLS
)
goto loop