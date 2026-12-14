@echo off
chcp 65001 > nul
cd /d "%~dp0"
set ARGS=%*
if "%ARGS%"=="" set ARGS=1
if exist "Run\BotClient\BotClient.exe" (
    "Run\BotClient\BotClient.exe" %ARGS%
) else (
    dotnet run --project BotClient -c Release -- %ARGS%
)
pause
