# 전달·인수 안내

이 스킬 세트를 다른 담당자에게 넘길 때 **무엇을, 어떻게 주고, 받은 사람이 무엇을 확인하는지** 정리한 문서다.

## 1. 전달할 것

| 파일 | 내용 | 크기 |
|---|---|---|
| `sdd-skillset-v1.2.zip` | 스킬 세트 전체(실행 파일, 실행기, 스킬 문서, 템플릿 원본·사양, 소스, 시험 사례, 완성 예제) | 약 140 MB |
| `sdd-skillset-v1.2.zip.sha256.txt` | 압축 파일의 SHA-256 해시(전달 중 손상·변조 확인용) | 1 KB |

두 파일은 스킬 세트 폴더에서 `sdd.cmd pack`을 실행하면 `dist\`에 만들어진다. 압축 파일 안의 구성은 `README.md` 2절에 있다. 받은 사람은 이 두 파일만 있으면 되고, 별도 설치 프로그램은 없다(.NET 런타임도 실행 파일에 들어 있다).

**전달하지 않는 것**

- 작업 폴더(`D:\sdd-work\…` 등): 소스 코드 발췌가 들어 있다. 필요하면 소스와 같은 보안 절차로 따로 넘긴다.
- LLM 모델 파일: 크기가 크고 라이선스가 모델마다 다르다. 받는 쪽 서버 관리자가 준비한다.
- 개인 API 키·서버 비밀번호: 파일에 적지 않는다(`SDD_LLM_API_KEY` 환경변수로만 쓴다).

**보내기 전에 확인할 것**

- `examples\pwradar-sdd\`는 PWRadarSystem SDD 작업 폴더 전체다(설계 지도, 원고, 코드 색인, 결함 목록, 최종 DOCX). HWPX는 `sdd.cmd build -Work examples\pwradar-sdd`로 다시 만들 수 있어 넣지 않았다.
- `skills\sdd-section-writer\examples\fewshot-examples.md`와 `references\common-mistakes.md`, `chapter-guide-dapa-sdd.md`에는 PWRadarSystem SDD를 작성하며 얻은 **실제 예문(함수 이름·설계 내용 일부)**이 들어 있다. 받는 사람이 PWRadarSystem 자료를 볼 수 없는 위치라면 보안 담당자와 확인한다. 예제 폴더는 빼고 보내도 동작에 지장이 없다. 퓨샷 예문은 빼면 모델의 형식 준수가 떨어지므로, 지우기보다 자기 체계 예문으로 바꾸는 것을 권한다.

## 2. 전달 방법

| 환경 | 방법 |
|---|---|
| 같은 사내망 | 사내 파일 서버·문서관리시스템에 올리고 경로를 알려 준다. 메일 첨부 한도(보통 10~25 MB)를 넘으므로 첨부는 어렵다 |
| 폐쇄망(개발망)으로 반입 | 승인된 반입 절차(보안 USB, 망연계 시스템)로 두 파일을 옮긴다. 실행 파일(.exe)이 들어 있으므로 반입 신청서에 "자체 개발 문서 작성 도구, 외부 통신 없음"을 적는다 |
| git 저장소(GitHub 등) | 스킬 세트는 PWRadarSystem 저장소의 `sdd-skillset\` 폴더에 들어 있다. 저장소에는 실행 파일과 zip이 없으므로(`.gitignore`), 저장소 주소와 함께 zip을 따로 준다(GitHub이면 Releases에 zip과 `.sha256.txt`를 첨부). .NET 9 SDK가 있는 사람은 clone 뒤 `sdd.cmd build-tools`로 실행 파일을 직접 만들어도 된다 |

받은 뒤 해시 확인(PowerShell):

```powershell
Get-FileHash .\sdd-skillset-v1.2.zip -Algorithm SHA256
```

출력의 Hash 값이 `.sha256.txt`의 값과 같아야 한다.

**외부 통신에 대해**: 실행 파일은 `project.yaml`에 적은 LLM 서버 주소로만 HTTP 요청을 보낸다. 그 밖의 인터넷 접속, 사용 기록 전송은 없다. MCP 서버(`sddmcp.exe`)는 켰을 때만 돌고, HTTP 방식도 기본은 그 PC 안에서만 접속된다(다른 PC에 열려면 토큰이 있어야 켜진다). `bin\*.exe`를 다시 만들 때(`sdd.cmd build-tools`)만 NuGet 패키지 저장소 접근이 필요하다.

## 3. 받는 사람이 준비할 것 (점검표)

- [ ] Windows 10/11 64비트 작업 PC
- [ ] LLM 서버: Ollama·vLLM·llama.cpp server·LM Studio 중 하나, **컨텍스트 32k 토큰 이상**으로 설정. 동시 작성을 쓰려면 요청 여러 개를 함께 처리하는 서버(vLLM·SGLang)
- [ ] 모델: 한국어 지시(instruct) 모델, 30B급 이상 권장(GPU 메모리에 맞게). 라이선스 확인
- [ ] 한글(한컴오피스): SDD.hwpx를 HWP·PDF로 저장할 PC 한 대(`sdd.cmd hwp`). 대화형으로 로그인한 Windows 세션에서 실행
- [ ] 대상 소스 코드(읽기 권한), 있으면 README·설계 메모 같은 개발 문서
- [ ] 설계 지도를 다듬고 결과를 검토할 사람(소프트웨어 구조를 아는 개발자)

## 4. 받은 첫날 할 일 (30분)

1. 해시 확인(2절) → 압축 파일 속성에서 **차단 해제** → 압축 풀기(예: `D:\tools\sdd-skillset`)
2. 그 폴더에서 명령 창을 열고(주소창에 `cmd`):
   ```
   sdd.cmd doctor
   sdd.cmd selftest
   ```
   마지막에 "자체 시험 통과"가 나오면 설치 끝.
3. `GETTING_STARTED.md` 1~4장을 읽고 LLM 서버를 준비한다.
4. 작은 대상(소스 파일 몇 개)으로 `GETTING_STARTED.md` 5장을 한 번 끝까지 해 본다. 그다음 실제 대상으로 간다.

## 5. 역할 나누기

| 역할 | 하는 일 | 참고 문서 |
|---|---|---|
| 도구 운용 담당 | 설치, `new`·`write`·`verify`·`build` 실행, 실패 단위 분석 | GETTING_STARTED.md |
| 설계 책임 개발자 | 설계 지도(CSC/CSU 나누기, 이름, 인터페이스) 확정(G2), 결과 문장의 설계 의도 검토(G3·G4) | design-map-schema.md, report.md |
| LLM 서버 관리자 | 서버·모델 설치, 컨텍스트 설정, 내부망 접근 통제 | local-llm-operation.md |
| 보안 담당 | 소스·작업 폴더 취급 등급, 반입·반출 승인 | 이 문서 1·2절 |

한 사람이 여럿을 맡아도 되지만, **설계 지도 확정과 최종 검토는 소프트웨어를 아는 사람이 해야 한다.**

## 6. 전달할 때 함께 보낼 안내문 (예시)

> 제목: SDD 자동 작성 도구(스킬 세트) v1.2 전달
>
> 로컬 LLM으로 SDD(소프트웨어설계기술서) 초안을 만드는 도구입니다.
> - 파일: sdd-skillset-v1.2.zip(약 140 MB), sdd-skillset-v1.2.zip.sha256.txt
> - 위치: (파일 서버 경로)
> - 시작: 압축을 풀고 `sdd.cmd selftest` → `GETTING_STARTED.md`를 따라 하시면 됩니다.
> - 필요한 것: 사내 LLM 서버(컨텍스트 32k 이상), 한글(HWP 저장용).
> - 결과물은 초안입니다. 설계 지도(CSC/CSU 나누기)는 사람이 정하고, 생성된 문서는 검증 보고서와 함께 사람이 검토해야 합니다.
> - 아직 실제 로컬 모델로 전체 문서를 만들어 본 적은 없습니다. 처음에는 CSU 한두 개로 결과를 먼저 확인해 주세요.

## 7. 현재 한계 (받는 사람에게 꼭 알릴 것)

| 항목 | 상태 |
|---|---|
| 실제 로컬 모델로 전체 문서 생성 | **미검증.** 모의 LLM으로 전체 흐름(PWRadarSystem 153개 단위, 소형 예제)과 재작성 흐름만 확인. 모델 품질에 따라 재시도·실패 단위가 생긴다 |
| 템플릿 | 방위사업청 SDD(SW기술문서-03) 사양만 들어 있음. 다른 템플릿은 사양을 사람이 만들어야 함 |
| HWP 출력 | 템플릿 서식의 HWPX를 만들고 `sdd.cmd hwp`(한글 자동화)로 HWP·PDF 저장과 차례 쪽 번호 채우기. **HWPX를 한글에서 열어 본 것과 한글 자동화는 한글이 없는 PC에서 만들어 미확인.** 첫 사용 때 한글에서 쪽 나눔·표·그림·차례를 확인 |
| 동시 작성 | `writer.parallel`. 모의 서버로만 확인(결과는 순차와 같음). 실제 서버의 동시 처리 수에 맞춰 정한다 |
| MCP 서버 | 채팅 화면의 LLM이 도구를 직접 부르게 하는 선택 기능(`mcp\README.md`). 시험용 클라이언트로만 확인했고 **LM Studio·Open WebUI·Qwen-Agent에 붙이는 것과 실제 모델의 도구 선택은 미확인.** 외부 서비스의 모델에 연결하면 소스 발췌가 밖으로 나가므로 로컬 모델에만 연결 |
| 그림 | 흐름도만 자동. 구조도·시퀀스도 등은 사람이 그려 넣음 |
| 설계 분해 | 초안(파일 = CSU)만 자동. 사람이 다듬어야 문서다운 구조가 됨 |
| 코드 색인 | C/C++·Python 정규식 기반 간이 색인. 매크로가 복잡한 코드는 함수를 놓칠 수 있음(`20_code\symbols.jsonl` 확인) |
| 의미 검증 | 검증기는 형식·식별자·코드 이름·수치 근거를 검사. 설명이 설계 의도와 맞는지는 사람이 판단 |

## 8. 유지보수

- 버전: v1.2 (2026-12-22). 고칠 때마다 `README.md` 맨 아래에 변경 이력을 한 줄씩 남기고, `sdd.ps1` 맨 위의 `$Version`을 올린 뒤 `sdd.cmd pack`으로 새 zip을 만든다.
- 프롬프트·지침·예문 같은 **문서만 고칠 때**는 빌드가 필요 없다. 고친 뒤 `sdd.cmd selftest`로 깨지지 않았는지 확인한다.
- **실행 파일 소스(tools\)를 고칠 때**는 .NET 9 SDK가 있는 PC에서 `sdd.cmd build-tools` → `sdd.cmd selftest`(검증기 시험 사례 포함) → `sdd.cmd verify -Work examples\pwradar-sdd`(오류 0이어야 함).
- 실제 문서 작성에서 모델이 자주 틀리는 것은 `common-mistakes.md`에 "잘못 / 바르게 / 미리 막기" 형식으로 더해 간다. 이 파일이 쌓일수록 재작성 횟수가 준다.
- 다시 압축은 `sdd.cmd pack`이 한다. 빌드 중간 산출물(`tools\*\bin|obj`), 시험 출력(`tests\cases\*\out`), 예제의 실행 결과(`70_verify\report.*`, `45_units`, `80_output\SDD.docx|hwpx|hwp|pdf|toc.json`), `dist\`는 빼고, `bin\`의 실행 파일은 넣는다.
