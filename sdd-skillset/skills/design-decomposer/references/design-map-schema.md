# design_map.yaml 스키마

```yaml
system:
  name: PWRadarSystem
  abbr: PWR
  version: 1.0.0
  baseline: v1.0.0

csci:
  - id: PWRC
    name: PWRadarCore 신호처리 엔진
    artifact: PWRadarCore.dll
    language: C17
    roots: [PWRadarCore/src, PWRadarCore/include]
    csc:
      - id: C4
        abbr: DET
        name: 표적 탐지
        files: [PWRadarCore/src/pwr_cfar.c]
        csu:
          - id: C41
            name: CFAR 검출
            kind: SFR
            design_id: D-PWR-SFR-012
            files: [PWRadarCore/src/pwr_cfar.c]
            functions: [pwr_cfar_alloc, pwr_cfar_run, pwr_cfar_tuning, pwr_so_weights]
            variables: ["e->cfar"]
            requirements: [R-PWR-SFR-004]
            tests: [T-PWR-ST-08, T-PWR-ST-10, T-PWR-ST-13]
            known_defects: [KD-01]
            development: 신규          # 신규 | 재사용 | 수정 재사용
            reuse: null              # 재사용이면 {name, version, doc, library}
            summary: 셀 평균 CFAR로 표적 후보 검출   # 3.1.2 식별자 표의 "기능" 칸(없으면 LLM이 채움)

interfaces:
  external:
    - ieir: D-PWR-IEIR-001
      name: PWRC 공개 API
      ie: IE-0001
      iec: IEC-0001
      iep: IEP-0001
      ie_name: 엔진 설정·프레임 자료                # 하위 절 제목 "{ieir.ie}(*)"의 * 자리. 없으면 LLM이 이름을 정함
      iec_name: 프로세스 내 함수 호출
      iep_name: 동기 함수 호출 규약
      parties: {a: "PWRU CSCI(U1)", b: "PWRC CSCI(C11, C14, C15)"}
      mechanism: 프로세스 내 C 함수 호출
      data_elements: [PWR_RadarConfig, PWR_Frame, PWR_Track]   # 구조체 이름이면 sddrun이 필드를 요소 행으로 미리 채움
      functions: [pwr_engine_create, pwr_engine_get_frame]     # 프롬프트에 넣을 대표 함수(소스 발췌)
      files: [PWRadarCore/include/pwr_api.h]                   # 프롬프트에 넣을 관련 파일
      interoperability: null                                     # 템플릿 상호운용성 수준 칸
  internal:
    - ieir: D-PWR-IEIR-008
      name: 프레임 삼중 버퍼
      ii: II-0008
      iic: IIC-0008
      iip: IIP-0008
      ii_name: 프레임 버퍼 슬롯                     # ii_name / iic_name / iip_name도 같은 뜻
      parties: {a: "C14", b: "U12"}
  user:
    - ieir: D-PWR-IEIR-013
      name: 레이다 운용 제어
      items:
        - {u: U-0001, name: 툴바, csu: U12}
        - {u: U-0002, name: RF 탭, csu: U13}

requirements:
  provisional: true
  items:
    - {id: R-PWR-SFR-004, name: 적응 임계 탐지, summary: 일정 오경보확률 CFAR 탐지, kind: SFR}

tests:
  - {id: T-PWR-ST-08, name: "자체시험 T8: CFAR Pfa", evidence: test.selftest.t8, csus: [C41]}

order:                       # 3·4장 절 번호 순서(기본: csci → csc → csu 순)
  csc: [C1, C2, C3, C4, C5, C6, C7, C8, U1, U2, U3, U4]

coverage:
  functions_total: 552
  functions_assigned: 552
  excluded: []               # 귀속에서 제외한 생성·외부 코드와 이유
```

## 규칙

- `id`, `design_id`, `ieir`, `ie`…`u`, 요구사항·시험 `id`는 전역 유일.
- 외부·내부 인터페이스의 하위 식별자 번호는 IEIR 번호와 같게 맞춘다(IEIR-008 ↔ II-0008). 사용자 인터페이스 U-번호는 0001부터 연속.
- `functions`의 이름은 symbols.jsonl의 `name`과 정확히 같아야 한다.
- 사람이 고친 뒤에는 `design-decomposer`의 검사(7절)를 다시 통과해야 한다.
- `sddrun design-draft`는 파일 하나를 CSC·CSU 하나로 둔 초안만 만든다(이름은 파일 이름, 인터페이스·요구사항은 빈 목록). 초안에서 사람이 할 일: ① CSC·CSU 이름을 기능 이름으로 ② 큰 파일은 `functions`를 나눠 CSU 여러 개로 ③ `kind`와 `design_id` 번호 ④ `interfaces`·`requirements`·`tests` 채우기 ⑤ 선택 필드(`summary`, `ie_name`…, `data_elements`)를 채우면 LLM이 지어낼 칸이 줄어든다.
- 필수: `system`, `csci[].csc[].csu[]`의 `id`·`name`·`design_id`·`files`·`functions`. 나머지는 선택이며, 없으면 해당 칸을 LLM이 근거로 채우거나 "추후결정"으로 둔다.
