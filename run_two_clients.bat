@echo off
chcp 65001 > nul
cd /d "%~dp0"
rem 클라이언트 두 개를 띄웁니다 (서버를 먼저 켜 두세요)
rem   960x540 창 두 개 — 화면에 나란히 놓고 시험하기 좋게 (창 크기는 마음대로 바꿔도 맵 · UI 가 맞춰짐)
if not exist "Run\Client\AnimalFighter.exe" (
    echo Run\Client\AnimalFighter.exe 가 없습니다. tools\make_submission.ps1 을 먼저 실행하세요.
    pause
    exit /b
)
start "" "Run\Client\AnimalFighter.exe" -nick Player1 -char 0 -screen-width 960 -screen-height 540
start "" "Run\Client\AnimalFighter.exe" -nick Player2 -char 1 -screen-width 960 -screen-height 540
