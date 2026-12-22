# 로컬 LLM 운용 지침

하네스가 OpenAI 호환 로컬 서버(Ollama, vLLM, llama.cpp server, LM Studio 등)로 작성 단위를 호출할 때의 설정과 응답 처리 규칙이다. 프롬프트 틀은 `../prompts/`, 실수 목록은 `common-mistakes.md`.

## 1. 기본 방침

- 한 번의 호출은 작업 단위 하나(CSU 하나, 인터페이스 하나, 절 하나). 장 전체를 한 번에 쓰게 하지 않는다.
- 모델은 내용만 쓰고 구조는 파이프라인이 정한다(골격 채우기, `../prompts/README.md`).
- 모든 응답은 `sddcheck verify --unit`을 통과해야 저장된다. 모델의 자기 평가를 믿지 않는다.
- 도구 호출(tool calling)을 모델에 맡기지 않는다. 필요한 자료는 하네스가 모아 프롬프트에 넣는다.

## 2. 컨텍스트 예산

토큰 수는 모델 토크나이저에 따라 크게 다르다. 한국어는 같은 글자 수라도 모델마다 토큰 수가 2배 이상 차이 날 수 있으므로, 시작 전에 실제 원고 한 절(예: CSU 상세 설계 하나)을 그 모델 토크나이저로 세어 "글자당 토큰" 계수를 잡고 아래 예산을 조정한다.

| 모델 컨텍스트 | 시스템 | 입력 자료 | 퓨샷 | 골격+지시 | 출력 상한 | 함수 내역 분할 |
|---|---|---|---|---|---|---|
| 8k | `system.md`만 | 2.5k | 없음 | 1k | 2.5k | 호출당 2~3개 |
| 16k | `system.md` | 6k | 1개(짧은 것) | 1.5k | 4k | 호출당 4~6개 |
| 32k | `system.md` + AGENTS.md | 14k | 1개 | 2k | 6k | 호출당 8~10개 |
| 64k | 32k와 같음 | 30k | 1~2개 | 2k | 8k~16k | 호출당 15개 |
| 128k~256k | 64k와 같게 둔다 | 30k | 1~2개 | 2k | 16k | 호출당 15개 |

- 컨텍스트가 128k를 넘는 모델(예: Qwen3.8-Flash-Next, 262,144 토큰)도 **호출 하나는 64k로 묶는다.** 작성 단위 하나에 필요한 입력은 30k 안팎이고, 그보다 많이 넣으면 사실을 옮기는 정확도와 속도가 함께 떨어진다. 남는 창은 여러 단위를 동시에 보내는 데 쓴다(2.3절).
- 원고 전체(PWRadarSystem 예: 약 60만 자, 27만 토큰 안팎)와 소스 전체(약 100만 자)는 어떤 모델에도 한 번에 들어가지 않는다. 단위로 나누어 쓰는 골격 채우기 방식이 컨텍스트 크기와 관계없이 기본이다.

- 입력 자료가 예산을 넘으면 우선순위대로 자른다: 확정 결함 > 골격에 등장하는 함수의 본문 > 사실 > 근거 > 파일 요약 > 그 밖의 소스.
- 소스 발췌는 함수 단위로 자르고 줄 번호를 붙인다. 파일 통째로 넣지 않는다.
- 출력 상한을 넘을 것 같으면(주요 함수가 많은 CSU) 호출을 나눈다. 이어 쓰기("계속")를 시키지 않는다. 이어 쓴 원고는 표가 중간에서 끊기거나 제목이 중복된다.

### 2.1 서버 설정에서 확인할 것

| 서버 | 확인 사항 |
|---|---|
| 공통 | 응답의 `usage.prompt_tokens`가 보낸 프롬프트 길이와 맞는지 첫 호출에서 확인한다. 작으면 서버가 프롬프트 앞부분을 잘라 낸 것이다. |
| Ollama | 기본 컨텍스트(`num_ctx`)가 작게 잡혀 있어 긴 프롬프트의 앞부분이 조용히 잘린다. Modelfile의 `PARAMETER num_ctx` 또는 서버 설정으로 늘린다. 모델을 상주시키려면 `keep_alive`를 길게 둔다. |
| llama.cpp server | `-c`(컨텍스트)를 병렬 슬롯 수(`-np`)로 나눈 값이 슬롯 하나의 컨텍스트이다. 병렬 호출을 하려면 `-np`를 `writer.parallel`과 같게, `-c`를 `max_context_tokens × 슬롯 수`로 둔다. |
| vLLM | `--max-model-len`을 `max_context_tokens`와 같게(예: 65536), `--max-num-seqs`를 `writer.parallel` 이상으로 둔다. `--enable-prefix-caching`을 켜면 모든 단위가 같이 쓰는 시스템 프롬프트(AGENTS.md 포함)를 한 번만 계산한다. |
| SGLang | `--context-length`를 `max_context_tokens`와 같게 둔다. 접두어 캐시(RadixAttention)는 기본으로 켜져 있다. |
| Ollama(동시) | `OLLAMA_NUM_PARALLEL`을 `writer.parallel`과 같게 둔다. 슬롯마다 `num_ctx`만큼 메모리를 따로 잡으므로 GPU 메모리를 확인한다. |

