# SDD 자동 작성 하네스 (로컬 LLM용 스킬 세트)

소스 코드, 개발 문서, SDD 템플릿(방위사업청 SW기술문서-03 소프트웨어설계기술서)을 입력으로 받아, **로컬 LLM**이 템플릿 형식에 맞는 SDD 원고를 쓰고, 프로그램이 그 원고를 검증·재작성시켜 한글에서 열 수 있는 문서(DOCX → HWP)로 조립하는 도구 묶음이다.

- 처음 쓰는 사람: **[GETTING_STARTED.md](GETTING_STARTED.md)** (설치부터 문서 완성까지 따라 하기)
- 이 묶음을 받거나 넘겨주는 사람: **[HANDOVER.md](HANDOVER.md)** (무엇을 어떻게 전달하고, 받은 뒤 무엇을 확인하나)
- 완성된 결과물을 먼저 보고 싶은 사람: **[examples/pwradar-sdd](examples/pwradar-sdd/README.md)** (PWRadarSystem SDD 작업 폴더 전체와 최종 DOCX)

> **git으로 받았다면** 실행 파일(`bin\*.exe`)이 없다. 크기 때문에 저장소에 넣지 않았다. .NET 9 SDK가 있는 PC에서 `sdd.cmd build-tools`로 만들거나, 전달용 zip(`sdd.cmd pack`으로 만든 것)을 받아 쓴다.

## 1. 한눈에 보기

```
소스 코드 ─┐                                         ┌─ 사람이 확인(G2) ─┐
개발 문서 ─┼─▶ 코드 색인·사실 추출 ─▶ 설계 지도 초안 ─┘                    │
템플릿 사양 ┘                                                              ▼
                     ┌──────────── sddrun (하네스) ────────────────────────────┐
                     │ 작성 단위 나누기 → 골격 만들기 → 프롬프트 → 로컬 LLM      │
                     │      ↑                                    │            │
                     │      └── 재작성 요청 ◀── 검증 실패 ◀── 응답 정리·검증    │
                     └──────────────────────────────────────────┬────────────┘
                                                                ▼
                            50_manuscript/*.md ─▶ 전체 검증(sddcheck) ─▶ DOCX 조립(sddgen) ─▶ 한글에서 HWP 저장
```

핵심 아이디어는 **"LLM은 빈칸만 채운다"**이다. 장·절 제목, 표 캡션, 표 머리행, 항목 칸, 식별자, 함수 이름·반환형·소스 파일·호출자처럼 코드와 설계 지도로 정해지는 것은 프로그램이 "골격"으로 미리 써 두고, LLM은 `{{LLM}}` 자리의 설명만 쓴다. 그래서 작은 로컬 모델도 템플릿 형식을 깨뜨리지 않는다. 응답은 매번 검증기로 검사하고, 틀리면 무엇이 틀렸는지와 바른 형태를 붙여 다시 쓰게 한다.

## 2. 들어 있는 것

```
sdd-skillset/
├─ README.md               이 문서
├─ GETTING_STARTED.md      입문자용 사용 설명서
├─ HANDOVER.md             전달·인수 안내
├─ sdd.cmd, sdd.ps1        실행기(한 줄 명령). sdd.cmd help
├─ bin/                    실행 파일(Windows x64, .NET 설치 불필요). zip에만 있고 git에는 없음
│  ├─ sddrun.exe             하네스: 작업 폴더·색인·설계 지도 초안·작성 단위·골격·프롬프트·LLM 호출·재작성
│  ├─ sddcheck.exe           원고 파서·검증기(구조·식별자·코드·사실·형식·문체 등 약 60개 검사)·코드 색인기
│  └─ sddgen.exe             흐름도 그리기, 원고 → DOCX 조립(표지·목차 포함)
├─ AGENTS.md               모든 LLM 호출에 넣는 공통 규칙
├─ templates/dapa-sdd/     방위사업청 SDD 템플릿: 원본 HWP(별첨1-5 SW기술문서-03)와 사양(template_spec.json, 검토 완료본)
├─ examples/pwradar-sdd/   완성 예제: PWRadarSystem SDD 작업 폴더(설계 지도·원고·그림·최종 DOCX)
├─ skills/                 단계별 절차서(SKILL.md)와 참고 문서 — 사람과 LLM이 함께 읽는 "스킬"
│  ├─ sdd-orchestrator/      전체 단계·작업 폴더·게이트·재시도 규칙
│  ├─ hwp-template-analyzer/ 템플릿 → 템플릿 사양(스키마, HWP 구조 덤프 도구 hwpdump)
│  ├─ code-fact-extractor/   코드 → 색인·사실 DB
│  ├─ evidence-runner/       시험·측정 근거 수집(선택)
│  ├─ design-decomposer/     CSCI/CSC/CSU 분해와 식별자(설계 지도 스키마)
│  ├─ sdd-section-writer/    원고 작성 — prompts/(프롬프트 틀), 퓨샷 예, 실수 목록, 문체, 로컬 LLM 운용
│  ├─ figure-builder/        그림
│  ├─ sdd-verifier/          검증 규칙 목록(check-catalog.md)
│  └─ hwp-assembler/         한글 문서 조립
├─ mcp/TOOLS.md            에이전트 하네스용 MCP 도구 명세(선택)
├─ tools/                  실행 파일의 소스(C#, .NET 9) — 고칠 때만 필요
│  ├─ sddrun/  sddcheck/(시험 사례 tests/ 포함)  sddgen/
└─ .gitignore, .gitattributes   git 설정(실행 파일·zip·실행 결과 제외, 줄바꿈은 저장소 루트 규칙)
```

