---
name: figure-builder
description: SDD에 들어갈 그림(HW/SW 연계 구조도, CSCI 구조도, 구성요소 관계도, 실행 흐름·DFD, 시퀀스도, 상태도, 인터페이스 구성도, 화면 배치도)을 원본 텍스트(flow, PlantUML, Graphviz DOT, 주석 좌표 JSON)로 작성하고 PNG로 렌더링할 때 사용한다. 원고의 flow 블록과 {fig=…} 참조를 그림 파일로 바꾸는 단계이다.
---

# 그림 작성

> **현재 구현.** `bin/sddgen.exe figs`(`sdd.cmd verify`가 먼저 부름)가 원고의 ```` ```flow ```` 블록을 세로·가로 흐름도 PNG로 그려 `60_figures/png/flow-<캡션 해시>.png`(또는 `{id=…}`)에 저장한다. 구조도·시퀀스·상태도처럼 `그림: 캡션 {fig=id}`로 참조한 그림은 사람이 그려 `60_figures/png/<id>.png`로 넣는다(PlantUML·Graphviz 렌더러 연동은 미구현). 그림이 없으면 검증에서 V-FIG-01, 조립 문서에는 "【그림 없음】" 자리가 남는다.

## 1. 원칙

- LLM은 **그림 원본 텍스트**만 쓴다. 그림은 렌더러가 결정적으로 만든다.
- 그림 속 이름·식별자는 design_map·사실 DB의 것만 쓴다(검증기가 그림 원본도 검사한다).
- 글꼴은 한글 글꼴(Windows: 맑은 고딕, Linux: 나눔고딕)로 고정한다.
- 크기: 본문 폭(A4, 좌우 여백 25 mm → 160 mm) 이하. 렌더 해상도 200~300 dpi. 글자는 인쇄 시 7 pt 이상.
- 색은 3~4가지 이내, 흑백 인쇄에서도 구분되게(선 모양·명암 차이).

## 2. 필요한 그림(SW기술문서-03 기준)

| 위치 | 그림 | 권장 원본 형식 |
|---|---|---|
| 2.2 | 실행 상태 전이도 | PlantUML state |
| 3장 도입 | HW/SW 연계 구조도 | Graphviz(cluster) 또는 PlantUML deployment |
| 3.1.1 | CSCI별 CSC·CSU 계층도, 구성요소 관계도 | Graphviz(dot, rankdir=TB) / PlantUML component |
| 3.2.1 | 실행 개념(데이터 흐름), 스레드 간 시퀀스도 | Graphviz / PlantUML sequence |
| 3.2.2 | CSC 실행개념 도식, CSU 흐름도·상태도 | 원고 `flow` 블록 / PlantUML activity·state |
| 3.3.1 | 외부·내부 인터페이스 구성도 | Graphviz |
| 4.2.2 | 버퍼·큐 구조 등 내부 인터페이스 개념도 | Graphviz(record 노드) |
| 4.2.3 | 화면 배치도(U-식별자 표시) | 화면 캡처 + 주석 좌표 JSON |
| 3.4.1 | ERD(DB가 있을 때) | PlantUML entity |

## 3. 형식별 규칙

### 3.1 flow 블록(원고 안)

규칙은 `sdd-section-writer/references/manuscript-format.md` 5절. 렌더러는 flow를 Graphviz로 변환한다.

- 세로: `rankdir=TB`, 가로: `rankdir=LR`
- 일반 상자: `shape=box, style="rounded,filled"`, 판단(`? `): `shape=diamond`
- 주석: 상자 오른쪽(세로) 또는 아래(가로)에 작은 글씨 `xlabel` 또는 별도 plaintext 노드
- 상자 순서대로 화살표 연결(분기 화살표는 flow로 표현하지 않는다. 분기가 핵심이면 PlantUML activity를 쓴다)

### 3.2 PlantUML

```
@startuml
skinparam defaultFontName "Malgun Gothic"
skinparam dpi 200
skinparam shadowing false
[*] --> STOPPED : create()
STOPPED --> RUNNING : start()
RUNNING --> PAUSED : pause()
PAUSED --> RUNNING : resume()
RUNNING --> STOPPED : stop()
@enduml
```
렌더: `java -jar plantuml.jar -tpng -charset UTF-8 <파일.puml>`

### 3.3 Graphviz

```
digraph G {
  graph [rankdir=TB, fontname="Malgun Gothic", dpi=200];
  node  [shape=box, style="rounded,filled", fillcolor="#EEF3FA", fontname="Malgun Gothic", fontsize=11];
  edge  [fontname="Malgun Gothic", fontsize=9];
  PWRU -> PWRC [label="D-PWR-IEIR-001\nC ABI 함수 호출"];
}
```
렌더: `dot -Tpng <파일.dot> -o <파일.png>`

### 3.4 화면 배치도

1. evidence-runner가 저장한 화면 캡처(PNG)를 쓴다.
2. 영역 좌표를 JSON으로 준비한다. 좌표는 UI 배치 코드(레이아웃 계산 함수)에서 계산하거나 사람이 지정한다. LLM이 좌표를 추정하지 않는다.
   ```json
   {"image": "work/30_evidence/screen.png",
    "regions": [{"id": "U-0001", "rect": [0, 0, 1540, 30], "label_at": "inside-right"},
                {"id": "U-0009", "rect": [240, 34, 610, 398]}]}
   ```
3. 스크립트가 빨간 사각형과 식별자 라벨을 그린다. 라벨이 중요한 정보를 가리지 않게 모서리에 둔다.

## 4. 절차

1. 원고에서 `{fig=ID}`와 flow 블록을 모은다. 각 그림에 필요한 사실(구성요소·인터페이스·상태 목록)을 design_map·facts에서 뽑는다.
2. LLM에 그림 원본을 요청한다(flow 블록은 이미 원고에 있으므로 생략).
   ```
   다음 구성요소와 관계만 사용하여 {형식} 원본을 작성하라. 목록에 없는 상자·화살표를 만들지 마라.
   [구성요소] {nodes}
   [관계] {edges}
   [그림 목적] {caption}
   글꼴 "Malgun Gothic", dpi 200을 지정하고, 원본 텍스트만 출력하라.
   ```
   구조도·계층도처럼 목록에서 바로 만들 수 있는 그림은 LLM 없이 스크립트로 생성한다.
3. 렌더링한다. 문법 오류면 오류 메시지를 붙여 재요청(최대 3회).
4. 점검(스크립트): 이미지 너비(160 mm × dpi 환산) 초과 여부, 빈 이미지, 원본의 이름이 design_map에 존재하는지.
5. 사람 점검이 필요하면 G3 보고서에 썸네일 목록을 넣는다. 겹친 글자·잘린 라벨은 원본을 고쳐 다시 렌더링한다.

## 5. 산출물

`work/60_figures/src/<ID>.(flow|puml|dot|json)`, `work/60_figures/png/<ID>.png`, `work/60_figures/index.json`(ID, 캡션, 원고 위치, 원본 형식, 크기).
