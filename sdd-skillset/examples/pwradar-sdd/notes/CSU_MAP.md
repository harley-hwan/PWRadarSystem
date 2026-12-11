# PWRadarSystem SDD — 형상항목·구성요소·식별자 기준표 (모든 작성자 공통, 변경 금지)

저장소: D:\GitHub\PWRadarSystem   (읽기 전용 — 저장소의 어떤 파일도 수정·생성하지 말 것)
체계명: PWRadarSystem (해상·공중 감시용 PW(Pulsed Waveform) 레이다 탐지 시스템), 장비약어 PWR, 기준선 v1.0.0 / ABI 7
설계 식별자 형식: D-PWR-<기능구분>-<일련번호>  (SFR 소프트웨어 기능, IEIR 내외부 인터페이스, IDR 내부 데이터 처리,
SSR 안전·보안, ECRR 환경·컴퓨터자원, SQR 품질, ETR 기타)

## CSCI
| CSCI | 명칭 | 산출물 |
|---|---|---|
| PWRC | PWRadarCore 신호처리 엔진 CSCI | PWRadarCore.dll / libPWRadarCore.so |
| PWRU | PWRadarUI 검증 콘솔 CSCI | PWRadarUI.exe / PWRadarUI |

## CSC / CSU / 설계 식별자 / 소스 / 함수 귀속
(3장 3.2.2 절 번호 / 4장 4.1 절 번호를 함께 표시. 각 함수는 정확히 하나의 CSU에 속한다.)

### C1 엔진 제어 CSC(ENG) — 3.2.2.1 / 4.1.1 — pwr_engine.c, pwr_core.h(엔진 구조체)
- C11 엔진 수명주기 관리 CSU — D-PWR-SFR-001 — pwr_log, pwr_set_error, pwr_engine_last_error, pwr_engine_set_log, pwr_engine_create, pwr_engine_destroy, pwr_engine_set_state, pwr_engine_start, pwr_engine_stop, pwr_engine_pause, pwr_engine_resume, pwr_engine_run_state, pwr_engine_reset, pwr_engine_step, pwr_engine_start_worker, pwr_engine_stop_worker, 유틸리티 공개함수(pwr_abi_version, pwr_version_string, pwr_time_now_s, pwr_sleep_s, pwr_window_fill, pwr_next_pow2, pwr_fft_forward, pwr_fft_inverse)
- C12 처리자원·보정 관리 CSU — D-PWR-ECRR-001 — pwr_engine_free_buffers, pwr_engine_update_fast_copy, pwr_engine_compute_dims, pwr_stc_gain_at, pwr_engine_update_stc_gain, pwr_engine_refresh_calibration, pwr_engine_alloc_buffers, pwr_engine_check_dwell
- C13 실시간 CPI 처리 제어 CSU — D-PWR-SFR-002 — pwr_engine_lock_proc_fair, pwr_engine_process_cpi, pwr_engine_apply_pending_locked, pwr_engine_try_apply_pending, pwr_worker_main
- C14 프레임 게시 CSU — D-PWR-IDR-001 — pwr_frames_free_one, pwr_frames_release, pwr_frames_alloc, pwr_frame_begin, pwr_frame_publish, pwr_engine_frame_acquire, pwr_engine_frame_release, pwr_engine_frame_sequence, pwr_engine_get_stats
- C15 런타임 설정·표적 관리 CSU — D-PWR-SFR-003 — pwr_engine_get_config, pwr_engine_get_metrics, pwr_dims_equal, pwr_engine_reconfigure, pwr_engine_set_cfar, _set_cluster, _set_tracker, _set_mti, _set_windows, _set_scan_rate, _set_time_scale, _set_stc, _set_cursor_range_bin, _set_environment, _get_environment, pwr_engine_target_add, _target_update, _target_remove, _target_clear, _target_count, _target_at

### C2 신호 모의 CSC(SIM) — 3.2.2.2 / 4.1.2 — pwr_waveform.c, pwr_sim.c
- C21 파형·정합필터 생성 CSU — D-PWR-SFR-004 — pwr_waveform.c 전체(pwr_taper_at, pwr_waveform_build, pwr_waveform_release)
- C22 표적 반사신호 모의 CSU — D-PWR-SFR-005 — pwr_pattern_prepare, pwr_pattern_oneway, pwr_pattern_elevation, pwr_swerling_amp, pwr_swerling_is_pulse_to_pulse, pwr_geom_compute, pwr_sim_generate_cpi (열잡음·재밍 등 generate_cpi 안에서 합성되는 성분 포함)
- C23 클러터 모의 CSU — D-PWR-SFR-006 — pwr_sim_clutter_spread_hz, pwr_sim_update_clutter_rho, pwr_sim_beam_on_land, pwr_sim_build_clutter_profile, pwr_sim_add_clutter
- C24 표적 운동·모의기 상태 관리 CSU — D-PWR-SFR-007 — pwr_sim_init, pwr_sim_release, pwr_sim_reset, pwr_sim_advance

