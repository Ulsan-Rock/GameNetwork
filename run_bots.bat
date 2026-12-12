@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 봇 접속 — 예) run_bots.bat 2              (클라이언트 하나 + 봇 둘로 3인전)
rem            run_bots.bat 2 --chars 0,1   (토끼 vs 곰 봇 대결 · 밸런스 시험)
set ARGS=%*
if "%ARGS%"=="" set ARGS=1
if exist "Run\BotClient\BotClient.exe" (
    "Run\BotClient\BotClient.exe" %ARGS%
) else (
    dotnet run --project BotClient -c Release -- %ARGS%
)
pause
