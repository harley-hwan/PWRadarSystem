# 한글 자동화(Windows COM)

한글(Hancom Office 한글)이 설치된 Windows에서 COM으로 문서를 열고 저장한다. 이 세트에서는 다음 세 가지에만 쓴다.
1. 템플릿 `.hwp` → `.hwpx` 변환(S1, 1회)
2. 조립한 `.hwpx` → `.pdf`(쪽 번호 계산·점검용), `.hwp`(최종)
3. (선택) 표지·서명란 같은 누름틀 필드 채우기

메서드·인자 이름은 한글 버전에 따라 다를 수 있다. 한컴 개발자 사이트의 한글 자동화(HwpAutomation) 문서로 설치된 버전에서 확인한다.

## 1. 보안 승인 모듈

자동화로 파일을 열고 저장하면 한글이 "파일 접근 허용" 확인 창을 띄운다. 무인 실행하려면 한컴이 배포하는 보안 승인 모듈 DLL을 레지스트리에 등록하고 코드에서 등록 함수를 호출한다.

- 레지스트리: `HKEY_CURRENT_USER\Software\HNC\HwpAutomation\Modules`에 문자열 값(예: 이름 `FilePathCheckerModule`, 값 = DLL 전체 경로)
- 코드: `hwp.RegisterModule("FilePathCheckDLL", "FilePathCheckerModule")`

등록이 안 되면 확인 창에서 멈춘다. 파이프라인은 제한 시간 후 한글 프로세스를 종료하고 실패로 기록한다.

## 2. Python 예(pywin32)

```python
import os, win32com.client as win32

def hwp_convert(src, dst, fmt):
    """fmt: "HWP" | "HWPX" | "PDF" (설치된 버전에서 지원 문자열 확인)"""
    hwp = win32.gencache.EnsureDispatch("HWPFrame.HwpObject")
    try:
        hwp.RegisterModule("FilePathCheckDLL", "FilePathCheckerModule")
        hwp.XHwpWindows.Item(0).Visible = False
        if not hwp.Open(os.path.abspath(src), "", "forceopen:true"):
            raise RuntimeError(f"열기 실패: {src}")
        if not hwp.SaveAs(os.path.abspath(dst), fmt, ""):
            raise RuntimeError(f"저장 실패: {dst}")
    finally:
        hwp.Quit()
```

누름틀 필드 채우기(템플릿에 필드 이름이 정의된 경우):
```python
hwp.PutFieldText("doc_no", "PWRS-SDD-001")
```

## 3. 운용 주의

- **대화형 데스크톱 세션**이 필요하다. Windows 서비스·작업 스케줄러의 "로그온 여부와 관계없이 실행"에서는 실패하거나 멈출 수 있다.
- 동시에 한 문서씩 처리한다. 병렬로 여러 한글 인스턴스를 띄우지 않는다.
- 실패 후 남은 한글 프로세스는 파이프라인이 띄운 프로세스 ID만 골라 종료한다.
- 경로에 한글·공백이 있으면 절대 경로로 넘긴다.
- 변환 결과 파일 크기가 0이거나 PDF 쪽 수가 0이면 실패로 본다.

## 4. 한글이 없을 때

- S1: 사람이 한글에서 템플릿을 열어 "다른 이름으로 저장 → HWPX"로 한 번 변환해 준다. 그것도 어려우면 `hwpdump` 덤프로 분석만 하고, 조립은 DOCX 백엔드로 한다.
- S10: HWPX(또는 DOCX)까지 만들고, 사람이 한글에서 열어 HWP로 저장한다. 차례 쪽 번호는 한글에서 확인·수정한다.