### C3 신호처리 CSC(SPC) — 3.2.2.3 / 4.1.3 — pwr_chain.c
- C31 펄스 압축 CSU — D-PWR-SFR-008 — pwr_chain_pulse_compress, pwr_chain_raw_profile
- C32 MTI 처리 CSU — D-PWR-SFR-009 — pwr_chain_mti
- C33 도플러 처리·산출물 생성 CSU — D-PWR-SFR-010 — pwr_chain_doppler, pwr_estimate_noise_floor, pwr_chain_products
- C34 전시영상 생성 CSU — D-PWR-SFR-011 — pwr_display_update_ppi, pwr_display_update_rti

### C4 표적 탐지 CSC(DET) — 3.2.2.4 / 4.1.4 — pwr_cfar.c
- C41 CFAR 검출 CSU — D-PWR-SFR-012 — pwr_alpha_ca, pwr_os_pfa, pwr_os_bias, pwr_tm_trim, pwr_tm_pfa, pwr_tm_bias, pwr_so_weights, pwr_so_pfa, pwr_go_pfa, pwr_cfar_pfa_of, pwr_cfar_solve_alpha, pwr_cfar_alloc, pwr_cfar_release, pwr_os_rank, pwr_cfar_tuning_sync, pwr_cfar_tuning, pwr_cfar_run
- C42 피크선택·군집화 CSU — D-PWR-SFR-013 — pwr_cfar_peak_select, pwr_detection_cmp_desc, pwr_detections_sort, pwr_cluster_run
- C43 드웰 병합 CSU — D-PWR-SFR-014 — pwr_plots_dwell_merge

### C5 표적 추적 CSC(TRK) — 3.2.2.5 / 4.1.5 — pwr_track.c
- C51 칼만 필터 CSU — D-PWR-SFR-015 — pwr_kf_predict, pwr_meas_cov, pwr_kf_gate, pwr_kf_update
- C52 자료 연관 CSU — D-PWR-SFR-016 — pwr_assign_jv (및 pwr_tracker_update 안의 비용행렬 구성·탐욕(NEAREST) 연관 로직 설명)
- C53 트랙 관리 CSU — D-PWR-SFR-017 — pwr_track_is_live, pwr_track_retire, pwr_tracker_init, pwr_tracker_release, pwr_tracker_reset, pwr_classify, pwr_popcount32, pwr_track_book_attempt, pwr_trail_push, pwr_track_init_from_detection, pwr_tracker_update

### C6 설정·시나리오 관리 CSC(CFG) — 3.2.2.6 / 4.1.6 — pwr_config.c, pwr_scenario.c, pwr_serial.c, pwr_names.c
- C61 레이다 설정 관리 CSU — D-PWR-SSR-001 — pwr_config.c 전체
- C62 검증 시나리오 관리 CSU — D-PWR-SFR-018 — pwr_scenario.c 전체
- C63 설정·시나리오 직렬화 CSU — D-PWR-IDR-002 — pwr_serial.c 전체
- C64 명칭 변환 CSU — D-PWR-ETR-001 — pwr_names.c 전체

### C7 공통 기반 CSC(LIB) — 3.2.2.7 / 4.1.7 — pwr_fft.c/.h, pwr_math.c/.h, pwr_platform.c/.h, pwr_guard.c
- C71 고속 푸리에 변환 CSU — D-PWR-IDR-003 — pwr_fft.c 전체
- C72 수치 연산 CSU — D-PWR-IDR-004 — pwr_math.c 전체
- C73 플랫폼 추상화 CSU — D-PWR-ECRR-002 — pwr_platform.c 전체(Win32/POSIX 양 구현)
- C74 ABI 무결성 검사 CSU — D-PWR-SSR-002 — pwr_guard.c (+ tools/check_name_collisions.py 와의 역할 분담)

### C8 성능 검증 CSC(VER) — 3.2.2.8 / 4.1.8 — pwr_score.c, pwr_selftest.c
- C81 추적 성능 채점 CSU — D-PWR-SQR-001 — pwr_score.c 전체
- C82 내장 자체시험 CSU — D-PWR-SQR-002 — pwr_selftest.c 전체 (T1~T21)

