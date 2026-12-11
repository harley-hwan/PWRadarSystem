# 부록A HDL로 구현되는 FPGA 기본구조 도면
PWRS는 FPGA 등 프로그래머블 논리소자를 사용하지 않고 범용 컴퓨터의 CPU에서만 실행되므로, HDL로 구현되는 FPGA 기본구조 도면은 해당 없음이다.
# 부록B 분류체계 식별자 목록
PWRS의 CSC별 분류체계 식별자는 아래 표와 같다. 체계 분류코드, 부품번호, SW 보안등급 등 분류체계 코드의 영역별 값은 사업의 분류체계 지침에 따라 부여할 예정이며, 본 표에는 본 문서에서 확정한 CSCI·CSC 약어와 버전만 기재하였다.
표: 분류체계 식별자 목록 {w=7,25,11,11,10,10,26}
| 순번 | 명 칭 | CSCI 약어 | CSC 약어 | SW 유형 | SW 버전 | 분류체계 코드 |
|---|---|---|---|---|---|---|
| 1 | C1 엔진 제어 | PWRC | ENG | 응용 | V1.00 | 부여 예정 |
| 2 | C2 신호 모의 | PWRC | SIM | 응용 | V1.00 | 부여 예정 |
| 3 | C3 신호처리 | PWRC | SPC | 응용 | V1.00 | 부여 예정 |
| 4 | C4 표적 탐지 | PWRC | DET | 응용 | V1.00 | 부여 예정 |
| 5 | C5 표적 추적 | PWRC | TRK | 응용 | V1.00 | 부여 예정 |
| 6 | C6 설정·시나리오 관리 | PWRC | CFG | 응용 | V1.00 | 부여 예정 |
| 7 | C7 공통 기반 | PWRC | LIB | 응용 | V1.00 | 부여 예정 |
| 8 | C8 성능 검증 | PWRC | VER | 응용 | V1.00 | 부여 예정 |
| 9 | U1 응용 제어 | PWRU | APP | 응용 | V1.00 | 부여 예정 |
| 10 | U2 전시 | PWRU | DSP | 응용 | V1.00 | 부여 예정 |
| 11 | U3 GUI 프레임워크 | PWRU | GUI | 응용 | V1.00 | 부여 예정 |
| 12 | U4 플랫폼 계층 | PWRU | PLT | 응용 | V1.00 | 부여 예정 |
# 부록C 설계식별자 별 변수·함수설명 결과파일 추적목록
PWRS의 변수·함수 설명은 자동화 도구의 결과파일을 첨부하지 않고 본문 4.1절에 작성서식(변수·함수 목록 표와 함수 내역 표)으로 기술하였다. 설계 식별자별 기술 위치와 원시 파일의 추적목록은 아래 표와 같다. 문서 자동화 도구(예: Doxygen)로 결과파일을 생성하는 경우 "결과파일 이름" 열을 `D-PWR-<기능구분>-<번호>-<순번>.html` 형식으로 갱신한다.
표: 설계 식별자 별 변수·함수설명 결과파일 추적목록 {w=20,26,17,17,20}
| 구성요소 | CSU | 설계 식별자 | 결과파일 이름 | 비 고(원시 파일) |
|---|---|---|---|---|
| C1 엔진 제어 CSC | C11 엔진 수명주기 관리 | D-PWR-SFR-001 | 본문 4.1.1.1.2절 | pwr_engine.c |
| ^^ | C12 처리자원·보정 관리 | D-PWR-ECRR-001 | 본문 4.1.1.2.2절 | pwr_engine.c |
| ^^ | C13 실시간 CPI 처리 제어 | D-PWR-SFR-002 | 본문 4.1.1.3.2절 | pwr_engine.c |
| ^^ | C14 프레임 게시 | D-PWR-IDR-001 | 본문 4.1.1.4.2절 | pwr_engine.c |
| ^^ | C15 런타임 설정·표적 관리 | D-PWR-SFR-003 | 본문 4.1.1.5.2절 | pwr_engine.c |
| C2 신호 모의 CSC | C21 파형·정합필터 생성 | D-PWR-SFR-004 | 본문 4.1.2.1.2절 | pwr_waveform.c |
| ^^ | C22 표적 반사신호 모의 | D-PWR-SFR-005 | 본문 4.1.2.2.2절 | pwr_sim.c |
| ^^ | C23 클러터 모의 | D-PWR-SFR-006 | 본문 4.1.2.3.2절 | pwr_sim.c |
| ^^ | C24 표적 운동·모의기 상태 관리 | D-PWR-SFR-007 | 본문 4.1.2.4.2절 | pwr_sim.c |
| C3 신호처리 CSC | C31 펄스 압축 | D-PWR-SFR-008 | 본문 4.1.3.1.2절 | pwr_chain.c |
| ^^ | C32 MTI 처리 | D-PWR-SFR-009 | 본문 4.1.3.2.2절 | pwr_chain.c |
| ^^ | C33 도플러 처리·산출물 생성 | D-PWR-SFR-010 | 본문 4.1.3.3.2절 | pwr_chain.c |
| ^^ | C34 전시영상 생성 | D-PWR-SFR-011 | 본문 4.1.3.4.2절 | pwr_chain.c |
| C4 표적 탐지 CSC | C41 CFAR 검출 | D-PWR-SFR-012 | 본문 4.1.4.1.2절 | pwr_cfar.c |
| ^^ | C42 피크선택·군집화 | D-PWR-SFR-013 | 본문 4.1.4.2.2절 | pwr_cfar.c |
| ^^ | C43 드웰 병합 | D-PWR-SFR-014 | 본문 4.1.4.3.2절 | pwr_cfar.c |
| C5 표적 추적 CSC | C51 칼만 필터 | D-PWR-SFR-015 | 본문 4.1.5.1.2절 | pwr_track.c |
| ^^ | C52 자료 연관 | D-PWR-SFR-016 | 본문 4.1.5.2.2절 | pwr_track.c |
| ^^ | C53 트랙 관리 | D-PWR-SFR-017 | 본문 4.1.5.3.2절 | pwr_track.c |
| C6 설정·시나리오 관리 CSC | C61 레이다 설정 관리 | D-PWR-SSR-001 | 본문 4.1.6.1.2절 | pwr_config.c |
| ^^ | C62 검증 시나리오 관리 | D-PWR-SFR-018 | 본문 4.1.6.2.2절 | pwr_scenario.c |
| ^^ | C63 설정·시나리오 직렬화 | D-PWR-IDR-002 | 본문 4.1.6.3.2절 | pwr_serial.c |
| ^^ | C64 명칭 변환 | D-PWR-ETR-001 | 본문 4.1.6.4.2절 | pwr_names.c |
| C7 공통 기반 CSC | C71 고속 푸리에 변환 | D-PWR-IDR-003 | 본문 4.1.7.1.2절 | pwr_fft.c, pwr_fft.h |
| ^^ | C72 수치 연산 | D-PWR-IDR-004 | 본문 4.1.7.2.2절 | pwr_math.c, pwr_math.h |
| ^^ | C73 플랫폼 추상화 | D-PWR-ECRR-002 | 본문 4.1.7.3.2절 | pwr_platform.c, pwr_platform.h |
| ^^ | C74 ABI 무결성 검사 | D-PWR-SSR-002 | 본문 4.1.7.4.2절 | pwr_guard.c |
| C8 성능 검증 CSC | C81 추적 성능 채점 | D-PWR-SQR-001 | 본문 4.1.8.1.2절 | pwr_score.c |
| ^^ | C82 내장 자체시험 | D-PWR-SQR-002 | 본문 4.1.8.2.2절 | pwr_selftest.c |
| U1 응용 제어 CSC | U11 명령행 처리 | D-PWR-SFR-019 | 본문 4.1.9.1.2절 | main.c |
| ^^ | U12 콘솔 주 루프·화면 배치 | D-PWR-SFR-020 | 본문 4.1.9.2.2절 | ui_app.c, ui_app.h |
| ^^ | U13 운용 제어 패널 | D-PWR-SFR-021 | 본문 4.1.9.3.2절 | ui_app.c |
| ^^ | U14 표적정보 보고 패널 | D-PWR-SFR-022 | 본문 4.1.9.4.2절 | ui_app.c |
| ^^ | U15 신호 영상 전시 화면 | D-PWR-SFR-023 | 본문 4.1.9.5.2절 | ui_app.c |
| U2 전시 CSC | U21 PPI 전시 | D-PWR-SFR-024 | 본문 4.1.10.1.2절 | ui_ppi.c, ui_ppi.h |
| ^^ | U22 과학 플롯 | D-PWR-SFR-025 | 본문 4.1.10.2.2절 | ui_plot.c, ui_plot.h |
| ^^ | U23 전시 이력 관리 | D-PWR-IDR-005 | 본문 4.1.10.3.2절 | ui_history.c, ui_history.h |
| ^^ | U24 컬러맵 | D-PWR-ETR-002 | 본문 4.1.10.4.2절 | ui_colormap.c, ui_colormap.h |
| U3 GUI 프레임워크 CSC | U31 즉시모드 위젯 | D-PWR-SFR-026 | 본문 4.1.11.1.2절 | ui_widget.c, ui_widget.h |
| ^^ | U32 소프트웨어 렌더러 | D-PWR-SFR-027 | 본문 4.1.11.2.2절 | ui_gfx.c, ui_gfx.h |
| ^^ | U33 글꼴 데이터 | D-PWR-ETR-003 | 본문 4.1.11.3.2절 | ui_font_data.c, ui_font.h, ui_theme.h |
| U4 플랫폼 계층 CSC | U41 Win32 플랫폼 | D-PWR-ECRR-003 | 본문 4.1.12.1.2절 | ui_platform_win32.c, ui_platform.h |
| ^^ | U42 X11 플랫폼 | D-PWR-ECRR-004 | 본문 4.1.12.2.2절 | ui_platform_x11.c, ui_platform.h |

