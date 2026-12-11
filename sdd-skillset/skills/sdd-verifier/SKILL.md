---
name: sdd-verifier
description: SDD 원고를 조립하기 전에 구조(템플릿 준수), 식별자 일관성, 코드 식별자 실존, 수치·근거 일치, 마크업 형식, 문체, 의미(코드와 서술의 모순)를 검사할 때 사용한다. LLM이 쓴 작업 단위를 바로 검사하는 단위 모드와, 전체 원고를 검사해 G3 보고서를 만드는 전체 모드가 있다.
---

# 원고 검증

## 1. 모드

| 모드 | 언제 | 검사 범위 | 결과 |
|---|---|---|---|
| 단위 | S7에서 LLM 응답 직후 | 그 단위 원고에 대한 형식·식별자·사실·문체 검사(+선택: 의미 검토) | 오류 목록 → 재작성 요청에 첨부 |
| 전체 | S9 | 모든 원고 + 장 간 일관성 + 그림 + 이슈 목록 | `report.json`, `report.md` → G3 |

검사 항목과 판정 기준은 `references/check-catalog.md`.

## 2. 결정적 검사(스크립트)

참조 구현은 `tools/sddcheck`(.NET, 외부 패키지 없음 — 폐쇄망에서 빌드 가능)이다. 사용법은 `tools/sddcheck/README.md`.

1. **형식(V-FMT)**: 원고 파서로 파싱. 제목 번호와 `#` 수, 번호 연속성, 표 칸 수, 병합 기호 위치, 캡션 옵션, flow 블록 문법, 금지 마크업.
2. **구조(V-STR)**: template_spec을 design_map으로 펼친 "있어야 할 제목" 목록과 원고 제목을 번호로 대조. 누락·순서·추가 절, 제목 글자, 필수 표(캡션·머리행·항목), 반복 규칙(design_map의 모든 CSC·CSU·IEIR·U-에 대응 절과 그 하위 고정 절), 함수별 반복 표.
3. **식별자(V-ID)**: 원고의 모든 `D-…`, `IE/IEC/IEP/II/IIC/IIP-…`, `U-…`, `R-…`, `T-…`가 design_map에 있음. `must_list`가 붙은 절(3.1.2, 5장, 부록 C 등)에 해당 식별자가 빠짐없이 나옴. IEIR 절에 다른 IEIR의 하위 식별자 없음.
4. **코드 식별자(V-CODE)**: 백틱 안의 식별자를 symbols.jsonl·files.jsonl·소스 토큰에서 찾는다. 함수 표기(`이름()`)는 함수 심볼, 경로는 파일 목록, `a->b.c`는 필드. 변수·함수 목록 표는 CSU의 design_map 함수와 집합 비교·반환형 비교, 함수 내역의 "모함수명"은 calls.jsonl 호출 관계, "소스파일명"은 정의 위치와 대조.
5. **근거(V-FACT)**: 근거 태그가 가리키는 키·줄이 존재. 태그가 붙은 문장 안의 수치가 사실 값과 일치(단위 환산·천 단위 쉼표·반올림 허용 규칙 적용). 태그 없는 물리량 수치는 "출처 없는 수치"로 경고. "알려진 제한사항"은 confirmed_defects.yaml에 있는 결함만.
6. **문체(V-STY)**: 추측 표현, 표·그림 번호 직접 기재, 템플릿 예시 잔존, 평가어, 1인칭, 경어체, 용어집, 민감정보.
7. **그림(V-FIG)**: 모든 `{fig=…}`·flow에 PNG가 있음, 크기·해상도 한도, flow·그림 원본 속 구성요소가 design_map에 존재, 캡션 중복.
8. **이슈(V-ISS)**: 응답의 `@@ISSUES`, `issues.jsonl`의 미처리 항목, 원고의 `추후결정` 개수와 위치.

### 2.1 실행

```
sddcheck verify --work <work> --unit <응답.md> --scope <절 번호>   # 단위 모드(S7)
sddcheck verify --work <work>                                      # 전체 모드(S9) → work/70_verify/report.json, report.md
sddcheck lint <원고.md|폴더>                                       # 작업 폴더 없이 형식·문체만
```

종료 코드: 0 오류 없음, 1 오류 있음, 2 사용법·입력 오류. 파이프라인은 종료 코드로 재작성 여부를 정한다.

### 2.2 단위 모드 출력(표준 출력 JSON)

```json
{"summary": {"errors": 2, "warnings": 1, "warnings_waived": 0, "infos": 0, "tbd": 0, "issues_open": 0,
             "by_check": {"V-CODE-01": 1, "V-CODE-07": 1, "V-FACT-04": 1}},
 "findings": [
   {"id": "V-CODE-01", "severity": "error", "file": "unit.md", "line": 5,
    "message": "함수 mr_detct()이(가) 소스에 없음", "suggest": "mr_detect"}],
 "unit": "…/unit.md", "scope": "2.1.1.2", "issues": [{"kind": "근거부족", "text": "…"}], "tbd": [], "ok": false}
```