### 2.2 sddrun에 반영하기

`sddrun`(= `sdd.cmd write`)은 위 표를 `project.yaml`의 값으로 적용한다.

| 표의 항목 | project.yaml | 비고 |
|---|---|---|
| 모델 컨텍스트 | `llm.max_context_tokens` | 서버의 컨텍스트 설정과 같게. 32k 이상이면 시스템 프롬프트에 AGENTS.md를 더한다 |
| 출력 상한 | `llm.max_output_tokens` | 입력 예산 = 컨텍스트 − 출력 상한 − 512 |
| 함수 내역 분할 | `writer.functions_per_call` | 출력이 잘리면(`finish_reason=length`) 줄인다 |
| 글자당 토큰 | `llm.hangul_per_token`(한글 음절당, 기본 1.2), `llm.chars_per_token`(그 밖, 기본 3.5) | `sdd.cmd ping`이 하네스 추정치와 서버 집계(`usage.prompt_tokens`)를 함께 보여 준다. 차이가 크면 고친다 |
| 동시 작성 | `writer.parallel`(기본 1), 명령행 `-Parallel N`, 환경변수 `SDD_PARALLEL` | 2.3절 |
| 서버별 추가 인자 | `llm.extra` | 요청 본문에 그대로 붙는다(`top_k`, `presence_penalty`, `chat_template_kwargs` 등) |

예산을 넘으면 퓨샷 → 주의 목록 → 근거 → 파일 요약 순으로 빼고, 남은 예산만큼 소스 발췌를 넣는다(잘랐으면 실행 화면에 "입력 일부 생략"이 나온다). 실제로 보낸 프롬프트는 `45_units/<단위>/attempt<N>.prompt.txt`에 남는다.

### 2.3 동시 작성(writer.parallel)

연속 배칭을 하는 서버(vLLM, SGLang, llama.cpp `-np`, Ollama `OLLAMA_NUM_PARALLEL`)는 요청 여러 개를 함께 처리해도 요청 하나의 속도가 크게 떨어지지 않는다. `writer.parallel: N`(또는 `.\sdd.cmd write -Parallel N`)이면 sddrun이 LLM 호출만 최대 N개 겹쳐 보낸다.

- 골격 만들기, 검증(`sddcheck verify --unit`), 원고 저장, issues.jsonl 기록은 한 번에 하나씩 한다. 결과 파일은 동시 수와 관계없이 순차 실행과 같다(같은 seed·같은 응답이면 바이트 단위로 같음).
- 실행 화면에는 단위 이름이 붙은 줄이 섞여 나온다. 끝에 "동시 작성 끝: N초"가 나온다.
- 값 고르기: 서버의 동시 처리 수(`--max-num-seqs`, `-np`, `OLLAMA_NUM_PARALLEL`) 이하. GPU 하나에 Ollama면 1~2, vLLM·SGLang이면 4~8에서 시작해 `finish_reason=length`나 시간 초과가 늘지 않는 선까지 올린다.
- 실측(가짜 서버, 응답 1.5초 지연, 17개 단위): 동시 1 → 81.5초, 동시 6 → 18.8초. 원고는 두 경우가 같았다.

시험용 endpoint: `mock`은 골격의 빈칸을 "추후결정"으로 채운 응답을, `mock-flaky`는 단위마다 첫 응답을 일부러 틀리게(사고 과정·잡담·코드 펜스·행 누락) 만든다. LLM 없이 하네스·검증·조립과 재작성 흐름을 확인할 때 쓴다(`sdd.cmd selftest`).

## 3. 디코딩 설정

| 항목 | 값 | 이유 |
|---|---|---|
| temperature | 첫 호출 0.2, 재작성 0.3 | 사실 문서는 낮게. 재작성에서 같은 실수를 되풀이하면 조금 올린다 |
| top_p | 0.9 | |
| 반복·존재 패널티 | 끄거나 1.05 이하 | 표는 `| ^^ |`, `<br>○`, `해당 없음`을 정상적으로 반복한다. 패널티가 크면 표 문법이 깨지고 항목을 빼먹는다 |
| seed | 고정 | 같은 입력에 같은 결과. 모델 비교·회귀 확인에 필요 |
| stop | `["@@END"]` | 멈춘 뒤 하네스가 `@@END`를 붙인다. 블록 뒤 잡담을 막는다 |
| max_tokens | 2절 표의 출력 상한 | |
| 사고(thinking) 모드 | 가능하면 끈다 | 사고 과정이 출력 예산을 먹는다. Qwen3 계열은 `llm.extra.chat_template_kwargs.enable_thinking: false`로 끈다. 끌 수 없으면 출력 상한을 사고 분량만큼 늘리고 4절 1단계로 지운다 |

