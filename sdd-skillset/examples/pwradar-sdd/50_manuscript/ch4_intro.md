# 4 소프트웨어 형상항목 상세설계
PWRS는 C17로 구현되어 클래스가 없으므로, 템플릿의 CSC별 상세 클래스 다이어그램은 다음 산출물로 대체한다. 각 CSU의 정적 구조는 "변수·함수 목록" 표(CSU가 소유한 구조체·상태 변수와 함수의 형식·이름·기능)로, 동적 동작은 "함수 내역" 표(기능, 모함수, 소스 파일, 입력, 출력, 처리 단계)로 기술한다. 데이터베이스를 접근·처리하는 구성요소는 없다.
구성요소별 상세 설계 산출물과 그 근거가 되는 소스 파일의 규모는 아래 표와 같다. 소스 줄 수는 주석과 빈 줄을 포함한 물리 줄 수이며, 함수 수는 기준선 v1.0.0 소스의 함수 정의 수이다(Win32·POSIX 양쪽 구현이 있는 함수는 각각 계수).
표: 구성요소별 상세 설계 산출물 목록 {w=22,30,30,9,9}
| CSC | 상세 설계 산출물 | 소스 파일 | 소스 줄 수 | 함수 수 |
|---|---|---|---|---|
| C1 엔진 제어 CSC | 4.1.1절 CSU별 변수·함수 목록, 함수 내역 | pwr_engine.c, pwr_core.h | 2,159 | 67 |
| C2 신호 모의 CSC | 4.1.2절 〃 | pwr_waveform.c, pwr_sim.c | 1,138 | 19 |
| C3 신호처리 CSC | 4.1.3절 〃 | pwr_chain.c | 444 | 8 |
| C4 표적 탐지 CSC | 4.1.4절 〃 | pwr_cfar.c | 1,099 | 22 |
| C5 표적 추적 CSC | 4.1.5절 〃 | pwr_track.c | 980 | 16 |
| C6 설정·시나리오 관리 CSC | 4.1.6절 〃 | pwr_config.c, pwr_scenario.c, pwr_serial.c, pwr_names.c | 1,457 | 40 |
| C7 공통 기반 CSC | 4.1.7절 〃 | pwr_fft.c/h, pwr_math.c/h, pwr_platform.c/h, pwr_guard.c | 1,889 | 94 |
| C8 성능 검증 CSC | 4.1.8절 〃 | pwr_score.c, pwr_selftest.c | 2,048 | 42 |
| PWRC 공개 헤더 | 4.2.1.1절 인터페이스 데이터요소 | pwr_api.h, pwr_types.h, pwr_status.h, pwr_version.h | 1,059 | — |
| U1 응용 제어 CSC | 4.1.9절 〃 | main.c, ui_app.c/h | 3,135 | 50 |
| U2 전시 CSC | 4.1.10절 〃 | ui_ppi.c/h, ui_plot.c/h, ui_history.c/h, ui_colormap.c/h | 2,493 | 67 |
| U3 GUI 프레임워크 CSC | 4.1.11절 〃 | ui_widget.c/h, ui_gfx.c/h, ui_font.h, ui_font_data.c, ui_theme.h | 5,376 | 88 |
| U4 플랫폼 계층 CSC | 4.1.12절 〃 | ui_platform.h, ui_platform_win32.c, ui_platform_x11.c | 1,155 | 39 |
＊ U3의 ui_font_data.c(2,576줄)는 gen_font.py가 생성한 글리프 데이터로, 함수 없이 데이터 배열만 포함한다.
## 4.1 소프트웨어 구성요소 설계
각 CSU의 상세 설계는 설계 제한사항, 변수·함수 목록, 주요 함수의 함수 내역 순으로 기술한다. 설계 제한사항 표는 입력조건, 오류·예외처리, 입력에 대한 응답 및 응답시간, 메모리 사용, 데이터 전송방법, 인터럽트 처리조건의 여섯 항목으로 구성한다. 기준선 v1.0.0에서 확인된 결함은 해당 CSU의 설계 제한사항에 "알려진 제한사항(기준선 v1.0.0)"으로 함께 기술한다.
