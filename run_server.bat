@echo off
chcp 65001 > nul
cd /d "%~dp0"
if exist "Run\Server\AnimalFighterServer.exe" (
    "Run\Server\AnimalFighterServer.exe" %*
) else (
    dotnet run --project AnimalFighterServer -c Release -- %*
)
pause
