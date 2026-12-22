# 처음 쓰는 사람을 위한 사용 설명서

이 문서만 따라 하면 설치 확인부터 SDD 한글 문서 초안까지 만들 수 있다. 명령은 모두 복사해서 붙여 넣으면 된다.

- 설치 확인: 15분
- LLM 서버 준비: 반나절(서버가 이미 있으면 10분)
- 문서 한 벌 작성: 설계 지도 다듬기 반나절~하루 + 자동 작성 수 시간(모델 속도에 따라) + 검토

---

## 1. 이 도구가 하는 일

SDD(소프트웨어설계기술서)는 장·절 구조와 표 형식이 엄격하고, 함수·식별자·수치를 정확히 적어야 하는 문서다. 이 도구는 그 일을 이렇게 나눈다.

| 누가 | 하는 일 |
|---|---|
| 프로그램 | 템플릿의 장·절 제목, 표 모양, 식별자 목록, 함수 목록, 반환형, 소스 파일, 호출 관계를 코드에서 뽑아 **골격**을 만든다. 결과를 검사하고, 틀리면 다시 쓰게 하고, 문서로 조립한다 |
| 로컬 LLM | 골격의 빈칸(`{{LLM}}`)에 설명을 쓴다. 소스 발췌와 사실 목록을 근거로 받는다 |
| 사람 | 소프트웨어를 어떤 단위로 나눌지(설계 지도) 정하고, 결과를 읽고 고치고 승인한다 |

알아 둘 용어:

| 용어 | 뜻 |
|---|---|
| CSCI / CSC / CSU | 소프트웨어 구성 단위. CSCI(실행 파일·라이브러리 하나) ⊃ CSC(기능 묶음) ⊃ CSU(가장 작은 설계 단위, 함수 몇 개~수십 개) |
| 설계 지도 | `40_design\design_map.yaml`. CSCI/CSC/CSU 나누기, 각 CSU의 함수 목록, 설계 식별자(D-…), 인터페이스 식별자(IE-…, II-…, U-…)를 적은 파일. **문서 품질을 가장 크게 좌우한다** |
| 작성 단위 | LLM에 한 번 보내는 일감. 절 하나, CSU 하나(함수가 많으면 여러 번), 인터페이스 하나 |
| 골격 | 작성 단위마다 프로그램이 미리 써 둔 원고 뼈대. LLM은 `{{LLM}}` 자리만 채운다 |
| 하네스 | LLM을 감싸서 입력을 만들어 주고, 출력을 검사하고, 다시 시키는 프로그램. 여기서는 `sddrun` |
| 원고 | `50_manuscript\*.md`. 표·글머리를 간단한 기호로 적은 텍스트 파일. 사람이 메모장으로 고칠 수 있다 |
| 작업 폴더 | 문서 한 벌에 필요한 모든 파일이 모이는 폴더(아래 `D:\sdd-work\radar` 같은 곳) |

---

## 2. 준비물

| 항목 | 필요 사항 | 비고 |
|---|---|---|
| 작업 PC | Windows 10/11 64비트, 디스크 여유 2 GB | .NET 설치 필요 없음(실행 파일에 포함) |
| LLM 서버 | OpenAI 호환 API를 내는 로컬 서버: Ollama, vLLM, llama.cpp server, LM Studio 중 하나 | 작업 PC와 같은 PC여도 되고, 내부망의 GPU 서버여도 된다 |
| 모델 | 한국어 기술 문서를 잘 쓰는 지시(instruct) 모델, 컨텍스트 32k 토큰 이상 | 4.1절 참고. 사용 전에 라이선스를 확인한다 |
| 한글(한컴오피스) | SDD.hwpx를 열어 SDD.hwp로 저장(`sdd.cmd hwp`가 자동으로 함) | 없으면 다른 PC에서 해도 된다. HWPX 조립 자체에는 필요 없다 |
| 입력 | 소스 코드 폴더, (있으면) README 등 개발 문서 | 소스 폴더는 읽기만 하고 아무것도 쓰지 않는다 |

