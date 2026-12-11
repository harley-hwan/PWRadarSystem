---
name: code-fact-extractor
description: SDD 작성 근거가 되는 소스 코드 색인(파일·심볼·호출 관계)과 사실 DB(상수, 기본값, 한계값, 구조체, 스레드·잠금, 빌드 설정)와 파일 요약을 만들 때 사용한다. 원고의 수치·식별자 검증도 이 DB를 기준으로 한다.
---

# 코드 사실 추출

## 1. 목표

원고가 인용할 수 있는 모든 사실을 **소스 위치와 함께** 모은다. 스키마는 `references/facts-schema.md`.

| 산출물 | 내용 | 만드는 방법 |
|---|---|---|
| `20_code/files.jsonl` | 파일 목록(언어, 줄 수, 해시, 역할) | 스크립트 |
| `20_code/symbols.jsonl` | 함수·구조체·필드·열거형·매크로·전역변수(이름, 종류, 위치, 시그니처, 범위) | ctags/clang |
| `20_code/calls.jsonl` | 호출 관계(호출자 → 피호출자, 위치) | clang 또는 휴리스틱 |
| `25_facts/facts.jsonl` | 인용 가능한 값(기본값, 상수, 한계, 크기, 빌드 플래그 …) | 스크립트 + LLM 보조(검증 필수) |
| `20_code/summaries/<경로>.md` | 파일별 설계 요약(목적, 자료구조, 알고리즘, 오류 처리, 스레드 문맥) | LLM |
| `25_facts/suspected_defects.jsonl` | 요약 중 발견한 의심 결함 | LLM → 사람 확인 |

## 2. 절차

### 2.1 파일 목록(스크립트)

`source_roots`를 걷고 `exclude`를 뺀다. 확장자로 언어를 정하고 역할을 붙인다: `src`, `header`, `test`, `build`(CMakeLists.txt, *.cmake, Makefile, *.csproj, pyproject.toml …), `doc`(README, docs/), `tool`(스크립트), `generated`(첫 줄에 GENERATED 등).

### 2.2 심볼(스크립트)

- 범용: universal-ctags JSON 출력
  ```
  ctags -R --output-format=json --fields=+neKSt --extras=+q -f work/20_code/ctags.json <소스루트>
  ```
  사용 가능한 필드 문자는 `ctags --list-fields`로 확인한다. `n` 시작 줄, `e` 끝 줄, `K` 종류, `S` 시그니처, `t` 타입.
- C/C++: 가능하면 `compile_commands.json`(CMake `-DCMAKE_EXPORT_COMPILE_COMMANDS=ON`)으로 libclang 분석을 해 정적(static) 여부, 정확한 시그니처, 구조체 필드 순서, 매크로 값을 얻는다.
- 헤더 인라인 함수, 매크로 함수도 심볼로 넣는다(CSU 귀속 대상).
- 공개 API 표시: 내보내기 매크로(예: `PWR_EXPORT`, `__declspec(dllexport)`, `visibility("default")`)가 붙은 함수에 `exported: true`.
- ctags·libclang이 없는 폐쇄망에서는 참조 구현 `tools/sddcheck`의 간이 색인기를 쓴다. files·symbols·calls.jsonl을 이 스키마로 바로 만든다.
  ```
  sddcheck index --root <소스루트> --out work/20_code --exclude "docs/**" --exclude "third_party/**"
  ```
  C/C++(함수, `PWR_EXPORT(T) f()` 같은 반환형 감싸기 매크로, static·inline, 구조체·공용체·열거형·필드·typedef·매크로)와 Python(`def`)을 읽는다. 정규식 기반이므로 조건부 컴파일의 양쪽 정의는 둘 다 잡히고, C++ 클래스 멤버 함수는 다루지 않는다.

### 2.3 호출 관계(스크립트)

- 우선: clang AST의 호출식. 함수 포인터·콜백은 `indirect: true`로.
- 대안 휴리스틱: 함수 본문 범위 안에서 다른 함수명 + `(` 패턴. 결과에 `heuristic: true`를 붙이고, 함수 내역의 "모함수명"에 쓰기 전 해당 줄을 확인한다. 함수형 매크로 안의 호출(`PWR_ALLOC_ARRAY` → `pwr_aligned_calloc`)은 한 단계 펼쳐 `via: 매크로이름`으로 넣는다(`sddcheck index`가 이렇게 한다).

### 2.4 사실 추출(스크립트 우선)

