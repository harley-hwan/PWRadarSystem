# sdd-tools MCP 서버 명세

에이전트 하네스(README 5절 방식 B)에서 스킬이 쓰는 결정적 스크립트를 MCP 도구로 노출할 때의 명세이다. 방식 A(파이프라인)에서는 같은 함수를 직접 호출하면 되므로 이 서버가 필요 없다.

> **구현 현황.** MCP 서버 자체는 들어 있지 않다. 방식 A는 `bin/sddrun.exe`가 구현하며, 아래 도구 대부분은 이미 명령으로 쓸 수 있다. MCP 서버를 만들 때는 각 도구가 해당 명령(또는 그 C# 함수)을 감싸면 된다.
>
> | 도구 | 대응 명령 |
> |---|---|
> | `code_search`·`code_read`·`calls_get` | `20_code/*.jsonl`(`sddrun index`) 조회 |
> | `facts_query`·`evidence_get` | `25_facts/facts.jsonl`, `30_evidence/evidence.jsonl` 조회 |
> | `design_get`·`design_check` | `40_design/design_map.yaml` 조회, `sddcheck verify`의 V-ID·V-CODE 검사 |
> | `unit_context` | `sddrun prompt --unit <id>` → `45_units/<id>/skeleton.md`, `prompt.user.txt`, `prompt.system.txt` |
> | `manuscript_write` | `sddrun accept --unit <id> --response <파일>`(이슈 블록 분리·저장 포함) |
> | `manuscript_lint`·`verify_unit`·`verify_all` | `sddcheck lint`, `sddcheck verify --unit … --scope …`, `sddcheck verify` |
> | `figure_render` | `sddgen figs`(흐름도) |
> | `assemble` | `sddgen build --work <W> --format all|hwpx|docx [--template <템플릿.hwp>]` → `80_output/SDD.hwpx`, `SDD.docx`, `SDD.toc.json`. 검사는 `sddgen validate <파일.hwpx|.docx>`, 템플릿 서식 대응은 `sddgen styles <템플릿.hwp>` |
> | `hwp_convert` | `tools/hwp-save.ps1 -Path <SDD.hwpx> [-Pdf] [-NoToc]`(= `sdd.cmd hwp`). 한글이 설치된 대화형 세션에서만 |
> | `pdf_pages` | 미구현(PDF 쪽 이미지는 `pdftoppm` 같은 외부 도구) |

## 1. 공통

- 전송: stdio(로컬 전용). 네트워크 포트를 열지 않는다.
- 구현 예: Python MCP SDK의 FastMCP. 도구 하나 = 스크립트 함수 하나.
- 작업 폴더: 서버 시작 인자로 `--work <work 경로>`, `--source <소스 루트>`(여러 개 가능)를 받는다.
- 파일 권한: 소스 루트는 읽기 전용. 쓰기는 `work/` 아래 해당 단계 폴더에만. 경로 인자는 정규화 후 허용 루트 밖이면 거부한다(`..`, 심볼릭 링크 탈출 포함).
- 모든 도구는 JSON을 반환하며, 실패 시 `{"ok": false, "error": "…"}`.
- 긴 결과(코드 본문, 보고서)는 `max_chars`로 자르고 `truncated: true`를 표시한다.

## 2. 도구 목록

| 도구 | 쓰는 스킬 | 쓰기 | 설명 |
|---|---|---|---|
| `project_get` | 전부 | 아니오 | project.yaml 내용 |
| `state_get` / `state_set_step` | orchestrator | state만 | 단계 상태 조회·변경(게이트 승인은 사람 표시가 있어야 함) |
| `template_dump` | template-analyzer | 10_template/raw | HWP/HWPX 원자료 덤프 |
| `template_spec_get` | writer, verifier, assembler | 아니오 | 절 사양(절 ID로 조회) |
| `code_search` | extractor, writer | 아니오 | 심볼·파일 검색 |
| `code_read` | extractor, writer, verifier | 아니오 | 줄 번호가 붙은 소스 구간 |
| `calls_get` | writer, verifier | 아니오 | 호출자·피호출자 |
| `facts_query` | writer, verifier | 아니오 | 사실 조회(키·접두사) |
| `facts_add` | extractor | 25_facts | 사실 추가(줄 검증 통과 시만 저장) |
| `evidence_get` | writer, verifier | 아니오 | 근거 조회 |
| `design_get` | writer, figure, verifier | 아니오 | design_map 항목(CSC/CSU/IEIR ID로) |
| `design_check` | decomposer | 아니오 | 함수 귀속·식별자 검사 |
| `unit_context` | writer | 아니오 | 작업 단위의 입력 묶음(컨텍스트 예산 반영) |
| `manuscript_write` | writer | 50_manuscript | 원고 단위 저장(이슈 블록 분리 포함) |
| `manuscript_lint` | writer, verifier | 아니오 | 형식 검사 |
| `verify_unit` / `verify_all` | verifier | 70_verify | 단위·전체 검증 |
| `figure_render` | figure | 60_figures | 그림 원본 렌더링 |
| `assemble` | assembler | 80_output | HWPX 조립 |
| `hwp_convert` | assembler | 80_output | 한글 자동화 변환(HWP/HWPX/PDF) |
| `pdf_pages` | assembler | 80_output/pages | PDF 쪽 이미지·쪽별 텍스트 |

빌드·시험 실행(evidence-runner)은 MCP 도구로 노출하지 않는다. 사람이 정한 명령만 파이프라인이 격리 환경에서 실행한다.

## 3. 입출력 스키마(주요 도구)

예시의 경로·값은 형식을 보이기 위한 것이다(PWRadarSystem 예).

### code_search
```json
{"input": {"query": "pwr_tracker", "kind": "function|struct|macro|field|file|any", "limit": 20},
 "output": {"ok": true, "items": [{"id": "fn:pwr_tracker_update", "name": "pwr_tracker_update", "kind": "function",
            "path": "PWRadarCore/src/pwr_track.c", "line": 702, "end": 960, "signature": "void pwr_tracker_update(PWR_Engine* e)"}]}}
```

### code_read
```json
{"input": {"path": "PWRadarCore/src/pwr_track.c", "start": 700, "end": 760, "max_chars": 12000},
 "output": {"ok": true, "text": " 700| …\n 701| …", "lines": [700, 760], "truncated": false}}
```

### facts_query
```json
{"input": {"keys": ["cfg.default.prf_hz"], "prefix": "cfg.default.tracker.", "limit": 50},
 "output": {"ok": true, "items": [{"key": "cfg.default.prf_hz", "value": 3000, "unit": "Hz", "src": {"path": "…", "line": 45}, "verified": true}]}}
```

### facts_add
```json
{"input": {"key": "cfg.default.tracker.gate_sigma", "value": 4.0, "unit": "σ", "src": {"path": "…/pwr_config.c", "line": 88}, "origin": "llm", "desc": "게이트 문턱"},
 "output": {"ok": true, "verified": true}}
```
서버는 `src` 줄(±2줄)에 값 문자열이 있는지 확인하고, 없으면 `{"ok": false, "error": "값이 근거 줄에 없음"}`.

### design_get
```json
{"input": {"id": "C41"},
 "output": {"ok": true, "item": {"id": "C41", "name": "CFAR 검출", "design_id": "D-PWR-SFR-012", "functions": ["…"], "files": ["…"], "requirements": ["…"], "tests": ["…"], "known_defects": ["KD-01"]}}}
```

### unit_context
```json
{"input": {"unit": "csu_detail", "id": "C51", "budget_tokens": 18000, "part": 1},
 "output": {"ok": true, "prompt_file": "unit-csu-detail.md", "first_heading": "#### 4.1.5.1 C51 칼만 필터 CSU(D-PWR-SFR-015)",
            "skeleton": "#### 4.1.5.1 …\n##### 4.1.5.1.1 설계 제한사항\n{{LLM: 설계 결정}}\n표: C51 CSU 설계 제한사항 {w=20,80}\n…",
            "vars": {"design_item": "…", "signatures": "…", "code_excerpts": "…", "facts": "…", "evidence": "…",
                     "confirmed_defects": "없음", "fewshot": "…", "cautions": "…", "baseline": "v1.0.0"},
            "parts": 2, "truncated": false}}
```
`unit`: `csc_concept | csu_detail | interface_ext | interface_int | narrative`. 각 값은 `skills/sdd-section-writer/prompts/`의 틀 하나에 대응한다.
- `skeleton`은 `prompts/README.md` 1절 규칙으로 만든 골격이다. 호출자는 응답을 받은 뒤 같은 골격으로 골격 보존 검사를 한다.
- `vars`는 틀의 `${이름}` 자리에 그대로 넣는 문자열이다. 비어 있는 입력은 "없음"으로 채워 돌려준다.
- 함수 내역이 출력 예산을 넘으면 `parts`가 2 이상이고, `part`로 회차별 골격을 받는다.
- `truncated: true`이면 입력 자료를 `local-llm-operation.md` 2절의 우선순위대로 잘랐다는 뜻이다.

### manuscript_write
```json
{"input": {"file": "ch4_C5.md", "unit_id": "C51", "content": "#### 4.1.5.1 …\n…\n@@ISSUES\n- …\n@@END", "mode": "replace_unit"},
 "output": {"ok": true, "issues_saved": 1, "lint": {"errors": 0, "warnings": 2}}}
```
`replace_unit`: 파일 안에서 그 단위의 제목부터 다음 같은 수준 제목 전까지를 교체한다.

### verify_unit
```json
{"input": {"file": "ch4_C5.md", "unit_id": "C51", "scope": "4.1.5.1", "semantic": false},
 "output": {"ok": false, "errors": [{"id": "V-CODE-01", "line": 98, "message": "함수 pwr_track_update()이(가) 소스에 없음", "suggest": "pwr_tracker_update"}], "warnings": []}}
```
구현: `sddcheck verify --work <work> --unit <파일> --scope <scope>`의 표준 출력 JSON(`findings`)을 심각도로 나눠 돌려준다. `verify_all`은 `sddcheck verify --work <work>`를 실행하고 `report.json`의 `summary`와 `report.md` 경로를, `manuscript_lint`는 `sddcheck lint <파일>`의 결과를 돌려준다. 참조 구현은 `tools/sddcheck/README.md`.

### figure_render
```json
{"input": {"id": "runstate", "format": "puml", "source": "@startuml …@enduml"},
 "output": {"ok": true, "png": "work/60_figures/png/runstate.png", "width_px": 1650, "height_px": 980, "errors": []}}
```

### assemble
```json
{"input": {"format": "all", "template": "templates/dapa-sdd/별첨1-5. (SW기술문서-03) 소프트웨어설계기술서(SDD).hwp"},
 "output": {"ok": true, "hwpx": "work/80_output/SDD.hwpx", "docx": "work/80_output/SDD.docx", "toc": "work/80_output/SDD.toc.json",
            "tables": 386, "figures": 47, "headings": 539, "missing_figures": 0, "validate_errors": 0}}
```

### hwp_convert
```json
{"input": {"src": "work/80_output/SDD.hwpx", "pdf": true, "fill_toc": true, "timeout_s": 900},
 "output": {"ok": true, "hwp": "work/80_output/SDD.hwp", "pdf": "work/80_output/SDD.pdf", "toc_filled": 582}}
```

## 4. 게이트 보호

`state_set_step`으로 게이트를 `approved`로 바꾸려면 입력에 `approved_by`(사람 이름)가 있어야 하며, 서버는 이 호출을 사람 확인 창(하네스의 권한 확인)으로만 허용하도록 설정한다. 모델이 스스로 게이트를 승인하지 못하게 하기 위해서이다.
