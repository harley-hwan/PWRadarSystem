# HWPX 구조 요약(조립용)

HWPX는 한글의 개방형 XML 문서 형식(OWPML, KS X 6101)이다. 아래는 sddgen의 HWPX 조립기(`tools/sddgen/HwpxWriter.cs`, `HwpxHeader.cs`)가 따르는 규칙이다. 요소·속성 이름과 순서는 한글이 저장한 파일과 공개 구현(neolord0/hwpxlib, hwp2hwpx, python-hwpx)에서 확인한 것이다. 한글 버전이 바뀌어 열리지 않으면 그 버전으로 저장한 HWPX를 풀어 이 문서와 비교한다.

## 1. 패키지

ZIP 파일이다.

| 항목 | 내용 | sddgen |
|---|---|---|
| `mimetype` | `application/hwp+zip`(줄바꿈 없음) | 첫 항목, 압축 없음 |
| `version.xml` | `hv:HCFVersion`(속성 이름 `tagetApplication`은 원래 철자) | |
| `Contents/header.xml` | 문서 공통 정의(2절) | |
| `Contents/section0.xml`, `section1.xml` | 본문 구역. 구역 0 = 앞부분, 구역 1 = 본문 | |
| `BinData/imageN.png` | 그림 원본 | 압축 없음 |
| `settings.xml` | 커서 위치 등 | |
| `Preview/PrvText.txt` | 미리보기 글(앞 1,024자) | 미리보기 그림은 넣지 않음(없어도 열림) |
| `META-INF/container.xml` | 루트 파일 목록(content.hpf, PrvText, container.rdf) | |
| `META-INF/manifest.xml` | 빈 목록 | |
| `META-INF/container.rdf` | 헤더·구역 파일 종류 | |
| `Contents/content.hpf` | 패키지 목록(OPF). manifest의 id: `header`, `section0`…, `settings`, `imageN` | 그림 항목에 `isEmbeded="1"`(철자 그대로) 필수 |

## 2. header.xml

```
hh:head version="1.4" secCnt="구역 수"
  hh:beginNum
  hh:refList
    hh:fontfaces itemCnt="7"   → hh:fontface lang=HANGUL|LATIN|HANJA|JAPANESE|OTHER|SYMBOL|USER fontCnt → hh:font id face type isEmbedded
    hh:borderFills             → hh:borderFill id(1부터) … slash, backSlash, left/right/top/bottomBorder, diagonal, hc:fillBrush
    hh:charProperties          → hh:charPr id height textColor shadeColor useFontSpace useKerning symMark borderFillIDRef
                                   fontRef ratio spacing relSz offset [italic] [bold] underline strikeout outline shadow …
    hh:tabProperties           → hh:tabPr id autoTabLeft autoTabRight [hp:switch(case: tabItem pos, default: pos×2)]
    hh:numberings, hh:bullets  → id 1부터
    hh:paraProperties          → hh:paraPr: align, heading, breakSetting, autoSpacing, hp:switch(margin+lineSpacing), border
    hh:styles                  → hh:style id type name engName paraPrIDRef charPrIDRef nextStyleIDRef langID lockForm
  hh:compatibleDocument, hh:docOption, hh:trackchageConfig(철자 그대로)
```

- **ID는 목록 안의 위치**다(글자 모양 0부터, 테두리 1부터). 한글은 id 값보다 위치로 찾는 경우가 있으므로 항상 위치 순서대로 매긴다.
- `itemCnt`, `fontCnt`는 실제 개수와 같아야 한다(`sddgen validate`가 검사).
- 문단 여백(`hh:margin`의 `hc:intent`·`left`·`right`·`prev`·`next`): `hp:case`(HwpUnitChar) 갈래에는 HWPUNIT 값, `hp:default` 갈래에는 그 2배. HWP 바이너리의 원값이 홀수이면 글자 단위(`unit="CHAR"`, 값 = (원값−1)/2). `intent`가 음수면 내어쓰기.
- 탭 위치는 문단 왼쪽 여백이 아니라 **편집 영역 왼쪽 끝**에서 잰다(DAPA 템플릿 차례 문단: 왼쪽 여백 15~85pt가 모두 같은 오른쪽 탭 43,500을 씀).

### HWP 5.0 → HWPX 변환 규칙(hwp2hwpx와 같게)

| 대상 | 규칙 |
|---|---|
| 색 | COLORREF(0x00BBGGRR) → `#RRGGBB`, 0xFFFFFFFF → `none` |
| 테두리 선 종류 | 0 NONE, 1 SOLID, 2 DOT, 3 DASH, 4 DASH_DOT, 5 DASH_DOT_DOT, 6 LONG_DASH, 7 CIRCLE, 8 DOUBLE_SLIM, 9 SLIM_THICK, 10 THICK_SLIM, 11 SLIM_THICK_SLIM |
| 테두리 굵기 | 0.1, 0.12, 0.15, 0.2, 0.25, 0.3, 0.4, 0.5, 0.6, 0.7, 1.0, 1.5, 2.0, 3.0, 4.0, 5.0 mm |
| 테두리 0번 참조 | 글자·문단 모양 중 하나라도 테두리 0번을 가리키면 기본 테두리(선 없음)를 1번에 넣고 템플릿 테두리를 2번부터 민다 |
| 문단 정렬 | 0 JUSTIFY, 1 LEFT, 2 RIGHT, 3 CENTER, 4 DISTRIBUTE, 5 DISTRIBUTE_SPACE |
| 줄 간격 | 종류 0 PERCENT, 1 FIXED, 2 BETWEEN_LINES, 3 AT_LEAST. 값은 5.0.2.5 이상이면 새 필드 |
| 글꼴 묶음 | ID_MAPPINGS의 언어별 글꼴 수대로 FACE_NAME 레코드를 차례로 나눔 |
| 스타일 종류 | 속성 하위 3비트 1 = CHAR, 그 밖 PARA |

