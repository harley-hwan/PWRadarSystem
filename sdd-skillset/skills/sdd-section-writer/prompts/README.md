# 작성 프롬프트 틀

하네스(파이프라인)가 작업 단위마다 이 폴더의 틀을 읽어 `${이름}` 자리를 채운 뒤 로컬 LLM에 보낸다. 틀의 문구는 로컬 중소형 모델에서 쓰도록 짧고 명령형으로 썼다. 모델을 바꿔도 틀은 그대로 두고, 모델별 차이는 `../references/local-llm-operation.md`의 설정으로 흡수한다.

| 파일 | 작업 단위 | 출력 범위 |
|---|---|---|
| `system.md` | 모든 작성 단위의 시스템 프롬프트 | — |
| `unit-csu-detail.md` | CSU 상세 설계(4.1.k.n) | 설계 제한사항, 변수·함수 목록, 주요 함수 내역 |
| `unit-csc-concept.md` | CSC·CSU 실행 개념(3.2.2.k) | CSC 서술, 흐름도, CSU별 요약 |
| `unit-interface-ext.md` | 외부 인터페이스(4.2.1.k) | .1 데이터요소 ~ .4 기타 특성 |
| `unit-interface-int.md` | 내부 인터페이스(4.2.2.k) | .1 데이터요소 ~ .4 기타 특성 |
| `unit-narrative.md` | 서술 절(1.2, 2.x, 장 도입부) | 요청한 절 하나 |
| `repair.md` | 검증 실패 단위의 재작성 | 같은 단위 전체 |
| `self-check.md` | 모든 단위 프롬프트의 끝에 붙임 | — |

## 1. 원칙: 골격 채우기

LLM에게 빈 종이를 주지 않는다. 파이프라인이 그 단위의 **골격**(제목, 표 캡션, 표 머리행, kv 항목 칸, 스크립트로 정해지는 값)을 원고 마크업으로 먼저 만들고, LLM은 `{{LLM}}` 또는 `{{LLM: 지시}}` 자리만 내용으로 바꾼다.

- 제목·항목 누락, 머리행 변경, 반환형 오기, 다른 CSU 함수 혼입(`../references/common-mistakes.md`의 A·B·C 군)은 골격으로 원천 차단된다. 실제 검증에서 나온 구조 오류 대부분이 이 군이었다.
- LLM의 일은 "코드를 읽고 의미를 문장으로 쓰는 것"으로 줄어든다. 작은 모델일수록 효과가 크다.

### 1.1 골격에 스크립트가 채우는 값

| 자리 | 원천 |
|---|---|
| 제목 번호·글자 | template_spec 제목 틀 + design_map(`{csu.id}`, `{ieir.ie}` 등). 템플릿 글자 그대로 |
| 표 캡션, 머리행, kv 항목 칸 | template_spec `caption`, `columns`, `keys`, `meta_keys` |
| 변수·함수 목록의 구분·형식·이름 | symbols.jsonl(`return`, `static`), design_map의 CSU 함수. 반환형이 같은 함수만 한 행에 묶는다 |
| 함수 내역의 모함수명 | calls.jsonl의 호출자(여러 개면 `, `로). 호출자가 없으면 `{{LLM: 외부 호출이면 "없음(공개 API)", 콜백이면 등록 함수와 "간접 호출"}}` |
| 함수 내역의 소스파일명 | symbols.jsonl의 정의 위치 |
| 데이터요소 표의 요소명·타입·크기 | 구조체 필드(symbols), `sizeof` 실측(evidence) |
| 확정 결함 문장의 위치 | confirmed_defects.yaml |

### 1.2 `{{LLM}}` 표기

- `{{LLM}}`: 그 칸·줄을 내용으로 바꾼다.
- `{{LLM: 지시}}`: 지시대로 쓴다. 한 줄에 단독으로 있으면 여러 줄(문단, 글머리)로 펼쳐도 된다.
- 남은 `{{LLM…}}`은 근거 태그가 아니므로 검증기가 형식 오류(V-FMT-01)로 잡는다.

### 1.3 골격 보존 검사(파이프라인, 검증기 실행 전)

1. 골격에서 `{{LLM…}}`이 없는 줄을 모두 뽑는다.
2. 그 줄들이 응답에 **같은 순서로, 글자 그대로** 있어야 한다.
3. `{{LLM…}}`이 칸 안에 있는 표 행은 첫 `{{LLM` 앞까지(예: `| 입력조건 | `)가 응답의 한 줄 앞부분과 같아야 한다.
4. 어긋나면 `repair.md`로 "골격 줄 N이 바뀌었다(기대: …)"를 붙여 재요청한다.

## 2. 프롬프트 조립 순서

```
[system]  system.md  (+ 컨텍스트 32k 이상이면 AGENTS.md 전문, manuscript-format.md 요약 부분)
[user]    ① 입력 자료(긴 것: 소스 발췌, 사실, 근거)
          ② 퓨샷 예 1개(examples/fewshot-examples.md에서 작업 단위에 맞는 것)
          ③ 주의(common-mistakes.md에서 아래 표의 항목만)
          ④ 골격
          ⑤ self-check.md
          ⑥ "출력을 시작하라. 첫 줄: ${first_heading}"
```

긴 자료를 앞에, 지시와 골격을 끝에 둔다. 중소형 모델은 프롬프트 끝부분의 지시를 더 잘 따른다.

### 2.1 단위별로 넣을 주의 항목

| 단위 | common-mistakes.md 항목 |
|---|---|
| CSU 상세 설계 | A1, A5, B3, C2, C3, C4, E1, E2, E3 |
| CSC 실행 개념 | C3, E1, E2, F(flow 관련) |
| 외부 인터페이스 | A1, A2, A3, A4, B2, D1, E2 |
| 내부 인터페이스 | A2, D1, E1 |
| 서술 절 | B2, E1, E2, E3 |

## 3. 자리표시 목록

| 자리 | 뜻 |
|---|---|
| `${first_heading}` | 골격 첫 줄(요청 범위의 첫 제목) |
| `${skeleton}` | 1절 규칙으로 만든 골격 |
| `${design_item}` | design_map 항목(YAML 발췌) |
| `${code_excerpts}` | 줄 번호 붙은 소스 발췌(`  812| …`). 함수 단위로 자르고 파일 경로를 머리에 |
| `${facts}` | 인용 가능한 사실: `키 = 값 단위 — 설명` 한 줄씩 |
| `${evidence}` | 실측 근거: 같은 형식, `not_measured`는 빼고 준다 |
| `${confirmed_defects}` | 확정 결함(없으면 "없음") |
| `${signatures}` | 주요 함수 시그니처와 호출자·피호출자 |
| `${summaries}` | 파일 요약(code-fact-extractor의 summaries/) |
| `${guidance}` | template_spec의 그 절 `guidance_raw`(작성 요령 원문) |
| `${fewshot}` | 퓨샷 예 1개 |
| `${cautions}` | 2.1절 표의 주의 항목 본문 |
| `${self_check}` | `self-check.md` 본문(`${first_heading}`을 채운 것) |
| `${baseline}` | 소스 기준선(예: v1.0.0) |
| `${inputs}`, `${previous}`, `${errors}` | 재작성(`repair.md`)에서만: 원래 입력 자료, 직전 원고, 검증 오류 |

자리표시를 채운 뒤 `${`가 남아 있으면 하네스 오류로 보고 LLM을 호출하지 않는다. 비어 있는 입력은 "없음"으로 채운다(빈 칸으로 두면 모델이 내용을 지어낸다).