JSON을 출력하는 단계(설계 분해 제안, 의미 검토 판정)는 서버의 구조화 출력 기능(JSON 스키마·문법 제약 디코딩)을 쓴다. 원고 마크업 출력에는 문법 제약을 걸지 않는다.

## 4. 응답 정리(파싱 전)

1. 사고 과정 제거: `<think>…</think>`(닫는 태그가 없으면 첫 제목 줄 앞까지)와 같은 형식의 블록을 지운다.
2. 앞뒤 잡담 제거: 첫 줄이 `${first_heading}`과 같아질 때까지 앞줄을 버린다. 찾지 못하면 형식 위반으로 재요청한다.
3. 응답 전체를 감싼 코드 펜스를 벗긴다(원고 안의 ```flow·``` 블록은 그대로).
4. 줄바꿈을 `\n`으로, 유니코드를 NFC로 정규화한다. 탭은 공백 4칸으로.
5. `@@END`가 없으면 잘린 응답이다. 단위를 나누어 다시 요청한다.
6. `@@ISSUES` 블록을 떼어 issues.jsonl에 저장한다.

그다음 골격 보존 검사 → `sddcheck verify --unit` 순서로 검사한다(`../SKILL.md` 6절). `sddrun`이 이 순서를 그대로 구현한다. 골격 보존 검사에서 공백만 다른 줄(표 칸 둘레 공백 등)은 오류로 보지 않고 골격의 글자로 되돌린다.

## 5. 재시도 정책

| 회차 | 하는 일 |
|---|---|
| 1 | `repair.md`로 오류(최대 10개)와 "바르게" 문장을 붙여 재요청 |
| 2 | 같은 검사 ID가 다시 나오면 그 검사에 맞는 퓨샷 예를 추가, temperature 0.3 |
| 3 | 단위를 더 작게 나누어(함수 내역 개수 줄이기) 처음부터 다시 요청. 더 큰 모델이 있으면 그 단위만 큰 모델로 보낸다 |
| 초과 | 마지막 원고 저장, 오류를 issues.jsonl에 기록, G3에서 사람이 처리 |

같은 오류가 여러 단위에서 반복되면 모델 문제가 아니라 골격·프롬프트 문제일 가능성이 크다. 그 검사 ID를 골격으로 막을 수 있는지 먼저 본다(예: 항목 누락 → 골격에 항목 칸을 넣는다).

## 6. 사실 정확도를 높이는 입력 형식

- 사실은 `키 = 값 단위 — 설명` 한 줄씩. 모델이 태그 키와 값을 그대로 옮기기 쉽다.
  `cfg.default.prf_hz = 3000 Hz — 기본 펄스 반복 주파수 (pwr_config.c:45)`
- 소스 발췌는 `  812| 코드` 형식으로 줄 번호를 붙이고, 발췌 머리에 파일 경로를 쓴다. 모델이 `{{S:경로#L812-L817}}` 태그를 정확히 단다.
- 입력에 없는 값은 "없음"이라고 명시한다. 빈 칸으로 두면 모델이 값을 지어낸다.
- 함수 목록·식별자처럼 틀리면 안 되는 값은 입력이 아니라 골격에 넣는다.

## 7. 모델 선정·비교 절차

이미 승인된 SDD가 있으면 그 원고와 design_map으로 정답 작업 폴더를 만들어 비교한다(PWRadarSystem SDD가 그 예다).

1. 평가 단위 6개를 고른다: CSU 상세 설계 2개(함수 5개 이하, 15개 이상), CSC 실행 개념 1개, 외부 인터페이스 1개, 내부 인터페이스 1개, 서술 절 1개.
2. 후보 모델마다 같은 입력·seed로 작성시키고 아래 지표를 기록한다.

| 지표 | 측정 |
|---|---|
| 1회 통과율 | 재작성 없이 `ok: true`인 단위 비율 |
| 단위당 오류 수 | 첫 응답의 error 수(검사 군별: FMT, STR, ID, CODE, FACT, STY) |
| 사실 불일치 | 첫 응답의 V-FACT-02 수(값을 틀리게 옮김) |
| 언어 이탈 | V-STY-09 수(한자·가나 혼입) |
| 통과까지 재시도 | 평균 재작성 횟수 |
| 사람 수정량 | 통과한 원고에서 사람이 고친 문장 수(정답 원고와 비교) |
| 속도 | 단위당 걸린 시간, 출력 토큰/초 |

