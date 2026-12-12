@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 클라이언트 두 개를 띄웁니다 (서버를 먼저 켜 두세요)
if not exist "Run\Client\AnimalFighter.exe" (
    echo Run\Client\AnimalFighter.exe 가 없습니다. Unity 에서 빌드하거나 AnimalFighterClient 프로젝트를 Unity 로 여세요.
    pause
    exit /b
)
start "" "Run\Client\AnimalFighter.exe" -nick Player1 -char 0
start "" "Run\Client\AnimalFighter.exe" -nick Player2 -char 1
