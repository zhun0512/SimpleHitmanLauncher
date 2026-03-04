@echo off
REM This batch file is used to launch the game and Peacock Patcher and Server.

REM This Sections read variables from the config.ini file, and start the game based on the values of the variables.
for /f "tokens=1,2* delims==" %%a in (config.ini) do (
    set "%%a=%%b"
)
cd "%GameDirectory%\Retail"
    echo Starting HITMAN 3...
    start HITMAN3.exe
cd "%PeacockDirectory%"
    echo Starting Peacock Patcher and Server...
    REM If HidePeacockPatcher is true, it will start the HidePeacockPatcher.vbs script, otherwise it will start the PeacockPatcher.exe.
    if "%HidePeacockPatcher%"=="true" (
        Start HidePeacockPatcher.vbs
    ) else (
        Start PeacockPatcher.exe
    )
    REM If HidePeacockServer is true, it will start the HidePeacockServer.vbs script, otherwise it will start the PeacockServer.cmd script.
    if "%HidePeacockServer%"=="true" (
        Start HidePeacockServer.vbs
    ) else (
        Start "" "%ServerDirectory%"
    )
REM Delay for 10 seconds to allow the game to start before checking for the process
    echo Launch process complete, waiting for the game to start...
timeout /t 10 > nul
    CLS
If "%AutomaticallyShutDown%"=="true" (
    echo The launcher will automatically close the PeacockPatcher and Server when the game is closed.
    REM A loop that checks if the game is running for every 5 seconds, if Not it will kill the PeacockPatcher.exe and PeacockServer processes and exit this batch file.
    :IsGameRunning
    TASKLIST | FIND /I "HITMAN3.exe" > nul
    IF %ERRORLEVEL% NEQ 0 (
        echo HITMAN 3 is not running, closing Peacock Patcher and Server...
        taskkill /IM PeacockPatcher.exe /F
        taskkill /IM node.exe /F
        taskkill /IM cmd.exe /F
    ) ELSE (
        echo HITMAN 3 is running...
        timeout /T 5 > nul
        CLS
    )
    goto IsGameRunning
) else (
    exit
)
