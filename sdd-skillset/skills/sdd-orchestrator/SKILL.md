---
name: sdd-orchestrator
description: HWP SDD 템플릿과 소스 코드로 SDD 한글 문서를 만드는 전체 파이프라인을 시작·재개·점검할 때 사용한다. 단계 순서, 작업 폴더 구조, 단계별 입출력과 완료 조건, 사람 승인 게이트, 재시도·변경 전파 규칙을 정의한다.
---

# SDD 파이프라인 오케스트레이터

## 1. 입력: project.yaml

파이프라인은 `work/project.yaml` 하나로 설정한다. `sddrun init`(또는 `sdd.cmd new`)이 주석 달린 파일을 만들고, 사람이 값을 고친다.

```yaml
skillset_dir: "D:/tools/sdd-skillset"   # 스킬 세트 폴더(프롬프트·지침을 읽는 곳). 옮기면 실행 파일 위치에서 다시 찾는다
project:
  system_name: PWRadarSystem            # 장비(체계) 명
  abbr: PWR                             # 설계 식별자 D-<abbr>-<기능구분>-<번호>의 체계 약어
  version: 1.0.0                        # 문서가 기술하는 SW 버전
  baseline: v1.0.0                      # 소스 기준선(태그·커밋)
inputs:
  source_roots: ["D:/src/PWRadarSystem"]  # 읽기만 한다
  exclude: ["**/build/**", "**/third_party/**"]
  docs: ["README.md", "docs/*.md"]      # 개발 문서(서술 절의 근거). 소스 루트 기준
llm:                                    # 값의 근거: sdd-section-writer/references/local-llm-operation.md
  endpoint: http://localhost:11434/v1   # OpenAI 호환 로컬 서버(내부망 전용). 시험용 mock / mock-flaky
  model: "qwen2.5:32b-instruct"         # 서버에 올린 모델 이름(예)
  temperature: 0.2                      # 재작성 회차는 retry_temperature
  retry_temperature: 0.3
  top_p: 0.9
  seed: 42                              # 모델 비교·회귀 확인용으로 고정
  max_context_tokens: 32768             # 서버 설정(Ollama num_ctx 등)도 같은 값 이상으로
  max_output_tokens: 6144               # 컨텍스트별 예산표(local-llm-operation.md 2절)
  retries: 3
  timeout_s: 900
  extra: {}                             # 서버별 추가 인자. 예: {repeat_penalty: 1.0}
writer:
  functions_per_call: 6                 # CSU 함수 내역을 몇 개씩 나누어 요청할지(출력이 잘리면 줄임)
  max_major_functions: 20               # CSU당 함수 내역을 쓸 최대 함수 수
document:                               # 표지·머리말(sddgen)
  doc_no: PWR-SDD-001
  title: 소프트웨어설계기술서
  version: "1.0"
  org: PWRadarSystem 개발팀              # 발행 주체(발주기관 명의 사용 금지)
verify:
  terms: {레이더: 레이다}
```

`stop: ["@@END"]`, `stream: false`는 하네스가 항상 붙인다. 사고 과정(`<think>`)은 응답 정리에서 지운다. API 키가 필요한 서버는 환경변수 `SDD_LLM_API_KEY`로 준다(파일에 적지 않는다). `SDD_LLM_ENDPOINT`, `SDD_LLM_MODEL`도 파일 값보다 우선한다.

## 2. 작업 폴더

```
work/
├─ project.yaml
├─ state.json                    단계 상태(아래 4절)
├─ input/                        템플릿 사본(해시 기록)
├─ 10_template/  raw/ template_spec.json style_map.json g1_summary.md
├─ 20_code/      files.jsonl symbols.jsonl calls.jsonl summaries/<경로>.md
├─ 25_facts/     facts.jsonl suspected_defects.jsonl confirmed_defects.yaml
├─ 30_evidence/  evidence.jsonl logs/
├─ 40_design/    design_map.yaml g2_summary.md
├─ 45_units/     units.json <단위>/skeleton.md prompt*.txt attempt*.response.txt result.json
├─ 50_manuscript/ order.txt *.md issues.jsonl
├─ 60_figures/   src/ png/
├─ 70_verify/    report.json report.md
└─ 80_output/    <name>.hwpx <name>.hwp <name>.pdf pages/ g4_checklist.md
```

규칙: 각 단계는 자기 폴더에만 쓴다. 이전 단계 산출물은 읽기 전용이다. 소스 저장소에는 아무것도 쓰지 않는다.

## 3. 단계표

