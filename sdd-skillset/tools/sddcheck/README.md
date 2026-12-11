# sddcheck — 원고 파서·검증기·간이 코드 색인기

SDD 원고 마크업(`skills/sdd-section-writer/references/manuscript-format.md`)을 파싱하고, `skills/sdd-verifier/references/check-catalog.md`의 결정적 검사(V-FMT, V-STR, V-ID, V-CODE, V-FACT, V-STY, V-FIG, V-ISS)를 수행하는 참조 구현이다. 의미 검토(V-SEM)는 LLM 몫이라 여기에 없다.

- C#, .NET 9(`sddcheck.csproj`의 `TargetFramework`를 설치된 SDK에 맞춰 `net8.0` 등으로 바꿀 수 있다).
- NuGet 패키지를 쓰지 않는다. 폐쇄망에서 `dotnet build`만으로 빌드된다.
- YAML은 이 파이프라인이 쓰는 부분집합(블록 사상·목록, 흐름 목록·사상, 따옴표 문자열, 블록 스칼라 `|`·`>`, 주석)만 읽는다. 앵커·별칭·태그, 여러 문서, 여러 줄 평문 스칼라는 위치와 함께 오류로 알린다.

## 빌드와 시험

```
dotnet build sdd-skillset/tools/sddcheck -c Release
dotnet sdd-skillset/tools/sddcheck/bin/Release/net9.0/sddcheck.dll test sdd-skillset/tools/sddcheck/tests
```

`test`는 `tests/cases/*`를 차례로 실행해 `PASS`/`FAIL`을 출력하고, 실패가 있으면 종료 코드 1을 낸다.

## 명령

| 명령 | 용도 | 입력 | 출력 |
|---|---|---|---|
| `parse <원고.md>` | 원고를 블록 목록 JSON으로 | 원고 파일 | 표준 출력(조립기·그림 생성기 입력) |
| `lint <원고.md\|폴더>...` | 작업 폴더 없이 형식·문체만 검사 | 원고 파일·폴더(폴더면 `order.txt` 순서) | 표준 출력 |
| `verify --work <work>` | 전체 검증(S9, G3) | 작업 폴더 | `work/70_verify/report.json`, `report.md` |
| `verify --work <work> --unit <응답.md> --scope <절 번호>` | 단위 검증(S7, LLM 응답 하나) | 응답 파일 | 표준 출력 JSON(`ok`, `findings`, `issues`, `tbd`) |
| `index --root <소스> --out <폴더>` | 간이 코드 색인 | 소스 루트(여러 개 가능) | `files.jsonl`, `symbols.jsonl`, `calls.jsonl` |
| `test <tests 폴더>` | 시험 사례 실행 | `tests/` | 표준 출력 |

`verify` 옵션:
- `--manuscript <폴더>`: 원고 폴더(기본 `work/50_manuscript`).
- `--source <루트>`: 소스 루트(기본 project.yaml `source_roots`). `{{S:}}` 줄 범위 확인과 소스 토큰 검색에 쓴다. 여러 번 줄 수 있다.
- `--out <폴더>`: 보고서 위치를 바꾼다. 단위 모드에서 주면 보고서 파일도 쓴다.
- `--waivers <파일>`: 수용 기록(기본 `work/70_verify/waivers.yaml`).
- `--quiet`: 전체 모드에서 오류 목록 출력을 생략하고 요약만.

`index` 옵션: `--exclude <glob>` 여러 번(`docs/**`, `third_party/**`). `.git`, `.vs`, `bin`, `obj`, `out`, `node_modules`, `build`로 시작하는 폴더, `cmake-build-*`는 기본으로 뺀다.

종료 코드: 0 오류 없음, 1 오류 있음(또는 시험 실패), 2 사용법·입력 오류.

## 작업 폴더에서 읽는 파일

| 파일 | 없으면 |
|---|---|
| `project.yaml` (`inputs.source_roots`, `verify.terms`, `verify.allow_identifiers`, `verify.placeholders`) | 기본값 |
| `10_template/template_spec.json` | 구조 검사(V-STR) 생략, V-INPUT 정보 |
| `20_code/files.jsonl`, `symbols.jsonl`, `calls.jsonl` | 코드 검사(V-CODE) 생략 |
| `25_facts/facts.jsonl`, `confirmed_defects.yaml` | 근거 키 확인이 오류로 나옴 |
| `30_evidence/evidence.jsonl` | 〃 |
| `40_design/design_map.yaml` | 식별자 검사(V-ID)·반복 절 생략 |
| `50_manuscript/order.txt`, `*.md`, `issues.jsonl` | 전체 모드는 `order.txt`가 있어야 한다(없으면 종료 코드 2). 단위 모드·`lint`는 필요 없음 |
| `60_figures/png/*.png`, `60_figures/src/*` | 그림 없음 오류(V-FIG-01) |
| `70_verify/waivers.yaml` | 수용 없음 |