다음은 규칙으로 뽑는다. 각 사실에 `src.path`, `src.line`을 붙인다.

| 종류 | 패턴 예 |
|---|---|
| 상수·한계 | `#define NAME value`, `enum { NAME = value }`, `static const T NAME = value;`, `constexpr` |
| 기본값 | 설정 기본값 함수(예: `*_default()`, `*_init_defaults()`) 안의 `cfg->field = value;` |
| 범위 보정 | `clamp(x, lo, hi)` 류 호출의 lo/hi(필드별) |
| 구조체 | 필드 이름·타입·배열 크기·주석(단위) |
| 상태 코드 | 오류 코드 열거형과 설명 문자열 대응 |
| 스레드·동기화 | 스레드 생성(`pthread_create`, `CreateThread`, `_beginthreadex`, `std::thread`), 뮤텍스·조건변수·원자 변수의 이름과 사용 함수 |
| 메모리 | `malloc/calloc/realloc/free/new/delete`가 나오는 함수 목록(“처리 경로에서 할당 없음” 같은 주장을 검증하는 데 쓴다) |
| 빌드 | CMake 대상·옵션·컴파일 플래그·표준 버전·테스트 등록 |
| 버전 | 버전 문자열, ABI 번호 |
| 명령행 | 옵션 문자열, 종료 코드 |

규칙으로 못 뽑는 값(복잡한 초기화, 계산식 기본값)은 LLM에 해당 코드 구간만 주고 JSON으로 받는다. 받은 값은 **해당 구간에 그 문자열(또는 계산 근거)이 실제로 있는지** 스크립트로 확인한 뒤에만 저장한다. 확인 못 한 값은 버린다.

### 2.5 파일 요약(LLM)

파일 하나(길면 400줄 단위 구간)씩 요약한다. 입력: 파일 경로, 해당 구간 코드(줄 번호 포함), 그 파일의 심볼 목록, 관련 사실 키 목록.

프롬프트 틀:
```
아래는 {path}의 {start}~{end}행이다. 줄 번호가 붙어 있다.
<code>
{numbered_code}
</code>
이 파일의 심볼: {symbol_list}
다음 항목을 한국어로 요약하라. 각 문장 끝에 근거 {{S:{path}#L시작-L끝}} 태그를 붙여라.
코드에 없는 의도·성능·요구사항을 추측하지 마라.
1 목적과 책임 2 주요 자료구조 3 주요 함수와 처리 순서 4 오류·예외 처리
5 스레드 문맥과 동기화 6 메모리 할당 7 설계상 제약·가정(주석에 근거가 있으면 인용 표시)
마지막에 @@DEFECTS 블록에 의심되는 결함을 "줄범위 | 현상 | 조건 | 영향" 형식으로 적어라. 확실하지 않으면 적지 마라.
```

- 요약의 S 태그 범위가 실제 파일 줄 수 안에 있는지 스크립트로 확인한다.
- `@@DEFECTS` 항목은 `suspected_defects.jsonl`로 옮긴다(`status: "suspected"`). G2에서 사람이 확인하여 `confirmed_defects.yaml`로 확정한 것만 원고에 "알려진 제한사항"으로 쓴다.

### 2.6 개발 문서

README·설계 노트에서 설계 의도, 운용 개념, 사용법, 화면 설명을 절 단위로 잘라 `docs` 종류 사실로 넣는다(`src.path`는 문서 경로·줄). 문서와 코드가 다르면 코드가 우선이며 차이를 `doc_code_mismatch` 사실로 기록한다(예: 문서의 "네 개" vs 코드의 다섯 개). 이런 불일치는 SDD에 정정 대상으로 기록할 가치가 있다.

## 3. 품질 검사

- 모든 함수 심볼에 시작·끝 줄이 있음
- 모든 사실에 소스 위치가 있고, 그 줄에 값 문자열이 존재(LLM 추출 사실)
- 같은 키에 값이 둘 이상이면 오류(조건부 기본값은 키를 나눈다: `cfg.default.mti.mode` vs `scenario.3.mti.mode`)
- 요약 파일이 모든 `src` 파일에 존재

## 4. 하지 말 것

- 주석만 보고 동작을 단정하지 않는다. 주석과 코드가 다르면 코드가 기준이고, 불일치를 사실로 기록한다.
- 코드를 실행하지 않는다(실행은 evidence-runner).
- 사실 키를 원고 작성 중에 새로 만들지 않는다. 필요한 사실이 없으면 이 단계로 돌아와 추가한다.
