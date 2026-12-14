# ═══════════════════════════════════════════════════════════════
#  애니멀 파이터 — 제출용 압축 파일 만들기 (Windows PowerShell)
#
#  사용법 (저장소 맨 위 폴더에서)
#    powershell -ExecutionPolicy Bypass -File tools\make_submission.ps1 -StudentId 20260000 -Name 홍길동
#    (클라이언트 압축 파일 위치를 직접 줄 때) ... -ClientZip C:\Users\나\Downloads\AnimalFighter-Client-win64.zip
#
#  하는 일
#    1. 소스 복사 (bin · obj · Library 등 빌드 찌꺼기 빼고)
#    2. dbsettings.json 넣기 (GitHub 에는 없는 파일)
#    3. 서버 · 봇 · 치트 클라이언트 실행 파일 만들기 (dotnet publish → Run\)
#    4. 클라이언트 실행 파일 복사 (AnimalFighterClient\Build → Run\Client)
#       Build 폴더가 없으면 AnimalFighter-Client-win64.zip 을 찾아서 풉니다 (Unity 가 없는 PC 용)
#       찾는 곳 : -ClientZip 으로 준 경로 → 저장소 맨 위 폴더 → 내 PC 의 다운로드 폴더 → GitHub 릴리스
#    5. submit\학번_이름_AnimalFighter.zip 으로 압축
# ═══════════════════════════════════════════════════════════════
param(
    [Parameter(Mandatory = $true)][string]$StudentId,
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$ClientZip = ""
)

$ErrorActionPreference = "Stop"
$root   = Split-Path -Parent $PSScriptRoot
$folder = "${StudentId}_${Name}_AnimalFighter"
$out    = Join-Path $root "submit"
$dest   = Join-Path $out $folder

Write-Host "[1/5] 소스 복사 → $dest"
if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
New-Item -ItemType Directory -Force $dest | Out-Null
robocopy $root $dest /E /XD bin obj .vs .git Library Temp Logs UserSettings submit Build "4주차_실습자료_학생용" "5주차_실습자료_학생용" /XF *.user *.suo AnimalFighter-Client-win64.zip /NFL /NDL /NJH /NJS /NP | Out-Null

Write-Host "[2/5] dbsettings.json"
$settings = Join-Path $root "AnimalFighterServer\dbsettings.json"
if (-not (Test-Path $settings)) { $settings = Join-Path $root "AnimalFighterServer\dbsettings.sample.json" }
Copy-Item $settings (Join-Path $dest "AnimalFighterServer\dbsettings.json") -Force

Write-Host "[3/5] 서버 · 봇 · 치트 클라이언트 실행 파일 (dotnet publish)"
dotnet publish (Join-Path $root "AnimalFighterServer\AnimalFighterServer.csproj") -c Release -o (Join-Path $dest "Run\Server") --nologo -v q
dotnet publish (Join-Path $root "BotClient\BotClient.csproj")                     -c Release -o (Join-Path $dest "Run\BotClient") --nologo -v q
dotnet publish (Join-Path $root "CheatClient\CheatClient.csproj")                 -c Release -o (Join-Path $dest "Run\CheatClient") --nologo -v q
Copy-Item $settings (Join-Path $dest "Run\Server\dbsettings.json") -Force

Write-Host "[4/5] 클라이언트 실행 파일"
$build = Join-Path $root "AnimalFighterClient\Build"
if (-not (Test-Path (Join-Path $build "AnimalFighter.exe"))) {
    # Unity 에서 직접 빌드한 것이 없으면 클라이언트 압축 파일을 찾아서 풂
    $zipName = "AnimalFighter-Client-win64.zip"
    $candidates = @(@($ClientZip, (Join-Path $root $zipName), (Join-Path $env:USERPROFILE "Downloads\$zipName")) | Where-Object { $_ -and (Test-Path $_) })
    if ($candidates.Count -gt 0) {
        Write-Host "      클라이언트 압축 파일 : $($candidates[0])"
        Expand-Archive -Path $candidates[0] -DestinationPath $build -Force
    } else {
        $clientUrl = "https://github.com/Ulsan-Rock/GameNetwork/releases/download/client-v1/$zipName"
        $tmpZip    = Join-Path $env:TEMP $zipName
        try {
            Write-Host "      내려받기 시도 : $clientUrl"
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $clientUrl -OutFile $tmpZip -UseBasicParsing
            Expand-Archive -Path $tmpZip -DestinationPath $build -Force
        } catch {
            Write-Warning "클라이언트 압축 파일을 찾지 못했습니다. $zipName 을 저장소 맨 위 폴더나 다운로드 폴더에 두고 다시 실행하세요."
        }
    }
}
if (Test-Path (Join-Path $build "AnimalFighter.exe")) {
    Copy-Item -Recurse $build (Join-Path $dest "Run\Client")
} else {
    Write-Warning "AnimalFighterClient\Build\AnimalFighter.exe 가 없습니다 (README '클라이언트 빌드')."
}

if (-not (Test-Path (Join-Path $dest "prompts.md"))) {
    Write-Warning "prompts.md 가 없습니다 — AI 를 썼다면 저장소 맨 위 폴더에 prompts.md 를 두고 다시 실행하세요 (공지 필수 제출물)."
}

Write-Host "[5/5] 압축"
$zip = Join-Path $out "$folder.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $dest -DestinationPath $zip
Write-Host ""
Write-Host "완성 : $zip"
Write-Host "★ 다른 폴더에 압축을 풀고 README 의 '실행 순서' 대로 한 번 실행해 보세요."
