# template_spec.json / style_map.json 스키마

## 1. template_spec.json

```json
{
  "template": {
    "path": "work/input/SDD_template.hwpx",
    "sha256": "…",
    "title": "소프트웨어설계기술서(SDD)",
    "revision": "2024.12.26",
    "page": {"size": "A4", "margin_mm": {"left": 25, "right": 25, "top": 25, "bottom": 15, "header": 10, "footer": 10}}
  },
  "front_matter": [
    {"id": "cover", "kind": "cover",
     "fields": {"doc_no": "project.doc_no", "date": "project.date", "system_name": "project.system_name",
                "doc_title": "fixed", "version": "project.doc_version", "org": "project.org"}},
    {"id": "warning", "kind": "fixed"},
    {"id": "signoff", "kind": "fill_table", "columns": ["구 분", "작 성 자", "검 토 자 1", "검 토 자 2", "승 인 자"], "rows_fixed": ["소 속", "성 명", "서 명", "일 자"]},
    {"id": "revision_history", "kind": "fill_table", "columns": ["제·개정일자", "버전번호", "개 정 내 용", "관 련 근 거"]},
    {"id": "toc", "kind": "toc", "levels": 4},
    {"id": "lot", "kind": "toc_tables"},
    {"id": "lof", "kind": "toc_figures"}
  ],
  "sections": [
    {
      "id": "1.1",
      "number": "1.1",
      "title": "적용범위",
      "level": 2,
      "required": true,
      "gen": "mixed",
      "instructions": {"must_include": ["장비명, 모델번호, 장비약어, 버전번호를 표로 기술"], "tables": [], "figures": [], "notes": []},
      "guidance_raw": "작성 요령 원문",
      "elements": [
        {"kind": "kv_table", "caption": null, "keys": ["장비명", "모델번호", "장비약어", "버전번호"], "source": "project"}
      ],
      "repeat": null,
      "children": []
    },
    {
      "id": "4.1.k",
      "number": "4.1.{k}",
      "title": "{csc.id} {csc.name} CSC({csc.abbr})",
      "level": 3,
      "required": true,
      "gen": "llm",
      "repeat": {"per": "csc", "order": "design_map"},
      "children": [
        {"id": "4.1.k.n", "number": "4.1.{k}.{n}", "title": "{csu.id} {csu.name} CSU({csu.design_id})", "level": 4,
         "repeat": {"per": "csu"},
         "children": [
           {"id": "4.1.k.n.1", "number": "4.1.{k}.{n}.1", "title": "설계 제한사항", "level": 5,
            "elements": [{"kind": "kv_table", "caption": "{csu.id} CSU 설계 제한사항",
                          "head": ["구 분", "내 용"],
                          "keys": ["입력조건", "오류, 예외처리", "입력에 대한 응답 및 응답시간", "메모리 사용", "데이터 전송방법", "인터럽트 처리조건"]}]},
           {"id": "4.1.k.n.2", "number": "4.1.{k}.{n}.2", "title": "함수설명", "level": 5,
            "elements": [
              {"kind": "fill_table", "caption": "{csu.id} CSU 변수·함수 목록", "columns": ["구분", "형식(반환 값)", "이 름", "기 능"]},
              {"kind": "kv_table", "repeat": {"per": "function", "select": "major"}, "caption": "{func}() 함수 내역",
               "keys": ["기능", "모함수명", "소스파일명", "입 력", "출 력", "처 리"]}
            ]}
         ]}
      ]
    }
  ],
  "appendices": [
    {"id": "A", "title": "부록A HDL로 구현되는 FPGA 기본구조 도면", "gen": "script", "not_applicable_text": "해당 없음"}
  ],
  "removed": {"guidance_paragraphs": 312, "placeholders": ["D-AAA-XXX-001", "xx", "… …"]},
  "issues": ["차례에 있으나 본문에 없는 제목: …"]
}
```

### 필드 규칙

