---
name: evidence-runner
description: SDD에 쓸 실측 근거(빌드 경고 수, 시험 결과, 산출물 크기, 구조체 크기, 실행 성능·메모리, 화면 캡처, 개발 환경 사양)를 격리 환경에서 빌드·실행하여 수집할 때 사용한다. 측정할 수 없으면 값을 지어내지 않고 미측정으로 기록한다.
---

# 실측 근거 수집

## 1. 왜 필요한가

SDD의 개발·운용 환경 표, 산출물 크기, 처리 성능, 시험 결과, 인터페이스 데이터 길이는 코드만 읽어서는 정확히 쓸 수 없다. 이 단계는 그 값을 실제로 측정해 `evidence.jsonl`에 넣는다. 원고는 `{{E:키}}` 태그로 인용한다.

## 2. 안전 규칙

- 격리 환경(가상머신, 컨테이너, 전용 빌드 PC)에서만 실행한다. 네트워크를 끊거나 막는다.
- 소스 저장소를 수정하지 않는다. 빌드는 저장소 밖 `evidence.build_dir`에서 한다(CMake out-of-tree 등).
- 명령은 project.yaml에 사람이 적은 것만 실행한다. LLM이 명령을 만들어 실행하지 않는다.
- 명령마다 제한 시간을 둔다. 초과 시 프로세스를 종료하고 `timeout`으로 기록한다.
- 실패도 근거다. 종료 코드와 로그를 그대로 기록한다.

## 3. project.yaml의 evidence 절

```yaml
evidence:
  enabled: true
  build_dir: ../_build_sdd
  commands:
    - key: build.configure
      run: cmake -S ../PWRadarSystem -B ../_build_sdd -DCMAKE_BUILD_TYPE=Release -DCMAKE_EXPORT_COMPILE_COMMANDS=ON
      timeout_s: 300
    - key: build.release
      run: cmake --build ../_build_sdd --config Release
      timeout_s: 900
      parse: {warnings: "warning [A-Z]+\\d+|warning:", errors: "error [A-Z]+\\d+|error:"}
    - key: test.selftest
      run: ../_build_sdd/bin/Release/PWRadarUI --selftest
      timeout_s: 300
      parse: {summary: "result: (PASS|FAIL)", cases: "^\\s*\\[(PASS|FAIL)\\]\\s+(T\\d+)"}
    - key: test.score
      run: ../_build_sdd/bin/Release/PWRadarUI --score 30
      timeout_s: 900
    - key: ui.capture
      run: ../_build_sdd/bin/Release/PWRadarUI --scenario 3 --capture 600 work/30_evidence/screen.ppm
      timeout_s: 120
  probes:
    sizeof: {headers: ["PWRadarCore/include/pwradar/pwr_types.h"], types: ["PWR_Frame", "PWR_Track", "PWR_Detection"]}
    artifacts: ["../_build_sdd/bin/Release/*.dll", "../_build_sdd/bin/Release/*.exe"]
    runtime: {cmd_key: ui.capture, sample: [peak_working_set, private_bytes]}
```

`parse`의 정규식은 사람이 적는다. 대상 프로젝트의 출력 형식에 맞춰야 한다.

## 4. 수집 항목

| 항목 | 방법 | 원고에서 쓰는 곳(SDD 기준) |
|---|---|---|
| 개발 환경 | CPU·RAM·OS·컴파일러·빌드 도구 버전 조회 | 2.10 개발 및 운용환경 |
| 빌드 결과 | 경고·오류 수, 소요 시간 | 2.1 자동화 도구, 5장 시험 |
| 산출물 | 파일 크기, 내보낸 심볼 수 | 1.1, 3.1, 4.2 |
| 시험 | 사례별 통과·실패와 수치 | 5장 추적표·시험 결과 |
| 구조체 크기 | 공개 헤더를 포함하는 작은 프로그램을 같은 컴파일러로 빌드해 `sizeof`·`offsetof` 출력 | 4.2 데이터요소의 크기 |
| 실행 성능 | 처리율, 부하율, 화면 갱신률(프로그램이 출력하는 값 또는 OS 계측) | 2.7 실시간 성능, 4.1 응답시간 |
| 메모리 | 최대 작업 집합, 전용 바이트 | 2.10, 4.1 메모리 사용 |
| 화면 | 프로그램의 캡처 기능 또는 OS 캡처 | 4.2.3 사용자 인터페이스 그림 |

### 구조체 크기 탐침 예(C)

```c
#include <stdio.h>
#include <stddef.h>
#include "pwr_types.h"
#define P(T) printf("%s %zu\n", #T, sizeof(T))
int main(void) { P(PWR_Frame); P(PWR_Track); P(PWR_Detection); return 0; }
```

대상 컴파일러·플랫폼(예: MSVC x64)을 근거 `env`에 함께 적는다. 플랫폼이 둘 이상이면 각각 측정한다.

## 5. 기록 형식

`code-fact-extractor/references/facts-schema.md` 5절의 evidence 형식을 따른다. 명령은 셸 연결 연산자(`&&` 등) 없이 하나씩 적는다(셸마다 문법이 달라서). 로그는 `work/30_evidence/logs/<key>.txt`에 원문 그대로 저장하고, 값이 나온 줄 번호를 `log_lines`에 적는다.

## 6. 측정할 수 없을 때

- 하드웨어·라이선스·플랫폼이 없어 실행할 수 없으면 `{"key": "...", "value": null, "status": "not_measured", "reason": "Linux 환경 없음"}`으로 기록한다.
- 원고는 이 값을 인용하지 못하고 해당 칸에 `추후결정` 또는 "미측정(사유)"을 쓴다.
