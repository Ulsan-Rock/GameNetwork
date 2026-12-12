@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 치트 클라이언트 — 서버가 치팅을 막는지 시험 (--all 이면 전부 자동)
if exist "Run\CheatClient\CheatClient.exe" (
    "Run\CheatClient\CheatClient.exe" 127.0.0.1 %*
) else (
    dotnet run --project CheatClient -c Release -- 127.0.0.1 %*
)
pause
