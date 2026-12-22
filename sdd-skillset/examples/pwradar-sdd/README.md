# 예제: PWRadarSystem SDD 작업 폴더

이 저장소의 소스(PWRadarCore, PWRadarUI)로 작성한 **PWRadarSystem 소프트웨어설계기술서(SDD)의 작업 폴더 전체**다. 완성 원고, 설계 지도, 코드 색인, 그림, 최종 DOCX가 모두 들어 있다.

쓰임새는 세 가지다.

- **완성본 보기**: 하네스가 목표로 하는 결과물이 어떤 모습인지 `80_output\PWRadarSystem_SDD.docx`로 확인한다.
- **입력 작성 참고**: 내 프로젝트의 `project.yaml`, `design_map.yaml`, `confirmed_defects.yaml`을 쓸 때 이 폴더의 같은 파일을 본보기로 쓴다.
- **도구 회귀 시험**: 검증기·조립기를 고친 뒤 이 폴더로 검증·조립을 다시 돌려 결과가 그대로인지 확인한다.

이 원고는 로컬 LLM이 아니라 사람이 Claude와 함께 작성했다. 스킬 세트의 퓨샷 예문(`skills\sdd-section-writer\examples\`)과 실수 목록도 이 원고에서 가져왔다.

## 폴더 구성

| 경로 | 내용 | 다시 만들 수 있나 |
|---|---|---|
| `project.yaml` | 작업 설정. 경로는 이 폴더 기준 상대 경로(`../../..` = 저장소 루트) | — |
| `10_template\template_spec.json` | 방위사업청 SDD 템플릿 사양(`templates\dapa-sdd`와 같은 내용) | 복사 |
| `20_code\*.jsonl` | 코드 색인(파일 52개, 함수 596개, 호출 1,503개) | `sdd.cmd index -Work examples\pwradar-sdd` |
| `25_facts\confirmed_defects.yaml` | 확정 결함 32건(원고에 '알려진 제한사항'으로 쓴 것) | 사람이 작성 |
| `40_design\design_map.yaml` | 설계 지도: CSCI 2개, CSC 12개, CSU 34개(PWRC 22, PWRU 12), 인터페이스, 요구사항 | 사람이 작성 |
| `50_manuscript\*.md`, `order.txt` | 원고 34개 파일과 조립 순서, `img\`(표지·화면 그림) | 사람이 작성 |
| `60_figures\png\` | 그림 47개: 직접 그린 구성도 11개 + 흐름도 36개 | 흐름도만 `sdd.cmd verify`가 다시 그림 |
| `70_verify\` | 검증 보고서(실행할 때마다 새로 생김, git에는 넣지 않음) | `sdd.cmd verify` |
| `80_output\PWRadarSystem_SDD.docx` | 최종 문서(제목 539개, 표 389개, 그림 48개) | `sdd.cmd build` (아래 참고) |
| `figures-src\Figures.cs` | 직접 그린 구성도 11개의 그리기 코드(참고용, 빌드에 포함되지 않음) | — |
| `notes\` | 작성 당시 쓴 작업 메모: 식별자 기준표(`CSU_MAP.md`), 원고 마크업 규칙 초안(`FORMAT.md`) | — |

## 검증·조립 다시 해 보기

스킬 세트 폴더(`sdd-skillset`)에서:

```
sdd.cmd verify -Work examples\pwradar-sdd
sdd.cmd build  -Work examples\pwradar-sdd
```

- 검증 결과: **오류 0**, 경고 614. 경고 대부분(556건)은 V-FACT-04(수치에 근거 태그 없음)다. 이 원고는 근거 태그 규칙을 만들기 전에 쓴 것이라 `{{F:…}}` 태그와 `25_facts\facts.jsonl`이 없다. 나머지는 V-CODE-01·05(소스에 없는 이름·구조 표기 확인 요청), V-FMT-08(긴 셀) 등 검토용 경고다.
- `build`는 `80_output\SDD.docx`와 `SDD.hwpx`(템플릿 서식 한글 문서), `SDD.toc.json`을 새로 만든다. `SDD.docx`는 저장된 `PWRadarSystem_SDD.docx`와 본문 문단 15,727개가 글자 하나까지 같다(그림 파일은 다시 그리지 않고 `60_figures`의 것을 쓴다).
- 한글에서 HWP로 저장한 파일은 넣지 않았다. 한글이 있는 PC에서 `sdd.cmd hwp -Work examples\pwradar-sdd -Pdf`로 만든다(차례 쪽 번호도 채움).

## 확정 결함 목록에 대해

`confirmed_defects.yaml`의 KD-01~05는 분석 단계(`notes\CSU_MAP.md`)에서 확인한 결함이다. KD-06~32는 SDD를 쓰면서 소스를 검토해 확인하고 원고에 근거 행과 함께 적은 제한사항이다. 검증기는 이 목록에 없는 CSU·절에 '알려진 제한사항'이 나오면 오류(V-FACT-06)로 처리한다. 모델이 결함을 지어내지 못하게 하기 위해서다. 내 프로젝트에서는 설계 책임자가 확인한 결함만 이 파일에 올린다.

## 주의

- 소스 코드 발췌는 없지만 함수 이름·구조·결함 내용이 모두 들어 있다. 이 폴더를 외부로 보낼 때는 소스와 같은 보안 기준을 적용한다.
- 이 폴더에서는 `sdd.cmd write`·`all`을 실행하지 않는다. `write`는 작성 단위별 원고 파일을 새로 만들고 `order.txt`를 그 목록으로 바꾸므로, 조립 결과가 사람이 쓴 원고가 아니게 된다(`llm.endpoint`가 `mock`이라 내용도 '추후결정'이 된다). 실수로 실행했다면 git으로 되돌린다. 연습은 `sdd.cmd new`로 만든 새 작업 폴더에서 한다.
