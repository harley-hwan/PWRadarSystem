# sddmcp — SDD 작성 MCP 서버

채팅 화면의 로컬 LLM(LM Studio, Open WebUI, Qwen-Agent 등)이 SDD 작성 도구를 **직접 부르게** 해 주는 서버다. "남은 단위 써 줘", "4.1.5.1절의 이 문장 고쳐 줘", "검증 오류 고쳐 줘"처럼 말로 시킬 수 있다.

- 도구 하나하나의 입력과 동작: [TOOLS.md](TOOLS.md)
- 명령 창에서 `sdd.cmd write`·`verify`·`build`만 써도 문서는 똑같이 만들어진다. MCP 서버는 **선택 사항**이다.

## 1. 언제 쓰나

| 하고 싶은 것 | 권하는 방법 |
|---|---|
| 문서 전체를 처음부터 작성 | 명령 창 `sdd.cmd all`. 또는 채팅에서 "남은 단위 전부 써 줘"(모델이 `write_start`를 부르고, 실제 작성은 같은 하네스가 한다) |
| 쓴 원고를 말로 고치기, 근거 찾아 보기, 검증 오류 정리 | **MCP 서버** |
| 진행 상황만 보기, 원고·코드에 대해 물어보기 | MCP 서버를 읽기 전용(`--read-only`)으로 |

채팅 모델이 문서 전체를 도구만으로 한 절씩 직접 쓰게 하는 방식은 권하지 않는다. 대화가 길어지며 컨텍스트가 차고, 로컬 모델은 여러 단계를 거칠수록 실수가 쌓인다. 그래서 `write_start`는 대화와 따로 단위마다 새 요청을 보내 쓰고, 대화에는 결과 요약만 돌려준다.

## 2. 준비

1. `sdd.cmd new`로 작업 폴더를 만들고, `project.yaml`의 `llm:`과 `40_design\design_map.yaml`을 사람이 채운다(GETTING_STARTED.md 5장 1~3단계). 이 두 가지는 MCP 도구로 고칠 수 없다.
2. 서버가 도는지 확인한다.

   ```
   bin\sddmcp.exe check --work D:\sdd-work\radar
   ```

   "PASS"만 나오고 작업 상태가 보이면 된다. 조회만 하므로 작업 폴더를 바꾸지 않는다.
3. 클라이언트에 넣을 설정을 본다(경로가 자동으로 채워진다).

   ```
   sdd.cmd mcp -Work D:\sdd-work\radar
   ```

서버 하나는 작업 폴더 하나만 다룬다. 문서가 여러 벌이면 이름을 달리해 서버를 여러 개 등록한다.

## 3. 클라이언트 연결

### 3.1 LM Studio (stdio)

LM Studio 0.3.17 이상이 MCP를 지원한다. `mcp.json` 편집 화면을 열어 `sdd.cmd mcp`가 보여 준 내용을 넣는다.

```json
{
  "mcpServers": {
    "sdd": {
      "command": "D:\\tools\\sdd-skillset\\bin\\sddmcp.exe",
      "args": ["--work", "D:\\sdd-work\\radar"]
    }
  }
}
```

- 이미 다른 서버가 있으면 `mcpServers` 안에 `"sdd": {…}`만 더한다.
- LM Studio가 도구를 부를 때마다 확인 창을 띄운다. 조회 도구는 늘 허용해도 되지만 `write_start`, `unit_submit`, `manuscript_edit`는 확인하며 쓰기를 권한다.
- 원고 작성에 쓸 LLM도 LM Studio라면 `project.yaml`의 `llm: endpoint:`를 LM Studio 서버 주소(기본 `http://localhost:1234/v1`)로 적는다. 채팅과 작성이 같은 모델을 나눠 쓰므로 작성 중에는 채팅 답이 느려진다.

### 3.2 Open WebUI (HTTP)

Open WebUI는 Streamable HTTP 방식의 MCP만 직접 지원한다. 작업 PC에서 서버를 켜 둔다.

```
sdd.cmd mcp -Work D:\sdd-work\radar -Http
```

관리자 설정의 외부 도구에 형식을 **MCP(Streamable HTTP)**로 하여 주소를 넣는다.

