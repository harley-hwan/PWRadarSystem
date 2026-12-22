<#
  sdd.ps1 — SDD 자동 작성 하네스 실행기
  보통은 같은 폴더의 sdd.cmd로 부른다:  .\sdd.cmd <명령> [옵션]
  명령 목록: .\sdd.cmd help
#>
param(
    [Parameter(Position = 0)][string]$Command = "help",
    [string]$Work,
    [string[]]$Source,
    [string]$Name,
    [string]$Abbr,
    [string[]]$Unit,
    [string]$From,
    [switch]$Redo,
    [switch]$DryRun,
    [string]$Response,
    [string]$Out,
    [int]$Parallel = 0,
    [string]$Format,
    [string]$Template,
    [switch]$Pdf,
    [switch]$NoToc,
    [switch]$Force,
    [switch]$Http,
    [int]$Port = 8765,
    [string]$Bind,
    [string]$AllowHost,
    [switch]$ReadOnly
)

$ErrorActionPreference = "Stop"
$Version = "1.2"          # 스킬 세트 버전(README.md 변경 이력과 맞춘다). pack이 zip 이름에 쓴다
$Root = $PSScriptRoot
# sdd.cmd(-File)로 부르면 "a,b"가 문자열 하나로 들어오므로 쉼표로 나눈다
$Source = @($Source | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Unit = @($Unit | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

function Show-Help {
    Write-Host @"
SDD 자동 작성 하네스 v$Version — 명령 목록 (자세한 설명: GETTING_STARTED.md)

  처음 한 번
    .\sdd.cmd doctor                       설치 상태 점검(실행 파일, 한글, LLM 서버)
    .\sdd.cmd selftest                     LLM 없이 전체 흐름을 시험(5분 이내)

  새 문서 시작
    .\sdd.cmd new    -Work <작업 폴더> -Source <소스 폴더> [-Name <시스템명>] [-Abbr <약어>]
                                           작업 폴더 만들기 + 코드 색인 + 사실 추출 + 설계 지도 초안
    (사람) project.yaml의 llm: 설정, 40_design\design_map.yaml 다듬기

  작성
    .\sdd.cmd ping   -Work <작업 폴더>     LLM 서버 연결 확인
    .\sdd.cmd plan   -Work <작업 폴더>     작성 단위 목록 보기
    .\sdd.cmd write  -Work <작업 폴더> [-Unit 4.1.1.1] [-From 4.1] [-Redo] [-DryRun] [-Parallel 6]
                                           LLM으로 원고 작성(골격 채우기 → 검증 → 재작성 반복)
                                           -Parallel: 동시에 보낼 단위 수(기본 project.yaml writer.parallel)
    .\sdd.cmd status -Work <작업 폴더>     단위별 진행 상태

  검증·조립
    .\sdd.cmd verify -Work <작업 폴더>     전체 검증 → 70_verify\report.md
    .\sdd.cmd build  -Work <작업 폴더> [-Format all|docx|hwpx] [-Template <템플릿.hwp>] [-Out <파일.docx>]
                                           80_output\SDD.docx와 SDD.hwpx 조립. HWPX는 HWP 템플릿의 서식(글꼴·문단·스타일)을 그대로 씀
    .\sdd.cmd hwp    -Work <작업 폴더> [-Pdf] [-NoToc] [-Out <파일.hwp>]
                                           한글(설치된 PC)로 SDD.hwpx를 열어 차례 쪽 번호를 채우고 SDD.hwp(와 .pdf)로 저장
    .\sdd.cmd all    -Work <작업 폴더>     write → verify → build 한 번에

  수동 모드(서버 API 없이 채팅 화면만 쓸 때)
    .\sdd.cmd prompt -Work <작업 폴더> -Unit <단위>    45_units\<단위>\prompt.txt 만들기
    .\sdd.cmd accept -Work <작업 폴더> -Unit <단위>    45_units\<단위>\response.md 검사·반영

  MCP 서버(채팅 화면의 LLM이 이 도구들을 직접 부르게 할 때. 설명: mcp\README.md)
    .\sdd.cmd mcp    -Work <작업 폴더>     LM Studio·Qwen-Agent 등에 붙여 넣을 설정 보기
    .\sdd.cmd mcp    -Work <작업 폴더> -Http [-Port 8765] [-Bind <IP>] [-AllowHost <이름>] [-ReadOnly]
                                           Open WebUI용 HTTP 서버 켜기(끄려면 Ctrl+C)

  그 밖
    .\sdd.cmd index | facts | design-draft -Work <작업 폴더> [-Force]   단계별 실행
    .\sdd.cmd build-tools                  소스에서 bin\*.exe 다시 만들기(.NET 9 SDK 필요)
    .\sdd.cmd pack [-Out <파일.zip>]       전달용 zip과 SHA-256 만들기(기본 dist\sdd-skillset-v$Version.zip)
"@
}

function Get-Tool([string]$tool) {
    $exe = Join-Path $Root "bin\$tool.exe"
    if (Test-Path $exe) { return , @($exe) }
    $dll = Get-ChildItem (Join-Path $Root "tools\$tool\bin\Release") -Recurse -Filter "$tool.dll" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -ne $dll) { return , @("dotnet", $dll.FullName) }
    throw "$tool 실행 파일이 없습니다. bin 폴더가 빠졌다면 다시 받거나, .NET 9 SDK가 있으면 .\sdd.cmd build-tools 로 만드세요."
}

function Invoke-Tool([string]$tool, [string[]]$arguments) {
    $t = Get-Tool $tool
    if ($t.Count -eq 1) { & $t[0] @arguments | Out-Host } else { & $t[0] $t[1] @arguments | Out-Host }
    return $LASTEXITCODE
}

function Need-Work {
    if (-not $Work) { throw "-Work <작업 폴더> 를 지정하세요." }
    $script:Work = [System.IO.Path]::GetFullPath($Work)
}

function Run-Args([string]$sub) {
    $a = @($sub, "--work", $Work)
    foreach ($u in $Unit) { if ($u) { $a += @("--unit", $u) } }
    if ($Parallel -gt 0 -and $sub -eq "write") { $a += @("--parallel", "$Parallel") }
    return , $a
}

function Build-Args {
    $a = @("build", "--work", $Work)
    if ($Format) { $a += @("--format", $Format.ToLower()) }
    if ($Template) { $a += @("--template", [System.IO.Path]::GetFullPath($Template)) }
    if ($Out) { $a += @("--out", [System.IO.Path]::GetFullPath($Out)) }
    return , $a
}

function Build-Outputs {
    # ChangeExtension(p, $null)은 PowerShell 5.1에서 "" 로 넘어가 "SDD." 가 된다. 디렉터리 + 파일 이름으로 만든다.
    $stem = if ($Out) { $full = [System.IO.Path]::GetFullPath($Out); Join-Path ([System.IO.Path]::GetDirectoryName($full)) ([System.IO.Path]::GetFileNameWithoutExtension($full)) } else { Join-Path $Work "80_output\SDD" }
    $f = if ($Format) { $Format.ToLower() } else { "all" }
    $r = @()
    if ($f -in "all", "docx") { $r += "$stem.docx" }
    if ($f -in "all", "hwpx") { $r += "$stem.hwpx" }
    return , $r
}

function Step([string]$title) { Write-Host ""; Write-Host "== $title" -ForegroundColor Cyan }

$code = 0
switch ($Command.ToLower()) {
    "help" { Show-Help }

    "doctor" {
        Step "실행 파일"
        foreach ($t in "sddrun", "sddcheck", "sddgen", "sddmcp") {
            try { $p = Get-Tool $t; Write-Host ("  [OK]  {0,-9} {1}" -f $t, ($p -join " ")) }
            catch { Write-Host ("  [없음] {0,-9} {1}" -f $t, $_.Exception.Message) -ForegroundColor Yellow; $code = 1 }
        }
        Step "스킬 문서"
        foreach ($f in "AGENTS.md", "skills\sdd-section-writer\prompts\system.md", "templates\dapa-sdd\template_spec.json") {
            if (Test-Path (Join-Path $Root $f)) { Write-Host "  [OK]  $f" } else { Write-Host "  [없음] $f" -ForegroundColor Yellow; $code = 1 }
        }
        Step "한글(한컴오피스) — .\sdd.cmd hwp(SDD.hwpx → SDD.hwp 자동 저장)에 필요"
        if ($null -ne [Type]::GetTypeFromProgID("HWPFrame.HwpObject")) { Write-Host "  [OK]  한글 자동화 개체(HWPFrame.HwpObject) 있음" }
        else { Write-Host "  [확인 필요] 한글 자동화 개체 없음: SDD.hwpx를 한글이 있는 PC에서 열어 .hwp로 저장하면 됨" -ForegroundColor Yellow }
        $tpl = @(Get-ChildItem (Join-Path $Root "templates\dapa-sdd") -Filter "*.hwp" -ErrorAction SilentlyContinue)
        if ($tpl.Count -gt 0) { Write-Host "  [OK]  HWPX 서식 템플릿: $($tpl[0].Name)" } else { Write-Host "  [확인 필요] templates\dapa-sdd\*.hwp 없음: HWPX는 기본 서식으로 만들어짐" -ForegroundColor Yellow }
        if ($Work) {
            Need-Work
            Step "LLM 서버(project.yaml의 llm:)"
            $c = Invoke-Tool "sddrun" @("ping", "--work", $Work)
            if ($c -ne 0) { $code = 1 }
        } else { Write-Host ""; Write-Host "  LLM 서버까지 확인하려면: .\sdd.cmd doctor -Work <작업 폴더>" }
    }

    "selftest" {
        $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("sdd-selftest-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
        $tests = Join-Path $Root "tools\sddcheck\tests"
        Step "1/7 검증기 시험 사례"
        $c = Invoke-Tool "sddcheck" @("test", $tests)
        if ($c -ne 0) { throw "검증기 시험 실패" }
        Step "2/7 시험용 작업 폴더 복사 → $tmp"
        New-Item -ItemType Directory -Force $tmp | Out-Null
        Copy-Item -Recurse (Join-Path $tests "mini-work") (Join-Path $tmp "mini-work")
        Copy-Item -Recurse (Join-Path $tests "mini-src") (Join-Path $tmp "mini-src")
        Copy-Item -Recurse (Join-Path $tests "mini-work") (Join-Path $tmp "mcp-work")
        $w = Join-Path $tmp "mini-work"
        $old = $env:SDD_LLM_ENDPOINT
        try {
            $env:SDD_LLM_ENDPOINT = "mock-flaky"     # 모의 LLM: 단위마다 첫 응답을 일부러 틀리게 해 재작성까지 시험
            Step "3/7 원고 작성(모의 LLM)"
            $c = Invoke-Tool "sddrun" @("write", "--work", $w, "--skills", $Root)
            if ($c -ne 0) { throw "원고 작성 실패" }
        } finally { $env:SDD_LLM_ENDPOINT = $old }
        Step "4/7 그림"
        $c = Invoke-Tool "sddgen" @("figs", "--work", $w)
        Step "5/7 전체 검증"
        $c = Invoke-Tool "sddcheck" @("verify", "--work", $w, "--quiet")
        if ($c -ne 0) { throw "전체 검증 오류: $w\70_verify\report.md" }
        Step "6/7 DOCX·HWPX 조립·형식 검사"
        $c = Invoke-Tool "sddgen" @("build", "--work", $w)
        $c = Invoke-Tool "sddgen" @("validate", (Join-Path $w "80_output\SDD.docx"))
        if ($c -ne 0) { throw "DOCX 검사 실패" }
        $c = Invoke-Tool "sddgen" @("validate", (Join-Path $w "80_output\SDD.hwpx"))
        if ($c -ne 0) { throw "HWPX 검사 실패" }
        Step "7/7 MCP 서버(접속 → 작성 → 제출 → 고치기 → 검증 → 조립)"
        try {
            $env:SDD_LLM_ENDPOINT = "mock-flaky"
            $c = Invoke-Tool "sddmcp" @("check", "--work", (Join-Path $tmp "mcp-work"), "--skills", $Root, "--full")
            if ($c -ne 0) { throw "MCP 서버 시험 실패" }
        } finally { $env:SDD_LLM_ENDPOINT = $old }
        Write-Host ""
        Write-Host "자체 시험 통과. 결과물: $w\80_output\SDD.docx, SDD.hwpx (모의 LLM이라 내용은 '추후결정'으로 채워져 있음)" -ForegroundColor Green
    }

    "new" {
        Need-Work
        if (-not $Source) { throw "-Source <소스 폴더> 를 지정하세요(여러 개면 쉼표로)." }
        $a = @("init", "--work", $Work)
        foreach ($s in $Source) { $a += @("--source", [System.IO.Path]::GetFullPath($s)) }
        if ($Name) { $a += @("--name", $Name) }
        if ($Abbr) { $a += @("--abbr", $Abbr) }
        Step "1/4 작업 폴더"
        $code = Invoke-Tool "sddrun" $a; if ($code -ne 0) { break }
        Step "2/4 코드 색인"
        $code = Invoke-Tool "sddrun" @("index", "--work", $Work); if ($code -ne 0) { break }
        Step "3/4 사실 추출(숫자 매크로)"
        $code = Invoke-Tool "sddrun" @("facts", "--work", $Work); if ($code -ne 0) { break }
        Step "4/4 설계 지도 초안"
        $code = Invoke-Tool "sddrun" @("design-draft", "--work", $Work); if ($code -ne 0) { break }
        Write-Host ""
        Write-Host "다음 할 일(GETTING_STARTED.md 5장 2~3단계):" -ForegroundColor Green
        Write-Host "  1) $Work\project.yaml 의 llm: endpoint, model 을 채운다"
        Write-Host "  2) $Work\40_design\design_map.yaml 의 CSC·CSU 이름과 인터페이스를 다듬는다"
        Write-Host "  3) .\sdd.cmd ping -Work `"$Work`"  →  .\sdd.cmd all -Work `"$Work`""
    }

    { $_ -in "index", "facts", "plan", "ping", "status" } {
        Need-Work
        $code = Invoke-Tool "sddrun" @($Command.ToLower(), "--work", $Work)
    }

    "design-draft" {
        Need-Work
        $a = @("design-draft", "--work", $Work); if ($Force) { $a += "--force" }
        $code = Invoke-Tool "sddrun" $a
    }

    "prompt" {
        Need-Work
        $code = Invoke-Tool "sddrun" (Run-Args "prompt")
    }

    "write" {
        Need-Work
        $a = Run-Args "write"
        if ($From) { $a += @("--from", $From) }
        if ($Redo) { $a += "--redo" }
        if ($DryRun) { $a += "--dry-run" }
        $code = Invoke-Tool "sddrun" $a
    }

    "accept" {
        Need-Work
        if (-not $Unit) { throw "-Unit <단위> 를 지정하세요." }
        $a = Run-Args "accept"
        if ($Response) { $a += @("--response", [System.IO.Path]::GetFullPath($Response)) }
        $code = Invoke-Tool "sddrun" $a
    }

    "verify" {
        Need-Work
        $null = Invoke-Tool "sddgen" @("figs", "--work", $Work)
        $code = Invoke-Tool "sddcheck" @("verify", "--work", $Work, "--quiet")
        Write-Host "보고서: $Work\70_verify\report.md"
    }

    "build" {
        Need-Work
        $code = Invoke-Tool "sddgen" (Build-Args)
        if ($code -eq 0) {
            foreach ($f in (Build-Outputs)) {
                if (Test-Path $f) { $v = Invoke-Tool "sddgen" @("validate", $f); if ($v -ne 0) { $code = 1 } }
                else { Write-Host "결과 파일이 없습니다: $f" -ForegroundColor Red; $code = 1 }
            }
        }
    }

    "hwp" {
        Need-Work
        $src = Join-Path $Work "80_output\SDD.hwpx"
        if (-not (Test-Path $src)) { throw "$src 가 없습니다. 먼저 .\sdd.cmd build -Work `"$Work`" 를 실행하세요." }
        $ha = @{ Path = $src }
        if ($Out) { $ha.OutHwp = [System.IO.Path]::GetFullPath($Out) }
        if ($Pdf) { $ha.Pdf = $true }
        if ($NoToc) { $ha.NoToc = $true }
        & (Join-Path $Root "tools\hwp-save.ps1") @ha
        $code = $LASTEXITCODE
    }

    "mcp" {
        Need-Work
        if ($Http) {
            $a = @("--work", $Work, "--http", "--port", "$Port")
            if ($Bind) { $a += @("--host", $Bind) }
            if ($AllowHost) { $a += @("--allow-host", $AllowHost) }
        } else { $a = @("config", "--work", $Work, "--port", "$Port") }
        if ($ReadOnly) { $a += "--read-only" }
        $code = Invoke-Tool "sddmcp" $a
    }

    "all" {
        Need-Work
        Step "1/3 원고 작성"
        $a = Run-Args "write"; if ($Redo) { $a += "--redo" }
        $w1 = Invoke-Tool "sddrun" $a
        Step "2/3 전체 검증"
        $null = Invoke-Tool "sddgen" @("figs", "--work", $Work)
        $v = Invoke-Tool "sddcheck" @("verify", "--work", $Work, "--quiet")
        Step "3/3 조립"
        $b = Invoke-Tool "sddgen" (Build-Args)
        if ($b -eq 0) {
            foreach ($f in (Build-Outputs)) {
                if (Test-Path $f) { if ((Invoke-Tool "sddgen" @("validate", $f)) -ne 0) { $b = 1 } }
                else { Write-Host "결과 파일이 없습니다: $f" -ForegroundColor Red; $b = 1 }
            }
        }
        Write-Host ""
        if ($w1 -ne 0 -or $v -ne 0) {
            Write-Host "실패한 단위나 검증 오류가 남았습니다. $Work\70_verify\report.md 를 보고 고친 뒤 다시 실행하세요." -ForegroundColor Yellow
            $code = 1
        } elseif ($b -ne 0) {
            Write-Host "조립 또는 결과 파일 검사에 실패했습니다. 위 출력을 확인하세요(남은 마크업이 원고 내용이면 그대로 두어도 된다)." -ForegroundColor Yellow
            $code = 1
        } else {
            Write-Host ("완료: " + ((Build-Outputs) -join ", ")) -ForegroundColor Green
            Write-Host "한글 파일(.hwp)은: .\sdd.cmd hwp -Work `"$Work`"  (한글이 설치된 PC)"
        }
    }

    "build-tools" {
        $dest = Join-Path $Root "bin"
        New-Item -ItemType Directory -Force $dest | Out-Null
        foreach ($t in "sddcheck", "sddrun", "sddgen", "sddmcp") {
            Step "빌드 $t"
            & dotnet publish (Join-Path $Root "tools\$t\$t.csproj") -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $dest -nologo | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "$t 빌드 실패(.NET 9 SDK와 NuGet 접근이 필요)" }
        }
        Get-ChildItem $dest -Filter "*.json" | Remove-Item -Force
        Write-Host "완료: $dest" -ForegroundColor Green
    }

    "pack" {
        # 전달용 zip = 저장소에 들어가는 파일 + bin\*.exe. 빌드 중간 산출물과 실행할 때마다 생기는 결과는 뺀다.
        foreach ($t in "sddcheck", "sddrun", "sddgen", "sddmcp") {
            if (-not (Test-Path (Join-Path $Root "bin\$t.exe"))) { throw "bin\$t.exe 가 없습니다. 먼저 .\sdd.cmd build-tools 를 실행하세요." }
        }
        $zip = if ($Out) { [System.IO.Path]::GetFullPath($Out) } else { Join-Path $Root "dist\sdd-skillset-v$Version.zip" }
        $skip = '^(dist/|\.vs/|tools/[^/]+/(bin|obj)/|tools/sddcheck/tests/cases/[^/]+/out/|examples/[^/]+/(45_units/|70_verify/report\.|80_output/SDD\.(docx|hwpx|hwp|pdf|toc\.json)$))'
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
        if (Test-Path $zip) { Remove-Item $zip -Force }
        $files = @(Get-ChildItem $Root -Recurse -File -Force | Where-Object { $_.FullName.Substring($Root.Length + 1).Replace('\', '/') -notmatch $skip })
        $z = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
        try {
            foreach ($f in $files) {
                $entry = 'sdd-skillset/' + $f.FullName.Substring($Root.Length + 1).Replace('\', '/')
                [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f.FullName, $entry, [System.IO.Compression.CompressionLevel]::Optimal)
            }
        } finally { $z.Dispose() }
        $h = (Get-FileHash $zip -Algorithm SHA256).Hash
        "$h  $(Split-Path $zip -Leaf)" | Out-File "$zip.sha256.txt" -Encoding ascii
        Write-Host ("완료: {0} (파일 {1}개, {2:N1} MB)" -f $zip, $files.Count, ((Get-Item $zip).Length / 1MB)) -ForegroundColor Green
        Write-Host "SHA-256: $h  →  $zip.sha256.txt"
    }

    default { Write-Host "알 수 없는 명령: $Command" -ForegroundColor Yellow; Show-Help; $code = 2 }
}
exit $code
