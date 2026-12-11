### 4.1.10 U2 전시 CSC(DSP)
U2 CSC는 레이다 영상과 과학 플롯을 그리는 전시 모듈 집합으로 `PWRadarUI/src/ui_ppi.c/.h`(U21 CSU), `ui_plot.c/.h`(U22 CSU), `ui_history.c/.h`(U23 CSU), `ui_colormap.c/.h`(U24 CSU)로 구성된다. 모든 CSU는 자체 스레드·타이머가 없는 수동형 모듈이며, U1 CSC가 UI 스레드에서 매 프레임 호출한다. 상태는 호출자가 소유한 구조체(`UI_Ppi`, `UI_Axes`, `UI_PathSet`, `UI_PlotHistory`)에 보존되고, 엔진 자료는 `PWR_Frame` 포인터로 빌려 읽기만 한다(D-PWR-IEIR-008). 그리기는 U3 CSC의 소프트웨어 렌더러(U32 CSU)가 제공하는 캔버스 기본도형을 사용하고, 입력은 즉시모드 GUI 문맥(`UI_Context`, D-PWR-IEIR-012)에서 읽는다.
U2 CSC는 사용자 인터페이스 D-PWR-IEIR-014 중 PPI(U-0009)를 직접 그리고, R-D 맵(U-0010), A-scope(U-0011), RTI/도플러 스펙트럼(U-0012)의 축·계열·영상 그리기 수단을 U15 CSU에 제공한다.
표: U2 CSC 구성 {w=14,13,15,25,33}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| U21 PPI 전시 | D-PWR-SFR-024 | ui_ppi.c, ui_ppi.h | UI_Ppi, 극좌표 색인표(lut_az, lut_rg) | PPI 배치·입력, 비디오·거리환·빔, 플롯·트랙·진실 심볼, 공분산 타원, 궤적·이력 중첩 |
| U22 과학 플롯 | D-PWR-SFR-025 | ui_plot.c, ui_plot.h | UI_Axes, UI_Ticks, UI_LegendEntry | 1-2-2.5-5·로그 눈금, 좌표변환, 확대·이동·커서, 데시메이션 계열, imagesc, 컬러바, 범례 |
| U23 전시 이력 관리 | D-PWR-IDR-005 | ui_history.c, ui_history.h | UI_PathSet, UI_Path, UI_PathPoint, UI_PlotHistory, UI_PlotMark | 트랙·진실 장기 경로와 플롯 이력의 누적·병합·보존시간 정리 |
| U24 컬러맵 | D-PWR-ETR-002 | ui_colormap.c, ui_colormap.h | UI_ColormapId, UI_CmapStop, g_tables[10][256] | 10종 256색 조회표 구축·조회·표본 추출 |
#### 4.1.10.1 U21 PPI 전시 CSU(D-PWR-SFR-024)
##### 4.1.10.1.1 설계 제한사항
PPI의 모든 화소는 (방위셀, 거리빈) 쌍이 필요하며, 이를 화소마다 계산하면 atan2와 sqrt를 호출해야 한다(700×700 화소에서 프레임당 약 50만 회의 초월함수 호출, 소스 주석 기준). 따라서 화소→(방위셀, 거리빈) 대응을 색인표(LUT) 2장(`lut_az`, `lut_rg`)으로 캐시하고, 기하나 거리척도가 바뀔 때만 다시 만든다. 평상시 비디오 그리기는 화소당 색인 2회와 팔레트 조회 1회로 끝난다. 색인표 원소는 `uint16_t`이며 범위 밖 화소는 0xFFFF(`UI_PPI_OUTSIDE`)로 표시한다. 엔진의 상한인 방위셀 2048(`PWR_MAX_PPI_AZ_CELLS`)과 거리빈 4096(`PWR_MAX_RANGE_BINS`)이 16비트에 들어가므로 32비트 대비 메모리를 절반으로 줄였다.
화면 배치 규칙: PPI는 패널 안 최대 정사각형(`box`)의 중앙에 그리며 반경은 변의 절반에서 22 화소(방위 라벨 여백)를 뺀 값, 최소 10 화소이다. 화면 위쪽이 북쪽(`heading_up_deg` = 0)이고 방위는 북 기준 시계방향이다. 화면 좌표와 극좌표의 관계는 아래와 같다(R_px: 반경 화소, R_max: 외곽 거리).
$$ β = atan2(dx, −dy)·180/π + heading,  R = d ÷ R_px × R_max,  d = √(dx² + dy²)
$$ p_x = c_x + (R ÷ R_max)·R_px·sin(β − heading),  p_y = c_y − (R ÷ R_max)·R_px·cos(β − heading)
레이다 비디오는 엔진(C34 CSU)이 잔광까지 반영해 게시한 8비트 로그압축 극좌표 버퍼(`ppi_video`, 방위셀 × 거리빈)를 그대로 쓴다. 콘솔은 운용자 밝기 조절인 비디오 이득만 더하며 1 dB를 4 LSB로 환산(정수 절삭)하고 0~255로 포화시켜 컬러맵(기본 phosphor) 표를 조회한다. 잔광·감쇠를 콘솔에서 다시 계산하지 않는 근거는 같은 영상을 헤드리스 경로와 공유하고 UI 비용을 화소당 상수로 유지하기 위함이다.
거리환은 U22 CSU의 눈금 엔진(`ui_ticks_linear()`, 5분할 목표)으로 정하여 A-scope와 PPI가 항상 같은 "좋은" 거리 간격(1-2-2.5-5 계열)을 쓰게 하고, 반경 6 화소 미만의 환은 생략하며 라벨은 "%g km"이다. 방위선은 30° 간격 12개를 반경 6%~100%에 긋고 반경 107.5% 위치에 "%03d" 라벨을 붙이며, 중심 십자선을 더한다. 빔은 이산 광선이 부채살처럼 보이는 것을 피하기 위해 조준선 뒤 16°를 14단계 쐐기로 채우고 단계 i의 불투명도를 56·exp(−3i/14)로 감쇠시킨 잔광과, 현재 조준선(불투명도 210, 1.6 px)으로 그린다.
그리기 순서는 장기 이력(플롯 이력 → 진실 경로 → 트랙 경로)을 먼저 깔고 빔 → 진실 → 플롯 → 트랙 순으로 덧그린다. 오래된 정보가 현재 상황을 가리지 않게 하기 위함이다. 이력 계층은 보존시간 T_ret에 대한 경과 비율로 불투명도를 줄인다.
$$ f = 1 − (t_now − t) ÷ T_ret (≤ 1),  α_plot = 28 + 130·f,  α_track_path = 18 + 135·f,  α_truth_path = 18 + 70·f
표: U21 CSU 표적 심볼 규칙 {w=20,30,50}
| 대상 | 심볼(크기 px, 선택 시) | 규칙 |
|---|---|---|
| 트랙 SURFACE | 사각형 10(13) | 글자·선 색 = ui_track_colour(상태): 확정·외삽·잠정·기타 별 색, Tracks 표와 공유 |
| 트랙 MISSILE | 마름모 12(15), 반투명 채움 | ^^ |
| 트랙 ROTARY, UAV | 위 삼각형 11(14) | ^^ |
| 트랙 AIR, 기타 | 원 11(14) | ^^ |
| 잠정(TENTATIVE) 트랙 | 점 4 | 선택되지 않은 잠정 트랙은 라벨·리더·궤적 없이 점만 표시(대부분 한 스캔 안에 폐기되는 오경보이므로 화면 혼잡 방지, 숨기지는 않음) |
| 외삽(COASTING) 트랙 | 반경 9 점선 호 2개 추가 | 추측항법 중임을 표시 |
| 드웰 피드백 | HIT: 녹색 원 15(20) / MISS: 적색 점선 호 15(20) | 이번 CPI에 빔이 트랙을 조사한 결과(M-of-N 증거), dwell hit/miss rings 선택 시 |
| 선택 트랙 | 초점색 원 17 | 라벨 아래 거리·침로·속력 추가 |
| 속도 리더 | 화살표 | 속력 > 0.5 m/s이고 잠정이 아닐 때, leader_time_s(기본 60 s, View 탭 15~240 s) 후 예상 위치까지. 선분 > 26 px이고 간격 > 9 px이면 30 s마다 눈금 |
| 트랙 궤적 | 꺾은선 | 엔진 궤적 링(최대 64점)을 과거→현재로, 불투명도 30→150 |
| 공분산 타원 | 24각형 | 위치 공분산의 2σ 타원, covariance ellipses 또는 단축키 G |
| 라벨 | "T%03u" | 심볼 오른쪽 12 px |
| 플롯 | + 9, 불투명도 220 | plot-track association 선택 시 연관 트랙 위치까지 연관선(불투명도 110) |
| 진실 표적 | × 11, 불투명도 190 | 같은 리더 시간의 점선 침로선과 화살촉, 이름 라벨. 짝 트랙과의 침로 오차를 두 화살촉 각도로 읽게 함 |
| 플롯 이력 | 원 2.0(연관) / 1.7(비연관) | 연관 플롯은 탐지색, 비연관은 탐지색·잠정색 혼합(주황 계열)으로 오경보 산포를 구별 |
| 경로 이력 | 꺾은선(트랙 1.3 px, 진실 1.0 px) | 점이 많으면 1 + 점수/512 간격으로 솎음. 소실된 확정·외삽 트랙은 마지막 위치에 × 7 표시 |
입력 처리 규칙: 포인터가 PPI 패널 안이고 팝업이 없을 때만 처리한다. 원 안에서는 커서 거리·방위를 계산하여 상태표시줄과 좌하단 판독 상자에 공급한다. 휠 1단계마다 외곽 거리를 0.8배(확대)·1.25배(축소)로 바꾸되 하한 500 m, 상한은 엔진 전범위의 1.05배를 넘으면 전범위로 맞춘다. 더블클릭은 전범위 복귀와 선택 해제, 좌클릭은 트랙 표시가 켜져 있을 때 18 화소 이내 최근접 트랙을 선택(없으면 해제)한다.
○ 입력 데이터: `PWR_Frame`(비디오, 축 메타자료, 플롯·트랙·진실), U23 CSU 이력(포인터 대여), `UI_Context` 입력 상태, 표시 설정.
○ 출력 데이터: 캔버스 화소, `selected_track`, 커서 거리·방위(`cursor_on`, `cursor_range_m`, `cursor_bearing_deg`).
○ 지역 데이터: 색인표 2장과 캐시 키(`lut_w`, `lut_h`, `lut_cells`, `lut_bins`, `lut_range_max`, `lut_heading`), 공분산 꼭짓점 24개(스택).
알려진 제한사항(기준선 v1.0.0)
○ 색인표 캐시 키 누락: `ui_ppi_build_lut()`는 거리빈 위치 계산에 `range_first_m`과 `range_step_m`을 쓰지만 재구성 여부는 외곽 거리, 방위셀 수, 거리빈 수, 방위 기준만으로 판단한다(ui_ppi.c:91-95). DSP 탭에서 거리빈 수(기본 1000)를 유지한 채 거리 범위(span)를 넓히거나 표본화율을 바꾸면 거리빈 간격만 바뀌는데, 외곽 거리는 전범위가 줄어들 때만 보정되므로(ui_app.c:2266-2270) 색인표가 갱신되지 않는다. 영향은 비디오가 이전 거리척도로 그려져 거리환·플롯·트랙 심볼과 어긋나는 것이며, 척도 변경·창 크기 변경 등 다른 사유로 재구성될 때까지 지속된다. 권고 조치는 두 값을 캐시 키에 추가하는 것이다.
○ 방위 기준(`heading_up_deg`)을 바꾸는 운용 수단이 없어 북쪽 위 고정으로만 사용된다.
표: U21 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ PWR_Frame은 NULL일 수 있다(첫 프레임 이전).<br>○ ppi_video 크기 = ppi_az_cells × range_bins(uint8_t), 방위셀 ≤ 2048, 거리빈 ≤ 4096(16비트 색인 범위).<br>○ 이력 포인터가 NULL이면 해당 계층을 생략한다. 패널은 ui_ppi_layout()으로 매 프레임 지정한다. |
| 오류, 예외처리 | ○ 색인표 할당 실패: 해제 후 비디오 생략, 다음 프레임 재시도.<br>○ 프레임 NULL: 배경·거리환만 그리고 빔·심볼 생략.<br>○ 공분산 det ≤ 0 또는 tr ≤ 0: 타원 생략.<br>○ 현재 척도 밖(플롯 > R_max, 트랙 > 1.02·R_max, 경로 > 1.05·R_max) 심볼은 그리지 않는다. |
| 입력에 대한 응답 및 응답시간 | ○ 매 UI 프레임 갱신(목표 1/60 s). 휠·클릭·커서는 같은 프레임에 반영된다.<br>○ 색인표 재구성은 캐시 키가 바뀐 프레임에만 상자 전 화소에 대해 1회 수행되고, 평상시 비디오는 화소당 상수 비용이다. |
| 메모리 사용 | ○ 색인표: 2 × 상자 폭 × 높이 × 2 B(700×700 화소이면 1,960,000 B), 상자 크기 변경 시에만 재할당, ui_ppi_release()에서 해제.<br>○ 그 외 동적 할당 없음. 이력 자료는 U23 CSU 소유이며 포인터로만 참조한다. |
| 데이터 전송방법 | ○ 프레임 포인터 읽기(D-PWR-IEIR-008), 입력 문맥 읽기·hot 위젯 등록(D-PWR-IEIR-012), 캔버스 쓰기(U32 CSU), 컬러맵 조회(U24 CSU).<br>○ 선택 트랙 id는 UI_Ppi 필드로 U14 CSU와 공유한다. |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. UI 스레드에서만 호출된다. |
##### 4.1.10.1.2 함수설명
표: U21 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | UI_Rect, double | p->frame, box, cx, cy, radius | 패널, 내접 정사각형, 중심, 반경(화소) |
| ^^ | double | p->range_max_m, range_max_full_m | 외곽 거리, 엔진 전범위(초기 24000 m) |
| ^^ | double | p->heading_up_deg | 화면 위 방위(0 = 북) |
| ^^ | int32_t, double | p->cmap, video_gain_db, leader_time_s | 비디오 컬러맵(phosphor), 비디오 이득(dB), 리더 시간(60 s) |
| ^^ | int32_t | p->show_video, show_rings, show_beam, show_detections, show_tracks, show_trails, show_truth, show_labels, show_gates | 계층 표시(진실·공분산만 기본 꺼짐) |
| ^^ | const UI_PathSet*, const UI_PlotHistory* | p->track_paths, truth_paths, plot_hist | 응용이 빌려준 이력 |
| ^^ | double, int32_t | p->hist_retain_s, show_track_paths, show_truth_paths, show_plot_hist, show_assoc, show_dwell | 이력 보존시간(300 s)과 이력 계층 표시(진실 경로만 기본 꺼짐) |
| ^^ | int32_t, double | p->selected_track, cursor_on, cursor_range_m, cursor_bearing_deg | 선택 트랙, 커서 판독 |
| ^^ | uint16_t*, int32_t, double | p->lut_az, lut_rg, lut_w, lut_h, lut_cells, lut_bins, lut_range_max, lut_heading | 극좌표 색인표와 캐시 키 |
| ^^ | #define | UI_PPI_OUTSIDE | 범위 밖 표시값 0xFFFF |
| 함수 | static double | ui_max_d() | 실수 최대값 |
| ^^ | void | ui_ppi_init() | 기본값 설정 |
| ^^ | void | ui_ppi_release() | 색인표 해제 |
| ^^ | void | ui_ppi_layout() | 내접 정사각형·중심·반경 계산 |
| ^^ | static void | ui_ppi_build_lut() | 극좌표 색인표 구축(캐시) |
| ^^ | static void | ui_ppi_polar_to_px() | (거리, 방위) → 화면 좌표 |
| ^^ | static void | ui_ppi_enu_to_px() | (동, 북) → 화면 좌표 |
| ^^ | UI_Color | ui_track_colour() | 트랙 상태별 색(표와 공유) |
| ^^ | int | ui_ppi_input() | 척도 확대·선택·커서 입력 처리 |
| ^^ | static void | ui_ppi_draw_video() | 레이다 비디오 그리기 |
| ^^ | static void | ui_ppi_draw_rings() | 거리환·방위선·십자선 |
| ^^ | static void | ui_ppi_draw_beam() | 빔 잔광·조준선 |
| ^^ | static void | ui_ppi_draw_plot_history() | 플롯 이력 점 |
| ^^ | static void | ui_ppi_draw_paths() | 트랙·진실 경로 이력 |
| ^^ | static const PWR_Track* | ui_ppi_find_track() | id로 트랙 찾기 |
| ^^ | static void | ui_ppi_draw_detections() | 플롯 심볼·연관선 |
| ^^ | static void | ui_ppi_draw_covariance() | 2σ 공분산 타원 |
| ^^ | static void | ui_ppi_draw_tracks() | 트랙 심볼·궤적·리더·라벨 |
| ^^ | static void | ui_ppi_draw_truth() | 진실 표적 심볼·침로선 |
| ^^ | void | ui_ppi_draw() | PPI 전체 그리기(계층 순서 제어) |
###### 4.1.10.1.2.1 ui_ppi_build_lut()
표: ui_ppi_build_lut() 함수 내역 {kv w=16,84}
| 기능 | PPI 상자의 각 화소에 대응하는 방위셀·거리빈 색인표를 필요할 때만 구축 |
| 모함수명 | ui_ppi_draw() |
| 소스파일명 | PWRadarUI/src/ui_ppi.c |
| 입 력 | UI_Ppi* p, int32_t cells(방위셀 수), int32_t bins(거리빈 수), double range_first_m, double range_step_m |
| 출 력 | 없음(void) — p->lut_az, p->lut_rg와 캐시 키 갱신 |
| 처 리 | 1 상자 크기나 cells·bins가 1 미만이면 복귀한다.<br>2 상자 크기가 바뀌었으면 두 표를 재할당하고(실패 시 ui_ppi_release() 후 복귀) 캐시를 무효화한다.<br>3 외곽 거리, cells, bins, 방위 기준이 모두 캐시 키와 같으면 복귀한다.<br>4 캐시 키를 갱신하고 상자의 모든 화소 (x, y)에 대해<br>  4.1 중심으로부터 거리 d가 반경을 넘으면 두 표에 0xFFFF를 쓴다.<br>  4.2 방위 β = atan2(dx, −dy)·180/π + heading을 [0, 360)으로 정규화하고 방위셀 a = round(β/360·cells)를 cells로 순환시킨다.<br>  4.3 거리 R = d/R_px·R_max에서 거리빈 r = round((R − range_first)/range_step)를 구하고, 0~bins−1 밖이면 0xFFFF를 쓴다.<br>  4.4 그 외에는 a, r을 기록한다. |
###### 4.1.10.1.2.2 ui_ppi_draw_video()
표: ui_ppi_draw_video() 함수 내역 {kv w=16,84}
| 기능 | 색인표와 컬러맵으로 엔진의 극좌표 비디오를 PPI 화소에 그림 |
| 모함수명 | ui_ppi_draw() |
| 소스파일명 | PWRadarUI/src/ui_ppi.c |
| 입 력 | UI_Canvas* cv, UI_Ppi* p, const PWR_Frame* f(ppi_video, range_bins) |
| 출 력 | 없음(void) — 캔버스 화소 |
| 처 리 | 1 컬러맵 표를 얻고 이득 정수 g = (int)(video_gain_db × 4)를 구한다.<br>2 색인표·프레임·비디오가 없거나 상자와 클립 영역의 교집합이 비면 복귀한다.<br>3 교집합의 각 행·열에 대해 방위 색인이 0xFFFF이면 건너뛴다.<br>4 v = ppi_video[a × range_bins + r] + g를 0~255로 포화시키고 팔레트 색을 화소에 쓴다. |
###### 4.1.10.1.2.3 ui_ppi_input()
표: ui_ppi_input() 함수 내역 {kv w=16,84}
| 기능 | PPI 위의 포인터·휠·클릭 입력으로 커서 판독, 거리척도, 트랙 선택을 갱신 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_ppi.c |
| 입 력 | UI_Context* c, UI_Ppi* p, uint32_t id(위젯 id), const PWR_Frame* f(NULL 가능) |
| 출 력 | int 1(선택 변경), 0(변경 없음) |
| 처 리 | 1 cursor_on = 0으로 두고, 팝업이 열려 있거나 포인터가 패널 밖이면 0을 반환한다.<br>2 hot 위젯으로 등록하고 커서 모양을 십자로 둔다.<br>3 포인터가 원 안이면 커서 방위·거리를 계산하고 cursor_on = 1로 둔다.<br>4 휠 입력이 있으면 R_max ← R_max × 0.8^wheel, 하한 500 m, 1.05·전범위 초과 시 전범위로 두고 휠을 소비한다.<br>5 더블클릭이면 전범위로 복귀하고 선택을 해제한다.<br>6 좌클릭이고 트랙 표시가 켜져 있으면 각 트랙의 화면 위치와 포인터 거리를 비교하여 18 px 이내 최근접 트랙 id(없으면 0)를 선택하고, 바뀌었으면 1을 반환한다. |
###### 4.1.10.1.2.4 ui_ppi_draw()
표: ui_ppi_draw() 함수 내역 {kv w=16,84}
| 기능 | PPI 전체를 계층 순서에 따라 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_ppi.c |
| 입 력 | UI_Canvas* cv, UI_Ppi* p, const PWR_Frame* f(NULL 가능) |
| 출 력 | 없음(void) — 캔버스 화소, 색인표 캐시 |
| 처 리 | 1 패널로 클리핑하고 배경을 채운다.<br>2 프레임이 있고 비디오 표시가 켜져 있으면 ui_ppi_build_lut() 후 ui_ppi_draw_video()를 호출한다.<br>3 거리환 표시가 켜져 있으면 ui_ppi_draw_rings()를 호출한다.<br>4 프레임이 있으면 플롯 이력, 진실 경로, 트랙 경로를 각 표시 설정에 따라 프레임 시각 기준으로 그린다.<br>5 빔, 진실 표적, 플롯, 트랙을 각 표시 설정에 따라 차례로 그린다.<br>6 커서가 켜져 있으면 중심에서 커서까지 선, 커서 원, 좌하단 "거리 km / 방위°" 판독 상자를 그린다.<br>7 프레임이 있으면 좌상단에 "PPI scale 척도 km 컬러맵", 우상단에 빔 방위와 스캔 수를 쓰고 클리핑을 해제한다. |
###### 4.1.10.1.2.5 ui_ppi_draw_tracks()
표: ui_ppi_draw_tracks() 함수 내역 {kv w=16,84}
| 기능 | 트랙별 궤적, 분류 심볼, 상태·드웰·선택 표식, 속도 리더, 공분산 타원, 라벨을 그림 |
| 모함수명 | ui_ppi_draw() |
| 소스파일명 | PWRadarUI/src/ui_ppi.c |
| 입 력 | UI_Canvas* cv, const UI_Ppi* p, const PWR_Frame* f(tracks, track_count) |
| 출 력 | 없음(void) — 캔버스 화소 |
| 처 리 | 1 각 트랙의 상태색과 선택 여부를 구하고, 1.02·R_max 밖이면 건너뛴다.<br>2 선택되지 않은 잠정 트랙은 점 4 px만 그리고 다음 트랙으로 넘어간다.<br>3 궤적 표시가 켜져 있고 2점 이상이면 링을 (trail_head + 64 + 1 + k − trail_count) mod 64 순으로 과거→현재로 따라 점점 진해지는 선으로 잇는다.<br>4 분류별 심볼을 그리고, 외삽 트랙이면 점선 호를, 드웰 표시가 켜져 있으면 HIT 녹색 원 또는 MISS 적색 점선 호를, 선택 트랙이면 초점 원을 덧그린다.<br>5 속력 > 0.5 m/s이고 잠정이 아니면 leader_time_s 후 예상 위치까지 화살표를 그리고, 조건이 맞으면 30 s 간격 눈금을 그린다.<br>6 공분산 표시가 켜져 있으면 ui_ppi_draw_covariance()를 호출한다.<br>7 라벨 표시가 켜져 있으면 "T%03u"와(선택 시) 거리·침로·속력을 쓴다. |
공분산 타원은 트랙 위치 공분산 P = [P_xx P_xy; P_xy P_yy]의 고유값 분해로 구한 2σ 타원을 24각형으로 근사한다. 고유값 λ₁ ≥ λ₂(음수이면 0)와 장축 각 θ를 구한 뒤 u = 2πi/24(i = 0…23)에서 꼭짓점을 만들어 화면 좌표로 변환하고 불투명도 110의 선으로 잇는다.
$$ λ₁,₂ = tr/2 ± √(max(tr²/4 − det, 0)),  θ = ½·atan2(2·P_xy, P_xx − P_yy)
$$ x = x_t + 2√λ₁·cos u·cos θ − 2√λ₂·sin u·sin θ,  y = y_t + 2√λ₁·cos u·sin θ + 2√λ₂·sin u·cos θ
#### 4.1.10.2 U22 과학 플롯 CSU(D-PWR-SFR-025)
##### 4.1.10.2.1 설계 제한사항
U22 CSU는 엔지니어에게 익숙한 MATLAB 플롯 어휘(axes, xlim/ylim, plot, stairs, area, scatter, semilogx/semilogy, grid, legend, imagesc, colormap, caxis, colorbar, datacursormode, zoom/pan)를 C 구조체 `UI_Axes`와 함수로 옮긴 것이다. 축 객체는 보기 범위(`xmin`~`ymax`)와 전체 범위(`xfull_*`, `yfull_*`)를 분리하여 보존하며, 확대·이동은 보기 범위만 바꾸고 더블클릭은 전체 범위로 복귀시킨다. 레이다 산출물은 모두 균일 격자 위의 값이므로 계열 함수는 x 배열 대신 (x0, dx)를 받아 x(i) = x0 + i·dx로 계산한다.
눈금은 1-2-2.5-5 선택 규칙을 쓴다. 원시 간격 (hi − lo) ÷ 목표 분할 수의 10의 거듭제곱 아래 단위를 구한 뒤 가수를 1, 2, 2.5, 5, 10 중 같거나 큰 첫 값으로 올린다. 2.5를 포함하는 근거는 dB 축에서 2.5 dB 간격이 2나 5보다 읽기 좋기 때문이다. 목표 분할 수는 상자 크기에 따라 y축 8(높이 > 220 px)·5(> 120 px)·3, x축 10(폭 > 520 px)·6(> 260 px)·4로 정하고 눈금은 최대 32개이다. 보조 눈금은 가수 2.5·5인 간격을 5분할, 그 외를 4분할한다. 로그 축은 10의 거듭제곱마다 주 눈금("1e%d")을, 그 사이 2~9배 위치에 보조 격자(9분할)를 둔다.
$$ mag = 10^⌊log10(raw)⌋,  step = mag × min{m ∈ (1, 2, 2.5, 5, 10) : m ≥ raw ÷ mag}
눈금 문자열의 소수 자릿수는 간격에서 정한다(⌈−log10(step) + 0.2⌉, 0~6자리). 값의 크기가 10⁶ 이상이거나 10⁻³ 미만(0 제외)이면 유효숫자 3자리 지수 표기로 바꾸고, 간격의 10⁻⁹배보다 작은 값은 0으로 표시하여 "−0.000" 같은 잔차 표기를 막는다.
축 배치 규칙: 왼쪽 여백 = y 눈금 문자열 최대 폭 + 10 px(+ y 축 제목 줄높이 + 2 px), 오른쪽 8 px, 위쪽 = 제목이 있으면 굵은 글꼴 줄높이 + 6 px 아니면 6 px, 아래쪽 = 눈금 줄높이 + 8 px(+ x 축 제목 줄높이)이며 자료 상자는 최소 8×8 px이다. 눈금 문자열 폭이 왼쪽 여백을 정하므로 배치 직전에 눈금을 먼저 계산한다. y축 오른쪽 배치와 등배율(axis equal) 옵션을 지원한다.
상호작용 규칙은 아래 표와 같다. 데이터 커서 판독은 "%.4g 단위 %.4g 단위" 형식이며 상자 오른쪽·위로 넘치면 반대편에 놓는다.
표: U22 CSU 축 상호작용 규칙 {w=26,74}
| 조작 | 동작 |
|---|---|
| 휠 | 포인터 위치를 고정점으로 보기 범위를 0.85^wheel배(로그 축은 로그 공간에서) 확대·축소 |
| Ctrl + 휠 / Shift + 휠 | Ctrl이면 y축만, Shift이면 x축만 확대·축소 |
| 좌 끌기 | 고무줄 상자 확대(가로·세로 모두 6 px 초과일 때 적용), 진행 중 반투명 상자 표시 |
| 중간 끌기, Shift + 좌 끌기 | 이동(로그 축 방향은 이동하지 않음) |
| 더블클릭 | 전체 범위로 복귀(zoom to fit) |
| 우클릭(수식키 없음) | 데이터 커서 고정·해제 토글, 고정 시 "locked" 표시 |
| 포인터 이동 | 커서가 고정되지 않았으면 데이터 커서(점선 십자, 원, 값 상자) 갱신 |
선 계열은 표본 수가 화면 열 수보다 많으면 열마다 담당 구간 [⌊c·n/cols⌋, ⌊(c+1)·n/cols⌋)의 최소·최대 한 쌍만 정점으로 남긴다. 1000빈 거리 단면을 400 px 축에 그리면 1000개 선분이 400열로 줄면서도 보이는 포락선은 보존되고, 오실로스코프와 같은 방식이므로 창이 좁아도 부엽 첨두가 사라지지 않는다. 면적 계열은 열마다 최대값까지 1 px 막대를 채운다. 정점 버퍼는 함수 정적 배열(최대 16384점)로 두어 매 프레임 할당을 피한다.
`ui_imagesc()`는 자료 전체 범위를 현재 보기 범위의 화면 좌표로 사상한 직사각형에 영상을 그리고 축 상자로 클리핑한다. 확대된 축에서는 사상 직사각형이 상자보다 커지므로 확대된 부분 영상이 보인다. 0행이 y 최저값(아래)에 오도록 상하를 뒤집어 그리며(MATLAB `axis xy`), 근접 표본 또는 이중선형 보간을 선택한다. 색 변환은 [clim0, clim1]을 0~255 색인으로 선형 사상한다. 컬러바는 폭 14 px 막대(위가 상한)와 눈금(막대 높이 > 200 px이면 8분할, 아니면 5분할 목표), 위쪽 단위 문자열로 구성한다. 범례는 네 모서리 중 하나에 반투명 상자로 그리며 선 견본(20 px) 또는 표식을 쓴다.
○ 입력 데이터: 자료 배열(float, 균일 격자)과 개수, 축 상태, 색범위·컬러맵, `UI_Context` 입력.
○ 출력 데이터: 캔버스 화소, 갱신된 보기 범위·커서·고무줄 상태, 보기 변경 여부.
○ 지역 데이터: 정점 정적 버퍼(계열용 float 16384점 × 2, xy 계열용 8192점 × 2), 축 객체 내 눈금 2벌(각 최대 32개).
알려진 제한사항(기준선 v1.0.0)
○ 수식키 안내 불일치: 구현(ui_plot.c:351-353)과 모듈 주석(ui_plot.c:271)은 Ctrl + 휠 = y축, Shift + 휠 = x축이나, 콘솔 도움말(ui_app.c:1879-1880)은 반대로 안내한다(U12 CSU 참조). 또한 모듈 주석의 "Right drag pan"(ui_plot.c:274)은 구현되어 있지 않으며 우클릭은 커서 고정에 쓰인다. 주석과 도움말을 구현에 맞출 것을 권고한다.
○ `ui_axes_set_full()`은 전체 범위와 함께 보기 범위도 덮어쓴다(ui_plot.c:128-133). 매 프레임 호출하는 쪽에서는 사용자 확대가 소실되며, U15 CSU의 RTI 확대 결함의 원인이다. 전체 범위만 갱신하는 함수를 추가하거나 호출 측에서 범위 변경 시에만 호출할 것을 권고한다.
○ 확대·이동에 한계가 없어 보기 범위가 전체 범위를 벗어나거나 매우 좁아질 수 있다(ui_plot.c:278-315, 390-403). 더블클릭으로 복귀한다.
○ `ui_imagesc()`는 선형 축을 전제하며 로그 축에서 영상을 왜곡 보정하지 않는다(ui_plot.c:864-885). 콘솔은 로그 축을 사용하지 않는다.
○ 정적 정점 버퍼(ui_plot.c:641-642, 719-720) 때문에 재진입이 불가하므로 UI 단일 스레드에서만 호출해야 한다.
※ 데시메이션 주석은 "열 안에서 단조가 되도록 순서를 정한다"고 적고 있으나 구현은 항상 최대→최소 순으로 낸다(ui_plot.c:690-693). 포락선 보존에는 영향이 없다.
표: U22 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 계열 자료는 균일 격자의 float 배열(n ≥ 1, 선·xy 계열은 n ≥ 2)이며 NULL이면 그리지 않는다.<br>○ 영상 자료는 행 우선 rows × cols 배열이며 0행이 최저 y이다.<br>○ 로그 축 값은 양수여야 하며 0 이하이면 1e-12로 대체한다.<br>○ ui_axes_set_lim()은 x1 > x0, y1 > y0일 때만 적용한다. |
| 오류, 예외처리 | ○ 퇴화 범위(hi ≤ lo): 눈금 1개, 좌표변환은 상자 경계 반환.<br>○ 고무줄 6 px 이하: 확대 없이 종료.<br>○ 팝업이 열려 있으면 입력을 처리하지 않는다.<br>○ 정점 버퍼 상한 초과분은 그리지 않으며, 영상 가시 폭이 4096 px를 넘으면 렌더러가 생략한다. |
| 입력에 대한 응답 및 응답시간 | ○ 눈금은 매 프레임 재계산된다. 확대·이동·커서 조작은 같은 프레임에 반영된다.<br>○ 계열 정점 수는 데시메이션으로 화면 열 수의 2배 이하로 제한된다. |
| 메모리 사용 | ○ 동적 할당 없음.<br>○ 정적 버퍼: float 16384점 × 2(128 KiB), float 8192점 × 2(64 KiB).<br>○ UI_Axes(호출자 소유)는 눈금 2벌과 제목·축 이름(96 B, 64 B × 2)을 포함한다. |
| 데이터 전송방법 | ○ 호출자 소유 UI_Axes를 포인터로 갱신, 자료 배열은 포인터 참조(D-PWR-IEIR-008).<br>○ 입력은 UI_Context에서 읽고 휠을 소비한다(D-PWR-IEIR-012). 출력은 캔버스(U32 CSU), 색은 U24 CSU. |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. |
##### 4.1.10.2.2 함수설명
표: U22 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | UI_Rect | a->frame, a->box | 전체 영역, 자료 상자 |
| ^^ | double | a->xmin, xmax, ymin, ymax / xfull_min, xfull_max, yfull_min, yfull_max | 보기 범위 / 전체 범위 |
| ^^ | int32_t | a->xlog, ylog, grid, box_on, y_right, equal_aspect | 로그 축, 격자(0·1·2), 테두리, y축 오른쪽, 등배율 |
| ^^ | char[] | a->title, xlabel, ylabel, xunit, yunit | 제목(96), 축 이름(64), 단위(16) |
| ^^ | int32_t, double | a->allow_zoom/pan/cursor, zooming, panning, zx0~zy1, pan_* | 상호작용 허용·진행 상태 |
| ^^ | int32_t, double | a->cursor_on, cursor_x, cursor_y, cursor_locked | 데이터 커서 |
| ^^ | UI_Ticks | a->xt, a->yt | x·y 눈금(pos, text[20], count, minor_per) |
| ^^ | #define | UI_MAX_TICKS, UI_AXES_TITLE_CAP, UI_AXES_LABEL_CAP, UI_PLOT_MAX_PTS | 32, 96, 64, 8192 |
| ^^ | static float | px[], py[] | 정점 버퍼(계열 16384, xy 8192) |
| 함수 | static double | ui_nice_step() | 1-2-2.5-5-10 간격 선택 |
| ^^ | void | ui_format_tick() | 눈금 문자열 형식화 |
| ^^ | void | ui_ticks_linear() | 선형 눈금 산출 |
| ^^ | void | ui_ticks_log() | 로그(10의 거듭제곱) 눈금 산출 |
| ^^ | void | ui_axes_init() | 축 초기화(격자 1, 상호작용 허용) |
| ^^ | void | ui_axes_set_lim() | 보기 범위 설정 |
| ^^ | void | ui_axes_set_full() | 전체·보기 범위 동시 설정 |
| ^^ | void | ui_axes_reset_view() | 보기를 전체 범위로 복귀 |
| ^^ | void | ui_axes_set_title() | 형식 문자열 제목 설정 |
| ^^ | void | ui_axes_layout() | 눈금 계산과 자료 상자 배치 |
| ^^ | double | ui_axes_x2px(), ui_axes_y2px() | 자료 → 화면 좌표(선형·로그) |
| ^^ | double | ui_axes_px2x(), ui_axes_px2y() | 화면 → 자료 좌표 |
| ^^ | static void | ui_axes_zoom_about() | 고정점 기준 확대·축소 |
| ^^ | int | ui_axes_input() | 커서·확대·이동·고무줄 입력 처리 |
| ^^ | void | ui_axes_draw_bg() | 상자 배경과 주·보조 격자 |
| ^^ | void | ui_axes_draw_frame() | 테두리·눈금·눈금 문자열·축 이름·제목 |
| ^^ | void | ui_axes_draw_overlay() | 고무줄 상자·데이터 커서 |
| ^^ | static void | ui_plot_trace_decim() | 최소/최대 데시메이션 선·계단 그리기 |
| ^^ | void | ui_plot_line(), ui_plot_stairs() | 균일 격자 선·계단 계열 |
| ^^ | void | ui_plot_line_xy() | 임의 (x, y) 선 계열 |
| ^^ | void | ui_plot_area() | 기준선까지 면적 채움 |
| ^^ | void | ui_plot_scatter() | 산점 표식 |
| ^^ | void | ui_plot_vline(), ui_plot_hline() | 수직·수평 기준선(실선·점선) |
| ^^ | void | ui_legend() | 범례 상자 |
| ^^ | void | ui_imagesc() | 색범위 사상 영상 |
| ^^ | void | ui_colorbar() | 컬러바와 눈금 |
###### 4.1.10.2.2.1 ui_ticks_linear()
표: ui_ticks_linear() 함수 내역 {kv w=16,84}
| 기능 | [lo, hi] 구간에 목표 분할 수에 가까운 1-2-2.5-5 간격 눈금과 문자열을 산출 |
| 모함수명 | ui_axes_layout(), ui_colorbar(), ui_ppi_draw_rings() |
| 소스파일명 | PWRadarUI/src/ui_plot.c |
| 입 력 | UI_Ticks* t, double lo, double hi, int32_t want(목표 분할 수, 최소 2) |
| 출 력 | 없음(void) — t->pos, t->text, t->count, t->minor_per |
| 처 리 | 1 t를 0으로 채우고 want < 2이면 2로 둔다.<br>2 hi ≤ lo이면 lo 하나만 눈금으로 두고 복귀한다.<br>3 step = ui_nice_step((hi − lo)/want)로 간격을 정한다.<br>  3.1 ui_nice_step()은 mag = 10^⌊log10(raw)⌋, norm = raw/mag를 구해 norm ≤ 1, 2, 2.5, 5이면 각각 1, 2, 2.5, 5배, 그 외 10배의 mag를 반환한다.<br>4 첫 눈금 first = ⌈lo/step − 1e-9⌉ × step을 구한다.<br>5 간격의 가수가 2.5 근처(2.2~2.8)이거나 4.5보다 크면 보조 5분할, 아니면 4분할로 둔다.<br>6 i = 0부터 최대 32개까지 v = first + i·step이 hi + 1e-6·step 이하인 동안 위치를 기록하고 ui_format_tick()으로 문자열을 만든다. |
###### 4.1.10.2.2.2 ui_axes_layout()
표: ui_axes_layout() 함수 내역 {kv w=16,84}
| 기능 | 현재 보기 범위로 눈금을 계산하고 눈금 문자열·축 이름·제목이 들어갈 여백을 뺀 자료 상자를 배치 |
| 모함수명 | app_draw_scope(), app_draw_rd(), app_draw_rti(), app_draw_spectrum() |
| 소스파일명 | PWRadarUI/src/ui_plot.c |
| 입 력 | UI_Axes* a, UI_Rect frame |
| 출 력 | 없음(void) — a->frame, a->box, a->xt, a->yt(등배율 시 보기 범위) |
| 처 리 | 1 y축은 로그이면 ui_ticks_log(), 아니면 높이에 따라 목표 8·5·3분할로 ui_ticks_linear()를 호출한다.<br>2 x축은 로그이면 ui_ticks_log(), 아니면 폭에 따라 목표 10·6·4분할로 ui_ticks_linear()를 호출한다.<br>3 y 눈금 문자열의 최대 폭을 구해 왼쪽 여백(최대 폭 + 10)을 정하고 오른쪽 8, 위(제목 유무), 아래(눈금 높이 + 8) 여백을 정한다.<br>4 축 이름이 있으면 해당 여백에 줄높이를 더하고, y축 오른쪽 배치이면 좌우 여백을 맞바꾼다.<br>5 자료 상자를 최소 8×8 px로 정한다.<br>6 등배율이면 화소당 자료 단위가 큰 쪽에 맞춰 다른 축의 보기 범위를 중심 기준으로 넓힌다. |
###### 4.1.10.2.2.3 ui_axes_input()
표: ui_axes_input() 함수 내역 {kv w=16,84}
| 기능 | 축 상자 위의 포인터 입력으로 데이터 커서, 휠 확대, 전체보기, 이동, 고무줄 확대를 처리 |
| 모함수명 | app_draw_scope(), app_draw_rd(), app_draw_rti(), app_draw_spectrum() |
| 소스파일명 | PWRadarUI/src/ui_plot.c |
| 입 력 | UI_Context* c, UI_Axes* a, uint32_t id |
| 출 력 | int 1(보기 범위 변경), 0(변경 없음) |
| 처 리 | 1 팝업이 없고 포인터가 상자 안이면 hot 위젯으로 등록하고 십자 커서를 쓴다.<br>2 커서 허용 시 고정되지 않았으면 포인터 위치의 자료 좌표로 커서를 갱신(밖이면 끔)하고, 상자 안에서 수식키 없는 우클릭이면 고정을 토글한다.<br>3 상자 안 휠이면 k = 0.85^wheel로 ui_axes_zoom_about()을 호출하되 Ctrl이면 x를, Shift이면 y를 제외하고 휠을 소비한다.<br>4 상자 안 더블클릭이면 ui_axes_reset_view()로 복귀하고 고무줄을 취소한다.<br>5 이동 허용 시 중간 버튼 또는 Shift+좌 버튼 누름으로 이동을 시작하여 시작 범위를 보관하고, 버튼이 눌린 동안 포인터 이동량 × (범위/상자 크기)만큼 선형 축 범위를 옮긴다.<br>6 이동 중이 아니면 수식키 없는 좌 버튼 누름으로 고무줄을 시작하고, 좌 버튼을 놓으면 가로·세로가 모두 6 px를 넘을 때 그 사각형을 자료 좌표로 바꾸어 보기 범위로 설정한다. |
###### 4.1.10.2.2.4 ui_plot_trace_decim()
표: ui_plot_trace_decim() 함수 내역 {kv w=16,84}
| 기능 | 균일 격자 계열을 화면 열당 최소/최대 데시메이션하여 선 또는 계단으로 그림 |
| 모함수명 | ui_plot_line(), ui_plot_stairs() |
| 소스파일명 | PWRadarUI/src/ui_plot.c |
| 입 력 | UI_Canvas* cv, const UI_Axes* a, const float* y, int32_t n, double x0, double dx, UI_Color col, double width, int stairs |
| 출 력 | 없음(void) — 캔버스 화소 |
| 처 리 | 1 y가 NULL이거나 n < 1이면 복귀한다.<br>2 자료 첫·끝 x의 화면 간격으로 열 수 cols를 구한다.<br>3 cols ≥ n이거나 cols < 2이면 모든 표본을 정점으로 변환한다(계단이면 이전 y로 수평 정점을 하나 더 넣음).<br>4 그 외에는 열 c마다 구간 [⌊c·n/cols⌋, ⌊(c+1)·n/cols⌋)의 최소·최대를 구해 구간 중앙 x에 최대·최소 두 정점을 낸다.<br>5 정점 수는 정적 버퍼(16384) 안으로 제한한다.<br>6 자료 상자로 클리핑하여 꺾은선을 그린다. |
###### 4.1.10.2.2.5 ui_imagesc()
표: ui_imagesc() 함수 내역 {kv w=16,84}
| 기능 | rows × cols 자료를 색범위와 컬러맵으로 사상하여 축의 전체 범위 위치에 영상으로 그림 |
| 모함수명 | app_draw_rd(), app_draw_rti() |
| 소스파일명 | PWRadarUI/src/ui_plot.c |
| 입 력 | UI_Canvas* cv, const UI_Axes* a, const float* data, int32_t rows, int32_t cols, double clim0, double clim1, UI_ColormapId cmap, int smooth |
| 출 력 | 없음(void) — 캔버스 화소 |
| 처 리 | 1 자료 상자로 클리핑한다.<br>2 전체 범위의 네 모서리(xfull_min/max, yfull_min/max)를 현재 보기 기준 화면 좌표로 변환하여(x는 내림·올림, y는 상하 반전) 대상 직사각형을 만든다.<br>3 ui_blit_field()에 대상 직사각형, 자료, 색범위, 컬러맵 표, 상하 반전(1), 보간 여부를 넘겨 그린다(값 → 색인 k = (v − clim0) × 255/(clim1 − clim0), 0~255 포화).<br>4 클리핑을 해제한다. |
#### 4.1.10.3 U23 전시 이력 관리 CSU(D-PWR-IDR-005)
##### 4.1.10.3.1 설계 제한사항
엔진은 현재 상황(플롯·트랙)과 트랙당 짧은 심볼 궤적(최대 64점, `PWR_TRACK_TRAIL_LEN`)만 게시한다. 장기 이력은 표시 상태이지 신호처리 상태가 아니므로, U23 CSU가 콘솔이 이미 획득한 프레임에서 누적한다. 이렇게 하면 엔진의 메모리·처리량이 전시 요구와 무관하게 유지되고, 이력 보존시간을 운용자가 엔진 재구성 없이 바꿀 수 있다.
경로는 키(트랙 id 또는 진실 표적 id)별 `UI_Path`로 관리하고 점은 시간순으로 저장한다. 새 점이 직전 끝점에서 최소 간격(호출자 지정, 콘솔은 25 m) 미만이면 점을 늘리지 않고 끝점의 위치·시각을 갱신한다. 그 결과 정지 표적은 항상 최신 1점으로 유지되고, 수 시간 분량의 상황도 수백 KB 안에 들어가며 그리기 비용이 제한된다(소스 주석 기준). 매 프레임 시작 시 모든 경로를 미관측(`alive = 0`)으로 표시하고 점을 받은 경로만 살아 있게 하여, U21 CSU가 소실된 트랙의 마지막 위치에 × 표식을 그릴 수 있게 한다.
정리는 보존시간 T_ret 기준이다. 각 경로와 플롯 이력에서 시각이 t_now − T_ret보다 이른 앞부분을 한 번에 밀어내고(`memmove`), 미관측이면서 비어 버린 경로는 마지막 원소와 맞바꾸어 제거한다. 용량 상한에 이르면 보존시간과 무관하게 가장 오래된 1/4을 버려 메모리 상한을 보장한다.
표: U23 CSU 용량·할당 규칙 {w=24,26,50}
| 대상 | 상수 | 규칙 |
|---|---|---|
| 경로 집합(UI_PathSet) | UI_PATHSET_INITIAL 16 | 첫 경로 생성 시 16개, 이후 2배씩 증가(realloc). clear 시 배열은 재사용 |
| 경로 점(UI_Path) | UI_PATH_INITIAL 64, UI_PATH_MAX_POINTS 8192 | 64점에서 2배씩 증가, 8192점 도달 후에는 가장 오래된 2048점(1/4) 삭제 |
| 플롯 이력(UI_PlotHistory) | UI_PLOT_HIST_CAP 16384 | 첫 추가 시 16384개 일괄 할당, 가득 차면 가장 오래된 4096개(1/4) 삭제 |
○ 입력 데이터: 키, 분류, 트랙 상태, 동·북 위치(m), 시나리오 시각(s), 최소 간격(m), 보존시간(s), 플롯 SNR(dB)과 연관 트랙 id.
○ 출력 데이터: 갱신된 `UI_PathSet`, `UI_PlotHistory`(U21 CSU가 const 포인터로 읽음).
○ 지역 데이터: 없음(모든 상태는 호출자 소유 구조체).
※ 시각 역행(엔진 리셋)은 U12 CSU의 `app_history_feed()`가 감지하여 이력을 비우므로, U23 CSU는 시각이 단조 증가한다고 가정한다.
알려진 제한사항(기준선 v1.0.0)
○ 용량 상한 도달 시 보존시간 안의 자료도 가장 오래된 1/4이 손실된다(ui_history.c:89-95, 169-175). 예를 들어 보존시간(기본 300 s, 최대 3600 s) 안에 플롯이 16384개를 넘으면 오래된 플롯 이력이 보존시간보다 먼저 사라진다. 의도된 메모리 상한 설계이다.
○ 경로 탐색은 키에 대한 선형 탐색이다(ui_history.c:43-46). 점 1개 추가마다 경로 수에 비례하는 비용이 들며, 트랙 상한(128)과 진실 표적 상한(64) 규모에서 사용한다.
○ 경로 제거가 원소 맞바꿈이라 경로 순서(그리기 순서)가 바뀔 수 있다(ui_history.c:130). 기능상 영향은 없다.
표: U23 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 경로 키는 집합 안에서 유일해야 한다(트랙 id, 진실 id를 별도 집합으로 관리).<br>○ 시각은 단조 증가해야 하며 역행 시 호출자가 clear한다.<br>○ min_step_m ≥ 0, retain_s > 0. |
| 오류, 예외처리 | ○ 경로 배열·점 배열 재할당 실패: 해당 경로 또는 점을 추가하지 않고 기존 자료를 유지한다.<br>○ 플롯 이력 최초 할당 실패: 해당 플롯을 버린다(다음 추가 시 재시도).<br>○ release·clear는 NULL을 무시한다. |
| 입력에 대한 응답 및 응답시간 | ○ 새 프레임당 1회 호출되며 시간 제약은 없다. 비용은 (경로 수 × 추가 점 수) 탐색과 정리 시 밀어내기에 비례한다. |
| 메모리 사용 | ○ 경로 점 16 B, 경로당 최대 8192점(131,072 B), 경로 구조체 32 B(64비트).<br>○ 플롯 표식 24 B × 16384개 = 393,216 B(일괄 할당).<br>○ 해제는 ui_pathset_release(), ui_plot_history_release()가 수행한다. |
| 데이터 전송방법 | ○ 호출자(App) 소유 구조체를 포인터로 갱신하고, U21 CSU에 const 포인터로 대여한다(복사 없음). |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. 동기화가 없으므로 UI 스레드에서만 호출한다. |
##### 4.1.10.3.2 함수설명
표: U23 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | UI_PathPoint | x_m, y_m(float), t_s(double) | 경로 점(동·북 m, 기록 시각) |
| ^^ | UI_Path | key, cls, state, alive, count, cap, pts | 키별 경로(분류·최종 상태·관측 여부·점 배열) |
| ^^ | UI_PathSet | paths, count, cap | 경로 집합 |
| ^^ | UI_PlotMark | x_m, y_m, t_s, snr_db, assoc_track_id | 플롯 이력 표식(0은 비연관) |
| ^^ | UI_PlotHistory | marks, count, cap | 플롯 이력(시간순) |
| ^^ | #define | UI_PATH_MAX_POINTS, UI_PLOT_HIST_CAP, UI_PATHSET_INITIAL, UI_PATH_INITIAL | 8192, 16384, 16, 64 |
| 함수 | void | ui_pathset_init() | 경로 집합 초기화 |
| ^^ | void | ui_pathset_release() | 모든 경로·배열 해제 |
| ^^ | void | ui_pathset_clear() | 점 배열 해제, 경로 배열 재사용 |
| ^^ | void | ui_pathset_begin_frame() | 모든 경로를 미관측으로 표시 |
| ^^ | static UI_Path* | ui_pathset_get() | 키로 경로 찾기·없으면 생성 |
| ^^ | void | ui_pathset_point() | 경로에 점 추가(근접점 병합) |
| ^^ | void | ui_pathset_prune() | 보존시간 밖 점·빈 미관측 경로 제거 |
| ^^ | void | ui_plot_history_init() | 플롯 이력 초기화 |
| ^^ | void | ui_plot_history_release() | 플롯 이력 해제 |
| ^^ | void | ui_plot_history_clear() | 개수만 0으로(메모리 유지) |
| ^^ | void | ui_plot_history_push() | 플롯 표식 추가 |
| ^^ | void | ui_plot_history_prune() | 보존시간 밖 표식 제거 |
###### 4.1.10.3.2.1 ui_pathset_point()
표: ui_pathset_point() 함수 내역 {kv w=16,84}
| 기능 | 키에 해당하는 경로에 위치점을 추가하되, 직전 끝점과 가까우면 끝점을 갱신 |
| 모함수명 | app_history_feed() |
| 소스파일명 | PWRadarUI/src/ui_history.c |
| 입 력 | UI_PathSet* s, int32_t key, int32_t cls, int32_t state, float x_m, float y_m, double t_s, double min_step_m |
| 출 력 | 없음(void) — 경로 생성·갱신 |
| 처 리 | 1 ui_pathset_get()으로 경로를 얻고(실패 시 복귀) 분류·상태를 갱신하며 alive = 1로 둔다.<br>2 점이 있고 끝점과의 거리 제곱이 min_step_m² 미만이면 끝점의 위치·시각을 새 값으로 바꾸고 복귀한다.<br>3 점 배열이 가득 찼으면<br>  3.1 용량이 8192 이상이면 앞 1/4을 밀어내 공간을 만든다.<br>  3.2 아니면 용량을 2배(처음이면 64)로 재할당하고, 실패하면 복귀한다.<br>4 새 점을 끝에 추가한다. |
###### 4.1.10.3.2.2 ui_pathset_get()
표: ui_pathset_get() 함수 내역 {kv w=16,84}
| 기능 | 키로 경로를 찾고 없으면 새 경로를 만들어 반환 |
| 모함수명 | ui_pathset_point() |
| 소스파일명 | PWRadarUI/src/ui_history.c |
| 입 력 | UI_PathSet* s, int32_t key |
| 출 력 | UI_Path* 경로(재할당 실패 시 NULL) |
| 처 리 | 1 경로 배열을 처음부터 선형 탐색하여 키가 같은 경로를 반환한다.<br>2 없고 배열이 가득 찼으면 용량을 2배(처음이면 16)로 재할당하고, 실패하면 NULL을 반환한다.<br>3 새 경로를 0으로 채우고 키를 기록하여 반환한다. |
###### 4.1.10.3.2.3 ui_pathset_prune()
표: ui_pathset_prune() 함수 내역 {kv w=16,84}
| 기능 | 보존시간을 지난 경로 점을 삭제하고 미관측이면서 빈 경로를 집합에서 제거 |
| 모함수명 | app_history_feed() |
| 소스파일명 | PWRadarUI/src/ui_history.c |
| 입 력 | UI_PathSet* s, double now_s, double retain_s |
| 출 력 | 없음(void) |
| 처 리 | 1 기준 시각 cutoff = now_s − retain_s를 구한다.<br>2 각 경로에 대해 시각이 cutoff보다 이른 앞쪽 점 개수 k를 세어 나머지를 앞으로 밀어낸다.<br>3 점이 0개이고 미관측이면 점 배열을 해제하고 마지막 경로를 그 자리로 옮긴 뒤 개수를 줄이고, 옮겨온 경로를 다시 검사한다.<br>4 그 외에는 다음 경로로 진행한다. |
###### 4.1.10.3.2.4 ui_plot_history_push()
표: ui_plot_history_push() 함수 내역 {kv w=16,84}
| 기능 | 플롯 표식 1개를 시간순 플롯 이력의 끝에 추가 |
| 모함수명 | app_history_feed() |
| 소스파일명 | PWRadarUI/src/ui_history.c |
| 입 력 | UI_PlotHistory* h, float x_m, float y_m, double t_s, float snr_db, int32_t assoc_track_id |
| 출 력 | 없음(void) |
| 처 리 | 1 표식 배열이 없으면 16384개를 할당하고(실패 시 복귀) 용량·개수를 설정한다.<br>2 가득 찼으면 앞 1/4(4096개)을 밀어내 공간을 만든다.<br>3 위치·시각·SNR·연관 트랙 id를 끝에 기록하고 개수를 늘린다. |
###### 4.1.10.3.2.5 ui_plot_history_prune()
표: ui_plot_history_prune() 함수 내역 {kv w=16,84}
| 기능 | 보존시간을 지난 플롯 표식을 앞에서부터 제거 |
| 모함수명 | app_history_feed() |
| 소스파일명 | PWRadarUI/src/ui_history.c |
| 입 력 | UI_PlotHistory* h, double now_s, double retain_s |
| 출 력 | 없음(void) |
| 처 리 | 1 h가 NULL이거나 비었으면 복귀한다.<br>2 시각이 now_s − retain_s보다 이른 앞쪽 표식 개수 k를 센다(시간순이므로 첫 비해당에서 중단).<br>3 k > 0이면 나머지를 앞으로 밀어내고 개수를 k만큼 줄인다. |
#### 4.1.10.4 U24 컬러맵 CSU(D-PWR-ETR-002)
##### 4.1.10.4.1 설계 제한사항
U24 CSU는 레이다 콘솔에 필요한 컬러맵을 엔지니어에게 익숙한 MATLAB 명칭으로 제공하고, 레이다 영역 고유의 두 가지(P7 형광체 녹색 phosphor, 앰버 amber)를 더한다. 각 맵은 공개된 기준 제어점 사이를 구간 선형 보간하여 256색 조회표로 기동 시 1회 구축한다. 그 결과 영상 전송 내부 루프(U32 CSU의 field blit, U21 CSU의 비디오 그리기)는 값 → 색인 변환 뒤 조회 1회로 끝난다. 제어점은 선형 보간이 원본과 육안으로 구별되지 않을 만큼 촘촘히 표본화한 것이다(소스 주석 기준).
표: U24 CSU 컬러맵 목록 {w=8,14,12,66}
| 번호 | 이름 | 제어점 수 | 특징·기본 사용처 |
|---|---|---|---|
| 0 | parula | 9 | MATLAB 기본 맵. R-D 맵 기본값, 범위 밖 식별자의 대체 맵 |
| 1 | jet | 9 | 전통적 레이다·스펙트로그램 맵 |
| 2 | turbo | 11 | 지각적 간격이 고른 무지개 맵. RTI 기본값, DSP 탭 처리단계 시간 막대 색 |
| 3 | viridis | 9 | 지각적 균일, 색각이상 안전 |
| 4 | hot | 4 | 흑-적-황-백 |
| 5 | gray | 2 | 흑-백 |
| 6 | bone | 4 | 청색조 회색 |
| 7 | cool | 2 | 청록-자홍 |
| 8 | phosphor | 6 | P7 장잔광 레이다 형광체(흑 → 진녹 → 백열 중심). PPI 기본값 |
| 9 | amber | 6 | 앰버 스코프(또 하나의 전통 PPI 관면) |
보간 규칙: 색인 i(0~255)의 정규화 값 t = i/255에 대해 t를 포함하는 제어점 구간 [t_k, t_k+1]을 찾고(k는 최대 n−2), 비율 u를 [0, 1]로 포화시킨 뒤 채널별로 반올림한다.
$$ u = (t − t_k) ÷ (t_k+1 − t_k),  C(i) = round(C_k + (C_k+1 − C_k)·u),  C ∈ {R, G, B}
○ 입력 데이터: 컬러맵 식별자(`UI_ColormapId`), 표본 추출 시 정규화 값 t.
○ 출력 데이터: 256색 조회표 포인터, 이름 문자열, 표본 색(`UI_Color`, 32비트).
○ 지역 데이터: 제어점 정적 표 10개(`k_parula` 등), 정의 표 `k_defs[10]`, 조회표 `g_tables[10][256]`, 초기화 플래그 `g_ready`.
※ 기준선 v1.0.0에서 확인된 결함은 없다. `g_ready`는 원자적 변수가 아니므로 UI 단일 스레드 사용을 전제로 한다.
표: U24 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 식별자는 0~9(UI_CMAP_COUNT 미만)이어야 하며, 표본 추출 값 t는 [0, 1] 범위를 기대한다. |
| 오류, 예외처리 | ○ 범위 밖 식별자: ui_colormap()은 parula 표, ui_colormap_name()은 "?"를 반환한다.<br>○ t ≤ 0이면 첫 색, t ≥ 1이면 마지막 색을 반환한다.<br>○ 제어점 구간 폭이 1e-12 이하이면 u = 0으로 둔다. |
| 입력에 대한 응답 및 응답시간 | ○ 구축은 기동 시 1회(10 × 256색), 이후 조회는 배열 색인 1회이다. |
| 메모리 사용 | ○ 정적 조회표 10 × 256 × 4 B = 10,240 B와 제어점 상수 표. 동적 할당 없음. |
| 데이터 전송방법 | ○ 조회표는 const 포인터로 반환하여 호출자가 직접 색인한다. 이름은 정적 문자열 포인터로 반환한다. |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. |
##### 4.1.10.4.2 함수설명
표: U24 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | enum | UI_ColormapId | 컬러맵 식별자(UI_CMAP_PARULA~UI_CMAP_AMBER, UI_CMAP_COUNT = 10) |
| ^^ | UI_CmapStop | t, r, g, b | 제어점(정규화 위치, RGB) |
| ^^ | static const UI_CmapStop[] | k_parula, k_jet, k_turbo, k_viridis, k_hot, k_gray, k_bone, k_cool, k_phosphor, k_amber | 맵별 제어점 표 |
| ^^ | static const UI_CmapDef | k_defs[UI_CMAP_COUNT] | 이름·제어점·개수 정의 |
| ^^ | static UI_Color | g_tables[10][256] | 256색 조회표 |
| ^^ | static int | g_ready | 구축 완료 플래그 |
| 함수 | static void | ui_build_one() | 제어점 보간으로 조회표 1개 구축 |
| ^^ | void | ui_colormap_init() | 모든 조회표 구축(1회) |
| ^^ | const UI_Color* | ui_colormap() | 식별자의 조회표 반환 |
| ^^ | const char* | ui_colormap_name() | 식별자의 이름 반환 |
| ^^ | UI_Color | ui_colormap_sample() | 정규화 값의 색 반환 |
###### 4.1.10.4.2.1 ui_build_one()
표: ui_build_one() 함수 내역 {kv w=16,84}
| 기능 | 제어점 표를 구간 선형 보간하여 256색 조회표 1개를 채움 |
| 모함수명 | ui_colormap_init() |
| 소스파일명 | PWRadarUI/src/ui_colormap.c |
| 입 력 | UI_Color* dst(256개), const UI_CmapStop* stops, uint32_t n(제어점 수) |
| 출 력 | 없음(void) — dst 256색 |
| 처 리 | 1 i = 0~255에 대해 t = i/255를 구한다.<br>2 k = 0부터 k + 2 < n이고 stops[k+1].t < t인 동안 k를 증가시켜 구간을 찾는다.<br>3 구간 폭이 1e-12보다 크면 u = (t − t_k)/(t_k+1 − t_k), 아니면 0으로 두고 [0, 1]로 포화시킨다.<br>4 R, G, B를 각각 선형 보간·반올림하여 UI_RGB()로 dst[i]에 기록한다. |
###### 4.1.10.4.2.2 ui_colormap_init()
표: ui_colormap_init() 함수 내역 {kv w=16,84}
| 기능 | 10종 컬러맵 조회표를 한 번만 구축 |
| 모함수명 | app_create(), ui_colormap() |
| 소스파일명 | PWRadarUI/src/ui_colormap.c |
| 입 력 | 없음 |
| 출 력 | 없음(void) — g_tables, g_ready |
| 처 리 | 1 g_ready가 0이 아니면 복귀한다.<br>2 각 식별자에 대해 k_defs의 제어점으로 ui_build_one()을 호출한다.<br>3 g_ready = 1로 둔다. |
###### 4.1.10.4.2.3 ui_colormap()
표: ui_colormap() 함수 내역 {kv w=16,84}
| 기능 | 식별자에 해당하는 256색 조회표를 반환(필요 시 구축) |
| 모함수명 | ui_ppi_draw_video(), ui_imagesc(), ui_colorbar(), ui_colormap_sample() |
| 소스파일명 | PWRadarUI/src/ui_colormap.c |
| 입 력 | UI_ColormapId id |
| 출 력 | const UI_Color* 조회표(유효 식별자에 대해 NULL이 아님) |
| 처 리 | 1 ui_colormap_init()을 호출하여 구축을 보장한다.<br>2 id가 0~9 밖이면 parula로 대체한다.<br>3 g_tables[id]를 반환한다. |
###### 4.1.10.4.2.4 ui_colormap_sample()
표: ui_colormap_sample() 함수 내역 {kv w=16,84}
| 기능 | 정규화 값 t ∈ [0, 1]에 해당하는 컬러맵 색을 반환 |
| 모함수명 | app_panel_process() |
| 소스파일명 | PWRadarUI/src/ui_colormap.c |
| 입 력 | UI_ColormapId id, double t |
| 출 력 | UI_Color 색 |
| 처 리 | 1 ui_colormap()으로 조회표를 얻는다.<br>2 t ≤ 0이면 0번, t ≥ 1이면 255번 색을 반환한다.<br>3 그 외에는 k = ⌊t × 255 + 0.5⌋번 색을 반환한다. |
