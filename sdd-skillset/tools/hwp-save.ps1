<#
  hwp-save.ps1 — 한글(한컴오피스) 자동화로 SDD.hwpx(또는 .docx)를 열어 .hwp(와 .pdf)로 저장한다.
  보통은 .\sdd.cmd hwp -Work <작업 폴더> 로 부른다. 한글이 설치된 Windows PC, 대화형 데스크톱 세션에서만 동작한다.

  하는 일
    1. 한글을 띄우고(자동화 개체 HWPFrame.HwpObject) 입력 파일을 연다
    2. (HWPX이고 <이름>.toc.json이 있으면) 각 제목이 놓인 쪽을 한글에게 물어 차례의 쪽 번호 칸을 채운다
    3. .hwp로 저장하고, -Pdf면 .pdf도 저장한다
    4. 이 스크립트가 띄운 한글만 닫는다(제한 시간을 넘기면 그 프로세스만 강제 종료)

  보안 승인 창: 한글은 자동화로 파일을 열고 저장할 때 "접근 허용" 확인 창을 띄운다.
    창이 뜨면 [모두 허용]을 누른다. 창 없이 돌리려면 한컴 개발자 사이트의 보안 승인 모듈(FilePathCheckerModule)을
    받아 HKCU\Software\HNC\HwpAutomation\Modules 에 등록한다(skills/hwp-assembler/references/hancom-automation.md).
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$OutHwp,
    [switch]$Pdf,
    [switch]$NoToc,
    [switch]$Hidden,
    [int]$TimeoutSec = 900
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

function Say([string]$m, [string]$color = "") { if ($color) { Write-Host $m -ForegroundColor $color } else { Write-Host $m } }

$in = [System.IO.Path]::GetFullPath($Path)
if (-not (Test-Path $in)) { throw "입력 파일 없음: $in" }
$ext = [System.IO.Path]::GetExtension($in).ToLowerInvariant()
if ($ext -notin ".hwpx", ".docx", ".hwp") { throw "입력은 .hwpx, .docx, .hwp 중 하나여야 함: $in" }
if (-not $OutHwp) { $OutHwp = [System.IO.Path]::ChangeExtension($in, ".hwp") }
$OutHwp = [System.IO.Path]::GetFullPath($OutHwp)
$outPdf = [System.IO.Path]::ChangeExtension($OutHwp, ".pdf")
$tocJson = [System.IO.Path]::ChangeExtension($in, ".toc.json")

if ($null -eq [Type]::GetTypeFromProgID("HWPFrame.HwpObject")) {
    throw "한글 자동화 개체(HWPFrame.HwpObject)가 없습니다. 한컴오피스 한글이 설치된 PC에서 실행하세요. 한글이 없으면 SDD.hwpx를 한글이 있는 PC에서 열어 '다른 이름으로 저장 → 한글 문서(*.hwp)' 하세요."
}