| Open WebUI가 도는 곳 | 주소 | 서버 쪽 추가 설정 |
|---|---|---|
| 같은 PC에 직접 설치 | `http://127.0.0.1:8765/mcp` | 없음 |
| 같은 PC의 Docker Desktop | `http://host.docker.internal:8765/mcp` | 없음 |
| 다른 서버 | `http://<작업 PC의 IP>:8765/mcp` | 토큰 필수(아래) |

다른 서버에서 접속하게 하려면 토큰을 정하고 주소를 지정해 연다. 토큰 없이는 서버가 켜지지 않는다.

```
set SDD_MCP_TOKEN=<16자 이상의 임의 문자열>
sdd.cmd mcp -Work D:\sdd-work\radar -Http -Bind <작업 PC의 IP>
```

Open WebUI의 인증 칸에는 Bearer와 같은 토큰을 넣는다. HTTP라 내용이 암호화되지 않으므로 **내부망에서만** 쓰고, Windows 방화벽에서 Open WebUI 서버의 IP만 허용한다.

### 3.3 Qwen-Agent (stdio)

`pip install -U "qwen-agent[mcp]"` 후 도구 목록에 같은 `mcpServers`를 넣는다.

```python
tools = [{
    "mcpServers": {
        "sdd": {
            "command": r"D:\tools\sdd-skillset\bin\sddmcp.exe",
            "args": ["--work", r"D:\sdd-work\radar"],
        }
    }
}]
```

### 3.4 모델 쪽 설정

- 도구 호출(tool calling)을 지원하는 모델과 서버 설정이 있어야 한다. vLLM으로 Qwen3.8-Flash-Next를 띄울 때는 `--enable-auto-tool-choice --tool-call-parser qwen3_coder --reasoning-parser qwen3`을 준다. 다만 Qwen-Agent는 자기 방식으로 도구 호출을 해석하므로 그 설명서의 권고(서버 쪽 파서를 켜지 않음)를 먼저 따르고, 도구 호출이 글로만 나오면 설정을 바꿔 본다.
- 채팅 모델의 컨텍스트는 32k 토큰 이상을 권한다. 도구 설명이 약 3천 토큰(추정)을 차지하고, 결과 하나는 최대 1만 2천 자다. 컨텍스트가 작으면 `--max-chars 6000`을 args에 더한다.
- 서버가 보내는 사용 규칙(instructions)을 모델에게 전해 주지 않는 클라이언트가 있다. 모델이 엉뚱한 순서로 도구를 부르면 아래 글을 시스템 프롬프트에 넣는다.

  ```
  SDD 작업은 sdd 도구로 한다. 먼저 sdd_status를 부르고 "다음 할 일"을 따른다.
  새 원고는 write_start로 하네스에 맡기고 job_status로 확인한다. 직접 처음부터 쓰지 않는다.
  고칠 때는 manuscript_read로 지금 글을 읽고 manuscript_edit로 필요한 부분만 바꾼다.
  수치·함수 이름·동작은 facts_query, code_search, code_read로 확인한 것만 쓰고, 확인되지 않으면 '추후결정'으로 둔다.
  다 고치면 verify_run, 오류가 없으면 build를 부른다.
  ```

## 4. 이렇게 말하면 된다

| 말 | 모델이 부르는 도구 |
|---|---|
| "지금 어디까지 됐어?" | `sdd_status` |
| "4.1.1.1만 먼저 써 봐" | `write_start(units="4.1.1.1")` → `job_status` |
| "남은 거 전부 써 줘" | `write_start(all_pending=true)` → `job_status`(몇 시간 걸릴 수 있다. 대화를 두고 나중에 물어도 된다) |
| "4.1.5.1절 보여 줘. 처리 절차 설명이 코드와 맞아?" | `manuscript_read`, `code_read` |
| "그 문장을 이렇게 바꿔 줘" | `manuscript_edit`(새 검증 오류가 생기면 저장하지 않는다) |
| "검증하고 오류 고쳐 줘" | `verify_run` → `verify_report` → `manuscript_edit` 반복 |
| "문서로 만들어 줘" | `build` |

## 5. 안전 장치

