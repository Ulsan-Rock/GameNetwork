@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 애니멀 파이터 서버 실행 — 옵션 예) run_server.bat --round 30
if exist "Run\Server\AnimalFighterServer.exe" (
    "Run\Server\AnimalFighterServer.exe" %*
) else (
    dotnet run --project AnimalFighterServer -c Release -- %*
)
pause