## 3. 본문 구역

```
hs:sec
  hp:p id paraPrIDRef styleIDRef pageBreak columnBreak merged         ← 구역의 첫 문단
    hp:run charPrIDRef
      hp:secPr …(용지 hp:pagePr landscape="WIDELY"=세로, hp:margin, 각주·미주, 쪽 테두리 3개, hp:startNum page="1"이면 쪽 번호 1부터)
      hp:ctrl > hp:colPr                                             ← 단 정의: 첫 문단 첫 run에 반드시
      hp:ctrl > hp:header / hp:footer > hp:subList > hp:p …          ← 머리말·꼬리말(본문 구역만)
    hp:run charPrIDRef > hp:t 제목 글자 …
  hp:p … > hp:run > hp:t 글자<hp:tab/>글자</hp:t>
  hp:p pageBreak="1" …                                                 ← 쪽 나누기
  hp:p … > hp:run > hp:tbl … <hp:t/>                                   ← 표(5절)
  hp:p … > hp:run > hp:pic … <hp:t/>                                   ← 그림(6절)
```

- 쪽 번호: 꼬리말 문단 안에서 run 하나를 `hp:ctrl > hp:autoNum num="1" numType="PAGE" > hp:autoNumFormat type="DIGIT"`로 둔다.
- 탭은 `hp:t` 안의 `<hp:tab/>`. run에 바로 두면 한글이 버린다.
- 줄 배치 캐시(`hp:linesegarray`)는 넣지 않는다. 한글이 열 때 다시 계산한다.
- XML에 쓸 수 없는 문자(U+0000~0008, 000B, 000C, 000E~001F, FFFE, FFFF)는 지운다.

## 4. 표

```
hp:tbl id zOrder numberingType="TABLE" textWrap="TOP_AND_BOTTOM" textFlow="BOTH_SIDES" lock dropcapstyle pageBreak="CELL" repeatHeader rowCnt colCnt cellSpacing borderFillIDRef noAdjust
  hp:sz width height …   hp:pos treatAsChar="0" vertRelTo="PARA" horzRelTo="COLUMN" horzAlign="CENTER" …   hp:outMargin   hp:inMargin
  hp:tr
    hp:tc header="1이면 머리행" borderFillIDRef
      hp:subList vertAlign="CENTER" … > hp:p …
      hp:cellAddr colAddr rowAddr   hp:cellSpan colSpan rowSpan   hp:cellSz width height   hp:cellMargin
```

- 병합에 덮인 칸은 쓰지 않는다(행마다 `hp:tc` 수가 달라진다).
- 머리행 반복은 `repeatHeader="1"`과 머리행 칸의 `header="1"`이 둘 다 있어야 한다.

## 5. 그림

```
hp:pic id zOrder numberingType="PICTURE" textWrap="TOP_AND_BOTTOM" … instid reverse
  hp:offset  hp:orgSz  hp:curSz  hp:flip  hp:rotationInfo  hp:renderingInfo(hc:transMatrix, scaMatrix, rotMatrix)
  hp:imgRect(hc:pt0~pt3)  hp:imgClip  hp:inMargin  hp:imgDim  hc:img binaryItemIDRef="imageN"  hp:effects
  hp:sz  hp:pos treatAsChar="1" …  hp:outMargin
```

- `imgDim`·`imgClip`은 원본 픽셀 × 75, `orgSz`·`curSz`·`sz`·`imgRect`는 표시 크기(HWPUNIT).

## 6. 단위

HWPUNIT = 1/7200 인치. 1 mm ≈ 283.46, 1 pt = 100, 1 twip = 5. A4 폭 210 mm = 59,528. DAPA 템플릿 본문 폭 155 mm(210 − 25 − 25 − 제본 5) = 43,937.

## 7. 새 템플릿·새 한글 버전에서 처음 쓸 때

1. `sddgen styles <템플릿.hwp>` → `style_map.txt`의 역할별 스타일 확인
2. 작은 원고(order.txt 한두 줄)로 `--format hwpx` 조립 → `sddgen validate` → 한글에서 열기
3. 표(병합 포함)·그림·코드·글머리가 든 장 하나 → 한글에서 확인
4. 전체 조립 → `sdd.cmd hwp -Pdf` → SKILL.md 7절 점검

열리지 않으면 2단계 크기로 줄여 이분 탐색한다.
