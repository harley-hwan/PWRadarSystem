### 4.1.11 U3 GUI 프레임워크 CSC(GUI)
U3 CSC는 외부 GUI 툴킷 없이 C 런타임과 libm만으로 운용 콘솔의 조작 요소와 그래픽을 구현한다. 계층 관계는 U31(위젯) → U32(렌더러) → U33(글꼴·테마 상수)의 단방향이며, U31은 U4의 공통 인터페이스(`ui_platform.h`)에서 이벤트·키 코드·커서 형식만 가져온다. U4 이외의 운영체제 의존 코드가 없으므로 Windows와 Linux 빌드는 같은 프레임버퍼 내용을 만든다.
U3이 제공하는 내부 인터페이스는 즉시모드 GUI 문맥 `UI_Context`(D-PWR-IEIR-012)이며, U4가 공급하는 UI 이벤트 큐(D-PWR-IEIR-011)의 `UI_Event`를 입력으로 받는다. 위젯·그리기 함수는 모두 UI 주 스레드에서 U12 `app_step()`의 프레임 처리 안에서만 호출된다.
표: U3 CSC 구성 {w=12,13,21,22,32}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| U31 즉시모드 위젯 | D-PWR-SFR-026 | PWRadarUI/src/ui_widget.c<br>ui_widget.h | UI_Context, UI_TableColumn, UI_TableState, UI_Stack | FNV-1a ID 기반 즉시모드 컨트롤(버튼·토글·체크박스·라디오·슬라이더·숫자 편집·콤보·탭·스크롤바·분할바·그룹·표), 팝업 지연 처리, 세로 배치 도우미 |
| U32 소프트웨어 렌더러 | D-PWR-SFR-027 | PWRadarUI/src/ui_gfx.c<br>ui_gfx.h | UI_Canvas, UI_Rect, UI_Color, UI_Marker, UI_Align | 커버리지 기반 안티에일리어싱 선·다각형·원·호·둥근 사각형·마커, 클리핑 스택, 알파 혼합, UTF-8 문자열, 팔레트 필드 블릿 |
| U33 글꼴 데이터 | D-PWR-ETR-003 | PWRadarUI/src/ui_font_data.c(생성물)<br>ui_font.h, ui_theme.h<br>tools/gen_font.py | UI_Font, UI_Glyph, UI_FontId, ui_fonts[4] | 글꼴 4종 8비트 알파 아틀라스·글리프 계량값, 테마 색상 46종·치수 10종 |
#### 4.1.11.1 U31 즉시모드 위젯 CSU(D-PWR-SFR-026)
##### 4.1.11.1.1 설계 제한사항
**즉시모드와 안정 ID.** 위젯은 그리기와 상호작용 결과 반환을 동시에 하는 함수 호출이며, 프레임 사이에 유지해야 하는 소량의 상태(hot·active·focus 위젯, 편집 중 문자열, 열린 드롭다운)만 `UI_Context`에 해시 ID로 보관한다. 화면 배치가 매 프레임 현재 설정값으로 다시 계산되는 콘솔에서는 유지형 위젯 트리보다 훨씬 적은 장치로 충분하고, 표시값이 자료와 어긋날 수 없다(`ui_widget.h` 주석). ID는 라벨 문자열의 32비트 FNV-1a 해시에 색인을 섞어 만들며, 0은 "없음"으로 예약되어 있어 결과가 0이면 1로 바꾼다.
$$ h₀ = 2166136261,   h ← (h ⊕ b)·16777619  (mod 2³², 라벨의 각 바이트 b)
$$ h ← (h ⊕ (index + 0x9E3779B9))·16777619,   ID = h (h = 0이면 1)
복합 위젯은 하위 요소 ID를 같은 방식으로 파생한다. 탭은 `ui_id("##tab", id ⊕ i)`, 표 머리는 `ui_id("##thdr", id ⊕ 131·i)`, 표 행은 `ui_id("##trow", id ⊕ 7919·row)`, 표 스크롤바는 `ui_id("##tsb", id)`를 사용한다.
**상호작용 판정.** 공통 함수 `ui_behave()`는 다음 규칙으로 0(대기)·1(hot)·2(누름 유지)·3(클릭)을 반환한다. 적중(hit)은 팝업이 닫혀 있고, 포인터가 창 안에 있으며, 좌표가 (위젯 사각형 ∩ 현재 클립) 안일 때 성립한다. 클립을 적용하므로 표·목록에서 잘린 부분은 클릭되지 않는다.
○ active = 이 위젯: 포인터 점유(`mouse_captured`) 표시 후 2를 반환한다. 왼쪽 버튼을 놓으면 안에서 놓았을 때만 3을 반환하고 active를 해제한다. 밖에서 놓으면 클릭이 취소된다.
○ active 없음이고 적중: `hot_next`에 ID를 기록하고 1을 반환한다. 이 프레임에 왼쪽 버튼이 눌렸으면 active·focus를 이 ID로 두고 2를 반환한다.
○ `ui_frame_begin()`은 직전 프레임의 `hot_next`를 `hot`으로 교대하고, `ui_frame_end()`는 세 버튼이 모두 놓였으면 active를 해제하여, 누른 채 사라진 위젯이 포인터를 영구 점유하지 않게 한다.
**입력 누적.** `ui_ctx_event()`는 이동(좌표·수정키, 창 안 표시), 이탈(창 밖 표시), 누름(버튼 상태·눌림 표시·누른 위치, wheel = 2이면 더블클릭 표시), 놓음, 휠(누적), 키 누름(최대 16개 큐), 문자(최대 16개 큐)를 누적한다. 키 놓음·크기 변경·종료 이벤트는 무시하며, 종료는 U12가 직접 처리한다. 1프레임용 상태(눌림·놓임·더블클릭·휠·키·문자 큐)는 `ui_frame_end()`에서 지운다.
**슬라이더.** 라벨 폭 min(104, w/3), 값 표시 폭 min(72, w/4), 트랙 높이 6 px이며 판정 영역은 트랙 좌우로 8 px씩 넓힌다. 좁은 도구막대에 놓여도 트랙이 남도록 라벨·값 여백을 컨트롤 폭의 비율로 제한한 것이다(주석). 끌기 중에는 포인터 x를 정규화 위치 t로 바꾸어 값을 절대 지정한다. log_scale이 1이고 lo, hi > 0이면 로그 사상을 쓰며(오경보확률·전력 조절용), 아니면 선형이다. focus 상태에서 ←/→ 키는 선형은 (hi − lo)/100, 로그는 정규화 위치 0.01만큼 조정한다. 정수 슬라이더는 반올림 값이 바뀔 때만 변경을 보고하여, 한 정수 구간 안의 끌기가 호출자의 재구성 경로를 매 프레임 자극하지 않게 한다.
$$ t = ln(v/lo) / ln(hi/lo),   v = lo·(hi/lo)^t   (로그 눈금)
$$ t = (v − lo) / (hi − lo),   v = lo + (hi − lo)·t   (선형 눈금, t ∈ [0, 1])
**숫자 편집.** 상자 안을 누르면 현재 값을 형식 문자열(기본 "%.6g")로 편집 버퍼에 옮겨 편집을 시작한다. 허용 문자는 ASCII 0~9, '.', '-', '+', 'e', 'E'이고 버퍼는 63자(`UI_EDIT_CAP` = 64, NUL 포함)이다. Backspace·Delete·←·→·Home·End로 편집하고 Esc는 취소(원래 값 유지)한다. Enter는 해석에 성공하면 [lo, hi]로 포화하여 확정하고, 실패하면 오류 표시만 한다. 상자 밖을 누르면 확정하되 해석 불가 값은 버린다. 해석은 `strtod` 후 뒤따르는 공백·탭만 허용하고 그 밖의 문자와 NaN은 거부한다. 해석 불가 상태에서는 적색 배경(`UI_C_EDIT_BG_BAD`)으로 표시하고, 커서는 1.6 Hz 주기 중 60% 구간에 표시한다(주석: 작업자가 지켜보는 화면에서 산만하지 않게 "입력 대기"로 읽히는 속도). U12는 편집 중(`edit_id` ≠ 0)에는 단축키를 무시하고, 지연 재구성도 active와 edit_id가 모두 0일 때만 수행한다.
**콤보와 지연 팝업.** 팝업이 없을 때 콤보 상자를 클릭하면 팝업을 연다. 목록 행 높이는 24 px(`UI_M_ROW_H`), 최대 표시 행 수는 40(`UI_POPUP_MAX_ROWS`)이며 높이는 캔버스 높이 − 16 이하로 제한한다. 아래 공간이 부족하면 상자 위로 뒤집어 띄우고, 현재 선택이 보이도록 초기 스크롤을 잡는다. 팝업 입력은 다음 프레임부터 `ui_frame_begin()`에서 직전 기하로 먼저 처리한다. 휠은 1눈금당 2행 스크롤, 행 위 클릭은 선택 후 닫기, 밖 클릭과 Esc는 닫기, Enter는 hover 행 확정 후 닫기(현재 값과 같으면 변경 없음), ↑/↓는 즉시 선택 변경이다. 처리 후 왼쪽 누름·놓음과 키 큐를 비워 입력을 독점한다. 선택값은 호출자 포인터가 아니라 문맥의 `popup_sel`에 보관하고, 콤보가 현재 프레임에 넘긴 새 포인터로 커밋한다. 콤보의 `sel`은 그 프레임에서만 유효한 패널 스택 변수를 가리키는 경우가 많기 때문이다. 닫힌 프레임에는 소유 콤보를 위치가 아닌 ID(`popup_closed`)로 기억하여, 같은 위치를 공유하는 두 위젯을 혼동하지 않는다. 팝업은 `ui_frame_end()`에서 클립을 해제한 뒤 그림자(알파 110)·목록면·테두리 순으로 그리고, 현재 선택 행 오른쪽에 "●"(U+25CF)를 표시한다.
**탭·스크롤바·분할바.** 탭 폭은 글자 폭 + 2·8 + 6 px이며 선택 탭 상단에 2 px 강조선을 그린다. 스크롤바 썸 높이는 h·view/content(최소 18 px, 최대 h)이고, 끌기 중에는 포인터 y를 썸 중앙으로 하는 절대 위치로 offset을 정한다. content ≤ view이면 offset을 0으로 둔다. 분할바는 판정 영역을 손잡이 양쪽으로 2 px씩 넓히고, 끌기 중 포인터 이동량을 전체 길이로 나누어 비율에 더한다.
$$ f ← clamp(f + Δx / total_px, lo, hi)   (세로 분할바, total_px > 1일 때만 적용, 가로 분할바는 Δy)
**데이터 표.** 머리 높이 22 px, 행 높이 `st->row_h`(0이면 20 px), 세로 스크롤바 폭 12 px이다. 폭이 지정된 열을 먼저 배치하고 폭 0인 열들이 남은 폭을 균등 분할한다(열당 최소 40 px). 휠 1눈금당 3행 스크롤하며 보이는 행(scroll/row_h부터 (scroll + 본문 높이)/row_h + 1까지)만 셀 콜백을 호출해 그린다. 홀수 행은 알파 8의 흰색으로 줄무늬를 넣는다. 셀 문자열은 128바이트 버퍼로 받고, 콜백이 전경색을 바꿀 수 있다. 머리 클릭은 같은 열이면 정렬 방향을 반전하고 다른 열이면 오름차순으로 지정하며 화살표 표지를 그린다.
**알려진 제한사항(기준선 v1.0.0).**
○ 분할바는 `total_px > 1` 조건에서만 이동한다(`ui_widget.c`:961, 991). U12는 오른쪽 분할바의 끌기 방향을 뒤집으려고 전체 길이에 −W를 넘기므로(`ui_app.c`:2238~2240) 조건을 통과하지 못해 분할바가 움직이지 않는다. 분석 단계 결함 4(오른쪽 분할바 고정)의 직접 원인은 이 계약 불일치이다.
○ `ui_table()`은 머리 클릭 시 `sort_col`·`sort_dir` 상태와 표지만 갱신하고 행을 재배열하지 않는다. 정렬은 호출자의 셀 콜백이 행 색인을 정렬 순서로 사상하여 구현해야 하며, U14가 이를 반영하지 않는 것이 결함 4(정렬 표시만 변경)의 원인이다. 또한 헤더 주석은 "선택 또는 정렬 변경 시 1 반환"이라 하나, 구현은 스크롤바 끌기로 offset이 바뀌어도 1을 반환한다.
○ 숫자 편집 중인 필드보다 프레임 안에서 먼저 호출되는 다른 숫자 편집 필드를 누르면, 앞 필드가 `edit_id`를 먼저 가져가고 뒤 필드는 진입 시점의 `edit_id`로 편집 여부를 판정하므로 "밖 클릭 확정" 조건을 만족하지 못한다. 그 결과 입력 중이던 값이 확정되지 않고 버려진다(`ui_widget.c`:530, 538~546). 현재 숫자 편집 필드는 U13 `app_panel_waveform()`에서만 사용된다.
○ focus는 다른 위젯을 누를 때까지 유지된다. 포커스된 체크박스는 Space 키로 토글되는데(`ui_widget.c`:324), U12 `app_hotkeys()`도 같은 키 큐의 Space를 실행/일시정지로 처리하므로(`ui_app.c`:1988) 한 번의 입력이 두 동작을 일으킬 수 있다. 포커스된 슬라이더의 ←/→ 키도 같은 방식으로 함께 소비된다.
○ 32비트 ID 충돌을 검출하지 않는다. 같은 라벨·색인으로 두 위젯을 만들면 상태를 공유한다.
○ 프레임당 키·문자 입력은 각 16개를 넘으면 버린다.
표: U31 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 프레임마다 ui_ctx_event()(이벤트별) → ui_frame_begin() → 위젯 호출 → ui_frame_end() 순서 준수<br>○ 위젯 ID는 프레임 간 안정되고 0이 아닐 것(ui_id() 사용)<br>○ 값 포인터(on, v, sel, frac, offset, st)는 NULL이 아닐 것<br>○ 콤보 항목 콜백·사용자 포인터는 팝업이 열려 있는 동안 유효할 것<br>○ 로그 슬라이더는 lo > 0, hi > 0(아니면 선형 동작) |
| 오류, 예외처리 | ○ 값은 [lo, hi]로 포화(슬라이더·숫자 편집·분할바)<br>○ 숫자 편집: 해석 불가·NaN은 적색 표시, Enter 시 미확정, 밖 클릭 시 폐기, Esc는 취소<br>○ 콤보: 선택 색인이 [0, count) 밖이면 빈 문자열 표시·커밋 안 함<br>○ 키·문자 큐 16개 초과분 폐기<br>○ 버튼이 모두 놓이면 active 해제(사라진 위젯의 포인터 점유 복구)<br>○ ui_table: cols NULL·n_cols ≤ 0이면 무동작 |
| 입력에 대한 응답 및 응답시간 | ○ 입력은 같은 프레임 안에서 위젯 반환값과 호출자 변수에 즉시 반영(U12 페이싱 1/60 s, 약 16.7 ms 주기)<br>○ hot 강조는 판정한 프레임에 즉시 그려지며, 문맥의 hot 필드는 1프레임 지연<br>○ 팝업 입력은 열린 다음 프레임부터 직전 프레임 기하로 처리<br>○ 슬라이더 키보드 조정 1회 1%, 커서 깜빡임 1.6 Hz |
| 메모리 사용 | ○ 동적 할당 없음<br>○ UI_Context 1개(U12 App 구조체에 내장): 캔버스·클립 스택 32단, 편집 버퍼 64바이트, 키·문자 큐 각 16<br>○ 스택 버퍼: 슬라이더 값 문자열 48바이트, 숫자 편집 표시 64바이트, 표 셀 128바이트 |
| 데이터 전송방법 | ○ 이벤트는 UI_Event 값으로 문맥에 누적<br>○ 위젯 값은 호출자 포인터로 직접 갱신하고 반환값(0/1)으로 변경 통지<br>○ 콤보 선택은 문맥의 popup_sel을 거쳐 현재 프레임 포인터로 커밋<br>○ 표 셀·콤보 항목 문자열은 콜백(UI_TableCellFn, UI_ItemFn)으로 수신 |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트·시그널 처리 없음<br>○ 윈도우 시스템의 비동기 입력은 U4가 이벤트 큐로 직렬화하여 프레임 경계에서 UI 주 스레드로 전달하므로, 위젯 계층은 단일 스레드에서 동기적으로만 동작 |
##### 4.1.11.1.2 함수설명
표: U31 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct UI_Context | UI_Context | 즉시모드 GUI 문맥(캔버스, 포인터·키·문자 입력, hot·active·focus·hot_next, 커서, 편집 상태, 팝업 상태, 시각) |
| ^^ | int32_t[3]·int | down, pressed, released, double_click, wheel | 버튼 유지·눌림·놓임, 더블클릭, 휠 누적 |
| ^^ | int32_t[16], uint32_t[16] | keys, text | 프레임당 키 코드·문자 큐 |
| ^^ | char[64], int32_t, uint32_t, int | edit, edit_len, edit_caret, edit_id, edit_bad | 숫자 편집 버퍼·길이·커서·대상 ID·오류 표시 |
| ^^ | uint32_t, UI_Rect, int32_t, UI_ItemFn, void*, int | popup_id, popup_closed, popup_rect, popup_count, popup_sel, popup_hover, popup_scroll, popup_items, popup_user, popup_changed | 드롭다운 팝업 상태(소유 ID, 닫힌 소유자, 기하, 선택·hover·스크롤, 항목 콜백, 변경 표시) |
| ^^ | struct | UI_TableColumn, UI_TableState | 표 열 정의(제목·폭·정렬·글꼴), 표 상태(scroll, selected, sort_col, sort_dir, row_h) |
| ^^ | struct | UI_Stack | 세로 배치 도우미(영역, 현재 y, 간격) |
| ^^ | typedef | UI_ItemFn, UI_TableCellFn | 콤보 항목 문자열 콜백, 표 셀 문자열·색 콜백 |
| ^^ | #define | UI_MAX_TEXT_QUEUE, UI_MAX_KEY_QUEUE, UI_EDIT_CAP, UI_POPUP_MAX_ROWS | 16, 16, 64, 40 |
| 함수 | uint32_t | ui_id() | 라벨·색인 FNV-1a 해시 ID 생성 |
| ^^ | void | ui_ctx_init() | 문맥 0 초기화, 화살표 커서, 팝업 선택 −1 |
| ^^ | void | ui_ctx_event() | 플랫폼 이벤트 1건을 문맥에 누적 |
| ^^ | void | ui_frame_begin() | 캔버스 바인딩, dt·포인터 이동량 계산, hot 교대, 팝업 입력 선처리 |
| ^^ | void | ui_frame_end() | 팝업 그리기, 1프레임 입력 초기화, active 해제 |
| ^^ | int | ui_popup_open() | 팝업 개방 여부 반환 |
| ^^ | static int | ui_hit() | 팝업·창 이탈·클립 고려 적중 판정 |
| ^^ | static int | ui_behave() | hot·active·focus 상태 기계, 0~3 반환 |
| ^^ | static int | ui_key_pressed() | 이 프레임 키 큐에 특정 키 존재 여부 |
| ^^ | void / UI_Rect | ui_panel(), ui_group(), ui_label(), ui_label_dim(), ui_readout(), ui_separator() | 패널·그룹 상자(내부 영역 반환)·라벨·흐린 라벨·판독값 행·구분선 그리기 |
| ^^ | static void | ui_draw_button_face() | 상태별 버튼 면(그라디언트·둥근 테두리) 그리기 |
| ^^ | int | ui_button(), ui_button_accent() | 버튼, 강조색 버튼(클릭 시 1) |
| ^^ | int | ui_toggle(), ui_checkbox(), ui_radio() | 토글 버튼, 체크박스(Space 토글), 라디오 버튼 |
| ^^ | static double | ui_slider_to_norm(), ui_slider_from_norm() | 값 ↔ 정규화 위치 사상(선형·로그) |
| ^^ | int | ui_slider(), ui_slider_int() | 실수 슬라이더(로그 눈금 선택), 정수 슬라이더 |
| ^^ | static void, static int | ui_edit_start(), ui_edit_parse() | 편집 시작(버퍼 적재), 숫자 문자열 해석 |
| ^^ | int | ui_edit_double() | 숫자 편집 필드 |
| ^^ | static void | ui_popup_input(), ui_popup_draw() | 팝업 입력 선처리, 팝업 최상위 그리기 |
| ^^ | int | ui_combo() | 콤보(드롭다운) 상자와 선택 커밋 |
| ^^ | int | ui_tabs() | 탭 막대 |
| ^^ | int | ui_scrollbar() | 세로 스크롤바 |
| ^^ | int | ui_splitter_v(), ui_splitter_h() | 세로·가로 분할바 비율 끌기 |
| ^^ | int | ui_table() | 데이터 표(선택·스크롤·머리 정렬 상태) |
| ^^ | void / UI_Rect / int32_t | ui_stack_begin(), ui_stack_row(), ui_stack_row_split(), ui_stack_remaining() | 세로 배치 시작, 행 배정, 행 n등분, 남은 높이 |
###### 4.1.11.1.2.1 ui_behave()
표: ui_behave() 함수 내역 {kv w=16,84}
| 기능 | 위젯 사각형에 대한 hot·active·focus 상태 기계를 수행하고 상호작용 상태를 반환 |
| 모함수명 | ui_button(), ui_button_accent(), ui_toggle(), ui_checkbox(), ui_radio(), ui_slider(), ui_combo(), ui_tabs(), ui_scrollbar(), ui_splitter_v(), ui_splitter_h(), ui_table() |
| 소스파일명 | PWRadarUI/src/ui_widget.c |
| 입 력 | UI_Context* c, uint32_t id(위젯 ID), UI_Rect r(판정 영역) |
| 출 력 | int 0(대기), 1(hot), 2(누름 유지), 3(안에서 놓음 = 클릭), c의 active·focus·hot_next·mouse_captured 갱신 |
| 처 리 | 1 ui_hit()로 적중 여부를 구한다(팝업 개방 시 거짓, 창 밖이면 거짓, (r ∩ 클립)에 포인터 포함 시 참).<br>2 c->active가 id이면 mouse_captured = 1, 결과 2로 둔다.<br>  2.1 이 프레임에 왼쪽 버튼이 놓였으면 적중일 때 결과 3으로 하고 active를 0으로 해제한다.<br>3 그렇지 않고 적중이며 active가 없으면 hot_next = id, 결과 1로 둔다.<br>  3.1 이 프레임에 왼쪽 버튼이 눌렸으면 active = focus = id, 결과 2로 둔다.<br>4 결과를 반환한다. |
active가 다른 위젯에 있으면 포인터가 지나가도 hot이 되지 않으므로, 끌기 중 다른 위젯이 반응하지 않는다. 클릭을 놓는 시점(3)에 확정하므로 누른 채 밖으로 나가 놓으면 동작이 취소된다.
###### 4.1.11.1.2.2 ui_slider()
표: ui_slider() 함수 내역 {kv w=16,84}
| 기능 | 라벨·값 표시가 있는 가로 슬라이더(선형·로그 눈금) |
| 모함수명 | ui_slider_int(), app_draw_toolbar(), app_panel_waveform(), app_panel_process(), app_panel_detect(), app_panel_track(), app_panel_scenario(), app_panel_display() |
| 소스파일명 | PWRadarUI/src/ui_widget.c |
| 입 력 | UI_Context* c, uint32_t id, UI_Rect r, const char* label, double* v, double lo, double hi, const char* fmt(값 형식, NULL이면 "%.3g"), int log_scale |
| 출 력 | int 변경 시 1, *v 갱신 |
| 처 리 | 1 라벨 폭 = min(104, r.w/3)(라벨 없으면 0), 값 폭 = min(72, r.w/4)로 트랙(높이 6 px)을 배치한다.<br>2 트랙 좌우 8 px 확장 영역으로 ui_behave()를 호출한다.<br>3 상태가 2 이상이면 t = (포인터 x − 트랙 x)/트랙 폭을 ui_slider_from_norm()으로 값으로 바꾸어 달라졌으면 기록한다.<br>4 focus가 이 위젯이면 ←/→ 키로 선형 (hi − lo)/100 또는 로그 정규화 ±0.01만큼 조정한다.<br>5 *v를 [lo, hi]로 포화하고 정규화 위치 t를 다시 구한다.<br>6 라벨, 홈, 채움 막대, 손잡이(상태별 반지름·색), 값 문자열을 그린다.<br>7 변경 여부를 반환한다. |
값을 포인터 위치로 절대 지정하므로 손잡이를 잡지 않고 트랙을 눌러도 해당 위치로 이동한다. 로그 눈금은 오경보확률처럼 여러 자릿수에 걸친 값을 일정한 조작감으로 다루기 위한 것이다.
###### 4.1.11.1.2.3 ui_edit_double()
표: ui_edit_double() 함수 내역 {kv w=16,84}
| 기능 | 숫자 텍스트 편집 필드(Enter·밖 클릭 확정, Esc 취소, 해석 불가 시 적색 표시) |
| 모함수명 | app_panel_waveform() |
| 소스파일명 | PWRadarUI/src/ui_widget.c |
| 입 력 | UI_Context* c, uint32_t id, UI_Rect r, const char* label, double* v, double lo, double hi, const char* fmt(NULL이면 "%.6g") |
| 출 력 | int 확정으로 값이 바뀌면 1, *v 갱신, c의 편집 상태 갱신 |
| 처 리 | 1 라벨 폭 = min(104, r.w/2)로 상자(높이 22 px)를 배치하고, 상자 적중과 편집 중 여부(edit_id = id)를 구한다.<br>2 적중이면 hot_next·텍스트 커서를 지정하고, 왼쪽 누름이며 편집 중이 아니면 현재 값을 형식화하여 ui_edit_start()로 편집을 시작하고 focus를 둔다.<br>3 적중이 아니고 왼쪽 누름이며 편집 중이면, 해석 성공 시 [lo, hi]로 포화하여 확정하고 edit_id를 해제한다.<br>4 편집 중이면 문자 큐에서 허용 문자를 커서 위치에 삽입하고(최대 63자), 키 큐로 Backspace·Delete·←·→·Home·End·Esc(취소)·Enter(해석 성공 시 확정, 실패 시 오류 표시)를 처리한 뒤 오류 표시를 다시 계산한다.<br>5 라벨, 상자(오류 시 적색), 테두리(편집 중 강조)를 그리고, 편집 중이면 버퍼를, 아니면 형식화한 값을 상자 안에 클립하여 그린다.<br>6 편집 중이면 커서 앞 문자열 폭에 1.6 Hz로 깜빡이는 세로 커서를 그린다. |
값 확정을 Enter와 밖 클릭에 모두 연결한 것은 스프레드시트에 익숙한 작업자의 기대에 맞추기 위함이다(주석). 3단계는 함수 진입 시 판정한 편집 여부를 사용하므로, 앞서 호출된 다른 편집 필드가 같은 프레임에 edit_id를 가져가면 확정되지 않는 제한이 있다(알려진 제한사항).
###### 4.1.11.1.2.4 ui_combo()
표: ui_combo() 함수 내역 {kv w=16,84}
| 기능 | 드롭다운 상자를 그리고 팝업을 열며, 팝업에서 바뀐 선택을 현재 프레임 포인터로 커밋 |
| 모함수명 | app_draw_toolbar(), app_panel_process(), app_panel_detect(), app_panel_track(), app_panel_scenario(), app_panel_display() |
| 소스파일명 | PWRadarUI/src/ui_widget.c |
| 입 력 | UI_Context* c, uint32_t id, UI_Rect r, const char* label, int32_t* sel, int32_t count, UI_ItemFn items, void* user |
| 출 력 | int 선택 변경 시 1, *sel 갱신, 팝업 상태(c->popup_*) 설정 |
| 처 리 | 1 라벨 폭 = min(104, r.w/2)로 상자를 배치하고 ui_behave()로 상태를 구한다.<br>2 상태 3(클릭)이며 열린 팝업이 없으면 팝업을 연다.<br>  2.1 높이 = count·24 + 2(40행 초과 시 40행분), 캔버스 높이 − 16 이하로 제한한다.<br>  2.2 상자 아래 2 px에 두고, 캔버스 아래 4 px를 넘으면 상자 위로 뒤집는다(최소 y = 4).<br>  2.3 popup_id, 기하, count, 항목 콜백, 사용자 포인터, 선택·hover = *sel을 기록하고 선택 행이 보이도록 초기 스크롤을 정한다.<br>3 popup_changed가 참이고 이 콤보가 팝업 소유자(popup_id 또는 popup_closed가 id)이며 popup_sel이 [0, count) 안이고 *sel과 다르면 *sel = popup_sel로 커밋한다.<br>4 라벨, 상자 면(팝업 개방 중 누름 상태), 현재 항목 문자열(갈매기 표지 영역 제외 클립), 갈매기 표지를 그린다. |
팝업 입력 처리(`ui_popup_input()`)는 다음 프레임 시작에서 수행되어 hover·클릭·Esc·Enter·↑/↓를 해석하고 입력을 독점한다. 팝업을 닫은 프레임에는 popup_id가 이미 0이므로, 3단계는 popup_closed로 소유자를 식별하여 마지막 선택도 빠짐없이 커밋한다.
###### 4.1.11.1.2.5 ui_table()
표: ui_table() 함수 내역 {kv w=16,84}
| 기능 | 머리·본문·스크롤바로 구성된 데이터 표를 그리고 선택·스크롤·정렬 상태를 처리 |
| 모함수명 | app_draw_right() |
| 소스파일명 | PWRadarUI/src/ui_widget.c |
| 입 력 | UI_Context* c, uint32_t id, UI_Rect r, const UI_TableColumn* cols, int32_t n_cols, int32_t n_rows, UI_TableState* st, UI_TableCellFn cell, void* user |
| 출 력 | int 선택·정렬·스크롤 변경 시 1, st 갱신 |
| 처 리 | 1 cols가 NULL이거나 n_cols ≤ 0이면 0을 반환한다.<br>2 머리(22 px), 본문, 스크롤바(12 px) 영역을 나누고, 고정 폭 합과 가변 열 폭(남은 폭 균등, 최소 40 px)을 계산한다.<br>3 배경과 머리 그라디언트를 그린다.<br>4 본문 적중 중 휠 입력이 있으면 1눈금당 3행 스크롤하고 휠을 소비하며, scroll을 [0, 내용 높이 − 본문 높이]로 제한한다.<br>5 각 열 머리에 대해 ui_behave()로 클릭을 판정하여 같은 열이면 sort_dir을 반전, 다른 열이면 sort_col 지정·오름차순으로 두고, 제목과 정렬 화살표를 그린다.<br>6 본문 클립 안에서 보이는 행만 반복한다.<br>  6.1 행 ID로 ui_behave()를 호출하여 클릭 시 selected를 갱신한다.<br>  6.2 선택·hot·홀수 행 배경을 그리고, 열마다 셀 콜백으로 문자열·색을 받아 열 클립 안에 그린다.<br>7 ui_scrollbar()를 호출하고 테두리를 그린다. |
표는 보이는 행에 대해서만 콜백을 호출하므로 행 수가 많아도 프레임 비용은 표시 높이에 비례한다. 정렬은 상태만 갱신하므로, 실제 행 순서 변경은 호출자가 셀 콜백에서 sort_col·sort_dir에 따라 행 색인을 사상하여 구현해야 한다.
#### 4.1.11.2 U32 소프트웨어 렌더러 CSU(D-PWR-SFR-027)
##### 4.1.11.2.1 설계 제한사항
**화소 형식과 혼합.** 색은 `UI_Color` = 0xAARRGGBB(알파 255 불투명)이며 프레임버퍼 화소도 같은 32비트 형식이다(U4가 무변환 전송). 혼합은 8비트 알파 source-over이며, R·B 두 채널을 0x00FF00FF 마스크로 묶어 한 번에, G를 따로 곱하여 화소당 곱셈을 6회에서 2회로 줄였다(주석). 나눗셈은 256으로 근사(≫ 8)하고 결과 알파는 항상 0xFF로 둔다. 완전 불투명 색의 사각형 채우기와 단일 화소 쓰기는 혼합 없이 직접 기록한다.
$$ C_out = ⌊(C_dst·(255 − a) + C_src·a) / 256⌋   (R·B 묶음, G 각각),   A_out = 255
$$ a = round(α_src · cov),   cov ∈ [0, 1]
색 보간 `ui_color_mix()`는 sRGB 공간 선형 보간이고, `ui_color_scale()`은 RGB에 배율을 곱해 [0, 255]로 포화한다.
**좌표계와 클리핑.** 실수 좌표는 화소 중심을 (i + 0.5)로 보며, 정수 좌표 진입점은 1화소 선명한 외곽선에 사용한다. 모든 원시함수는 캔버스 클립 사각형으로 잘리며, 클립은 32단 스택으로 `ui_clip_push()`가 현재 클립과 교차하여 중첩하고 `ui_clip_pop()`이 복원한다. 클리핑 후에만 화소 주소를 계산하므로 좌표는 음이 아니며, 주소 계산은 부호 없는 정수로 넓혀 수행한다(`ui_px_at()`).
**안티에일리어싱 선.** 선분을 주축(|dx| ≥ |dy|이면 x)으로 걸으며 각 열(행)에서 주축에 수직한 짧은 구간만 칠한다. 커버리지는 화소 중심과 선 중심선 사이의 실제 수직 거리로 구하고, 선분 끝 밖에서는 끝점까지의 거리를 합성하여 둥근 끝 모양을 만든다. 따라서 비용은 경계 상자가 아닌 O(길이·폭)이며 긴 대각선도 같은 길이의 수평선과 비용이 같다(주석). 길이가 10⁻⁹ 미만이면 반지름 w/2의 원을 칠한다.
$$ s = L / |dx| (= 1/cos θ),   구간 반폭 = hw·s + 0.5,   hw = w/2
$$ d⊥ = |(i + 0.5) − c| / s,   d = √(d⊥² + e²),   cov = hw + 0.5 − d   (e: 선분 끝 밖 거리)
**다각형·원·호.** 다각형은 짝홀(even-odd) 규칙 주사선 채우기로 화소 행마다 4개 수직 부표본 주사선(y + (s + 0.5)/4)의 교차점을 구하고, 각 구간의 수평 커버리지를 정확한 길이 비율로 누적한다(꼭짓점 3~64개, 할당 없음). 원 채우기 커버리지는 r + 0.5 − d, 원 테두리는 hw + 0.5 − |d − r|이다. 호는 약 2 px마다 1개 선분의 다각선으로 근사하며(분할 수 = |Δθ|·r/2 + 2, 최대 4096), 주석은 현(chord) 오차가 0.1 화소 미만이라고 기술한다. 둥근 사각형은 가운데 띠 3개와 네 모서리 사분원 커버리지로 채우고, 테두리는 직선 4개와 호 4개로 그린다. 반지름은 짧은 변의 절반으로 제한하며 0.5 이하이면 일반 사각형으로 처리한다.
**마커.** MATLAB 플롯 마커 어휘를 따라 원, 사각형, 마름모, 위·아래 삼각형, ×, +, 별(*), 점 9종을 제공하며, 채움색 알파가 0이 아니면 내부를 먼저 채운다.
**문자열.** 문자열은 UTF-8로 해석한다. 잘못된 시퀀스는 U+FFFD로 바꾸고 1바이트만 전진하여 잘못된 입력에서도 무한 반복하지 않는다. 글리프 검색은 ASCII 32~126을 직접 색인하고, 나머지 기호 22개는 선형 탐색한다. 글리프가 없는 코드 포인트(U+FFFD 포함)는 건너뛴다. 각 글리프는 아틀라스의 8비트 커버리지 × 색 알파/255로 혼합되며, 펜은 글리프 advance만큼 전진한다(커닝 없음). 세로 문자열은 90° 반시계 회전으로 그린다(y축 라벨용).
**필드 블릿.** rows×cols 스칼라 필드를 대상 사각형에 256색 팔레트로 사상한다. 대상 열마다 원본 열 색인과 소수부를 한 번 계산한 색인표를 두어 내부 반복을 색인 복사로 만들었다. 쌍선형(smooth = 1) 또는 최근접(smooth = 0) 표본화와 상하 반전(flip_y = 1이면 원본 0행이 아래)을 지원한다. 8비트 필드 블릿(`ui_blit_field_u8()`)은 값 자체를 팔레트 색인으로 쓰는 최근접 표본화만 수행하며 smooth 인수는 무시한다. 이 함수는 현 기준선에서 호출처가 없는 예비 기능이다.
$$ u = ((x + 0.5)/W)·cols − 0.5,   i = ⌊u⌋,   f = u − i   (행 방향도 동일)
$$ k = clamp(⌊(val − lo)·255/(hi − lo) + 0.5⌋, 0, 255),   화소 = palette[k]   (hi ≤ lo이면 분모 1)
**알려진 제한사항(기준선 v1.0.0).**
○ `ui_blit_field()`의 최근접 경로(smooth = 0)는 쌍선형용 좌표 u의 내림 ⌊u⌋를 그대로 원본 색인으로 쓴다(`ui_gfx.c`:921~926, 951~957). 반올림이 아니므로 영상이 원본 반 셀만큼 +x·+y 방향으로 밀리고, 확대 표시에서 첫 셀은 1.5배, 마지막 셀은 0.5배 폭으로 그려진다. U15 RTI 전시(`ui_app.c`:1830, smooth = 0)가 해당하며, `ui_blit_field_u8()`은 (x + 0.5)·cols/W 절사를 써서 영향이 없다.
○ 혼합의 ≫ 8 근사로 커버리지 1.0 혼합 화소의 채널 값이 최대 1 LSB 어두워진다(예: 255 → 254).
○ 정적 작업 버퍼 때문에 재진입이 불가능하다. 그릴 영역(대상 ∩ 클립) 폭이 4096 px를 넘으면 필드 블릿은 그리지 않고, 다각형은 클립 원점에서 4096 px를 넘는 부분을 그리지 않는다.
○ 클립 스택이 32단을 넘으면 이전 클립을 저장하지 않고 교차만 수행하므로 push·pop 짝이 어긋난다.
○ 꼭짓점이 64개를 넘는 다각형은 그리지 않는다.
표: U32 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ ui_canvas_bind()로 유효한 32비트 프레임버퍼(px, w, h, stride[화소])에 바인딩된 캔버스<br>○ 색 0xAARRGGBB(알파 0은 그리지 않음), 실수 좌표는 화소 중심 i + 0.5 기준<br>○ ui_fill_poly(): 꼭짓점 3~64개, xs·ys 분리 float 배열<br>○ ui_text(): NUL 종료 UTF-8, 글꼴 ID 0~3<br>○ 필드 블릿: rows, cols ≥ 1, 팔레트 256색, 클립 폭 4096 px 이하 |
| 오류, 예외처리 | ○ 모든 화소 쓰기를 클립 사각형으로 제한하여 버퍼 범위 밖 접근 방지<br>○ 퇴화 입력(폭·높이 ≤ 0, 반지름 ≤ 0, 길이 0 화살표)은 무동작, 길이 0 선은 원으로 대체, 선 폭 ≤ 0은 1로 보정<br>○ 꼭짓점 64개 초과, 클립 폭 4096 초과 블릿은 무동작<br>○ 잘못된 UTF-8은 U+FFFD로 대체 후 1바이트 전진, 글리프 없는 문자는 생략<br>○ 잘못된 글꼴 ID·NULL 문자열은 폭 0 반환 |
| 입력에 대한 응답 및 응답시간 | ○ 모든 원시함수는 호출 즉시 동기 완료(지연 버퍼 없음)<br>○ 비용: 사각형 O(면적), 선 O(길이·폭), 원 O((r + 1)²), 다각형 O(높이·4·꼭짓점 + 높이·클립 폭), 필드 블릿 O(대상 화소)<br>○ 문자열: ASCII O(1) 검색, 기호 22개 선형 탐색 |
| 메모리 사용 | ○ 동적 할당 없음<br>○ 정적 작업 버퍼: ui_fill_poly cov_row[4096](float, 16 KB), ui_blit_field col_idx[4096]·col_frac[4096](32 KB), ui_blit_field_u8 col_idx[4096](16 KB)<br>○ UI_Canvas 클립 스택 32 × 16바이트 |
| 데이터 전송방법 | ○ 프레임버퍼 포인터에 직접 기록(U4와 공유 메모리)<br>○ 좌표 배열은 분리 float 배열 포인터, 필드는 행 우선 배열 포인터, 글꼴은 ui_fonts[] 상수 표 참조 |
| 인터럽트 처리조건 | ○ 해당 없음. 비동기 사건을 처리하지 않음<br>○ 정적 작업 버퍼 때문에 재진입 불가하며 모든 그리기는 UI 주 스레드에서 수행 |
##### 4.1.11.2.2 함수설명
표: U32 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | typedef uint32_t | UI_Color | 0xAARRGGBB 색(UI_RGB(), UI_RGBA(), UI_ALPHA_OF() 등 매크로) |
| ^^ | struct | UI_Rect | 정수 사각형 x, y, w, h |
| ^^ | struct | UI_Canvas | 프레임버퍼(px, w, h, stride), 현재 클립, 클립 스택[32], 깊이 |
| ^^ | enum | UI_Marker, UI_Align | 마커 9종(+NONE), 문자열 정렬(왼쪽·가운데·오른쪽) |
| ^^ | #define | UI_CLIP_STACK_DEPTH, UI_POLY_MAX_VERTS, UI_POLY_SUBSAMP, UI_BLIT_MAX_DIM, UI_PI | 32, 64, 4, 4096, π |
| ^^ | static float[4096] | cov_row | 다각형 행 커버리지 누적 버퍼 |
| ^^ | static int32_t[4096], float[4096] | col_idx, col_frac | 필드 블릿 열 색인·소수부 표(u8 블릿은 col_idx만 별도) |
| 함수 | UI_Color | ui_color_alpha(), ui_color_mix(), ui_color_scale() | 알파 교체, sRGB 선형 보간, RGB 배율 |
| ^^ | static int32_t | ui_clamp255() | 실수를 [0, 255] 정수로 반올림·포화 |
| ^^ | static inline UI_Rect / size_t | ui_rect(), ui_px_at(), ui_row_at() | 사각형 생성, 화소·행 주소 계산(헤더 인라인) |
| ^^ | int / UI_Rect | ui_rect_contains(), ui_rect_intersect(), ui_rect_inset(), ui_rect_empty() | 포함 판정, 교차, 안쪽 축소, 공집합 판정 |
| ^^ | void | ui_canvas_bind(), ui_clip_push(), ui_clip_pop(), ui_clip_reset() | 캔버스 바인딩, 클립 중첩·복원·초기화 |
| ^^ | static inline uint32_t | ui_blend() | 8비트 알파 source-over 혼합 |
| ^^ | void | ui_pixel(), ui_pixel_cov() | 단일 화소 쓰기, 커버리지 가중 화소 쓰기 |
| ^^ | void | ui_clear(), ui_fill_rect(), ui_frame_rect(), ui_frame_rect_w(), ui_fill_gradient_v() | 지우기, 사각형 채우기·테두리·두께 테두리, 세로 그라디언트 |
| ^^ | void | ui_hline(), ui_vline(), ui_hline_dash(), ui_vline_dash() | 수평·수직 선, 수평·수직 점선 |
| ^^ | void | ui_line(), ui_polyline(), ui_line_dash(), ui_arrow() | AA 선, 다각선, 점선, 화살표(축 + 채운 삼각 머리) |
| ^^ | void | ui_fill_poly() | 짝홀 규칙 4배 부표본 다각형 채우기 |
| ^^ | void | ui_fill_circle(), ui_frame_circle(), ui_arc() | AA 원 채우기·테두리, 호 |
| ^^ | void | ui_fill_round_rect(), ui_frame_round_rect() | 둥근 사각형 채우기·테두리 |
| ^^ | void | ui_marker() | MATLAB 어휘 마커 그리기 |
| ^^ | static uint32_t | ui_utf8_next() | UTF-8 코드 포인트 해석·전진 |
| ^^ | static const UI_Glyph* | ui_glyph_for() | 코드 포인트 글리프 검색 |
| ^^ | static void | ui_draw_glyph() | 글리프 커버리지 혼합 그리기 |
| ^^ | int32_t | ui_text(), ui_text_width(), ui_text_aligned(), ui_text_vertical(), ui_text_in_rect() | 문자열 그리기·폭 측정·정렬·세로 회전·사각형 내 세로 중앙 배치 |
| ^^ | int32_t | ui_font_ascent(), ui_font_descent(), ui_font_line_height() | 글꼴 계량값 조회 |
| ^^ | void | ui_blit_field(), ui_blit_field_u8() | 실수 필드 팔레트 블릿(쌍선형·최근접), 8비트 필드 블릿 |
###### 4.1.11.2.2.1 ui_pixel_cov()
표: ui_pixel_cov() 함수 내역 {kv w=16,84}
| 기능 | 커버리지 가중 알파로 한 화소에 색을 혼합 기록 |
| 모함수명 | ui_line(), ui_fill_poly(), ui_fill_circle(), ui_frame_circle(), ui_fill_round_rect(), ui_text_vertical() |
| 소스파일명 | PWRadarUI/src/ui_gfx.c |
| 입 력 | UI_Canvas* c, int32_t x, int32_t y, UI_Color col, double cov(커버리지) |
| 출 력 | 없음(void), 프레임버퍼 1화소 갱신 |
| 처 리 | 1 cov ≤ 0이면 반환하고, 1을 넘으면 1로 제한한다.<br>2 (x, y)가 클립 밖이면 반환한다.<br>3 a = round(색 알파 × cov)를 구하고 0이면 반환한다.<br>4 ui_blend()로 기존 화소와 혼합한다.<br>  4.1 R·B 묶음 = (dst_rb·(255 − a) + src_rb·a) ≫ 8, G = (dst_g·(255 − a) + src_g·a) ≫ 8을 계산한다.<br>  4.2 0xFF000000과 합쳐 불투명 화소로 기록한다. |
모든 안티에일리어싱 원시함수는 기하별로 커버리지만 계산하고 이 함수로 수렴하므로, 클립 검사와 혼합 규칙이 한 곳에서 일관되게 적용된다.
###### 4.1.11.2.2.2 ui_line()
표: ui_line() 함수 내역 {kv w=16,84}
| 기능 | 임의 두께의 안티에일리어싱 선분 그리기 |
| 모함수명 | ui_polyline(), ui_line_dash(), ui_arrow(), ui_arc(), ui_frame_round_rect(), ui_marker(), U31 위젯(체크 표시·갈매기), U2 플롯·PPI |
| 소스파일명 | PWRadarUI/src/ui_gfx.c |
| 입 력 | UI_Canvas* c, double x0, y0, x1, y1(끝점), UI_Color col, double width(폭, ≤ 0이면 1) |
| 출 력 | 없음(void), 프레임버퍼 갱신 |
| 처 리 | 1 hw = width/2, 길이 L을 구하고, L < 10⁻⁹이면 반지름 hw의 원을 칠하고 반환한다.<br>2 \|dx\| ≥ \|dy\|이면 x 주축으로 처리한다.<br>  2.1 기울기 dy/dx, s = L/\|dx\|, 구간 반폭 = hw·s + 0.5를 구하고 x0 ≤ x1이 되도록 끝점을 정렬한다.<br>  2.2 x 범위 [⌊x0 − hw⌋, ⌈x1 + hw⌉]를 클립 범위로 줄인다.<br>  2.3 각 열 중심 px에서 선분 내로 제한한 x로 중심선 y를 구하고, 선분 밖 거리 e가 hw + 0.5를 넘으면 건너뛴다.<br>  2.4 중심선 ± 구간 반폭의 각 화소에 대해 d⊥ = \|(iy + 0.5) − cy\|/s, d = √(d⊥² + e²)로 커버리지 hw + 0.5 − d를 ui_pixel_cov()에 넘긴다.<br>3 그렇지 않으면 y 주축으로 같은 절차를 수행한다. |
열마다 기울기 보정 s로 수직 거리를 환산하므로 기울어진 선도 실제 두께가 유지된다. 끝점 밖 거리를 합성하는 방식은 별도 끝 모양 처리 없이 둥근 끝을 만든다.
###### 4.1.11.2.2.3 ui_fill_poly()
표: ui_fill_poly() 함수 내역 {kv w=16,84}
| 기능 | 짝홀 규칙과 4배 수직 부표본으로 볼록·오목 다각형을 안티에일리어싱 채우기 |
| 모함수명 | ui_arrow(), ui_marker(), U2 PPI 빔 부채꼴 그리기(ui_ppi.c) |
| 소스파일명 | PWRadarUI/src/ui_gfx.c |
| 입 력 | UI_Canvas* c, const float* xs, const float* ys(꼭짓점), int32_t n(3~64), UI_Color col |
| 출 력 | 없음(void), 프레임버퍼 갱신 |
| 처 리 | 1 입력이 NULL이거나 n이 3~64 밖이면 반환한다.<br>2 y 최소·최대로 행 범위를 구하고 클립 범위로 줄인다.<br>3 행마다 cov_row를 min(클립 폭, 4096)만큼 0으로 지운다.<br>4 부표본 s = 0…3마다 sy = y + (s + 0.5)/4에서 모든 변과의 교차 x를 구하고 삽입 정렬한다.<br>5 교차점 쌍(짝홀 규칙)마다 구간을 클립 폭으로 자르고, 덮는 각 화소에 겹침 길이/4를 누적한다.<br>6 누적값이 양수인 화소를 ui_pixel_cov()로 기록한다. |
수평 방향은 정확한 구간 길이로, 수직 방향은 4개 부표본으로 커버리지를 구하여 마커·기호 크기의 도형에 충분한 안티에일리어싱을 할당 없이 얻는다(주석).
###### 4.1.11.2.2.4 ui_text()
표: ui_text() 함수 내역 {kv w=16,84}
| 기능 | 기준선(baseline) 위치에 UTF-8 문자열을 그리고 전진 폭을 반환(캔버스 NULL이면 폭 측정만) |
| 모함수명 | ui_text_width(), ui_text_aligned(), ui_text_in_rect(), U31 ui_group()·ui_edit_double(), U2 플롯 |
| 소스파일명 | PWRadarUI/src/ui_gfx.c |
| 입 력 | UI_Canvas* c(NULL 허용), UI_FontId fid, int32_t x(펜 시작), int32_t y(기준선), UI_Color col, const char* s |
| 출 력 | int32_t 전진 폭(화소) |
| 처 리 | 1 s가 NULL이거나 fid가 0~3 밖이면 0을 반환한다.<br>2 문자열 끝까지 ui_utf8_next()로 코드 포인트를 얻는다(잘못된 시퀀스는 U+FFFD, 1바이트 전진).<br>3 ui_glyph_for()로 글리프를 찾는다(ASCII 32~126은 직접 색인, 그 밖은 색인 95부터 선형 탐색).<br>  3.1 없으면 다음 문자로 넘어간다.<br>4 c가 있으면 ui_draw_glyph()로 (펜 + bx, 기준선 + by)에서 아틀라스 행마다 클립 안의 화소를 커버리지 × 알파/255로 혼합한다.<br>5 펜을 advance만큼 전진한다.<br>6 펜 이동량을 반환한다. |
폭 측정과 그리기가 같은 경로를 쓰므로 정렬 계산과 실제 그리기 폭이 항상 일치한다.
###### 4.1.11.2.2.5 ui_blit_field()
표: ui_blit_field() 함수 내역 {kv w=16,84}
| 기능 | 행 우선 실수 필드를 256색 팔레트로 대상 사각형에 재표본화하여 그리기 |
| 모함수명 | ui_imagesc() |
| 소스파일명 | PWRadarUI/src/ui_gfx.c |
| 입 력 | UI_Canvas* c, UI_Rect dst, const float* src, int32_t rows, int32_t cols, double lo, double hi(색 범위), const UI_Color* palette, int flip_y, int smooth |
| 출 력 | 없음(void), 프레임버퍼 갱신 |
| 처 리 | 1 q = dst ∩ 클립을 구하고, 입력 무효·q 공집합·q 폭 > 4096이면 반환한다.<br>2 scale = 255/(hi − lo)(hi ≤ lo이면 분모 1)를 구한다.<br>3 q의 각 열 x에 대해 u = ((x + 0.5)/W)·cols − 0.5, 색인 ⌊u⌋(0~cols−1로 제한)과 소수부를 표에 기록한다.<br>4 q의 각 행에 대해 v로 원본 행 r0·r1과 소수부를 구하고, flip_y이면 행 색인을 뒤집는다.<br>5 smooth = 0이면 r0 행의 col_idx 원소 값을 팔레트 색인 k로 바꾸어 기록한다.<br>6 smooth = 1이면 4개 이웃의 쌍선형 보간값을 k로 바꾸어 기록한다.<br>7 k = clamp(⌊(값 − lo)·scale + 0.5⌋, 0, 255)이다. |
열 색인표를 호출마다 한 번 만들어 내부 반복을 색인 조회와 팔레트 복사로 줄였다. 5단계의 최근접 경로는 3·4단계의 쌍선형용 좌표를 내림하여 쓰므로 반 셀 편이가 생긴다(알려진 제한사항).
#### 4.1.11.3 U33 글꼴 데이터 CSU(D-PWR-ETR-003)
##### 4.1.11.3.1 설계 제한사항
**오프라인 생성 방식.** 글리프 아틀라스는 개발 단계에서 `tools/gen_font.py`가 Pillow(`ImageFont.truetype`)로 글꼴 파일을 8비트 알파("L" 모드)로 래스터화하여 C 소스(`ui_font_data.c`)로 출력하고, 그 결과를 저장소에 등록한다. 빌드는 이 도구를 호출하지 않으므로 PWRadarUI는 글꼴 라이브러리·글꼴 파일·Python 없이 C 런타임만으로 안티에일리어싱된 글자를 그린다(`ui_font.h`, `gen_font.py` 주석). 생성물 머리에는 "GENERATED by tools/gen_font.py - do not edit." 문구가 있으며, `.gitattributes`는 이 파일을 `linguist-generated`로 표시한다. 글꼴·크기·글리프 집합을 바꿀 때만 `python3 tools/gen_font.py PWRadarUI/src/ui_font_data.c`로 다시 생성한다.
**글꼴 원천과 라이선스 표기.** 원천 글꼴은 `gen_font.py`의 `FACES` 표에 지정된 DejaVu 계열 파일(`/usr/share/fonts/truetype/dejavu/` 아래 DejaVuSans.ttf, DejaVuSans-Bold.ttf, DejaVuSansMono.ttf)이며, 도구 주석은 "Pillow와 DejaVu 계열"을 필요 조건으로 명시한다. 저장소에는 글꼴 라이선스 파일이나 생성물 내 저작권·라이선스 고지 문구가 포함되어 있지 않다. 따라서 생성물(글리프 비트맵)을 포함한 배포 형상의 글꼴 라이선스 고지 여부는 형상관리 단계에서 별도로 확인해야 한다.
**글리프 집합과 아틀라스 배치.** 글리프는 글꼴마다 117개(`UI_FONT_GLYPHS`)로, ASCII 32~126의 95개와 공학 기호 22개(°, ±, µ, ², ³, ×, λ, σ, Δ, √, ≈, ≤, ≥, ▲, ▼, ◀, ▶, ●, ■, ○, ─, │)로 구성된다. 코드 포인트 표 `ui_codepoints[]`는 네 글꼴이 공유한다. 아틀라스는 한 줄 배치로서 글리프 비트맵을 좌우로 이어 붙이고 높이는 가장 큰 글리프 높이로 맞춘다. 글리프 계량값은 아틀라스 열 위치(atlas_x), 크기(w, h), 펜 기준 수평 베어링(bx), 기준선 기준 수직 베어링(by, 위쪽이 음수), 전진 폭(advance)이다. by는 Pillow 경계 상자 상단에서 ascent를 뺀 값이고, advance는 `getlength()`의 반올림 값이다.
표: U33 글꼴 아틀라스 구성 {w=17,25,10,16,14,18}
| 글꼴 ID | 원천 파일(gen_font.py) | 크기(px) | 아틀라스(폭×높이) | 크기(바이트) | ascent / descent / 줄 높이 |
|---|---|---|---|---|---|
| UI_FONT_SMALL | DejaVuSans.ttf | 11 | 814 × 14 | 11,396 | 11 / 3 / 14 |
| UI_FONT_BODY | DejaVuSans.ttf | 13 | 946 × 17 | 16,082 | 13 / 4 / 17 |
| UI_FONT_BOLD | DejaVuSans-Bold.ttf | 13 | 1030 × 17 | 17,510 | 13 / 4 / 17 |
| UI_FONT_MONO | DejaVuSansMono.ttf | 12 | 834 × 15 | 12,510 | 12 / 3 / 15 |
글꼴 용도는 `ui_font.h` 주석에 따라 SMALL이 축 눈금 라벨·조밀한 표, BODY가 기본 UI 글꼴, BOLD가 제목·머리·판독값, MONO가 정렬이 필요한 숫자 열이다. 아틀라스 합계는 57,498바이트이다.
**테마 상수.** `ui_theme.h`는 콘솔이 사용하는 모든 색과 치수를 한 곳에 모아, 화면의 일관성을 유지하고 이 헤더만 고쳐 외관을 바꿀 수 있게 한다. 배색은 어두운 계측기 화면으로, 채도 높은 강조색을 의미 표시에만 쓴다(황색 = 가(tentative) 트랙, 녹색 = 확정 트랙, 청록 = 탐지, 적색 = 경보).
표: U33 테마 상수 구성 {w=18,12,70}
| 분류 | 개수 | 주요 상수(값) |
|---|---|---|
| 표면 | 9 | UI_C_DESK(0x101216), UI_C_PANEL(0x1A1D23), UI_C_PLOT_BG(0x0A0C10), UI_C_BORDER(0x303640), UI_C_SPLITTER_HOT(0x3E8ED0) 등 |
| 글자 | 4 | UI_C_TEXT(0xD6DCE4), UI_C_TEXT_DIM(0x8A93A0), UI_C_TEXT_FAINT(0x5C6470), UI_C_TEXT_ON_ACCENT(0x080A0D) |
| 조작 요소 | 13 | UI_C_CTRL_ON(0x1E6FA8), UI_C_FOCUS(0x4FA8E8), UI_C_SLIDER_FILL(0x2C7EB8), UI_C_EDIT_BG_BAD(0x2A1214), UI_C_SELECTION(0x1C4C74) 등 |
| 축·자료 | 9 | UI_C_AXIS, UI_C_GRID, UI_C_GRID_MINOR, UI_C_CURSOR(0xE8C84A), UI_C_SERIES_0~4(처리 영상, 원시 영상, CFAR 임계값, 예비 2) |
| 레이다 기호 | 11 | UI_C_DETECTION(0x40E0D0), UI_C_TRACK_TENT(0xF0B040), UI_C_TRACK_CONF(0x5CE070), UI_C_TRACK_COAST(0xE07050), UI_C_TRUTH, UI_C_BEAM, UI_C_PPI_RING, UI_C_PPI_SPOKE, UI_C_ALARM(0xE84A40), UI_C_OK, UI_C_WARN |
| 치수 | 10 | UI_M_PAD 8, UI_M_GAP 6, UI_M_ROW_H 24, UI_M_CTRL_H 22, UI_M_HEADER_H 26, UI_M_TOOLBAR_H 38, UI_M_STATUS_H 24, UI_M_SPLITTER 6, UI_M_RADIUS 3.0, UI_M_LABEL_W 104 |
**알려진 제한사항(기준선 v1.0.0).**
○ 전진 폭만 사용하고 글자 쌍 커닝 정보는 생성·사용하지 않는다. `gen_font.py` 머리 주석의 "correctly-kerned" 표현과 달리 커닝은 적용되지 않는다.
○ `UI_FONT_GLYPHS`(117)는 `ui_font.h`에 수동으로 정의되어 있으며, 생성 도구는 `CODEPOINTS` 길이와의 일치를 검사하지 않는다. 글리프 집합을 바꾸면 헤더도 함께 고쳐야 한다(헤더 주석 "Keep in step with tools/gen_font.py").
○ `ui_font.h`는 코드 포인트가 "각 블록 안에서 오름차순"이라고 적고 있으나 추가 기호 22개는 오름차순이 아니다(예: U+00B5 다음 U+00B2). 검색이 선형 탐색이므로 기능 영향은 없다.
○ 도구는 Linux 표준 경로의 DejaVu 파일을 고정 경로로 참조하므로 다른 환경에서는 경로를 수정해야 재생성할 수 있다.
○ 저장소에 글꼴 라이선스 고지가 없다(위 '글꼴 원천과 라이선스 표기' 참조).
표: U33 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 실행 시: 없음(상수 자료), U32가 글꼴 ID 0~3으로 ui_fonts[]를 참조<br>○ 생성 시: Python 3, Pillow, /usr/share/fonts/truetype/dejavu/ 아래 DejaVuSans·DejaVuSans-Bold·DejaVuSansMono 글꼴 파일, 출력 경로 인수 |
| 오류, 예외처리 | ○ 실행 시: 해당 없음(컴파일 시 크기가 확정된 상수 배열)<br>○ 생성 시: 글리프 마스크·경계 상자 획득 예외나 빈 비트맵(공백 등)은 크기 0 글리프(advance만 유지)로 기록, 글꼴 파일이 없으면 Pillow 예외로 도구 종료 |
| 입력에 대한 응답 및 응답시간 | ○ 실행 시 계산 없음. U32의 글리프 검색은 ASCII 직접 색인 O(1), 기호 22개 선형 탐색<br>○ 생성은 개발 단계의 오프라인 작업으로 빌드 시간에 영향 없음 |
| 메모리 사용 | ○ 아틀라스 합계 57,498바이트(11,396 + 16,082 + 17,510 + 12,510)<br>○ 글리프 표 4 × 117개(UI_Glyph 7바이트 필드), 코드 포인트 표 117 × 4바이트(공유)<br>○ 모두 static const 읽기 전용 영역, 동적 할당 없음 |
| 데이터 전송방법 | ○ 전역 상수 표 ui_fonts[UI_FONT_COUNT]를 통한 직접 참조<br>○ 테마는 전처리 매크로로 컴파일 시 치환<br>○ 생성 도구 → 저장소: C 소스 파일(ui_font_data.c) |
| 인터럽트 처리조건 | ○ 해당 없음(읽기 전용 상수 자료로 비동기 사건 처리와 동시 접근 제약이 없음) |
##### 4.1.11.3.2 함수설명
U33에 귀속된 C 함수는 없다. 글꼴 자료는 U32의 문자열 함수가 참조하며, 아래 표의 함수는 개발 단계 생성 도구 `tools/gen_font.py`의 구성 함수이다.
표: U33 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | const UI_Font[4] | ui_fonts | 글꼴 4종 기술자(아틀라스, 글리프 표, 코드 포인트 표, 아틀라스 크기, ascent, descent, 줄 높이, 글리프 수) |
| ^^ | static const uint8_t[] | ui_atlas0 ~ ui_atlas3 | 글꼴별 8비트 알파 아틀라스(11,396 / 16,082 / 17,510 / 12,510바이트) |
| ^^ | static const UI_Glyph[117] | ui_glyphs0 ~ ui_glyphs3 | 글꼴별 글리프 계량값 |
| ^^ | static const int32_t[117] | ui_codepoints | 공유 코드 포인트 표(ASCII 95 + 기호 22) |
| ^^ | struct | UI_Glyph | atlas_x(uint16), w·h(uint8), bx·by(int8), advance(uint8) |
| ^^ | struct | UI_Font | atlas, glyphs, codepoints, atlas_w·atlas_h(uint16), ascent·descent·line_height(uint8), count(uint16) |
| ^^ | enum, #define | UI_FontId, UI_FONT_GLYPHS | SMALL 0, BODY 1, BOLD 2, MONO 3, COUNT 4 / 글리프 수 117 |
| ^^ | #define | UI_C_* (46종), UI_M_* (10종) | 테마 색상·치수(ui_theme.h) |
| ^^ | list | FACES, EXTRA, CODEPOINTS | 생성 도구의 글꼴 표(ID·경로·크기), 추가 기호 22개, 전체 코드 포인트 |
| 함수 | dict | render_face() | 글꼴 1종의 117개 글리프 래스터화와 계량값 산출 |
| ^^ | tuple | emit() | 아틀라스 배치와 C 배열 출력 |
| ^^ | 없음 | main() | 4종 래스터화, ui_font_data.c 작성, 요약 출력 |
###### 4.1.11.3.2.1 render_face()
표: render_face() 함수 내역 {kv w=16,84}
| 기능 | 글꼴 파일 1개를 지정 크기로 래스터화하여 글리프 비트맵·계량값과 아틀라스 크기를 산출 |
| 모함수명 | main() |
| 소스파일명 | tools/gen_font.py |
| 입 력 | path(글꼴 파일 경로), size(화소 크기) |
| 출 력 | dict(ascent, descent, line = ascent + descent, glyphs 목록, atlas_w = 글리프 폭 합, atlas_h = 최대 글리프 높이) |
| 처 리 | 1 ImageFont.truetype(path, size)로 글꼴을 열고 getmetrics()로 ascent·descent를 얻는다.<br>2 CODEPOINTS의 각 문자에 대해 getmask(mode "L")와 getbbox()를 구한다(예외 시 없음으로 처리).<br>3 advance = round(getlength(문자))로 둔다.<br>4 마스크가 없거나 크기가 0이면 w = h = 0 글리프로 기록하고 다음 문자로 간다.<br>5 bx = bbox 왼쪽, by = bbox 위 − ascent로 계산하고 비트맵 바이트를 보관한다.<br>6 폭을 누적하고 최대 높이를 갱신한다. |
by를 ascent 기준으로 바꾸어 기준선 위쪽을 음수로 표현하므로, 렌더러는 기준선 y에 by를 더하는 것만으로 글리프 위치를 정한다.
###### 4.1.11.3.2.2 emit()
표: emit() 함수 내역 {kv w=16,84}
| 기능 | 글리프 비트맵을 한 줄 아틀라스로 배치하고 아틀라스·글리프 표를 C 배열로 출력 |
| 모함수명 | main() |
| 소스파일명 | tools/gen_font.py |
| 입 력 | out(출력 파일), name(글꼴 ID 이름), face(render_face() 결과), index(글꼴 번호) |
| 출 력 | (atlas_w, atlas_h), 파일에 ui_atlas{index}[], ui_glyphs{index}[] 기록 |
| 처 리 | 1 atlas_w × atlas_h 바이트 배열을 0으로 만든다.<br>2 글리프를 왼쪽부터 차례로 놓아 atlas_x를 기록하고, 비트맵 각 행을 아틀라스 해당 행에 복사한다.<br>3 크기·글리프 수·줄 높이를 담은 주석 머리를 쓴다.<br>4 static const uint8_t ui_atlas{index}[] 배열을 한 줄 28값씩 쓴다.<br>5 static const UI_Glyph ui_glyphs{index}[] 배열을 {atlas_x, w, h, bx, by, advance} 순서로 쓴다. |
한 줄 배치는 글리프 행 주소를 (행 × atlas_w + atlas_x)로 계산할 수 있게 하여 렌더러의 내부 반복을 단순화한다.
###### 4.1.11.3.2.3 main()
표: main() 함수 내역 {kv w=16,84}
| 기능 | 글꼴 4종을 래스터화하여 ui_font_data.c 전체를 생성 |
| 모함수명 | 스크립트 진입점(__main__) |
| 소스파일명 | tools/gen_font.py |
| 입 력 | 명령행 인수 1(출력 경로, 없으면 "ui_font_data.c") |
| 출 력 | 생성 C 소스 파일, 표준출력 요약(글꼴 수, 글리프 수, 아틀라스 총 바이트) |
| 처 리 | 1 FACES의 4개 항목에 대해 render_face()를 수행한다.<br>2 출력 파일에 "GENERATED … do not edit" 머리 주석과 #include "ui_font.h"를 쓴다.<br>3 글꼴마다 emit()을 호출하여 아틀라스·글리프 표를 쓴다.<br>4 ui_codepoints[UI_FONT_GLYPHS]를 한 줄 14값씩 쓴다.<br>5 ui_fonts[UI_FONT_COUNT]에 각 글꼴의 {아틀라스, 글리프 표, 코드 포인트 표, 폭, 높이, ascent, descent, 줄 높이, UI_FONT_GLYPHS}를 쓴다.<br>6 요약을 출력한다. |
생성 파일은 `ui_font.h`의 형식 정의와 `UI_FONT_GLYPHS` 상수에 의존하므로, 글리프 집합 변경 시 헤더 상수를 함께 갱신해야 컴파일이 일치한다.