- **작업 폴더 고정.** 서버를 켤 때 정한 폴더만 다루고, 모델은 다른 폴더를 지정할 수 없다. 코드는 색인된 소스 파일만 읽을 수 있고 쓰지 않는다. `..`, 절대 경로, 소스 폴더 밖을 가리키는 링크는 거부한다.
- **저장 전 검사.** `unit_submit`은 하네스와 같은 검사를 통과해야 저장된다. `manuscript_edit`는 고친 뒤의 전체 검증에서 새 오류가 하나라도 생기면 저장하지 않는다.
- **되돌리기.** 도구로 원고를 바꾸기 전의 글은 `45_units\_backup\<시각>\`에 남는다. 되돌리려면 그 파일을 `50_manuscript\`로 복사한다.
- **사람 몫은 도구가 없다.** 설계 지도·사실 목록·`project.yaml` 수정, 경고 수용, 게이트(G1~G4) 승인, 프로그램 실행 도구는 만들지 않았다.
- **동시 쓰기 방지.** 원고를 쓰는 작업은 한 번에 하나다. 명령 창의 `sdd.cmd write`와도 겹치지 않는다.
- **HTTP는 기본으로 이 PC에서만** 접속된다(127.0.0.1). 모르는 Host·Origin의 요청은 거부해, 웹 브라우저로 연 다른 사이트가 이 서버를 부르지 못한다.
- 채팅 화면이 외부 서비스의 모델을 쓰면 **소스 발췌가 그 서비스로 나간다.** 로컬 모델에만 연결한다.

## 6. 문제 해결

| 증상 | 원인과 해결 |
|---|---|
| 클라이언트에 도구가 안 보임 | `bin\sddmcp.exe check --work <작업 폴더>`를 실행해 본다. 여기서 실패하면 메시지를 따르고, 통과하면 `mcp.json`의 경로(역슬래시는 `\\`)를 확인한다 |
| `project.yaml이 없는 폴더` | 소스 폴더가 아니라 `sdd.cmd new`로 만든 작업 폴더를 지정한다 |
| 모델이 도구를 부르지 않고 부른 척 글만 씀 | 모델이나 서버의 도구 호출 설정(3.4절). 더 큰 모델로 바꿔 본다 |
| `LLM 서버 연결 실패` | 채팅 모델이 아니라 `project.yaml`의 `llm:` 서버 문제다. `sdd.cmd ping -Work …`로 확인한다 |
| `다른 프로세스가 … 원고를 쓰는 중` | 명령 창의 `sdd.cmd write`나 다른 MCP 서버가 쓰는 중이다. 끝난 뒤 다시 한다 |
| 작성 중에 클라이언트를 껐음 | 끝난 단위까지 남는다. 다시 켜고 "남은 거 써 줘"라고 하면 이어서 쓴다. 오래 걸리는 작성은 HTTP 서버로 켜 두거나 명령 창에서 하는 편이 낫다 |
| `사람이 나눈 파일이다` | 완성 예제(`examples\pwradar-sdd`)처럼 장별로 쓴 원고다. 다시 쓰기는 막혀 있고 `manuscript_edit`로 고친다 |
| Open WebUI에서 403 | 주소의 이름을 서버가 모른다. `-AllowHost <그 이름>`을 더한다 |
| Open WebUI에서 401 | 토큰이 다르다 |

## 7. 확인한 것과 못 한 것

- 확인함: 공식 MCP C# SDK 클라이언트로 stdio·HTTP 양쪽에서 접속해 조회·작성·제출·고치기·검증·조립을 모의 LLM으로 끝까지 실행(`sdd.cmd selftest` 7단계). SDK를 쓰지 않은 원시 JSON-RPC로도 같은 도구를 호출. PWRadarSystem 예제에서 조회·검증.
- **아직 못 함: LM Studio, Open WebUI, Qwen-Agent에 실제로 붙여 보기와 실제 로컬 모델이 도구를 알맞게 고르는지.** 3절의 설정은 각 제품 설명서를 보고 적었다. 화면 이름은 버전에 따라 다를 수 있다.
- `build(format="hwp")`는 한글이 설치된 PC에서만 되며, 한글이 없는 PC에서 만들어 저장 동작은 확인하지 못했다.
