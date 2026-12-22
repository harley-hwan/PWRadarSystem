# sddmcp 도구 명세

`bin/sddmcp.exe`(소스 `tools/sddmcp/`)가 제공하는 MCP 도구·자료·프롬프트의 명세다. 연결 방법은 [README.md](README.md).

## 1. 공통

- 구현: C# / .NET 9, 공식 MCP C# SDK 1.4.2(`ModelContextProtocol`, `.AspNetCore`). 2.x의 HTTP 패키지는 .NET 10 이상 전용이라 1.x 마지막 버전을 쓴다.
- 전송: stdio(기본), Streamable HTTP(`--http`, 경로 `/mcp`, 세션 없음). HTTP는 `127.0.0.1`에만 열리고, 다른 주소로 열려면 환경변수 `SDD_MCP_TOKEN`(16자 이상)이 있어야 한다. `/health`는 살아 있는지 확인용이다.
- 서버 인자: `--work <작업 폴더>`(필수), `--read-only`, `--max-chars <N>`(기본 12000), `--skills <폴더>`.
- 결과는 JSON이 아니라 **짧은 한국어 글**이다. 로컬 모델이 읽는 토큰을 줄이고, 다음에 부를 도구를 글 안에 적어 준다.
- 실패하면 `isError: true`와 까닭·고치는 방법을 돌려준다. 없는 이름에는 비슷한 이름을 제안한다.
- 긴 결과는 `--max-chars`에서 줄 단위로 자르고 이어 보는 방법(`offset` 또는 `start`)을 적는다.
- 오래 걸리는 도구(`write_start`, `verify_run`, `build`)는 배경에서 돌고 `wait_seconds`(최대 50초)까지만 기다린다. 넘으면 `job_status`로 확인한다. 배경 작업은 한 번에 하나다.
- 입력 파일(설계 지도, 색인, 소스, 프롬프트 틀)이 바뀌면 다음 호출 때 다시 읽는다. 서버를 다시 켤 필요가 없다.

## 2. 조회 도구 (읽기 전용)

| 도구 | 입력(기본값) | 돌려주는 것 |
|---|---|---|
| `sdd_status` | 없음 | 단위 진행, 마지막 검증 결과와 그 뒤 원고가 바뀌었는지, 결과 문서, **다음 할 일** |
| `unit_list` | `status`(all) = all·ok·failed·todo, `prefix`, `offset` | 작성 단위 번호·상태·종류·제목 |
| `unit_context` | `unit`, `what`(prompt) = prompt·skeleton·result, `offset` | 단위의 작성 규칙+근거+골격 / 골격만 / 마지막 결과와 오류 |
| `design_get` | `id`(빈 값), `offset` | 전체 구조, 또는 CSC·CSU·설계 식별자·인터페이스·요구사항·시험·함수 이름으로 찾은 항목 |
| `code_search` | `query`, `mode`(symbol) = symbol·text, `limit`(20) | 이름 검색(정의 위치·시그니처·호출 관계·소속 CSU) 또는 본문 검색 |
| `code_read` | `symbol` 또는 `path`+`start`(1)+`end`(0) | 줄 번호가 붙은 소스. 색인된 파일만 |
| `facts_query` | `query`, `limit`(40) | 사실·측정 근거와 원고에 붙일 태그, 확인된 결함 |
| `manuscript_read` | `section`, `offset` | 차례, 또는 절 번호·제목으로 찾은 절의 원고 |
| `verify_report` | `severity`(error) = error·warning·all·tbd·issue, `check`, `file`, `limit`(20) | 마지막 전체 검증의 항목 |

## 3. 실행 도구 (`--read-only`면 등록하지 않음)