### U1 응용 제어 CSC(APP) — 3.2.2.9 / 4.1.9 — main.c, ui_app.c, ui_app.h
- U11 명령행 처리 CSU — D-PWR-SFR-019 — main.c 전체
- U12 콘솔 주 루프·화면 배치 CSU — D-PWR-SFR-020 — app_max, app_maxi, app_logf, app_core_log, app_scenario_count, app_history_clear, app_history_feed, app_create, app_destroy, app_draw_toolbar, app_draw_help, app_draw_status, app_hotkeys, app_write_ppm, app_step
- U13 운용 제어 패널 CSU — D-PWR-SFR-021 — app_item_window, app_item_mti, app_item_cfar, app_item_assoc, app_item_scenario, app_item_cmap, app_item_swerling, app_panel_waveform, app_panel_process, app_panel_detect, app_panel_track, app_panel_scenario, app_panel_display
- U14 표적정보 보고 패널 CSU — D-PWR-SFR-022 — app_cell_track, app_cell_plot, app_cell_verify, app_cell_target, app_draw_right, app_draw_readouts
- U15 신호 영상 전시 화면 CSU — D-PWR-SFR-023 — app_draw_scope, app_draw_rd, app_draw_rti, app_draw_spectrum

### U2 전시 CSC(DSP) — 3.2.2.10 / 4.1.10 — ui_ppi.c/.h, ui_plot.c/.h, ui_history.c/.h, ui_colormap.c/.h
- U21 PPI 전시 CSU — D-PWR-SFR-024 — ui_ppi.c 전체
- U22 과학 플롯 CSU — D-PWR-SFR-025 — ui_plot.c 전체
- U23 전시 이력 관리 CSU — D-PWR-IDR-005 — ui_history.c 전체
- U24 컬러맵 CSU — D-PWR-ETR-002 — ui_colormap.c 전체

### U3 GUI 프레임워크 CSC(GUI) — 3.2.2.11 / 4.1.11 — ui_widget.c/.h, ui_gfx.c/.h, ui_font.h, ui_font_data.c, ui_theme.h
- U31 즉시모드 위젯 CSU — D-PWR-SFR-026 — ui_widget.c 전체
- U32 소프트웨어 렌더러 CSU — D-PWR-SFR-027 — ui_gfx.c 전체
- U33 글꼴 데이터 CSU — D-PWR-ETR-003 — ui_font_data.c(자동 생성물, tools/gen_font.py), ui_font.h, ui_theme.h

### U4 플랫폼 계층 CSC(PLT) — 3.2.2.12 / 4.1.12 — ui_platform.h, ui_platform_win32.c, ui_platform_x11.c
- U41 Win32 플랫폼 CSU — D-PWR-ECRR-003 — ui_platform_win32.c 전체
- U42 X11 플랫폼 CSU — D-PWR-ECRR-004 — ui_platform_x11.c 전체

## 인터페이스 식별자 (2·3장 및 4.2 절에서 사용 — 4.1 절에서 참조할 때 이 번호를 쓴다)
외부: D-PWR-IEIR-001 PWRC 공개 API(C ABI) / IEIR-002 설정·시나리오 파일 / IEIR-003 화면 캡처(PPM) / IEIR-004 명령행·시험 자동화 / IEIR-005 윈도우 시스템(Win32·X11)
내부: D-PWR-IEIR-006 실행 제어(ctrl_lock·ctrl_cond) / IEIR-007 설정 우편함(pending_lock) / IEIR-008 프레임 삼중 버퍼 / IEIR-009 CPI 데이터 큐브 / IEIR-010 진단 로그 콜백 / IEIR-011 UI 이벤트 큐 / IEIR-012 즉시모드 GUI 문맥
사용자: D-PWR-IEIR-013 레이다 운용 제어(U-0001~0008) / IEIR-014 레이다 영상 전시(U-0009~0012) / IEIR-015 표적정보·검증 보고(U-0013~0015)

## 실측 근거(기준선 v1.0.0, MSVC 19.44 x64 Release, 본 작성 시 실행)
- 빌드: /W4 경고 0건. 전체 자체시험 21/21 PASS(약 45 s). 빠른 자체시험은 T11, T12, T13, T18, T20 다섯 건을 제외한다
  (도움말·헤더 주석은 "four cases"라고 적고 있어 실제와 다름).
- 시나리오 채점(--score 30): 9개 시나리오, 26개 표적, 실패 0, result PASS(약 141 s).

## 분석 단계에서 확인된 결함(해당 CSU 작성자는 소스로 재확인 후 "설계 제한사항"에 '알려진 제한사항(기준선 v1.0.0)'으로 기술)
1. C41: GO/SO-CFAR 사용 중 CFAR 도플러 축 가드/기준 셀 수를 런타임 변경(set_cfar)하면 so_scratch 작업영역이 재할당되지 않아 힙 오버플로가 발생할 수 있음.
2. C62: 시나리오 7(Rain+jammer)이 켜는 다중경로(enable_multipath)가 다른 시나리오를 불러와도 해제되지 않음(환경 누수).
3. C15: pwr_engine_reconfigure()가 설정 우편함(pending)을 비우기 전에 환경(env)을 캡처하여, 대기 중인 환경 변경이 덮어써질 수 있음.
4. U12/U14: 오른쪽 분할바(splitter)가 움직이지 않음, 보고 표 정렬이 표시만 바뀌고 실제 정렬되지 않음.
