# HWPX 구조 요약(조립용)

HWPX는 한글의 개방형 XML 문서 형식(OWPML, KS X 6101)이다. 아래는 조립에 필요한 개요이다. **요소·속성 이름은 한글 버전에 따라 다를 수 있으므로, 구현 전에 반드시 실제 템플릿 HWPX를 풀어 확인하고, 이 문서보다 템플릿 XML을 우선한다.** 이 세트의 조립 방식이 "새로 만들지 않고 템플릿 XML을 복제"하는 이유가 이것이다.

## 1. 패키지

ZIP 파일이며 대표적인 항목은 다음과 같다.

| 항목 | 내용 |
|---|---|
| `mimetype` | 문서 종류 문자열. 다시 묶을 때 첫 항목·무압축으로 두는지 템플릿에서 확인하고 그대로 따른다 |
| `version.xml` | 형식 버전 |
| `settings.xml` | 보기 설정 등 |
| `META-INF/container.xml`, `META-INF/manifest.xml` 등 | 패키지 메타 정보 |
| `Contents/content.hpf` | 패키지 목록(OPF 형식). 본문 구역 파일, 헤더, 그림(BinData) 항목이 들어 있다 |
| `Contents/header.xml` | 문서 공통 정의: 글꼴, 테두리/배경, 글자모양, 탭, 번호, 글머리, 문단모양, 스타일 |
| `Contents/section0.xml`, `section1.xml` … | 본문(구역별) |
| `BinData/…` | 그림 원본 |
| `Preview/PrvText.txt`, `Preview/PrvImage.png` | 미리보기 |

다시 묶을 때 원칙: 템플릿의 항목 순서와 항목별 압축 방식을 그대로 따르고, 바뀐 항목만 내용을 교체하며, 추가한 그림은 BinData와 패키지 목록에 함께 넣는다.

## 2. 이름공간

문서 루트에 선언된 이름공간을 그대로 복사해 쓴다. 흔히 보이는 접두사: `hp`(문단), `hs`(구역), `hh`(헤더), `hc`(공통), `hpf`/`opf`(패키지). 버전에 따라 추가 접두사(예: 연도가 붙은 확장 이름공간)가 있을 수 있다.

## 3. 본문 요소 개요

```
<hs:sec …>
  <hp:p id="…" paraPrIDRef="…" styleIDRef="…" pageBreak="0" columnBreak="0" merged="0">
    <hp:run charPrIDRef="…">
      <hp:t>본문 텍스트</hp:t>
    </hp:run>
    <hp:linesegarray> … </hp:linesegarray>      ← 줄 배치 캐시
  </hp:p>
  <hp:p …>
    <hp:run charPrIDRef="…">
      <hp:tbl rowCnt="…" colCnt="…" borderFillIDRef="…" …>
        <hp:sz width="…" height="…" …/>
        <hp:pos …/>  <hp:outMargin …/>  <hp:inMargin …/>
        <hp:tr>
          <hp:tc borderFillIDRef="…" …>
            <hp:subList …>
              <hp:p …> … </hp:p>                 ← 셀 안 문단(여러 개 가능)
            </hp:subList>
            <hp:cellAddr colAddr="0" rowAddr="0"/>
            <hp:cellSpan colSpan="1" rowSpan="1"/>
            <hp:cellSz width="…" height="…"/>
            <hp:cellMargin …/>
          </hp:tc>
        </hp:tr>
      </hp:tbl>
    </hp:run>
  </hp:p>
</hs:sec>
```

- 문단의 서식은 ID 참조다: `paraPrIDRef`(문단모양), `styleIDRef`(스타일), run의 `charPrIDRef`(글자모양). 이 ID는 `header.xml`의 정의를 가리킨다.
- 표는 문단 안 run 안에 놓이는 개체다. 셀은 다시 문단 목록을 갖는다.
- 그림 개체는 run 안에 놓이며, 이미지 참조 ID로 패키지 목록의 BinData 항목을 가리킨다.
- 첫 구역의 첫 문단에는 구역 정의(용지·여백·쪽 번호 등)가 들어 있다. 지우지 않는다.

## 4. 텍스트 안의 특수 요소

탭, 강제 줄바꿈, 하이픈, 고정폭 빈칸 등은 `hp:t` 안의 문자로 넣지 않고 별도 요소로 표현하는 경우가 있다. 템플릿에서 탭이 들어간 문단(차례 항목 등)의 XML을 찾아 같은 표기를 쓴다.

## 5. 단위

HWPUNIT = 1/7200 인치. 1 mm ≈ 283.46. A4 폭 210 mm ≈ 59,528, 본문 폭 160 mm ≈ 45,354.

## 6. ID 규칙

- 문단·개체의 `id`는 문서 안에서 중복되지 않게 새로 매긴다(견본을 복제하면 ID도 복제되므로 반드시 바꾼다).
- 서식 ID(`…IDRef`)는 템플릿 `header.xml`에 있는 것만 참조한다. 새 서식이 꼭 필요하면 `header.xml`의 해당 목록에 항목을 추가하고 개수 속성(있다면)을 갱신한다. 이 경우 G1에서 사람 확인을 받는다.

## 7. 첫 구현 때의 시험 순서

1. 템플릿 HWPX를 풀었다가 그대로 다시 묶어 한글에서 열리는지(왕복 시험)
2. 본문에 문단 하나 추가
3. 표 하나(2×2) 복제·추가, 이어서 병합이 있는 표
4. 그림 하나 추가
5. 원고 한 장(CSU 하나 분량) 조립

각 단계마다 한글에서 열어 확인한다. 이 순서를 건너뛰면 "열리지 않는 파일"의 원인을 찾기 어렵다.