| 도구 | 입력(기본값) | 쓰는 곳 | 동작 |
|---|---|---|---|
| `write_start` | `units` 또는 `all_pending`, `redo`(false), `wait_seconds`(20) | 45_units, 50_manuscript | 하네스로 작성(골격 → `project.yaml`의 LLM → 검증 → 재작성). 시작 전에 LLM 서버에 짧은 요청을 보내 확인하고, 실패하면 아무 단위도 바꾸지 않는다. 있던 원고는 백업 |
| `job_status` | `wait_seconds`(0) | 없음 | 배경 작업의 진행·남은 시간·결과 |
| `job_cancel` | 없음 | 없음 | 쓰는 중인 단위까지 마치고 멈춤 |
| `unit_submit` | `unit`, `text` | 45_units, 50_manuscript | 채팅 모델이 직접 쓴 단위를 하네스와 같은 기준(골격 보존 + 단위 검증)으로 검사하고 통과할 때만 저장 |
| `manuscript_edit` | `file`, `old_text`, `new_text` | 50_manuscript | `old_text`가 정확히 한 번 나올 때만 바꾼다. 고친 뒤의 전체 검증에 새 오류가 생기면 저장하지 않음. 실패로 남은 단위가 이 수정으로 통과하면 완료로 바꿈 |
| `verify_run` | `wait_seconds`(45) | 60_figures, 70_verify | 흐름도를 그리고 전체 검증 |
| `build` | `format`(all) = all·hwpx·docx·hwp, `wait_seconds`(45) | 80_output | 조립과 형식 검사. `hwp`는 한글이 설치된 PC에서만 |

`write_start`, `unit_submit`, `manuscript_edit`에는 MCP의 `destructiveHint`를 달았다. 클라이언트가 확인 창을 띄우는 기준으로 쓸 수 있다.

## 4. 자료와 프롬프트

지원하는 클라이언트에서만 보인다. 없어도 도구만으로 모든 일을 할 수 있다.

| 자료(resource) | 내용 |
|---|---|
| `sdd://template-spec`, `sdd://design-map`, `sdd://verify-report` | 템플릿 사양, 설계 지도, 검증 보고서 |
| `sdd://manuscript/{file}` | `order.txt`에 있는 원고 파일 |
| `sdd://rules/{name}` | 작성 규칙: `manuscript-format`, `writing-style-ko`, `chapter-guide-dapa-sdd`, `common-mistakes` |

프롬프트: `sdd_start`(상태 확인 후 진행), `sdd_write_unit(unit)`(단위 하나를 직접 쓰기), `sdd_fix_errors`(검증 오류 고치기). 읽기 전용에서는 등록하지 않는다.

## 5. 일부러 만들지 않은 것

| 기능 | 까닭 |
|---|---|
| 게이트(G1~G4) 승인, 경고 수용(`waivers.yaml`) | 사람의 판단이다. 모델이 스스로 승인하면 게이트의 뜻이 없다 |
| 설계 지도·사실 DB·근거 DB·`project.yaml` 수정 | 원고 검증의 기준이 되는 자료다. 모델이 기준을 고쳐 오류를 없앨 수 있게 된다 |
| 시험·빌드·셸 실행 | 임의 코드 실행 위험. 측정 근거는 사람이 정한 명령으로 모은다(evidence-runner) |
| 작업 폴더 바꾸기, 임의 경로 읽기·쓰기 | 소스와 다른 파일의 유출·변경을 막는다 |

## 6. 고칠 때

- 도구는 `tools/sddmcp/QueryTools.cs`(조회)와 `RunTools.cs`(실행)의 메서드 하나가 하나씩이다. 설명 문구도 거기 있다. 모델이 도구를 잘못 고르면 **설명 문구부터** 고친다.
- 도구를 늘리면 모든 대화의 컨텍스트를 그만큼 차지한다. 새로 만들기 전에 있는 도구의 인자로 되는지 본다.
- 고친 뒤 `sdd.cmd build-tools`, `sdd.cmd selftest`. MCP 부분만 보려면 시험용 작업 폴더에 `bin\sddmcp.exe check --work <폴더> --full`(원고를 쓰고 고치므로 실제 작업 폴더에는 쓰지 않는다).