| 단계 | 스킬 | 입력 | 출력 | 완료 조건 |
|---|---|---|---|---|
| S0 초기화 | 이 스킬 | project.yaml | state.json, input/ 사본, 해시 | 경로 존재, 템플릿이 배포용·암호 문서가 아님 |
| S1 템플릿 분석 | hwp-template-analyzer | 템플릿 | template_spec.json, style_map.json, g1_summary.md | 스키마 검사 통과, 차례 목록 ↔ 본문 제목 일치, **G1 승인** |
| S2 코드 색인 | code-fact-extractor | source_roots | files.jsonl, symbols.jsonl, calls.jsonl | 모든 소스 파일 색인, 심볼 0개 파일 목록 보고 |
| S3 사실 추출 | code-fact-extractor | S2 + 소스 + docs | facts.jsonl, summaries/, suspected_defects.jsonl | 사실 항목 전부 소스 위치 검증 통과 |
| S4 근거 수집 | evidence-runner | 빌드·시험 명령 | evidence.jsonl, logs/ | 명령별 종료 코드·로그 기록(실패도 기록) |
| S5 설계 분해 | design-decomposer | S2, S3, S4, template_spec | design_map.yaml, g2_summary.md | 함수 귀속 100 %, 식별자 유일, **G2 승인** |
| S6 결정적 절 | sdd-section-writer(모드 S) | design_map, facts, evidence, template_spec | 식별자 표·추적표·부록 등 원고 | 원고 lint 통과 |
| S7 서술 절 | sdd-section-writer(모드 L) | 작업 단위별 입력 묶음 | 장·CSC·CSU·인터페이스 원고 | 단위 검증 통과 또는 재시도 한도 도달(이슈 기록) |
| S8 그림 | figure-builder | 원고의 그림 참조, design_map, facts | src/, png/ | 모든 `{fig=…}` 참조가 PNG로 존재 |
| S9 전체 검증 | sdd-verifier | 원고 전체 + 모든 DB | report.json, report.md | 오류 0, 경고는 사람이 확인, **G3 승인** |
| S10 조립 | hwp-assembler | 원고, 그림, 템플릿 .hwp(서식 정의), project.yaml `document:` | .hwpx, .docx, toc.json(+.hwp, .pdf) | `sddgen validate` 구조 오류 0, 한글에서 열림, PDF 생성 |
| S11 점검 | hwp-assembler | PDF | pages/, g4_checklist.md | **G4 승인** |

### 3.1 참조 구현으로 실행하기

스킬 세트에 들어 있는 실행 파일(`bin/`)과 실행기(`sdd.cmd`)로 단계표를 다음과 같이 돌린다. 사용법은 `GETTING_STARTED.md`.