`ok`가 false이면 `findings`의 오류를 `sdd-section-writer`의 재작성 요청에 그대로 붙인다(`message`와 `suggest`를 함께). 경고는 재작성 대상이 아니며 G3에서 처리한다.

### 2.3 수용 기록(`work/70_verify/waivers.yaml`)

경고를 고치지 않고 받아들일 때 사유를 남긴다. 오류는 수용할 수 없다(그런 항목은 무시되고 V-WAIVE 정보로 보고된다).

```yaml
- check: V-CODE-05          # 와일드카드 * 허용(V-FACT-*)
  file: ch4_C1.md           # 선택
  line: 299                 # 선택
  match: "pwr_worker_main"  # 선택: 메시지에 포함된 문자열
  reason: 스레드 시작 함수 포인터로 호출됨(pwr_thread_create 인자)
  by: 홍길동
```

수용된 경고는 보고서의 "수용됨" 목록에 사유와 함께 남고 `warnings_waived`로 집계된다. 맞는 결과가 없는 항목도 V-WAIVE로 알려 오래된 기록을 정리하게 한다.

### 2.4 알려진 한계(참조 구현)

- 색인기(`sddcheck index`)는 정규식 기반 간이 색인이다. 함수 포인터·콜백·OS 콜백 호출은 calls.jsonl에 없으므로 V-CODE-05 경고는 수용 기록으로 처리한다. ctags·libclang 색인이 있으면 그 결과를 같은 jsonl 형식으로 넣는다.
- 소스에 없는 외부 API 이름(Win32·Xlib 등)을 원고가 인용하면 V-CODE-07/01이 난다. 검토 후 project.yaml `verify.allow_identifiers`에 넣는다.
- 의미(서술이 코드와 맞는가)는 판단하지 않는다. 3절의 LLM 의미 검토가 맡는다.

## 3. 의미 검토(LLM, 선택이지만 권장)

결정적 검사가 잡지 못하는 "코드와 다른 서술"을 찾는다. CSU 하나씩 실행한다.

1. 원고에서 주장 문장을 뽑는다(스크립트: 동사가 있는 문장, 표의 "처 리" 단계, 설계 제한사항 칸).
2. 주장마다 관련 소스 구간(근거 태그 또는 함수 본문)을 붙여 LLM에 묻는다.
   ```
   [주장] {claim}
   [소스] {numbered_code}
   이 주장이 소스와 일치하는지 판정하라. 출력은 JSON만:
   {"verdict": "일치" | "불일치" | "판단불가", "reason": "한 문장", "lines": [시작, 끝]}
   소스에 없는 내용을 상상하지 마라. 근거 줄을 찾을 수 없으면 "판단불가".
   ```
3. `불일치`는 오류, `판단불가`는 경고로 보고한다.
4. 같은 주장을 다른 모델(또는 같은 모델, 다른 시드)로 한 번 더 판정해, 판정이 갈리면 사람 검토 목록에 넣는다. 작성 모델이 자기 글을 판정할 때 생기는 확증 편향을 줄이기 위해서이다.

## 4. 보고서

`report.json`:
```json
{"summary": {"errors": 0, "warnings": 12, "warnings_waived": 3, "infos": 1, "tbd": 5, "issues_open": 3, "by_check": {"V-FACT-04": 9}},
 "findings": [
   {"id": "V-CODE-01", "severity": "error", "file": "ch4_C5.md", "line": 98,
    "message": "함수 pwr_track_update()이(가) 소스에 없음", "suggest": "pwr_tracker_update"},
   {"id": "V-CODE-05", "severity": "warning", "file": "ch4_C1.md", "line": 299, "message": "…", "waived": "스레드 시작 함수 포인터로 호출됨 (홍길동)"}
 ],
 "tbd": [{"loc": "ch5.md:107", "text": "…"}], "issues_open": ["…"]}
```

`report.md`: 사람용 요약 — G3 판정, 검사별 개수, 파일별 상위 문제, 오류·경고 목록(검사당 30건), `추후결정` 목록, 미처리 이슈, 수용된 경고와 사유. 의미 검토 결과는 파이프라인이 덧붙인다.

## 5. G3 통과 기준

- `error` 0건
- `warning`은 모두 "수정" 또는 "수용(사유)"으로 처리 기록
- `추후결정`은 사람이 채우거나 "추후결정으로 발행" 승인
- 의미 검토 `불일치` 0건

## 6. 하지 말 것

- 검사를 통과시키려고 원고를 임의로 고치지 않는다. 수정은 작성 단계(재작성) 또는 사람이 한다.
- 오류를 경고로 낮추지 않는다. 기준 변경은 check-catalog.md를 고치고 기록한다.