# 이 스크립트가 띄운 한글 프로세스만 골라 두었다가, 제한 시간을 넘기거나 끝날 때 그것만 닫는다
$before = @(Get-Process -Name "Hwp" -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
$hwp = New-Object -ComObject HWPFrame.HwpObject
Start-Sleep -Milliseconds 500
$mine = @(Get-Process -Name "Hwp" -ErrorAction SilentlyContinue | Where-Object { $before -notcontains $_.Id } | ForEach-Object { $_.Id })
$watch = $null
if ($mine.Count -gt 0) {
    $watch = Start-Job -ArgumentList $mine, $TimeoutSec -ScriptBlock {
        param($ids, $sec)
        Start-Sleep -Seconds $sec
        foreach ($i in $ids) { Stop-Process -Id $i -Force -ErrorAction SilentlyContinue }
    }
}

$exit = 0
try {
    $registered = $false
    try { $registered = [bool]$hwp.RegisterModule("FilePathCheckDLL", "FilePathCheckerModule") } catch { $registered = $false }
    if (-not $registered) { Say "보안 승인 모듈이 등록되어 있지 않습니다. 한글이 '접근 허용' 창을 띄우면 [모두 허용]을 누르세요." "Yellow" }
    try { $hwp.XHwpWindows.Item(0).Visible = (-not $Hidden.IsPresent) } catch { }

    $fmt = if ($ext -eq ".hwpx") { "HWPX" } elseif ($ext -eq ".hwp") { "HWP" } else { "" }
    Say "열기: $in"
    if (-not $hwp.Open($in, $fmt, "forceopen:true")) { throw "한글에서 파일을 열지 못했습니다: $in" }

    # ------------------------------------------------------------ 차례 쪽 번호
    if (-not $NoToc -and (Test-Path $tocJson)) {
        try {
            $toc = Get-Content $tocJson -Raw -Encoding UTF8 | ConvertFrom-Json
            $entries = @($toc.entries)
            Say "차례 쪽 번호 채우기: 항목 $($entries.Count)개"

            function Get-ParaText([int]$para) {
                [void]$hwp.SetPos(0, $para, 0)
                [void]$hwp.HAction.Run("MoveParaBegin")
                [void]$hwp.HAction.Run("MoveSelParaEnd")
                $t = [string]$hwp.GetTextFile("UNICODE", "saveblock")
                [void]$hwp.HAction.Run("Cancel")
                return ($t -replace "[\r\n\t]", " ").Trim()
            }
            function Get-Page([int]$para) {
                [void]$hwp.SetPos(0, $para, 0)
                $seccnt = 0; $secno = 0; $prnpage = 0; $colno = 0; $line = 0; $pos = 0; [int16]$over = 0; $ctrl = ""
                [void]$hwp.KeyIndicator([ref]$seccnt, [ref]$secno, [ref]$prnpage, [ref]$colno, [ref]$line, [ref]$pos, [ref]$over, [ref]$ctrl)
                return $prnpage
            }

            # 문단 번호가 문서 전체 기준(구역을 이어서 셈)인지 확인한다. 본문 첫 문단은 구역 정의를 품고 있으므로 두 번째 제목으로 본다.
            # 제목 글자가 맞지 않으면 채우지 않는다
            if ($entries.Count -eq 0) { throw "toc.json에 항목이 없음" }
            $probe = $entries[[Math]::Min(1, $entries.Count - 1)]
            $got = Get-ParaText ([int]$probe.heading)
            $want = ([string]$probe.text).Trim()
            if (-not $got.StartsWith($want)) {
                throw "문단 위치가 예상과 다름(기대 '$want', 실제 '$got')"
            }
            $pages = @{}
            foreach ($e in $entries) { $pages[[int]$e.heading] = Get-Page ([int]$e.heading) }
            # 차례 문단 끝에 쪽 번호를 넣는다. 뒤에서부터 넣어 앞 문단 위치가 바뀌지 않게 한다
            for ($k = $entries.Count - 1; $k -ge 0; $k--) {
                $e = $entries[$k]
                [void]$hwp.SetPos(0, [int]$e.toc, 0)
                [void]$hwp.HAction.Run("MoveParaEnd")
                $act = $hwp.HAction
                $set = $hwp.HParameterSet.HInsertText
                [void]$act.GetDefault("InsertText", $set.HSet)
                $set.Text = [string]$pages[[int]$e.heading]
                [void]$act.Execute("InsertText", $set.HSet)
            }
            Say "차례 쪽 번호를 채웠습니다." "Green"
        } catch {
            Say "차례 쪽 번호를 채우지 못했습니다: $($_.Exception.Message)" "Yellow"
            Say "  한글에서 차례 쪽을 열어 쪽 번호를 직접 확인하거나, 도구 → 차례/색인 → 차례 만들기로 다시 만드세요." "Yellow"
            $exit = 1
        }
    }

    # ------------------------------------------------------------ 저장
    if (Test-Path $OutHwp) { Remove-Item $OutHwp -Force }
    Say "저장: $OutHwp"
    if (-not $hwp.SaveAs($OutHwp, "HWP", "")) { throw "HWP로 저장하지 못했습니다: $OutHwp" }
    if ((Get-Item $OutHwp).Length -eq 0) { throw "저장한 HWP 파일 크기가 0입니다: $OutHwp" }
    if ($Pdf) {
        if (Test-Path $outPdf) { Remove-Item $outPdf -Force }
        Say "저장: $outPdf"
        if (-not $hwp.SaveAs($outPdf, "PDF", "")) { Say "PDF로 저장하지 못했습니다." "Yellow"; $exit = 1 }
    }
    Say "완료: $OutHwp" "Green"
} catch {
    Say "실패: $($_.Exception.Message)" "Red"
    $exit = 2
} finally {
    try { [void]$hwp.Clear(1) } catch { }
    try { [void]$hwp.Quit() } catch { }
    try { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($hwp) } catch { }
    if ($watch) { Stop-Job $watch -ErrorAction SilentlyContinue; Remove-Job $watch -Force -ErrorAction SilentlyContinue }
    Start-Sleep -Milliseconds 500
    foreach ($i in $mine) { Stop-Process -Id $i -Force -ErrorAction SilentlyContinue }
}
exit $exit
