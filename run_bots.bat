@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 봇 접속 — 예) run_bots.bat 2   (클라이언트 하나 + 봇 둘로 3인전)
set COUNT=%1
if "%COUNT%"=="" set COUNT=1
if exist "Run\BotClient\BotClient.exe" (
    "Run\BotClient\BotClient.exe" %COUNT%
) else (
    dotnet run --project BotClient -c Release -- %COUNT%
)
pause