`project.yaml`의 `verify:` 예:

```yaml
verify:
  terms: {레이더: 레이다, 쓰레드: 스레드}        # 틀린 표기: 바른 표기 (V-STY-07)
  allow_identifiers: [CreateThread, XInitThreads] # 소스에 없지만 인용해도 되는 외부 API (V-CODE-01/07)
  placeholders: [OOO 체계]                        # 추가 템플릿 예시 문자열 (V-STY-03)
```

## 시험 사례 형식

`tests/cases/<이름>/`:
- `args.txt`: 한 줄에 인자 하나. `#` 주석. `{case}`는 사례 폴더, `{tests}`는 `tests/` 폴더로 바뀐다.
- `expect.txt`: `검사ID 건수` 줄. `exit N`은 종료 코드, `waived N`은 수용된 건수, `only`는 목록에 없는 검사(정보 제외)가 나오면 실패. `V-FACT-*`처럼 접두 일치 가능.

`tests/mini-src`는 작은 C·Python 소스, `tests/mini-work`는 그 소스에 맞춘 작업 폴더(`20_code`는 `sddcheck index`로 만든 것)다. 소스를 고치면 색인을 다시 만든다.

```
dotnet …/sddcheck.dll index --root sdd-skillset/tools/sddcheck/tests/mini-src --out sdd-skillset/tools/sddcheck/tests/mini-work/20_code
```

검사 규칙을 바꿀 때는 오탐을 재현하는 원고 조각을 `09-regress`처럼 사례로 남긴다.

## 간이 색인기의 한계

- 정규식 기반이다. 주석·문자열을 가린 뒤 함수 정의(`반환형 이름(인자) {`), `PWR_EXPORT(T) 이름(` 같은 반환형 감싸기 매크로, 구조체·공용체·열거형과 그 필드, typedef, 매크로, Python `def`를 찾는다.
- C++ 클래스 멤버 함수, 템플릿, 람다는 다루지 않는다. `#if`의 양쪽 정의는 둘 다 잡힌다(플랫폼별 구현).
- 호출 관계는 함수 본문 안의 `이름(` 패턴이다(`heuristic: true`). 함수형 매크로 안의 호출은 한 단계 펼쳐 `via`에 매크로 이름을 남긴다. 함수 포인터·콜백·스레드 시작 함수는 잡지 못한다.
- 정확도가 필요하면 libclang·ctags 결과를 같은 jsonl 스키마(`skills/code-fact-extractor/references/facts-schema.md`)로 넣는다. 검증기는 색인을 누가 만들었는지 가리지 않는다.

## 검증기의 오탐 방지 규칙(요약)

실제 원고로 돌려 보며 넣은 규칙이다. 상세는 check-catalog.md.

- 식별자 경계는 ASCII 기준(`.NET`의 `\w`가 한글을 포함해 `II-0002로`를 놓치던 문제).
- 일련번호가 0인 식별자(`IE-0000`)는 형식 예시로 본다.
- `ui_`처럼 `_`로 끝나는 표기는 접두어, `ui_ppi.c/.h`는 파일 쌍, `_stop()`은 앞 함수 이름으로 푼 약칭(경고).
- 표 머리행·항목 칸은 띄어쓰기 무시. 제목의 띄어쓰기 차이는 경고.
- `T** p`의 `**`는 굵게가 아님. `[x y](ENU)`는 링크가 아님.
- `"추후결정"`, `"알려진 제한사항"`처럼 따옴표로 인용한 표기 설명, 다른 절의 제한사항을 가리키는 상호 참조는 해당 검사에서 제외.
- "형식(반환 값)" 칸의 호출 규약·내보내기 매크로 무시, 여러 형식 중 하나만 맞아도 통과.
- 변수·함수 목록의 한 칸에 여러 함수를 묶어 쓴 행(`ui_panel(), ui_group(), ui_label()`)은 이름을 모두 읽는다. 묶은 행의 static 검사는 그 함수의 반환형과 맞는 형식이 모두 static일 때만 한다.