## 3. 가장 짧은 사용법

```powershell
.\sdd.cmd selftest                                              # 설치 확인(LLM 없이 전체 흐름 시험)
.\sdd.cmd new -Work D:\sdd-work\radar -Source D:\src\radar -Name 레이다체계 -Abbr RDR
#   → D:\sdd-work\radar\project.yaml 의 llm: 을 채우고, 40_design\design_map.yaml 을 다듬는다
.\sdd.cmd ping -Work D:\sdd-work\radar                          # LLM 서버 연결 확인
.\sdd.cmd all  -Work D:\sdd-work\radar                          # 작성 → 검증 → 조립
#   → 70_verify\report.md 확인, 80_output\SDD.docx 를 한글에서 열어 .hwp로 저장
```

## 4. 설계 원칙

| 원칙 | 내용 | 이유 |
|---|---|---|
| 결정적 작업은 프로그램이 | 목차 구조, 식별자, 목록·추적표, 함수 목록, 반환형·호출자, 표·그림 번호, 조립 | 로컬 LLM은 긴 목록·번호·형식에서 실수가 잦다. 같은 입력이면 같은 결과가 나와야 검증·재생성이 된다 |
| LLM은 빈칸만 | 설계 서술, 처리 절차, 설계 근거, 표의 설명 칸 | 모델 품질에 좌우되는 범위를 줄인다 |
| 근거 없는 문장 금지 | 수치·동작 주장에 근거 태그(`{{F:}}`, `{{E:}}`, `{{S:경로#L줄}}`), 모르면 "추후결정" | 설계서의 가장 큰 위험은 그럴듯한 허위 기술이다 |
| 작은 작업 단위 | LLM 호출 1회 = 절 1개, CSU 1개(함수 내역은 몇 개씩), 인터페이스 1개 | 로컬 모델의 컨텍스트·주의력 한계 |
| 매번 검증, 틀리면 다시 | 응답마다 골격 보존 검사 + 단위 검증, 오류와 바른 형태를 붙여 최대 3회 재작성 | 모델의 자기 평가를 믿지 않는다 |
| 사람 승인 게이트 | G1 템플릿 사양, G2 설계 지도, G3 검증 결과, G4 최종 문서 | 설계 의도·요구사항 해석·보안 판단은 사람이 한다 |
| 코드는 밖으로 나가지 않음 | 로컬 서버만 호출, 소스 폴더는 읽기만 | 방산 소스 보안 |

## 5. 구현 현황

| 단계 | 상태 | 비고 |
|---|---|---|
| 작업 폴더·설정(`new`) | 구현 | |
| 템플릿 분석 | 방위사업청 SDD는 사양 완성본 제공 | 다른 템플릿은 `template-spec-schema.md`대로 사람이 사양을 만든다(`hwpdump`가 HWP 구조 덤프를 돕는다) |
| 코드 색인 | 구현 | C/C++·Python 간이 색인(정규식 기반) |
| 사실 추출 | 숫자 매크로만 자동 | 단위가 있는 설정값 등은 사람·LLM이 `facts.jsonl`에 추가 |
| 시험 근거 수집 | 미구현(선택) | 시험 결과를 `evidence.jsonl`에 사람이 적는다 |
| 설계 분해 | 초안만 자동(파일 = CSU) | 사람이 다듬는다(G2). 문서 품질을 가장 크게 좌우하는 단계 |
| 원고 작성(하네스) | 구현 | 골격·프롬프트·LLM 호출·응답 정리·검증·재작성, 수동(채팅) 모드 |
| 검증 | 구현 | 의미(설계 의도가 맞는지) 검토는 사람 |
| 그림 | 흐름도만 자동 | 구조도 등은 사람이 PNG로 넣는다 |
| 조립 | DOCX 구현 | 한글에서 열어 HWP 저장. 템플릿 HWPX 서식 복제 조립은 미구현 |