3. 사실 불일치와 언어 이탈은 사람이 고치기 어려우므로 1회 통과율보다 무겁게 본다. 양자화 수준이 다른 같은 모델도 같은 표로 비교한다.

## 8. 모델별 권장 설정: Qwen3.8-Flash-Next

공개 모델 카드(https://huggingface.co/Qwen/Qwen3.8-Flash-Next)와 vLLM 레시피(https://recipes.vllm.ai/Qwen/Qwen3.8-Flash-Next) 기준. 전문가 혼합(MoE) 모델로 토큰당 활성 매개변수가 작아 빠르고, 기본 컨텍스트는 262,144 토큰이다.

| 항목 | 권장값 | 이유 |
|---|---|---|
| 호출당 컨텍스트 | `max_context_tokens: 65536` | 2절. 262k 창은 단위 하나에 다 쓰지 않고 동시 작성에 쓴다 |
| 출력 상한 | `max_output_tokens: 16384` | 함수 15개짜리 CSU 상세 설계도 잘리지 않는다 |
| 함수 내역 분할 | `functions_per_call: 15` | 64k 행 |
| 사고 모드 | 끔(`chat_template_kwargs.enable_thinking: false`) | 모델 기본값은 켜짐. 켜 두면 출력 예산 대부분을 사고 과정이 쓴다 |
| temperature | 0.2(재작성 0.3) | 모델 카드의 비사고 모드 권장값(0.7)은 일반 대화용이다. 사실 문서는 낮춘다 |
| top_p / top_k | 0.8 / 20 | 모델 카드 비사고 모드 권장값 |
| presence_penalty | 0 | 모델 카드 권장값(1.5)을 쓰면 표 문법(`^^`, `<br>○`, `해당 없음`) 반복이 깨진다(3절) |
| 동시 작성 | `parallel: 6`(서버 `--max-num-seqs 8`) | 2.3절. GPU 메모리에 맞춰 조정 |
| 긴 문맥 확장(YaRN) | 쓰지 않는다 | 262k로 충분하고, 정적 YaRN은 짧은 입력의 품질을 떨어뜨릴 수 있다 |

project.yaml:

```yaml
llm:
  endpoint: http://<서버>:8000/v1
  model: Qwen/Qwen3.8-Flash-Next          # 서버에 등록한 이름과 같게
  max_context_tokens: 65536
  max_output_tokens: 16384
  temperature: 0.2
  retry_temperature: 0.3
  top_p: 0.8
  seed: 42
  hangul_per_token: 1.2                    # sdd.cmd ping의 "토큰 추정 확인"을 보고 고친다
  extra:
    top_k: 20
    presence_penalty: 0
    chat_template_kwargs:
      enable_thinking: false
writer:
  functions_per_call: 15
  parallel: 6
```

vLLM 서버(뼈대. 텐서 병렬 수와 MTP 추측 디코딩 인자는 레시피 값을 그대로 쓴다):

```
vllm serve Qwen/Qwen3.8-Flash-Next --max-model-len 65536 --max-num-seqs 8 --enable-prefix-caching --reasoning-parser qwen3 --tensor-parallel-size <GPU 수>
```

- FP8 가중치만 약 173 GiB이다. GPU 메모리 합계가 가중치 + KV 캐시(동시 수 × 64k)보다 넉넉히 커야 한다.
- MTP(다중 토큰 예측) 추측 디코딩을 레시피대로 켜면(예측 토큰 3개) 같은 GPU에서 출력 속도가 오른다. 원고 내용은 바뀌지 않는다.
- 첫 실행 전 `.\sdd.cmd ping -Work <작업 폴더>`로 연결과 토큰 계수를 확인하고, 7절 평가 단위 6개로 1회 통과율을 본 뒤 전체를 돌린다.
- 확인됨: 위 `extra` 값은 요청 본문에 `"top_k":20`, `"presence_penalty":0`, `"chat_template_kwargs":{"enable_thinking":false}`로 그대로 실린다(가짜 서버로 요청 본문을 받아 확인).

## 9. 하지 말 것

- 모델에게 장 전체, 여러 CSU를 한 번에 맡기지 않는다.
- 검증 실패 원고를 사람 몰래 고쳐 통과시키지 않는다. 고친 것은 issues에 남긴다.
- 소스 코드·원고를 외부 API로 보내지 않는다. 서버는 내부망에서만 접근하게 둔다.
