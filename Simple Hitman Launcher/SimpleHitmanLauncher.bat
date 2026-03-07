@echo off
REM This batch file is used to launch the game and Peacock Patcher and Server.

REM This Sections read variables from the config.ini file, and start the game based on the values of the variables.
SET "INI_FILE=Config.ini"
FOR /F "usebackq tokens=1,* delims==" %%a in ("%INI_FILE%") DO (
    IF "%%a" NEQ "" IF "!%%a:~0,1!" NEQ "[" (
        REM Set a variable with the key name and its value
        SET "%%a=%%b"
    )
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
        Start PeacockServer.cmd
    )
REM Delay for 10 seconds to allow the game to start before checking for the process
    echo Launch process complete, waiting for the game to start...
timeout /t 10 > nul
    CLS
If "%AutomaticallyShutDown%"=="true" (
    cd "%GameDirectory%\Simple Hitman Launcher"
    Start HideIsGameRunning.vbs
) ELSE (
    exit
)