검증 상태: 검증기 시험 사례 12개 통과, 모의 LLM으로 PWRadarSystem(작성 단위 153개)과 시험용 소형 예제를 처음부터 끝까지 돌려 검증 오류 0·DOCX 형식 오류 0을 확인했다. 완성 예제(`examples/pwradar-sdd`)는 검증 오류 0이고, 다시 조립하면 저장된 DOCX와 본문이 같다. **실제 로컬 모델로는 아직 돌려 보지 않았다.** 첫 실사용 때 `local-llm-operation.md` 7절의 모델 비교 절차로 모델을 고르고, 몇 단위를 먼저 돌려 결과를 사람이 읽어 보는 것을 권한다.

## 6. 고치고 싶을 때 어느 파일을

| 하고 싶은 것 | 고칠 파일 |
|---|---|
| LLM 서버·모델·출력 길이 | 작업 폴더의 `project.yaml` → `llm:` |
| 표지의 문서번호·발행 조직 | `project.yaml` → `document:` |
| 모든 호출에 들어가는 공통 규칙 | `AGENTS.md`, `skills/sdd-section-writer/prompts/system.md` |
| 특정 종류 절의 지시문 | `skills/sdd-section-writer/prompts/unit-*.md` |
| 모델이 자주 틀리는 것 알려 주기 | `skills/sdd-section-writer/references/common-mistakes.md` (재작성 요청에 "바르게" 줄이 자동으로 붙는다) |
| 좋은 예 보여 주기 | `skills/sdd-section-writer/examples/fewshot-examples.md` |
| 절별 작성 지침 | `skills/sdd-section-writer/references/chapter-guide-dapa-sdd.md` 또는 템플릿 사양 노드의 `guidance` |
| 다른 템플릿 | `templates/` 아래에 사양을 새로 만들고 `sddrun init --template` |
| 검사 규칙 자체 | `tools/sddcheck` 소스를 고치고 `sdd.cmd build-tools`(.NET 9 SDK 필요), `sdd.cmd selftest`와 `sdd.cmd verify -Work examples\pwradar-sdd`로 회귀 확인 |
| 전달용 zip 다시 만들기 | `sdd.ps1` 맨 위 `$Version`과 아래 변경 이력을 올리고 `sdd.cmd pack` |

## 7. 한계와 주의

- 생성 결과는 **초안**이다. 검증기는 형식·식별자·코드 이름·수치 근거를 잡지만, 설명이 설계 의도와 맞는지는 사람이 읽어야 한다(G3·G4).
- 설계 지도(CSC/CSU 나누기, 이름, 인터페이스)를 사람이 다듬지 않으면 문서 구조가 "파일 하나 = CSU 하나"가 된다.
- HWP를 직접 쓰지 않는다. DOCX를 한글에서 열어 저장한다. 한글의 DOCX 가져오기에 따라 표 너비·글꼴이 조금 달라질 수 있으니 G4에서 쪽 단위로 본다. 차례는 한글에서 새로 고친다.
- 템플릿에 발주기관 로고·명칭이 있어도 생성 문서의 발행 주체는 작성 조직으로 한다.
- 작업 폴더(`45_units`, `50_manuscript`)에는 소스 코드 발췌가 들어간다. 소스와 같은 보안 등급으로 다룬다.

## 8. 변경 이력

| 버전 | 날짜 | 내용 |
|---|---|---|
| v1.0 | 2026-12-11 | 첫 전달본. 하네스(sddrun)·검증기(sddcheck)·조립기(sddgen)·실행기(sdd.cmd, `pack` 포함), 방위사업청 SDD 템플릿 원본·사양, 프롬프트 틀·퓨샷·실수 목록, 입문 설명서·전달 안내, 완성 예제(PWRadarSystem SDD) |
