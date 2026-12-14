@echo off
chcp 65001 > nul
cd /d "%~dp0"
if exist "Run\CheatClient\CheatClient.exe" (
    "Run\CheatClient\CheatClient.exe" 127.0.0.1 %*
) else (
    dotnet run --project CheatClient -c Release -- 127.0.0.1 %*
)
pause
