@echo off
chcp 65001 > nul
cd /d "%~dp0"
if not exist "Run\Client\AnimalFighter.exe" (
    echo Run\Client\AnimalFighter.exe 가 없습니다. tools\make_submission.ps1 을 먼저 실행하세요.
    pause
    exit /b
)
start "" "Run\Client\AnimalFighter.exe" -nick Player1 -char 0 -screen-width 960 -screen-height 540
start "" "Run\Client\AnimalFighter.exe" -nick Player2 -char 1 -screen-width 960 -screen-height 540