| 필드 | 값 | 설명 |
|---|---|---|
| `gen` | `script` \| `llm` \| `mixed` \| `fixed` | 원고 생성 방식. 판단 기준은 `sdd-section-writer/references/chapter-guide-dapa-sdd.md` 1절 |
| `required` | 불리언(기본 true) | false면 원고에 없어도 V-STR-01/05를 내지 않는다 |
| `open` | 불리언(기본 false) | true면 이 절 아래에 템플릿에 없는 하위 제목을 두어도 된다(예: 함수설명 아래 함수별 제목, 식별자 부여 규칙의 세부 절). false인 절 아래 모르는 제목은 V-STR-03 |
| `repeat.per` | `csci` \| `csc` \| `csu` \| `function` \| `ieir_ext` \| `ieir_int` \| `ieir_user` \| `u` | 설계 지도의 어느 목록으로 반복하는가. 반복 절 아래의 고정 하위 절도 반복마다 있어야 한다 |
| `repeat.var` | 문자열 | 번호 자리표시 이름. 기본은 csci→`i`, csc→`k`, csu→`n`, ieir_*→`k`, u→`n` |
| `must_list` | `design_ids` \| `interface_ids` \| `interface_sub_ids` \| `u_ids` \| `requirement_ids` \| `test_ids` 배열 | 이 절(하위 포함)에 design_map의 해당 식별자가 모두 나와야 한다(V-ID-02/03). `appendices` 항목에도 쓴다 |
| `elements[].kind` | `fixed` \| `fill_table` \| `kv_table` \| `meta_table` \| `figure` \| `paragraphs` \| `code_sample` | `meta_table`은 데이터요소 표처럼 위쪽에 항목-내용 메타 행(`meta_keys`), 아래에 요소 머리행(`columns`)이 있는 표 |
| `elements[].role` | `function_list` \| `function_detail` | 변수·함수 목록 표와 함수 내역 표. 검증기가 CSU 함수 집합·반환형·모함수·소스파일을 대조한다 |
| `elements[].repeat` | `{"per": "function", "select": "major"}` | 함수마다 반복하는 표. 캡션에 `{func}`, 최소 개수는 `min` |
| `elements[].head` | 문자열 배열 | kv 표의 머리행(예: `["구 분", "내 용"]`). 없으면 머리행 없는 kv 표 |
| `columns` | 문자열 배열 | 템플릿 머리행 텍스트 **그대로**(띄어쓰기 포함). 다중 머리행은 `head_rows`에 2차원 배열로. 검증기는 표 머리행·항목 칸의 띄어쓰기 차이를 무시한다 |
| `title` | 템플릿 제목 그대로 또는 `{변수}` 틀 | 템플릿 제목을 바꾸지 않는다. `*`는 임의 문자열(예: `"{ieir.ie}(*)"` — 요소 이름은 작성자가 정함) |
| `removed.placeholders` | 문자열 배열 | 원고에 남으면 안 되는 템플릿 예시 문자열(V-STY-03) |
| `script` | `design_ids` \| `appendix_c` \| `u_list` \| `trace` \| `interface_list` \| `interface_list_ext` \| `interface_list_int` (쉼표로 여럿) | sddrun이 design_map에서 표를 만들어 골격에 넣는다(LLM은 표 앞 설명만 쓴다). 없으면 `must_list`로 정한다: requirement/test → `trace`, design_ids → `design_ids`(부록이면 `appendix_c`), interface_ids → `interface_list` + `u_list` |
| `unit` | `narrative` \| `csc_concept` \| `csu_detail` \| `interface_ext` \| `interface_int` \| `interface_user` | 이 반복 절을 어떤 작성 단위(프롬프트 틀)로 쓸지 강제한다. 없으면 `repeat.per`로 정한다(csc→csc_concept, csu→함수 목록이 있으면 csu_detail, ieir_ext→interface_ext …) |
| `guidance` | 문자열 | 이 절의 작성 지침. 없으면 `chapter-guide-dapa-sdd.md` 표의 "내용" 칸을 절 번호로 찾아 쓴다. 새 템플릿이면 여기에 적는 것이 가장 쉽다 |

`templates/dapa-sdd/template_spec.json`은 방위사업청 SW기술문서-03 SDD 템플릿을 이 형식으로 옮긴 것이다(G1 승인 완료본). `sddrun init`이 작업 폴더에 복사한다. 다른 템플릿을 쓰려면 이 파일을 복사해 고친 뒤 `sddrun init --template <파일>`로 지정한다.

자리표시: `{k}`·`{n}` 같은 번호 변수, `{csci.*}`·`{csc.*}`·`{csu.*}`(design_map 필드, 예: `{csu.design_id}`), `{ieir.ieir}`·`{ieir.name}`·`{ieir.ie}`·`{ieir.iec}`·`{ieir.iep}`·`{ieir.ii}`·`{ieir.iic}`·`{ieir.iip}`, `{u.u}`·`{u.name}`, 함수 반복 표의 `{func}`. 모르는 자리표시는 그대로 남아 제목 불일치(V-STR-10)로 드러난다.

## 2. style_map.json

```json
{
  "backend": "hwpx",
  "roles": {
    "heading1": {"style_id": 1, "para_pr_id": 12, "char_pr_id": 7, "sample": "1 개요", "source": "section0.xml p#118"},
    "heading2": {"style_id": 1, "para_pr_id": 13, "char_pr_id": 7, "sample": "1.1 적용범위", "source": "…"},
    "body": {"style_id": 2, "para_pr_id": 3, "char_pr_id": 4, "sample": "…"},
    "bullet1": {"style_id": 2, "para_pr_id": 30, "char_pr_id": 4, "prefix": "○ "},
    "bullet2": {"style_id": 2, "para_pr_id": 31, "char_pr_id": 4, "prefix": "- "},
    "note": {"style_id": 2, "para_pr_id": 32, "char_pr_id": 9, "prefix": "※ "},
    "table_caption": {"style_id": 3, "para_pr_id": 1, "char_pr_id": 3, "prefix": "표 {n}. "},
    "figure_caption": {"style_id": 3, "para_pr_id": 1, "char_pr_id": 3, "prefix": "그림 {n}. "},
    "table_head": {"style_id": 4, "para_pr_id": 4, "char_pr_id": 2, "border_fill_id": 16},
    "table_body": {"style_id": 6, "para_pr_id": 2, "char_pr_id": 1, "border_fill_id": 15},
    "table_key": {"style_id": 4, "para_pr_id": 4, "char_pr_id": 2, "border_fill_id": 16},
    "code": {"derived_from": "body", "char_pr_override": {"font": "D2Coding", "size_pt": 9}},
    "table_prototype": {"source": "section0.xml tbl#14", "note": "테두리·여백·셀 여백을 복제할 표"},
    "figure_prototype": {"source": "section0.xml pic#3"}
  },
  "inline": {"bold": {"char_pr_id": 22}, "code": {"char_pr_id": 40}}
}
```

ID 값은 예시이다. 실제 값은 템플릿에서 읽은 것만 쓴다. 템플릿에 없는 서식(예: 코드 글꼴)을 새로 정의하면 `derived_from`으로 표시하고 G1에서 사람이 확인한다.
