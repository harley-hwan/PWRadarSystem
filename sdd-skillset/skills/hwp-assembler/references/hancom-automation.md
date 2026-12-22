# 한글 자동화(Windows COM)

한글(Hancom Office 한글)이 설치된 Windows에서 COM(`HWPFrame.HwpObject`)으로 문서를 열고 저장한다. 이 세트에서는 조립이 끝난 뒤 한 곳에서만 쓴다.

- `.\sdd.cmd hwp -Work <작업 폴더> [-Pdf] [-NoToc] [-Out <파일.hwp>]` → `tools/hwp-save.ps1`
  1. SDD.hwpx 열기
  2. 차례 쪽 번호 채우기(`SDD.toc.json`, `-NoToc`면 건너뜀)
  3. SDD.hwp 저장, `-Pdf`면 SDD.pdf도 저장
  4. 이 스크립트가 띄운 한글만 닫기

템플릿은 .hwp를 그대로 읽으므로(`sddgen`) 템플릿을 HWPX로 바꾸는 단계는 없다. 메서드·인자 이름은 한글 버전에 따라 다를 수 있다. 한컴 개발자 사이트의 한글 자동화(HwpAutomation) 문서로 설치된 버전에서 확인한다.

## 1. 보안 승인 모듈

자동화로 파일을 열고 저장하면 한글이 "파일 접근 허용" 확인 창을 띄운다. 창이 뜨면 [모두 허용]을 누르면 된다. 창 없이 돌리려면 한컴이 배포하는 보안 승인 모듈 DLL을 레지스트리에 등록한다(스크립트는 `RegisterModule`을 항상 먼저 부른다).

- 레지스트리: `HKEY_CURRENT_USER\Software\HNC\HwpAutomation\Modules`에 문자열 값(이름 `FilePathCheckerModule`, 값 = DLL 전체 경로)
- 코드: `hwp.RegisterModule("FilePathCheckDLL", "FilePathCheckerModule")`

등록이 안 되어 있고 아무도 창을 누르지 않으면 멈춘다. 스크립트는 제한 시간(`-TimeoutSec`, 기본 900초)이 지나면 자기가 띄운 한글 프로세스만 종료하고 실패로 끝낸다.

## 2. hwp-save.ps1이 하는 일

```powershell
$hwp = New-Object -ComObject HWPFrame.HwpObject
$hwp.RegisterModule("FilePathCheckDLL", "FilePathCheckerModule")
$hwp.Open($hwpx, "HWPX", "forceopen:true")
# 차례: toc.json의 각 항목 { toc: 차례 문단 번호, heading: 제목·캡션 문단 번호, text }
$hwp.SetPos(0, $heading, 0)                       # 본문 목록(0)의 문단 번호(구역을 이어서 셈)
$hwp.KeyIndicator(... [ref]$prnpage ...)          # 그 위치의 인쇄 쪽 번호(본문 구역은 1부터)
$hwp.SetPos(0, $toc, 0); $hwp.HAction.Run("MoveParaEnd")
InsertText(쪽 번호)                               # 차례 문단 끝(오른쪽 점선 탭 뒤)에 넣는다
$hwp.SaveAs($hwp_path, "HWP", "")
$hwp.SaveAs($pdf_path, "PDF", "")                 # -Pdf
$hwp.Quit()
```

- 차례를 채우기 전에 두 번째 제목 문단의 글자를 읽어 toc.json의 글자와 맞는지 본다. 다르면(한글 버전에 따라 문단 번호 세는 방식이 다르면) 차례 채우기만 건너뛰고 경고를 낸 뒤 저장은 계속한다. 종료 코드 1.
- 표·그림 차례도 같은 방식(캡션 문단의 쪽 번호)으로 채운다.
- 저장한 .hwp 크기가 0이면 실패(종료 코드 2).

## 3. 운용 주의

- **대화형 데스크톱 세션**이 필요하다. Windows 서비스·작업 스케줄러의 "로그온 여부와 관계없이 실행"에서는 실패하거나 멈출 수 있다.
- 동시에 한 문서씩 처리한다. 병렬로 여러 한글 인스턴스를 띄우지 않는다.
- 스크립트는 실행 전에 있던 한글 프로세스는 건드리지 않는다(자기가 띄운 프로세스 ID만 종료).
- 경로에 한글·공백이 있어도 된다(절대 경로로 넘긴다).
- 한글 창을 보며 확인하려면 기본값(창 보임), 숨기려면 `tools\hwp-save.ps1 -Path … -Hidden`.

## 4. 한글이 없을 때

- `.\sdd.cmd build`까지 이 PC에서 하고, `80_output\SDD.hwpx`(와 `SDD.toc.json`)를 한글이 있는 PC로 옮긴다.
- 그 PC에 스킬 세트가 있으면 `.\sdd.cmd hwp -Work <작업 폴더>`. 없으면 한글에서 SDD.hwpx를 열어 "다른 이름으로 저장 → 한글 문서(*.hwp)" 하고, 차례 쪽 번호는 각 제목의 쪽을 보고 넣거나 도구 → 차례/색인 → 차례 만들기로 다시 만든다.
- 한글 뷰어(무료)로는 열어 보기·인쇄만 되고 .hwp 저장은 되지 않는다.