---

## 3. 설치와 확인 (15분)

### 3.1 압축 풀기

1. 받은 `sdd-skillset-*.zip` 파일을 오른쪽 클릭 → **속성** → 아래쪽에 **차단 해제** 칸이 있으면 체크 → 확인. (인터넷·메일로 받은 파일은 Windows가 실행을 막을 수 있다.)
2. 원하는 곳에 압축을 푼다. 예: `D:\tools\sdd-skillset`

### 3.2 명령 창 열기

탐색기에서 `D:\tools\sdd-skillset` 폴더를 열고, 위쪽 주소창을 클릭해 `cmd`를 입력하고 Enter. 그 폴더에서 명령 프롬프트가 열린다. (PowerShell 창이면 명령 앞에 `.\`를 붙인다: `.\sdd.cmd doctor`)

### 3.3 설치 점검

```
sdd.cmd doctor
```

`[OK]`가 실행 파일 4개와 스킬 문서에 나오면 된다. 한글은 "확인 필요"여도 괜찮다.

### 3.4 자체 시험

```
sdd.cmd selftest
```

LLM 없이 "모의 LLM"으로 작은 예제 문서를 처음부터 끝까지 만든다(1분 이내). 마지막 줄에 **자체 시험 통과**가 나오면 설치가 끝난 것이다. 중간에 "1회차 … 오류 1 → 2회차 … 통과"가 보이는데, 일부러 틀린 응답을 넣어 재작성 기능을 시험한 것이니 정상이다.

> Windows가 "PC 보호" 창을 띄우면 3.1의 차단 해제를 하지 않은 것이다. 압축을 다시 풀거나, 창의 "추가 정보 → 실행"을 누른다(회사 보안 정책이 허용하는 경우).

> **git으로 받았다면** `bin\*.exe`가 없어 `doctor`가 "[없음]"을 보인다. 실행 파일은 크기 때문에 저장소에 넣지 않았다. 전달용 zip을 받아 쓰거나, .NET 9 SDK가 있는 PC에서 `sdd.cmd build-tools`를 한 번 실행한다(몇 분 걸림).

### 3.5 완성 예제 보기

`examples\pwradar-sdd\80_output\PWRadarSystem_SDD.docx`가 이 도구가 목표로 하는 완성 문서다(PWRadarSystem의 SDD). 같은 폴더의 `40_design\design_map.yaml`과 `50_manuscript\*.md`를 보면 5장에서 무엇을 만들게 되는지 미리 감이 온다. 검증기를 직접 돌려 볼 수도 있다: `sdd.cmd verify -Work examples\pwradar-sdd` (오류 0이 나와야 한다). 단, 이 폴더에서 `write`·`all`은 실행하지 않는다(예제 README 참고).

---

## 4. LLM 서버 준비

이미 내부망에 LLM 서버가 있으면 주소(예: `http://10.0.0.5:8000/v1`)와 모델 이름만 받아서 4.3으로 간다.

### 4.1 모델 고르기

- 한국어 기술 문서와 코드 이해가 되는 **지시(instruct) 모델**. 대략 14B 이상, 가능하면 30B급 이상을 권한다. 작을수록 재작성이 늘고 문장이 어색해진다.
- **컨텍스트 32k 토큰 이상.** 작성 단위 하나에 소스 발췌·사실·예시가 함께 들어가서 8k 정도로는 모자란다.
- 양자화(4비트 등)를 강하게 할수록 수치·식별자 오기가 늘어난다.
- 후보가 여럿이면 `skills\sdd-section-writer\references\local-llm-operation.md` 7절처럼 같은 단위 몇 개를 각 모델로 써 보고 비교한다.
- 컨텍스트가 아주 큰 모델(128k~262k)도 호출 하나는 64k로 묶고, 남는 여유는 동시 작성(`writer.parallel`)에 쓴다. Qwen3.8-Flash-Next 권장 설정은 `local-llm-operation.md` 8절에 그대로 옮겨 쓸 수 있게 적혀 있다.

### 4.2 서버 켜기 (예: Ollama)

1. Ollama를 설치하고 모델을 받는다(폐쇄망이면 인터넷 PC에서 받은 모델 파일을 옮긴다).
2. **컨텍스트를 늘린다.** Ollama는 기본 컨텍스트가 작아서 그대로 쓰면 긴 프롬프트의 앞부분이 조용히 잘린다. `Modelfile`이라는 텍스트 파일을 만들어

   ```
   FROM <받은 모델 이름>
   PARAMETER num_ctx 32768
   ```

   `ollama create sdd-model -f Modelfile` 로 새 이름(`sdd-model`)을 만든다.
3. 다른 PC에서 접속하려면 서버 쪽 환경변수 `OLLAMA_HOST=0.0.0.0`을 설정하고 Ollama를 다시 시작한다. **내부망에서만** 열어 둔다.

vLLM이면 `vllm serve <모델> --max-model-len 32768` 처럼 띄우고 주소는 `http://<서버>:8000/v1`이다. llama.cpp server는 `-c 32768`, LM Studio는 설정 화면에서 컨텍스트 길이를 올린다.

### 4.3 연결 정보 적기

작업 폴더를 만든 뒤(5장 1단계) `project.yaml`의 `llm:` 부분을 고친다.

```yaml
llm:
  endpoint: http://localhost:11434/v1     # Ollama(같은 PC). 다른 서버면 http://서버주소:포트/v1
  model: "sdd-model"                       # 서버의 모델 이름
  max_context_tokens: 32768                # 서버 컨텍스트와 같게
  max_output_tokens: 6144
```

API 키가 필요한 서버면 파일에 적지 말고 명령 창에서 `set SDD_LLM_API_KEY=키값` 을 먼저 실행한다.

확인:

```
sdd.cmd ping -Work D:\sdd-work\radar
```

"연결 확인 완료"와 비슷한 응답이 나오면 된다. "토큰 추정 확인" 줄의 두 숫자가 크게 다르면(2배 이상) `local-llm-operation.md` 2.2절대로 계수를 고친다.

---

## 5. 문서 한 벌 만들기

아래 예에서 소스는 `D:\src\radar`, 작업 폴더는 `D:\sdd-work\radar`이다. 자기 경로로 바꾼다. 경로에 공백이 있으면 `"D:\내 문서\radar"`처럼 따옴표로 감싼다.

### 1단계. 작업 폴더 만들기

```
sdd.cmd new -Work D:\sdd-work\radar -Source D:\src\radar -Name 레이다체계 -Abbr RDR
```

- `-Name`: 장비·시스템 이름(표지, 머리말에 들어감)
- `-Abbr`: 설계 식별자 약어. `D-RDR-SFR-001`처럼 쓰인다
- 소스 폴더가 여러 개면 `-Source D:\src\core,D:\src\ui`

이 명령은 작업 폴더를 만들고, 코드를 색인하고(함수·구조체·호출 관계), 숫자 매크로를 사실 목록에 옮기고, 설계 지도 초안을 만든다.

### 2단계. project.yaml 채우기

`D:\sdd-work\radar\project.yaml`을 메모장으로 연다. 각 줄 뒤에 설명이 있다. 꼭 볼 것:

| 위치 | 할 일 |
|---|---|
| `project: baseline` | 문서가 근거로 삼는 소스 버전(태그·커밋) |
| `inputs: docs` | 개발 문서가 있으면 적는다. 예: `["README.md", "docs/*.md"]` (소스 폴더 기준). 개요·운용 개념 절의 근거가 된다 |
| `inputs: exclude` | 문서에 넣지 않을 코드. 예: `["third_party/**", "test/**"]`. 바꿨으면 `sdd.cmd index -Work …`를 다시 실행 |
| `llm:` | 4.3절 |
| `document:` | 문서번호, 발행 조직(`org`). 발주기관 이름을 발행 주체로 쓰지 않는다 |

### 3단계. 설계 지도 다듬기 (가장 중요, 사람이 한다)

`D:\sdd-work\radar\40_design\design_map.yaml`을 연다. 초안은 **소스 파일 하나를 CSC 하나, CSU 하나**로 만들어 두었다. 이대로 쓰면 문서 구조가 파일 목록과 같아진다. 다음을 고친다.

1. **CSC·CSU 이름을 기능 이름으로.** `name: "radar 기능"` → `name: "펄스 압축"`
2. **큰 파일은 CSU를 나눈다.** 한 CSU에 함수가 수십 개면, 기능별로 `functions` 목록을 나눠 CSU를 더 만든다. 모든 함수는 정확히 한 CSU에만 있어야 한다.

   ```yaml
   csu:
     - id: C11
       name: 펄스 압축
       kind: SFR
       design_id: D-RDR-SFR-001
       files: ["src/radar.c"]
       functions: [mr_window_fill, mr_compress]
     - id: C12
       name: 표적 검출
       kind: SFR
       design_id: D-RDR-SFR-002
       files: ["src/radar.c"]
       functions: [mr_cfar_alpha, mr_detect, mr_prepare]
   ```

3. **식별자 규칙을 맞춘다.** `kind`(SFR 기능, IEIR 인터페이스, IDR 데이터, SSR 안전·보안, ECRR 환경·자원 등)와 `design_id` 번호.
4. **인터페이스를 적는다.** 외부(다른 장비·프로그램과), 내부(CSC끼리), 사용자(화면). 형식과 예: `skills\design-decomposer\references\design-map-schema.md`. 인터페이스 이름(`ie_name` 등)과 자료 구조체(`data_elements`)를 적어 두면 LLM이 지어낼 칸이 줄어든다.
5. **요구사항·시험 식별자.** 정식 SRS가 없으면 `provisional: true`로 잠정 요구사항을 적는다. 없으면 추적표가 "추후결정"으로 채워진다.

다 고쳤으면 구조를 확인한다:

```
sdd.cmd plan -Work D:\sdd-work\radar
```

작성 단위 목록이 나온다. 4장(상세설계)에 CSU마다 단위가 있고 함수 수가 맞는지 본다. 오류가 나면 메시지가 가리키는 줄을 고친다.

완성된 설계 지도의 본보기는 `examples\pwradar-sdd\40_design\design_map.yaml`이다(CSCI 2개, CSC 12개, CSU 34개, 인터페이스·요구사항 포함).

### 4단계. (선택) 사실과 결함 더하기

- `25_facts\facts.jsonl`: 문서에 쓸 수치(설정 기본값, 한계값 등). 한 줄에 하나. 예:
  `{"key": "cfg.default.prf_hz", "value": 2000, "unit": "Hz", "desc": "기본 PRF", "src": {"path": "src/config.c", "line": 42}, "origin": "human", "verified": true}`
  LLM은 이 목록의 값만 `{{F:키}}` 태그를 달아 인용할 수 있다. 없는 수치는 "추후결정"으로 쓴다.
- `25_facts\confirmed_defects.yaml`: 사람이 확인한 결함 중 문서에 "알려진 제한사항"으로 남길 것. 한 줄에 하나, CSU(`csu:`)나 절 번호(`sections:`)를 적는다. 예: `- {id: KD-01, csu: C41, title: "도플러 창 변경 시 작업영역 미재할당", document: true}`. 여기 없는 곳에 "알려진 제한사항"이 나오면 검증 오류(V-FACT-06)가 난다. 본보기는 `examples\pwradar-sdd\25_facts\confirmed_defects.yaml`.

### 5단계. 시험 삼아 한두 단위만

전체를 돌리기 전에 CSU 하나만 써 본다(단위 이름은 `plan` 목록에서).

```
sdd.cmd write -Work D:\sdd-work\radar -Unit 4.1.1.1
```

결과 보기:
- 원고: `50_manuscript\4.1.1.1.md` (메모장으로 연다)
- LLM에 보낸 프롬프트와 받은 응답: `45_units\4.1.1.1\attempt1.prompt.txt`, `attempt1.response.txt`

문장이 이상하면 모델을 바꾸거나 `prompts\unit-csu-detail.md`, `common-mistakes.md`를 고친 뒤 `-Redo`로 다시 쓴다.

```
sdd.cmd write -Work D:\sdd-work\radar -Unit 4.1.1.1 -Redo
```

### 6단계. 전체 작성

```
sdd.cmd write -Work D:\sdd-work\radar
```

- 단위마다 "1회차 요청 … 통과" 또는 "오류 N → 2회차 …"가 나온다. 3회 다시 써도 안 되면 그 단위는 "실패"로 남고 다음 단위로 넘어간다.
- 걸리는 시간 ≈ 단위 수 × (모델이 단위 하나를 쓰는 시간, 보통 20초~3분). 150단위면 1~6시간.
- **동시 작성**: vLLM·SGLang처럼 요청 여러 개를 함께 처리하는 서버면 `sdd.cmd write -Work … -Parallel 6`(또는 `project.yaml`의 `writer: parallel: 6`)으로 단위 여러 개를 겹쳐 보낸다. 걸리는 시간이 대략 동시 수만큼 줄고, 원고는 차례로 쓸 때와 같다. 서버 쪽 동시 처리 수 설정은 `local-llm-operation.md` 2.1·2.3절.
- 중간에 **Ctrl+C**로 멈춰도 된다. 다시 실행하면 끝난 단위는 건너뛴다.
- 진행 상황: `sdd.cmd status -Work D:\sdd-work\radar`

### 7단계. 전체 검증

```
sdd.cmd verify -Work D:\sdd-work\radar
```

`70_verify\report.md`를 연다.

| 구분 | 의미 | 할 일 |
|---|---|---|
| 오류(error) | 형식·구조·식별자·코드 이름이 틀림 | **0개가 될 때까지** 고친다(8단계) |
| 경고(warning) | 사람이 판단할 것(근거 태그 없는 수치, 띄어쓰기 등) | 읽고, 맞으면 두고, 틀리면 고친다. 일부러 둘 경고는 `70_verify\waivers.yaml`에 이유와 함께 적는다 |
| 추후결정 | 근거가 없어 비워 둔 칸 | 사람이 내용을 채우거나, 근거(사실·문서)를 더하고 그 단위를 다시 쓴다 |
| 이슈 | LLM이 `@@ISSUES`로 보고한 것(근거 부족, 의심 결함, 재시도 초과) | `50_manuscript\issues.jsonl`에서 처리한 줄의 `"status": "open"`을 `"closed"`로 바꾼다 |

### 8단계. 고치기

세 가지 방법이 있다. 섞어 써도 된다.

1. **다시 쓰게 하기**: 근거를 더하거나 설계 지도를 고친 뒤 그 단위만 `-Unit … -Redo`.
2. **직접 고치기**: `50_manuscript\*.md`를 메모장으로 고친다. 형식은 `skills\sdd-section-writer\references\manuscript-format.md`. 고친 뒤 `verify`.
3. **규칙 고치기**: 같은 실수가 여러 단위에서 나오면 `common-mistakes.md`에 "잘못 / 바르게"를 더하고 해당 단위들을 `-Redo`. 이후 재작성 요청에 그 안내가 자동으로 붙는다.

> 설계 지도를 크게 바꿨으면(CSU 추가·삭제) 작성 단위 번호가 바뀐다. `50_manuscript`를 다른 이름으로 옮겨 두고 `write`를 처음부터 다시 실행하는 것이 깔끔하다.

### 9단계. 문서 조립

```
sdd.cmd build -Work D:\sdd-work\radar
```

`80_output\SDD.hwpx`(한글 문서, 템플릿 서식)와 `80_output\SDD.docx`(검토용)가 생긴다. 마지막 줄의 "구조 오류 0"·"형식 오류 0"과 "남은 마크업"을 본다(남은 마크업이 원고 내용, 예를 들어 비트 연산 `1<<0`이면 그대로 둔다).

- HWPX는 템플릿 `.hwp`의 글꼴·글자 모양·문단 모양·스타일·용지 설정을 그대로 쓴다. 템플릿을 HWPX로 바꿔 둘 필요가 없다. 다른 템플릿을 쓰려면 `-Template <파일.hwp>` 또는 `project.yaml`의 `document: template_hwp:`.
- 한쪽만 필요하면 `-Format hwpx` 또는 `-Format docx`.

**한글 파일(.hwp)로 저장 — 한글이 설치된 PC에서:**

```
sdd.cmd hwp -Work D:\sdd-work\radar -Pdf
```

한글이 SDD.hwpx를 열어 차례·표 목차·그림 목차의 쪽 번호를 채우고 `SDD.hwp`와 `SDD.pdf`로 저장한다. 한글이 "접근 허용" 창을 띄우면 [모두 허용]을 누른다. 그다음 표 너비·쪽 나눔을 훑어본다.

한글이 없는 PC라면 `80_output\SDD.hwpx`를 한글이 있는 PC로 옮겨 같은 명령을 쓰거나, 한글에서 열어 **파일 → 다른 이름으로 저장 → 한글 문서(*.hwp)** 한다(이때 차례 쪽 번호는 직접 확인한다).

한 번에 하려면 `sdd.cmd all -Work …` (작성 → 검증 → 조립).

### 10단계. 사람 최종 점검 (G4)

- [ ] 검증 오류 0, 남은 경고는 모두 읽고 판단함
- [ ] "추후결정"이 남은 칸은 일부러 남긴 것뿐(발주처와 협의할 항목 등)
- [ ] 1·2장의 시스템 개요·운용 개념이 사실과 맞음(LLM이 개발 문서를 근거로 쓴 부분)
- [ ] 4장 CSU 설명이 실제 설계 의도와 맞음(코드만으로는 의도를 알 수 없다)
- [ ] 표지 문서번호·발행 조직·보안 등급·서명란
- [ ] 한글에서 쪽 번호·목차·표 깨짐 확인

---

## 6. LLM API 없이 채팅 화면만 있을 때 (수동 모드)

서버 API는 못 쓰고 사내 채팅형 LLM 화면만 쓸 수 있을 때:

```
sdd.cmd prompt -Work D:\sdd-work\radar -Unit 4.1.1.1
```

1. `45_units\4.1.1.1\prompt.txt`를 연다. "시스템 프롬프트"와 "사용자 프롬프트"가 나뉘어 있다. 채팅 도구에 시스템 프롬프트 칸이 있으면 거기에, 없으면 둘을 이어서 붙여 넣는다.
2. 받은 답을 그대로 `45_units\4.1.1.1\response.md`로 저장한다(메모장 → 다른 이름으로 저장 → 인코딩 UTF-8).
3. 검사:

   ```
   sdd.cmd accept -Work D:\sdd-work\radar -Unit 4.1.1.1
   ```

   통과하면 원고로 저장된다. 실패하면 `repair.prompt.txt`가 생기니 그것을 채팅에 보내고 2~3을 반복한다.

단위가 많으면 시간이 많이 드니, 가능하면 서버 API를 쓰는 것이 좋다.

### 6.1 채팅 화면에서 말로 시키기 (MCP, 선택)

LM Studio나 Open WebUI처럼 MCP를 지원하는 채팅 화면이면, 복사해 붙이는 대신 모델이 이 도구를 직접 부르게 할 수 있다. "남은 단위 써 줘", "이 문장 고쳐 줘", "검증 오류 고쳐 줘"처럼 말하면 된다. 5장 1~3단계(작업 폴더, `project.yaml`, 설계 지도)를 마친 뒤:

```
sdd.cmd mcp -Work D:\sdd-work\radar
```

보여 주는 설정을 채팅 프로그램에 넣는다. 프로그램별 방법과 주의할 점은 `mcp\README.md`에 있다. 문서 전체를 쓰는 일은 채팅에서 시켜도 6단계와 같은 하네스가 하므로 결과가 다르지 않다.

---

## 7. 작업 폴더 안내

| 폴더·파일 | 내용 | 사람이 고치나 |
|---|---|---|
| `project.yaml` | 설정 | 예 |
| `10_template\template_spec.json` | 템플릿 사양(장·절·표 구조) | 보통 아니오 |
| `20_code\` | 코드 색인 | 아니오(`index`로 다시 만듦) |
| `25_facts\facts.jsonl`, `confirmed_defects.yaml` | 사실, 확인된 결함 | 예(더하기) |
| `30_evidence\evidence.jsonl` | 시험·측정 근거 | 예(선택) |
| `40_design\design_map.yaml` | 설계 지도 | **예(가장 중요)** |
| `45_units\` | 단위별 골격·프롬프트·응답·결과(기록) | 아니오(문제 분석용) |
| `50_manuscript\*.md` | 원고 | 예(직접 고쳐도 됨) |
| `50_manuscript\issues.jsonl` | 검토할 이슈 | 예(status 변경) |
| `60_figures\png\` | 그림. `{fig=id}` 그림은 사람이 `id.png`로 넣는다 | 예 |
| `70_verify\report.md`, `waivers.yaml` | 검증 보고서, 경고 수용 기록 | waivers만 |
| `80_output\SDD.hwpx`, `SDD.toc.json` | 결과 문서(한글), 차례 쪽 번호 자리 | `sdd.cmd hwp`가 `SDD.hwp`·`SDD.pdf`로 저장 |
| `80_output\SDD.docx` | 결과 문서(검토용) | 아니오 |

---

## 8. 문제 해결

| 증상 | 원인과 해결 |
|---|---|
| `LLM 서버 연결 실패` | 서버가 꺼졌거나 주소가 틀림. 브라우저로 `http://서버:포트/v1/models`가 열리는지 본다. 방화벽 확인 |
| `LLM 서버 오류 404` | `endpoint` 끝에 `/v1`이 빠졌거나 `model` 이름이 서버에 없음 |
| 매번 "출력이 잘림" | `project.yaml`의 `writer: functions_per_call`을 줄이거나(6 → 3) `llm: max_output_tokens`를 늘린다 |
| "골격 N번째 줄이 없거나 바뀜"이 반복 | 모델이 표 항목을 지우거나 합침. 더 큰 모델로 바꾸거나, `common-mistakes.md`에 그 실수를 더한다 |
| 같은 단위가 계속 실패 | `45_units\<단위>\attempt*.response.txt`로 모델이 무엇을 썼는지 본다. 최후에는 원고를 사람이 고친다 |
| 한자·영어 문장이 섞임 | 모델의 한국어 능력 문제. 다른 모델로 비교. `V-STY-09`가 한자·가나를 잡는다 |
| 너무 느림 | 모델 크기·양자화, GPU 메모리 확인. 서버가 동시 처리를 지원하면 `-Parallel N`(`writer.parallel`)으로 단위를 겹쳐 보낸다 |
| 프롬프트가 잘린 것 같음(엉뚱한 답) | 서버 컨텍스트가 작다(Ollama `num_ctx`). `sdd.cmd ping`의 서버 집계 토큰 수를 본다 |
| `sdd.cmd`가 실행 안 됨 | 3.1 차단 해제. 회사 정책으로 PowerShell이 막혔으면 `bin\sddrun.exe` 등을 직접 실행(`bin\sddrun.exe --help`) |
| `'sdd.cmd'은(는) … 명령 … 이 아닙니다` | 현재 폴더의 실행 파일을 찾지 않도록 설정된 PC다. 명령 앞에 `.\`를 붙인다(`.\sdd.cmd doctor`, cmd·PowerShell 모두 동작) |
| `doctor`에서 실행 파일이 "[없음]" | git으로 받아 `bin\`이 없는 경우. zip을 받거나 `sdd.cmd build-tools`(3.4 아래 참고) |
| 화면 글자가 깨짐 | 명령 창 글꼴을 "D2Coding"이나 "맑은 고딕"으로 바꾼다. 파일 내용은 UTF-8이라 깨지지 않는다 |
| 문서에 "【그림 없음】" | `60_figures\png\<id>.png`를 넣고 `build`를 다시 실행 |
| `sdd.cmd hwp`: "한글 자동화 개체가 없습니다" | 한글이 설치되지 않은 PC. SDD.hwpx를 한글이 있는 PC에서 연다 |
| `sdd.cmd hwp`가 멈춤 | 한글의 "접근 허용" 창이 뒤에 떠 있다. 창을 찾아 [모두 허용]. 15분이 지나면 스크립트가 자기가 띄운 한글을 닫고 실패로 끝낸다 |
| 차례 쪽 번호가 비어 있음 | `sdd.cmd hwp`가 "차례 쪽 번호를 채우지 못했습니다"를 냈다. 한글에서 차례 쪽을 직접 고치거나 도구 → 차례/색인 → 차례 만들기 |

---

## 9. 명령 요약

| 명령 | 하는 일 |
|---|---|
| `sdd.cmd help` | 명령 목록 |
| `sdd.cmd doctor [-Work W]` | 설치·서버 점검 |
| `sdd.cmd selftest` | 모의 LLM으로 전체 흐름 시험 |
| `sdd.cmd new -Work W -Source S [-Name N] [-Abbr A]` | 작업 폴더 + 색인 + 사실 + 설계 지도 초안 |
| `sdd.cmd index / facts / design-draft -Work W` | 단계별로 다시 실행(`design-draft`는 `-Force` 없으면 기존 파일을 덮지 않음) |
| `sdd.cmd ping -Work W` | LLM 연결 확인 |
| `sdd.cmd plan -Work W` | 작성 단위 목록 |
| `sdd.cmd write -Work W [-Unit U] [-From U] [-Redo] [-DryRun] [-Parallel N]` | 원고 작성. `-DryRun`은 프롬프트만 만들고 LLM은 부르지 않음. `-Parallel`은 동시에 보낼 단위 수 |
| `sdd.cmd status -Work W` | 진행 상태 |
| `sdd.cmd verify -Work W` | 전체 검증 |
| `sdd.cmd build -Work W [-Format all|docx|hwpx] [-Template T] [-Out F]` | HWPX(템플릿 서식)·DOCX 조립 |
| `sdd.cmd hwp -Work W [-Pdf] [-NoToc] [-Out F]` | 한글로 SDD.hwpx를 열어 차례 쪽 번호를 채우고 .hwp(.pdf) 저장 |
| `sdd.cmd all -Work W` | 작성 → 검증 → 조립 |
| `sdd.cmd prompt / accept -Work W -Unit U` | 수동 모드 |
| `sdd.cmd mcp -Work W [-ReadOnly]` | 채팅 프로그램(LM Studio 등)에 넣을 MCP 설정 보기 |
| `sdd.cmd mcp -Work W -Http [-Port P] [-Bind IP] [-AllowHost H]` | Open WebUI용 MCP 서버 켜기 |
| `sdd.cmd build-tools` | 소스에서 실행 파일 다시 만들기(.NET 9 SDK 필요) |
| `sdd.cmd pack [-Out F]` | 전달용 zip과 SHA-256 만들기(`dist\`) |

더 깊이 알고 싶으면: 전체 절차 `skills\sdd-orchestrator\SKILL.md`, 원고 형식 `skills\sdd-section-writer\references\manuscript-format.md`, 검사 목록 `skills\sdd-verifier\references\check-catalog.md`.