| 단계 | 명령 | 구현 상태 |
|---|---|---|
| S0 | `sdd.cmd new -Work W -Source S` (= `sddrun init`) | 구현. 기본 템플릿 사양(`templates/dapa-sdd`)을 복사 |
| S1 | (사람) 다른 템플릿이면 `template-spec-schema.md`대로 사양을 만든다. `hwpdump`가 구조 덤프를 돕는다 | 방위사업청 SDD 템플릿은 사양 완성본 제공. 자동 분석기는 미구현 |
| S2 | `sddrun index` (= `sddcheck index`) | 구현(C/C++·Python 간이 색인) |
| S3 | `sddrun facts` + 사람·LLM이 `facts.jsonl`에 단위 있는 사실 추가 | 숫자 매크로만 자동 |
| S4 | (사람) 시험 결과를 `30_evidence/evidence.jsonl`에 적는다 | 미구현(선택 단계) |
| S5 | `sddrun design-draft` → 사람이 다듬음(**G2**) | 초안만 자동 |
| S6·S7 | `sdd.cmd write` (= `sddrun write`): 작성 단위 계획 → 골격 → 프롬프트 → LLM → 응답 정리 → 골격 보존 검사 → 단위 검증 → 재작성 | 구현 |
| S8 | `sddgen figs`: ```` ```flow ```` 흐름도를 PNG로. `그림: {fig=id}`는 사람이 `60_figures/png/<id>.png`를 넣는다 | 흐름도만 자동 |
| S9 | `sdd.cmd verify` (= `sddcheck verify`) → `70_verify/report.md` (**G3**) | 구현(의미 검토는 사람) |
| S10 | `sdd.cmd build` (= `sddgen build --format all`): 원고 → SDD.hwpx(템플릿 .hwp의 서식 정의 사용) + SDD.docx(검토용) + SDD.toc.json. 이어서 한글이 있는 PC에서 `sdd.cmd hwp -Pdf`: 차례 쪽 번호 채우기 → SDD.hwp, SDD.pdf | 구현. 한글 자동화(`hwp`)는 한글이 설치된 대화형 세션에서만 |
| S11 | (사람) PDF·한글에서 쪽 점검(**G4**). 쪽 이미지 자동 점검은 미구현 | 사람 |

작성 단위는 `sddrun plan`이 템플릿 사양과 설계 지도로 정한다: 반복 절 머리(스크립트), CSC 실행 개념(`csc_concept`), CSU 상세(`csu_detail`, 함수 내역은 `writer.functions_per_call`개씩 나눔), 외부·내부·사용자 인터페이스, 그 밖의 서술 절(`narrative`). 단위마다 `45_units/<단위>/`에 골격·프롬프트·응답·결과가 남으므로 무엇을 보냈고 무엇이 돌아왔는지 언제든 확인할 수 있다.

## 4. state.json

```json
{
  "run_id": "2026-12-11T09:00:00",
  "inputs_hash": {"template": "sha256:…", "source_tree": "sha256:…"},
  "steps": {
    "S1": {"status": "done", "gate": "approved", "approved_by": "홍길동", "at": "…"},
    "S7": {"status": "running", "units_total": 43, "units_done": 12, "units_failed": ["C41"]}
  }
}
```

`status`는 `pending | running | done | failed | blocked_gate` 중 하나이다. 재실행 시 `done` 단계는 입력 해시가 같으면 건너뛴다.

## 5. 승인 게이트

| 게이트 | 사람에게 보이는 것 | 승인 기준 |
|---|---|---|
| G1 | 섹션 트리, 표 목록(머리행), 반복 규칙, 삭제할 작성 요령·예시 목록, 역할별 서식 견본 | 템플릿을 빠짐없이·올바르게 해석했다 |
| G2 | CSCI/CSC/CSU 표, 함수 귀속 통계, 설계 식별자, 인터페이스 목록, 잠정 요구사항·시험 식별자, 의심 결함 목록 | 구조가 개발 조직의 실제 설계 인식과 맞다. 결함 중 문서화할 것을 `confirmed_defects.yaml`로 확정 |
| G3 | 검증 보고서(오류·경고·@@ISSUES 목록) | 오류 0, 경고와 이슈를 모두 처리 또는 수용 |
| G4 | PDF 쪽 이미지, 점검표 | 서식·내용 최종 승인 |

게이트 승인 없이 다음 단계로 넘어가지 않는다. 승인 기록은 state.json에 남긴다.

## 6. 작업 단위와 순서(S7)

1. 장 단위 개요 절(1장, 2장, 3장·4장 도입부)은 설계 지도가 확정된 뒤 작성한다.
2. CSC 단위: `3.2.2.k`(실행 개념) → `4.1.k`(상세 설계) 순서로 같은 CSC를 연속 처리한다. 같은 입력 묶음을 재사용할 수 있다.
3. CSU 단위: CSU 하나당 LLM 호출 1~2회(실행 개념 1회, 상세 설계 1회). 함수가 많으면 함수 내역을 15개 단위로 나눠 추가 호출한다.
4. 인터페이스 단위: IEIR 하나당 1회.
5. 각 단위는 작성 직후 단위 검증(sdd-verifier의 단위 모드)을 거친다. 실패하면 오류 목록을 붙여 재작성한다(최대 `llm.retries`회). 한도를 넘으면 원고를 남기고 `issues.jsonl`에 기록한다. 이 경우 G3에서 오류로 남는다.

## 7. 재시도와 실패 처리

- LLM 응답이 형식 위반(마크업 파서 오류, 제목 불일치, 필수 표 누락)이면 즉시 재요청한다.
- 같은 오류가 2회 반복되면 프롬프트에 해당 퓨샷 예시를 추가해 재요청한다.
- 근거 부족으로 `추후결정`이 남은 칸은 실패가 아니다. G3에서 사람이 채우거나 수용한다.
- 스크립트 단계 실패는 재시도하지 않고 `failed`로 두고 로그를 보고한다.

## 8. 변경 전파

| 바뀐 입력 | 다시 할 단계 |
|---|---|
| 템플릿 | S1부터 전부 |
| 소스 코드 | S2, S3, S4 → S5 차이 보고(G2 재승인) → 영향받은 CSU만 S7 → S8~S11 |
| project.yaml의 표지 정보 | S10만 |
| design_map 수정(사람) | S6, 영향받은 단위 S7, S8~S11 |
| confirmed_defects 수정 | 해당 CSU S7, S9~S11 |

영향 범위는 design_map의 CSU ↔ 파일·함수 대응으로 계산한다.

## 9. 진행 보고

각 단계 종료 시 한 줄 보고를 남긴다(예: `S7 C4 3/3 CSU 완료, 재시도 2회, 이슈 1건`). 사람에게 묻는 것은 게이트에서만 한다.
