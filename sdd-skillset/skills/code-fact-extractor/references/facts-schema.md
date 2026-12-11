# 코드 색인·사실 DB 스키마

모든 파일은 UTF-8 JSON Lines(한 줄에 객체 하나)이다. 경로는 소스 루트 기준 상대 경로, `/` 구분자.

## 1. files.jsonl

```json
{"path": "PWRadarCore/src/pwr_track.c", "lang": "c", "role": "src", "lines": 1099, "sha256": "…", "csci_hint": "PWRadarCore"}
```

## 2. symbols.jsonl

```json
{"id": "fn:pwr_tracker_update", "name": "pwr_tracker_update", "kind": "function",
 "path": "PWRadarCore/src/pwr_track.c", "line": 702, "end": 960,
 "signature": "void pwr_tracker_update(PWR_Engine* e)", "return": "void",
 "static": false, "exported": false, "scope": null, "decl": "PWRadarCore/src/pwr_core.h:510"}
{"id": "struct:PWR_Track", "name": "PWR_Track", "kind": "struct", "path": "PWRadarCore/include/pwradar/pwr_types.h", "line": 470, "end": 500}
{"id": "field:PWR_Track.pos_cov", "name": "pos_cov", "kind": "field", "parent": "PWR_Track", "type": "double[4]", "line": 478, "comment": "2x2 position covariance, row-major"}
{"id": "macro:PWR_MAX_TRACKS", "name": "PWR_MAX_TRACKS", "kind": "macro", "value": "128", "line": 40}
```

`kind`: `function | inline_function | macro_function | struct | union | field | enum | enumerator | typedef | macro | variable | class | method`.

## 3. calls.jsonl

```json
{"caller": "fn:pwr_tracker_update", "callee": "fn:pwr_kf_predict", "path": "PWRadarCore/src/pwr_track.c", "line": 731, "indirect": false, "heuristic": false}
```

## 4. facts.jsonl

```json
{"key": "cfg.default.prf_hz", "value": 3000, "unit": "Hz", "type": "number",
 "desc": "기본 PRF", "src": {"path": "PWRadarCore/src/pwr_config.c", "line": 45},
 "origin": "extract", "verified": true}
{"key": "limit.max_tracks", "value": 128, "unit": "개", "type": "number", "src": {"path": "…/pwr_types.h", "line": 40}, "origin": "extract", "verified": true}
{"key": "build.msvc.flags", "value": "/W4 /fp:precise", "type": "string", "src": {"path": "CMakeLists.txt", "line": 31}, "origin": "extract", "verified": true}
{"key": "doc_code_mismatch.quick_selftest_count", "value": {"doc": "four", "code": 5}, "type": "object",
 "src": {"path": "PWRadarCore/src/pwr_selftest.c", "line": 1805}, "doc_src": {"path": "PWRadarCore/include/pwradar/pwr_api.h", "line": 295}, "origin": "extract", "verified": true}
```

### 키 이름 규칙

`<영역>.<대상>.<속성>`, 소문자와 밑줄, 점 구분.

| 영역 | 예 |
|---|---|
| `cfg.default` | 설정 기본값 `cfg.default.carrier_hz` |
| `cfg.range` | 보정 범위 `cfg.range.pfa.min` |
| `limit` | 고정 한계 `limit.max_detections` |
| `abi` | `abi.version`, `abi.sizeof.PWR_Frame`(근거는 evidence) |
| `status` | 상태 코드 `status.PWR_ERR_NUMERIC.value` |
| `thread` | `thread.worker.name`, `thread.lock.proc_lock.users` |
| `build` | `build.cmake.min_version`, `build.c_standard` |
| `cli` | `cli.option.--selftest`, `cli.exit.7` |
| `ui` | `ui.window.width`, `ui.hotkey.space` |
| `doc` | 개발 문서 사실 `doc.readme.purpose` |
| `doc_code_mismatch` | 문서와 코드 불일치 |

### 필드 규칙

| 필드 | 필수 | 설명 |
|---|---|---|
| `key` | 예 | 유일 |
| `value` | 예 | 숫자는 숫자형으로. 원문 표기가 다르면 `raw`에 원문(예: `"2e-05"`) |
| `unit` | 숫자면 예 | SI 단위 표기(원고 표기와 같게) |
| `src` | 예 | 근거 위치 |
| `origin` | 예 | `extract`(규칙) \| `llm`(LLM 추출 후 검증) \| `doc` \| `human` |
| `verified` | 예 | `origin: llm`은 줄 검증 통과 시에만 true. false인 사실은 원고에 인용할 수 없다 |

## 5. evidence.jsonl (evidence-runner가 작성)

```json
{"key": "test.selftest.summary", "value": "21/21 PASS", "cmd": "PWRadarUI --selftest", "exit": 0,
 "log": "work/30_evidence/logs/selftest.txt", "log_lines": [3, 25], "duration_s": 45.3,
 "env": "env.host", "at": "2026-12-11T05:40:00"}
{"key": "abi.sizeof.PWR_Frame", "value": 568, "unit": "B", "cmd": "sizeof probe (MSVC x64)", "exit": 0, "log": "…"}
{"key": "env.host", "value": {"cpu": "…", "ram_gb": 15.7, "os": "…", "compiler": "MSVC 19.44"}}
```

## 6. suspected_defects.jsonl / confirmed_defects.yaml

```json
{"id": "SD-014", "path": "PWRadarCore/src/pwr_cfar.c", "lines": [255, 273], "symptom": "so_scratch가 할당 시 도플러 창 크기로 고정",
 "condition": "GO/SO CFAR 사용 중 도플러 가드·기준 셀 수 증가", "impact": "힙 범위 초과 기록", "status": "suspected", "found_by": "summary:pwr_cfar.c"}
```

```yaml
# 사람이 G2에서 확정
- id: KD-01
  from: SD-014
  csu: C41
  title: GO/SO-CFAR 작업영역 범위 초과 기록
  evidence: ["PWRadarCore/src/pwr_cfar.c#L255-L273", "PWRadarCore/src/pwr_engine.c#L1320-L1331"]
  document: true          # SDD에 알려진 제한사항으로 기재
  sections: ["4.1.4.1.1", "4.2.3.1.4"]
```
