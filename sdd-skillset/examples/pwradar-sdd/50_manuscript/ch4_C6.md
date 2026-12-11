### 4.1.6 C6 설정·시나리오 관리 CSC(CFG)
C6 설정·시나리오 관리 CSC는 레이다 설정의 기본값·보정·검증·파생지표와 레이다 방정식(C61), 9개 내장 검증 시나리오(C62), 설정·시나리오의 평문 직렬화(C63), 상태 코드·열거형의 명칭 변환(C64)을 제공한다. 소스는 pwr_config.c, pwr_scenario.c, pwr_serial.c, pwr_names.c의 4개 파일이며, 공개 함수는 모두 pwr_api.h에 선언된 D-PWR-IEIR-001의 일부이다.
C61과 C64는 엔진 상태를 건드리지 않는 순수 함수로만 구성되어 재진입 가능하고 어느 스레드에서나 호출할 수 있다. C61은 엔진으로 들어가는 모든 설정 경로(생성·재구성·핫 세터·파일 적재)의 정의역과 상호 정합성을 보장하는 입력 방호 기능이므로 안전·보안 기능(SSR)으로 식별한다. C62와 C63은 C1 공개 API만 호출하여 엔진을 구성하는 "API 고객"으로 설계되어, 엔진 내부 구조에 의존하지 않고 C1의 잠금 규칙과 설정 우편함 의미를 그대로 따른다(C63의 저장 함수만 엔진 구조체를 직접 읽는다).
표: C6 CSC 구성 {w=15,13,13,27,32}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C61 레이다 설정 관리 | D-PWR-SSR-001 | pwr_config.c | `PWR_RadarConfig`(CFAR·군집화·추적 구역 포함), `PWR_SimEnvironment`, `PWR_DerivedMetrics` | 기본 설정·기본 환경 생성, 보정(clamp), 검증(validate), 파생지표 계산(derive), 단일 펄스 SNR·최대 탐지거리 |
| C62 검증 시나리오 관리 | D-PWR-SFR-018 | pwr_scenario.c | `PWR_ScenarioDef`, g_scenarios[9] | 시나리오 이름 열거, 환경·표적 구성과 엔진 적재 |
| C63 설정·시나리오 직렬화 | D-PWR-IDR-002 | pwr_serial.c | `PWR_Field`, 필드 표 3종(74·24·18행), `PWR_TextOut` | 설정 단독·시나리오 전체의 key = value 텍스트 저장, 텍스트 해석·검증·엔진 적용 |
| C64 명칭 변환 | D-PWR-ETR-001 | pwr_names.c | 함수 내 정적 명칭 표 6종 | 상태 코드와 6개 공개 열거형의 명칭 문자열 |
#### 4.1.6.1 C61 레이다 설정 관리 CSU(D-PWR-SSR-001)
##### 4.1.6.1.1 설계 제한사항
C61 CSU는 기본 설정과 기본 모의 환경의 생성, 설정 보정, 설정 검증, 파생지표 계산, 레이다 방정식 계산을 구현한다. 모든 함수는 호출자가 넘긴 구조체만 읽고 쓰며 정적 가변 상태와 동적 할당이 없다. 주요 설계 결정과 근거는 다음과 같다.
○ 기본 설정: 단일 CPU 코어로 실시간을 유지하면서도 검증 콘솔이 보여야 할 모든 효과(도플러 모호성, 해상 클러터, 송신 차폐(eclipsing), 거리 부엽, 주사 간 변동)가 나타나도록 크기를 정한 S-band 연안 감시 PW 레이다이다. 안테나 이득 29 dB는 1.6°×20° 개구의 실제 이득(G ≈ 26000/(θ_az·θ_el))과 일치시켜 모의기의 안테나 패턴과 링크 예산이 서로 모순되지 않게 했다. 앙각 경사와 cosecant² 채움은 선택 기능으로 기본값 0이다. MTI는 도플러 필터링이 그 역할을 하므로 기본값이 꺼짐이다.
○ 오경보확률 근거: Pfa는 셀 단위 수치이므로 셀 시험률에서 정한다. 기본 격자는 CPI당 1000×64셀을 시험하고 주사당 약 234 CPI를 처리하여 회전당 약 1.5×10⁷셀이 되므로, 주사당 오경보 플롯 약 1개를 목표로 Pfa = 10⁻⁷로 둔다. 관용적인 10⁻⁶은 주사마다 약 15개의 오경보 플롯을 만들어 트랙 파일을 잠정 트랙으로 채운다.
○ 보정 후 검증: 보정은 각 값을 정의역으로 당기고 종속 제약을 맞추며, 검증은 보정으로 해소할 수 없는 상호 모순만 거부한다. 듀티 상한을 넘으면 PRF를 낮추지 않고 펄스폭을 줄이는데, PRF를 바꾸면 운용자가 고른 비모호 거리가 조용히 바뀌기 때문이다. 펄스 수와 도플러 빈은 FFT 요구에 맞게 2의 거듭제곱으로 올리고, MTI 차수 k의 소거기는 k개 펄스를 소모하므로 펄스 수가 모드값 이하이면 모드를 한 단계씩 낮춘다.
○ 파생지표: 설정만의 순수 함수이므로 엔진 재구성 판정(C15 `pwr_dims_equal()`)이 두 설정의 파생값을 계산해 정확 비교할 수 있다. 거리 데시메이션은 올림이 아니라 반올림 비율이다. 24.0 km 범위를 원시 표본 간격 23.98 m로 덮으려면 1001개 표본이 필요하므로, 올림을 쓰면 1000개 빈 요청이 데시메이션 2로 넘어가 거리 표본화를 조용히 절반으로 줄인다. 반올림은 요청 빈 수를 우선하고 실제 범위가 요청과 최대 반 빈 다르게 한다. 고속시간 FFT는 표시 거리 빈에 닿을 수 있는 표본(게이트 창 + 펄스 1개)에 원형 컨볼루션의 감김(정합 탭과 등화기의 비인과 꼬리)을 흡수할 펄스 2개 길이의 영 채움을 더한 크기로 줄이되, PRI 전체를 상한으로 한다. 짧은 표시 범위는 그만큼 작은 변환을 쓴다.
기본 설정값은 아래 표와 같다.
표: C61 CSU 기본 설정값(pwr_config_default) {w=13,33,20,34}
| 구분 | 변수 | 기본값 | 근거·비고 |
|---|---|---|---|
| 송신·파형 | carrier_hz | 3.05×10⁹ Hz | S-band |
| ^^ | bandwidth_hz | 5.0×10⁶ Hz | 거리 해상도 약 30 m |
| ^^ | pulse_width_s | 20 µs | TB = 100, 압축이득 20 dB |
| ^^ | sample_rate_hz | 6.25×10⁶ Hz | 1.25배 과표본 |
| ^^ | prf_hz | 3000 Hz | 비모호 거리 약 50 km |
| ^^ | peak_power_w, duty_limit | 20 kW, 0.10 | 듀티 0.06 |
| 안테나·RF | tx_gain_db, rx_gain_db | 29 dB, 29 dB | 1.6°×20° 개구 이득과 일치 |
| ^^ | noise_figure_db, system_loss_db | 3 dB, 8 dB | |
| ^^ | receiver_bandwidth_hz | 0 | 0이면 표본화율 사용 |
| ^^ | azimuth/elevation_beamwidth_deg | 1.6°, 20° | |
| ^^ | elevation_tilt_deg, elevation_csc2_deg | 0°, 0° | 수평 지향 가우스 빔, 채움 없음 |
| ^^ | sidelobe_level_db, antenna_height_m | −45 dB, 25 m | |
| ^^ | scan_rate_rpm | 24 rpm | 주사 주기 2.5 s |
| 신호처리 | range_start_m, range_span_m, range_bins | 0 m, 24000 m, 1000 | |
| ^^ | pulses_per_cpi, doppler_bins | 32, 64 | 도플러 2배 과표본 |
| ^^ | range_window, doppler_window | Taylor −35 dB, Hamming | |
| ^^ | mti_mode | OFF | 도플러 필터링이 대행 |
| ^^ | enable_pulse_compression, enable_doppler_processing | 1, 1 | |
| ^^ | enable_stc, stc_range_m | 0, 6000 m | |
| CFAR | type, pfa, extra_threshold_db | CA, 10⁻⁷, 0 dB | 주사당 오경보 약 1개 |
| ^^ | guard_range/doppler, train_range/doppler | 3/2, 12/4 | 셀 수(한쪽) |
| ^^ | os_rank, trim_low, trim_high | 0, 2, 4 | os_rank 0이면 0.75·N |
| ^^ | censor_zero_doppler, zero_doppler_guard, peak_selection | 1, 1, 1 | |
| 군집화 | enable, range/doppler_tolerance | 1, 3/3 | |
| ^^ | min_cells, max_cells, min_snr_db | 1, 400, 8 dB | |
| 추적 | enable, assoc_mode | 1, GLOBAL | 전역 최근접(Jonker-Volgenant) |
| ^^ | process_noise_accel | 6 m/s² | |
| ^^ | meas_sigma_range_m/azimuth_deg/velocity_mps | 20 m, 0.5°, 3 m/s | |
| ^^ | gate_sigma, gate_max_range_m | 4, 2500 m | |
| ^^ | init_velocity_sigma, max_speed_mps, min_speed_for_course | 150, 600, 1.5 m/s | |
| ^^ | confirm_m/confirm_n, coast_misses, delete_misses | 3/5, 2, 6 | |
| ^^ | use_doppler_in_gate, init_inhibit_m | 1, 600 m | |
| 전시 | ppi_azimuth_cells, rti_rows, ppi_persistence_s | 1024, 256, 6 s | |
| 실행 | time_scale, max_cpi_per_second | 1.0, 0 | 0이면 제한 없음 |
| ^^ | worker_thread, deterministic | 1, 1 | |
기본 모의 환경(`pwr_sim_environment_default()`)은 잔잔한 바다의 잡음 위주 환경이다. 해상상태 2, CNR 20 dB, 클러터 스펙트럼 폭 12 Hz, 평균 도플러 0 Hz, 해면 K-분포 형상 0(레일리), 강우 0 mm/h·범위 8 km, 굴절계수 4/3(표준대기), 육지 CNR 45 dB·스펙트럼 폭 1 Hz·방위 0°·폭 0°(육지 없음)·해안선 거리 3000 m, 재머 방위 120°·JNR 15 dB·대역 비율 1.0, 난수 시드 0x5150524152, 그리고 열잡음·해상 클러터·송신 차폐 켬, 강우·재밍·다중경로·거리 모호성 끔이다.
보정 범위는 아래 표와 같다(pwr_config.c:170-281).
표: C61 CSU 보정(clamp) 범위 {kv w=14,86}
| 송신·파형 | carrier_hz [10⁸, 10¹¹], bandwidth_hz [10⁴, 5×10⁸], pulse_width_s [10⁻⁷, 2×10⁻³], sample_rate_hz [bandwidth_hz, 10⁹], prf_hz [50, 10⁵], peak_power_w [1, 10⁸], duty_limit [0.001, 0.5]; T_p·PRF > duty_limit이면 T_p = duty_limit/PRF |
| 안테나·RF | tx_gain_db·rx_gain_db [0, 70], noise_figure_db [0, 20], system_loss_db [0, 30], azimuth_beamwidth_deg [0.2, 30], elevation_beamwidth_deg [0.5, 90], elevation_tilt_deg [−30, 60], elevation_csc2_deg [0, 85], sidelobe_level_db [−80, −10], antenna_height_m [0, 2000], scan_rate_rpm [0, 120] |
| 신호처리 | range_start_m [0, 10⁶], range_span_m [200, 10⁶], pulses_per_cpi = 2의 거듭제곱 올림(clamp [2, 256]), doppler_bins = 2의 거듭제곱 올림(max(N_d, N_p)), 512 초과 시 512, range_bins(≠0) [64, 4096], range_window·doppler_window [0, 8], mti_mode [0, 4] 후 DC 제거 초과 모드에서 N_p ≤ 모드값이면 한 단계씩 낮춤, stc_range_m [100, 10⁶] |
| CFAR | type [0, 4], pfa [10⁻¹², 0.1], extra_threshold_db [−20, 40], guard_range [0, 32], guard_doppler [0, 16], train_range [1, 64], train_doppler [0, 16], zero_doppler_guard [0, 16] |
| 군집화 | range_tolerance·doppler_tolerance [0, 16], min_cells [1, 64], max_cells [1, 100000], min_snr_db [−10, 60] |
| 추적 | assoc_mode [0, 1], process_noise_accel [0.01, 200], meas_sigma_range_m [0.5, 5000], meas_sigma_azimuth_deg [0.01, 20], meas_sigma_velocity_mps [0.1, 200], gate_sigma [1, 12], gate_max_range_m [50, 50000], init_velocity_sigma [1, 1000], max_speed_mps [5, 2000], confirm_n [1, 31], confirm_m [1, confirm_n], init_inhibit_m [0, 20000], coast_misses [1, 60], delete_misses [coast_misses, 120] |
| 전시·실행 | ppi_azimuth_cells [64, 2048], rti_rows [16, 512], ppi_persistence_s [0, 60], time_scale [0.01, 100], max_cpi_per_second [0, 100000] |
| 보정 제외 | receiver_bandwidth_hz, enable_* 플래그, cfar.os_rank·trim_low·trim_high·censor_zero_doppler·peak_selection, cluster.enable, tracker.enable·use_doppler_in_gate·min_speed_for_course, worker_thread, deterministic |
검증은 아래 표의 순서로 수행되며 첫 위반에서 사유를 err에 쓰고 PWR_ERR_CONFIG_INVALID를 반환한다. 양수 조건은 `!(x > 0)` 형태로 작성되어 NaN도 거부한다.
표: C61 CSU 검증 규칙과 오류 메시지 {w=6,38,56}
| 순서 | 조건 | 위반 시 메시지(서식 문자열) |
|---|---|---|
| 1 | carrier_hz, bandwidth_hz, pulse_width_s, sample_rate_hz, prf_hz > 0 | `non-positive RF/waveform parameter` |
| 2 | f_s ≥ B | `sample rate %.3f MHz below Nyquist for %.3f MHz bandwidth` |
| 3 | T_p·PRF ≤ duty_limit + 10⁻¹² | `duty cycle %.3f%% exceeds the %.3f%% limit` |
| 4 | N_tx = round(T_p·f_s) ≥ 2 | `pulse spans %u samples: raise the pulse width or sample rate` |
| 5 | f_s/PRF ≥ N_tx + 4 | `PRI (%.0f samples) shorter than the pulse (%u samples)` |
| 6 | f_s/PRF ≤ 10⁷ | `PRI of %.0f samples exceeds the working limit` |
| 7 | 2 ≤ N_p ≤ 256 | `pulses per CPI (%u) outside [%u, %u]` |
| 8 | N_p는 2의 거듭제곱 | `pulses per CPI (%u) must be a power of two` |
| 9 | N_d는 2의 거듭제곱, N_p ≤ N_d ≤ 512 | `Doppler FFT size (%u) must be a power of two in [%u, %u]` |
| 10 | MTI 모드 > DC 제거이면 N_p > 모드값 | `MTI order %d needs more than %u pulses per CPI` |
| 11 | range_bins = 0 또는 64 ≤ range_bins ≤ 4096 | `range bins (%u) outside [%u, %u]` |
| 12 | 2·(guard_doppler + train_doppler) + 1 ≤ N_d | `CFAR Doppler window (%d cells) wider than the map (%u)` |
| 13 | range_bins ≠ 0이면 2·(guard_range + train_range) + 1 ≤ range_bins | `CFAR range window (%d cells) wider than the map (%u)` |
| 14 | 0 < Pfa < 1 | `Pfa must lie strictly inside (0, 1)` |
| 15 | time_scale > 0 | `time scale must be positive` |
파생지표 계산식은 다음과 같다(c = 299792458 m/s, k = 1.380649×10⁻²³ J/K, T0 = 290 K).
$$ λ = c / f_c,   ΔR_raw = c / (2·f_s),   B_rx = receiver_bandwidth_hz (> 0) 또는 f_s
$$ N_tx = max(1, round(T_p·f_s)),   N_spp = max(2, ⌊f_s / PRF⌋),   N_span = round(R_span / ΔR_raw)를 [64, N_spp]로 제한
$$ N_r = min(N_span, 4096) (range_bins = 0) 또는 range_bins,   D = max(1, ⌊(N_span + ⌊N_r/2⌋) / N_r⌋)
$$ N_max = max(1, ⌊(N_spp − n_off) / D⌋),   N_r ← min(N_r, N_max),   N_r < 64이면 N_r = min(64, N_max)
$$ N_fft = min(2^⌈log₂(n_off + (N_r − 1)·D + 1 + 3·N_tx)⌉,  2^⌈log₂(N_spp + N_tx)⌉)
$$ ΔR = c/(2B),  τ_c = 1/B,  TB = T_p·B,  G_pc = 10·log₁₀(max(TB, 1)),  G_ci = 10·log₁₀(N_p)
$$ R_u = c/(2·PRF),  v_u = λ·PRF/4,  Δv = λ·PRF/(2·N_p),  R_blind = c·T_p/2,  T_CPI = N_p/PRF
$$ d = T_p·PRF,  P_avg = P_t·d,  P_n = k·T0·B_rx·F,  P_n[dBm] = 10·log₁₀(P_n) + 30
$$ ΔR_bin = ΔR_raw·D,  Δθ_PPI = 360°/N_az,  T_scan = 60/rpm (응시 시 0),  N_bw = (θ_az/360°)·T_scan·PRF (응시 시 N_p)
여기서 n_off = round(R_start/ΔR_raw)이다. 속도 해상도 Δv는 펄스 수 N_p 기준이고, 게시 속도축 간격(C12)은 도플러 빈 N_d 기준이므로 기본 설정에서 축 간격은 해상도의 절반이다. 기본 설정에 대한 산출값은 아래 표와 같다.
표: C61 CSU 기본 설정의 파생지표 산출값 {w=34,30,36}
| 지표 | 산출값 | 비고 |
|---|---|---|
| 파장 λ | 0.0983 m | |
| 거리 해상도 / 압축 펄스폭 | 29.98 m / 0.2 µs | |
| 시간-대역폭 곱 / 압축이득 | 100 / 20.0 dB | |
| 코히어런트 적분이득 | 15.05 dB | N_p = 32 |
| 비모호 거리 R_u | 49.97 km | |
| 비모호 속도 v_u | ±73.7 m/s | 첫 블라인드 속도 λ·PRF/2 = 147.4 m/s |
| 속도 해상도 Δv | 4.61 m/s | 게시 축 간격 2.30 m/s |
| 블라인드 거리 | 3.00 km | 송신 차폐 구간 |
| CPI 길이 | 10.67 ms | 주사당 약 234 CPI |
| 듀티 / 평균 전력 | 0.06 / 1.2 kW | |
| 잡음 전력 | −103.0 dBm | B_rx = 6.25 MHz, F = 3 dB |
| PRI당 표본 수 / 펄스 표본 수 | 2083 / 125 | |
| 거리 빈 수 / 데시메이션 / 빈 간격 | 1000 / 1 / 23.98 m | 표시 범위 약 23.98 km |
| 고속시간 FFT 크기 | 2048 | PRI 전체 기준 상한 4096 |
| PPI 방위 셀 / 주사 주기 | 0.352° / 2.5 s | |
| 빔폭당 펄스 수 | 33.3 | CPI 32 펄스 ≤ 33.3이므로 C1 드웰 경고 조건 미해당 |
레이다 방정식은 정합필터 후의 에너지 형식을 쓴다. 정합필터를 거치면 달성 가능한 단일 펄스 SNR은 수신 대역폭이 아니라 송신 에너지 P_t·T_p에 의존하므로 대역폭 항이 없다. 최대 탐지거리는 SNR이 R⁻⁴로 감소한다는 관계로 1 km 기준값에서 환산한다. UI 파형 패널은 RCS 0.1·1·100 m² 표적에 대해 요구 SNR 13 dB의 최대 탐지거리를 이 함수로 표시하고, 모의기(C22)는 표적별 반사 진폭을 이 함수의 SNR로부터 만든다.
$$ SNR₁ = P_t·T_p·G_t·G_r·λ²·σ / ((4π)³·R⁴·k·T0·F·L)
$$ R_max = 1 km · 10^((SNR₁(1 km) − SNR_req) / 40)
입력 데이터는 `PWR_RadarConfig`(및 RCS, 거리, 요구 SNR), 출력 데이터는 보정된 설정, 검증 결과와 사유 문자열, `PWR_DerivedMetrics`, SNR[dB]·최대거리[m]이다. 지역 데이터는 파생지표 계산의 중간 정수(N_tx, N_spp, N_span, D, N_r)와 실수(λ, ΔR_raw, B_rx)뿐이다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ NaN 통과(본 작성 시 확인): 보정에 쓰는 `pwr_clampd()`는 두 비교가 모두 거짓이 되는 NaN을 그대로 반환하고(pwr_math.h:22-25), 검증은 RF 변수 5개·Pfa·시간배율에 대해서만 NaN을 거부한다(pwr_config.c:304-306, 407, 412). 따라서 안테나 이득·잡음지수·빔폭·군집화·추적 실수 필드 등에 NaN이 들어오면 보정·검증을 모두 통과한다. 시나리오 파일에서 "nan"은 strtod()가 수용하는 값이므로(C63), 손상되었거나 수기 편집된 파일이 예를 들어 tx_gain_db를 NaN으로 만들면 표적 반사 진폭(pwr_sim.c:636)부터 처리 결과가 오염된다. 권고 조치: 보정에서 비유한값(NaN)을 하한으로 대체하거나, 검증에서 모든 실수 필드의 유한성을 검사한다.
○ 검증 한계와 FFT 한계 불일치: 검증은 PRI당 표본 수를 10⁷까지 허용하지만(pwr_config.c:343) FFT 계획은 2²²점까지만 생성되므로(pwr_fft.c:24), 고표본화율·넓은 표시 범위 설정은 검증을 통과한 뒤 엔진 할당(C12)에서 실패할 수 있다.
○ range_bins = 0(자동 산출)이면 거리축 CFAR 창과 맵 크기의 비교가 생략된다(pwr_config.c:399).
○ 요청 표시 범위가 PRI(비모호 거리)를 넘으면 오류 없이 PRI 길이로 줄어든다(N_span ≤ N_spp). 실제 범위는 파생지표의 거리 빈 수와 빈 간격으로 확인해야 한다.
○ 레이다 방정식은 단일 펄스, 주빔 최대 이득 기준이며 안테나 패턴, 수평선·다중경로 전파, STC, 송신 차폐, 적분 이득, CFAR 손실을 포함하지 않는다. 최대 탐지거리는 순수 R⁻⁴ 환산값이므로 참고 지표로만 쓴다.
표: C61 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 임의 값의 `PWR_RadarConfig`(파일·UI 편집 포함) — 보정 후 검증 순으로 적용하는 것이 전제<br>○ 파생지표 계산은 검증을 통과한 설정에 대해 의미가 있음(엔진은 항상 검증 후 호출)<br>○ 레이다 방정식: rcs_m2 > 0, range_m > 0 |
| 오류, 예외처리 | ○ NULL 인자: PWR_ERR_NULL_POINTER(검증은 err[0]을 먼저 비움)<br>○ 검증 실패: PWR_ERR_CONFIG_INVALID + 위 표의 사유 문자열(err가 NULL이거나 용량 0이면 생략)<br>○ 보정은 항상 PWR_STATUS_OK(값을 바꾸어 수용)<br>○ SNR 함수: cfg NULL, 거리·RCS 비양수이면 −300 dB, 최대거리 함수: cfg NULL 또는 RCS 비양수이면 0 |
| 입력에 대한 응답 및 응답시간 | 모든 함수가 고정 횟수의 산술 연산만 수행하는 O(1) 동기 함수이다(MTI 모드 축소 루프 최대 3회 외 반복 없음). |
| 메모리 사용 | 동적 할당 없음. 호출자 소유 구조체를 제자리 갱신하고, 지역 변수는 스칼라뿐이다. |
| 데이터 전송방법 | 공개 C ABI(D-PWR-IEIR-001) 구조체 포인터 전달, 사유 문자열은 호출자 버퍼(권장 용량 PWR_ERRMSG_LEN = 256 B)에 vsnprintf()로 기록 |
| 인터럽트 처리조건 | 해당 없음 — 순수 함수로서 비동기 사건을 처리하지 않으며, 재진입 가능하므로 어느 스레드(작업자 스레드 포함)에서 동시에 호출해도 된다. |
##### 4.1.6.1.2 함수설명
표: C61 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_RadarConfig | cfg(cfar, cluster, tracker 구역 포함) | 레이다 전체 설정(74개 스칼라 멤버) |
| ^^ | PWR_SimEnvironment | env | 모의 환경(24개 멤버) |
| ^^ | PWR_DerivedMetrics | out | 파생지표(실수 19개, 정수 4개) |
| ^^ | 매크로 | PWR_C_LIGHT, PWR_BOLTZMANN, PWR_T0_KELVIN, PWR_PI | 광속, 볼츠만 상수, 기준 온도 290 K, π |
| ^^ | 매크로 | PWR_MIN/MAX_RANGE_BINS(64/4096), PWR_MIN/MAX_PULSES_PER_CPI(2/256), PWR_MAX_DOPPLER_BINS(512), PWR_MAX_PPI_AZ_CELLS(2048), PWR_MAX_RTI_ROWS(512) | ABI 고정 한계값 |
| 함수 | PWR_Status | pwr_config_default() | S-band 연안 감시 기본 설정 생성 |
| ^^ | PWR_Status | pwr_sim_environment_default() | 잔잔한 바다·잡음 위주 기본 환경 생성 |
| ^^ | PWR_Status | pwr_config_clamp() | 전 멤버 정의역 보정과 종속 제약 정합 |
| ^^ | static void | pwr_verr() | 검증 사유 문자열 서식화(err NULL·용량 0이면 생략) |
| ^^ | PWR_Status | pwr_config_validate() | 상호 정합성 15개 규칙 검사 |
| ^^ | PWR_Status | pwr_config_derive() | 거리 격자·FFT 크기와 해상도·모호성·이득·잡음전력 등 파생지표 계산 |
| ^^ | double | pwr_snr_single_pulse_db() | 레이다 방정식(에너지 형식) 단일 펄스 SNR[dB] |
| ^^ | double | pwr_max_range_for_snr() | 요구 SNR에 대한 최대 탐지거리[m] |
###### 4.1.6.1.2.1 pwr_config_default()
표: pwr_config_default() 함수 내역 {kv w=16,84}
| 기능 | 검증을 통과하는 자기정합적 S-band 해상·공중 감시 기본 설정을 생성 |
| 모함수명 | pwr_engine_create()(C11, cfg NULL 시), 응용 호출자 — app_create()(U12), run_save()·score_scenario()(U11), C82 자체시험 |
| 소스파일명 | PWRadarCore/src/pwr_config.c |
| 입 력 | PWR_RadarConfig* cfg |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER. *cfg에 기본값 |
| 처 리 | 1 cfg가 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 구조체 전체를 0으로 지운다(패딩·미사용 필드 포함).<br>3 송신·파형, 안테나·RF, 신호처리, CFAR, 군집화, 추적, 전시, 실행 구역 순으로 기본값 표의 값을 기록한다.<br>4 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.1.2.2 pwr_config_clamp()
표: pwr_config_clamp() 함수 내역 {kv w=16,84}
| 기능 | 설정의 모든 보정 대상 멤버를 정의역으로 제한하고 종속 제약을 정합시킴(제자리 갱신) |
| 모함수명 | pwr_engine_create()·pwr_engine_reconfigure()·pwr_engine_set_cfar/cluster/tracker()(C1), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_config.c |
| 입 력 | PWR_RadarConfig* cfg |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER. *cfg 보정 |
| 처 리 | 1 cfg가 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 송신·파형 변수를 제한하되 표본화율의 하한은 대역폭으로 둔다.<br>3 T_p·PRF가 duty_limit을 넘으면 T_p = duty_limit/PRF로 줄인다.<br>4 안테나·RF, 거리 범위 변수를 제한한다.<br>5 펄스 수를 [2, 256]으로 제한한 뒤 2의 거듭제곱으로 올리고, 도플러 빈을 max(N_d, N_p)의 2의 거듭제곱 올림으로 두되 512를 넘으면 512로 둔다.<br>6 range_bins가 0이 아니면 [64, 4096]으로 제한한다.<br>7 창 함수·MTI 모드를 열거 범위로 제한하고, MTI 모드가 DC 제거보다 크고 N_p ≤ 모드값인 동안 모드를 1씩 낮춘다. STC 기준거리를 제한한다.<br>8 CFAR·군집화 변수를 제한한다.<br>9 추적 변수를 제한하되 confirm_m의 상한은 confirm_n, delete_misses의 하한은 coast_misses로 둔다.<br>10 전시·실행 변수를 제한하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.1.2.3 pwr_config_validate()
표: pwr_config_validate() 함수 내역 {kv w=16,84}
| 기능 | 보정으로 해소되지 않는 설정의 상호 모순을 검사하고 첫 위반의 사유를 문자열로 보고 |
| 모함수명 | pwr_engine_create()·pwr_engine_reconfigure()·pwr_engine_set_cfar()(C1), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_config.c |
| 입 력 | const PWR_RadarConfig* cfg, char* err(NULL 허용), size_t err_cap |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CONFIG_INVALID. err에 사유 |
| 처 리 | 1 err가 있으면 err[0]을 비우고, cfg가 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 검증 규칙 표의 1~3(RF 양수, 나이퀴스트, 듀티)을 검사한다.<br>3 N_spp = f_s/PRF(실수), N_tx = round(T_p·f_s)를 구하고 규칙 4~6을 검사한다.<br>4 규칙 7~11(펄스 수, 도플러 FFT, MTI 차수, 거리 빈 수)을 검사한다.<br>5 CFAR 창 폭 W_d = 2(G_d+T_d)+1, W_r = 2(G_r+T_r)+1을 구해 규칙 12~13을 검사한다.<br>6 규칙 14~15(Pfa, 시간배율)를 검사한다.<br>7 위반 시 pwr_verr()로 사유를 쓰고 PWR_ERR_CONFIG_INVALID를 즉시 반환하며, 모두 통과하면 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.1.2.4 pwr_config_derive()
표: pwr_config_derive() 함수 내역 {kv w=16,84}
| 기능 | 설정으로부터 거리 격자(빈 수·간격·FFT 크기)와 해상도·모호성·이득·전력·잡음·주사 관련 파생지표를 할당 없이 계산 |
| 모함수명 | pwr_engine_create()·pwr_engine_reconfigure()·pwr_dims_equal()·pwr_engine_apply_pending_locked()(C1), 응용 호출자 |
| 소스파일명 | PWRadarCore/src/pwr_config.c |
| 입 력 | const PWR_RadarConfig* cfg, PWR_DerivedMetrics* out |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER. *out에 파생지표 |
| 처 리 | 1 인자를 검사하고 out을 0으로 지운다.<br>2 λ, ΔR_raw, B_rx, N_tx(≥1), N_spp(≥2)를 구한다.<br>3 N_span = round(R_span/ΔR_raw)를 [64, N_spp]로 제한한다.<br>4 range_bins가 0이면 N_r = min(N_span, 4096), 아니면 N_r = range_bins로 두고, 반올림 비율 D = (N_span + N_r/2)/N_r(정수 나눗셈, ≥1)을 구한다.<br>5 오프셋 n_off = round(R_start/ΔR_raw)에서 수신창에 들어가는 최대 빈 수 N_max = (N_spp − n_off)/D(≥1)로 N_r을 제한하고, 64 미만이면 min(64, N_max)로 둔다.<br>6 samples_per_pri = N_spp, 게이트 FFT 크기 = min(2의 거듭제곱 올림(n_off + (N_r−1)D + 1 + N_tx + 2N_tx), 2의 거듭제곱 올림(N_spp + N_tx))를 기록한다.<br>7 파생지표 계산식에 따라 λ, ΔR, τ_c, TB, G_pc, G_ci, R_u, v_u, Δv, R_blind, T_CPI, 듀티, P_avg, P_n(W·dBm), ΔR_bin, N_r, N_d, Δθ_PPI, T_scan, N_bw를 기록한다.<br>8 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.1.2.5 pwr_snr_single_pulse_db()
표: pwr_snr_single_pulse_db() 함수 내역 {kv w=16,84}
| 기능 | 레이다 방정식(에너지 형식)으로 주어진 RCS·거리의 정합필터 후 단일 펄스 SNR[dB]을 계산 |
| 모함수명 | pwr_max_range_for_snr(), C22 표적 반사신호 모의(pwr_sim_generate_cpi()), C82 자체시험(T13) |
| 소스파일명 | PWRadarCore/src/pwr_config.c |
| 입 력 | const PWR_RadarConfig* cfg(peak_power_w, pulse_width_s, tx/rx_gain_db, carrier_hz, noise_figure_db, system_loss_db), double rcs_m2, double range_m |
| 출 력 | double — 단일 펄스 SNR[dB]. 무효 입력은 −300 |
| 처 리 | 1 cfg NULL, range_m ≤ 0, rcs_m2 ≤ 0(NaN 포함)이면 −300을 반환한다.<br>2 λ = c/f_c를 구한다.<br>3 분자 = 10log P_t + 10log T_p + G_t + G_r + 20log λ + 10log σ [dB]를 계산한다.<br>4 분모 = 30log(4π) + 40log R + 10log(k·T0) + F + L [dB]를 계산한다.<br>5 분자 − 분모를 반환한다. |
`pwr_max_range_for_snr()`는 cfg가 NULL이거나 RCS가 양수가 아니면 0을 반환하고, 그 외에는 1 km에서의 SNR을 위 함수로 구한 뒤 R_max = 1000·10^((SNR(1 km) − SNR_req)/40) [m]를 반환한다.
#### 4.1.6.2 C62 검증 시나리오 관리 CSU(D-PWR-SFR-018)
##### 4.1.6.2.1 설계 제한사항
C62 CSU는 9개 내장 검증 시나리오의 등록표, 이름 열거, 엔진 적재를 구현한다. 각 시나리오는 PW 레이다 처리기가 확인받아야 할 거동 하나를 분리하도록 구성되어, 시나리오 파일을 편집하지 않고 콘솔에서 인수 시험 목록 전체를 차례로 수행할 수 있다. 주요 설계 결정과 근거는 다음과 같다.
○ 구성 함수 등록표: 시나리오는 {이름, 구성 함수} 쌍의 정적 상수 배열(`g_scenarios`)로 등록된다. 이름은 두 자리 번호 접두어를 가져 콤보 상자와 명령행 목록에서 그대로 쓰인다. 시나리오 추가는 구성 함수 하나와 등록표 한 줄로 끝나며, 개수(`PWR_SCENARIO_COUNT`)는 배열 크기에서 자동 산출된다.
○ 공개 API만 사용: 구성 함수와 보조 함수는 엔진 내부를 직접 쓰지 않고 `pwr_engine_target_add()`·`pwr_engine_target_update()`·`pwr_engine_set_environment()` 등 C1 공개 API만 호출한다. 따라서 시나리오 적재는 외부 응용이 같은 API로 수행하는 것과 동일한 잠금·검증 경로를 거치며, 엔진 내부 구조 변경의 영향을 받지 않는다.
○ 극좌표 배치: 표적은 대부분 방위 β(나침 기준, 0° = 북 +y, 90° = 동 +x), 지상거리 R, 고도 h, 침로 χ, 속력 V로 주어지며 다음과 같이 ENU 좌표로 변환된다(수직 속도 0). 수명은 0(무한), 활성화 1, 식별번호 0(자동 부여)이다.
$$ x = R·sin β,  y = R·cos β,  z = h,  v_x = V·sin χ,  v_y = V·cos χ,  v_z = 0
○ 환경 보조 함수 `pwr_env(sea, CNR, rain, jam)`: 현재 엔진 환경을 읽어 열잡음 켬, 해상 클러터 = (해상상태 ≠ 0), 해상상태, CNR, 강우 켬·끔과 강우율(켬이면 8 mm/h, 끔이면 0), 재밍 켬·끔, 송신 차폐 켬으로 고친 뒤 게시한다. 그 밖의 환경 필드는 바꾸지 않는다.
○ 시나리오별 설계 근거: 4번 해상도 쌍은 적재 시점의 거리 해상도(파생지표)를 읽어 1.2셀 간격으로 배치하고, 정지한 쌍은 기본 CFAR가 억제하는 영 도플러 노치에 들어가 탐지되지 않으므로 노치를 벗어나고 비모호 구간 안에 있는 60 m/s로 함께 움직이게 한다. 5번 교차 항적의 CROSS-B는 정면으로 접근하여 속력 전체가 거리변화율이 되므로, 150 m/s이면 첫 블라인드 속도(λ·PRF/2 = 147.4 m/s)의 3 m/s 이내로 접혀 영 도플러 노치에서 사라진다. 그래서 120 m/s로 두고 출발 거리를 조정하여 세 표적이 모두 t ≈ 93.3 s에 (0, 12000) m에서 만나게 했다. 8번 탐지거리 보행은 지상거리 2 km에서 시작하므로, 항로 고도라면 앙각이 50°를 넘어 수평 지향 가우스 빔 밖에서 출발한다. 고도를 200 m로 낮추어 처음부터 빔 안(시작 앙각 약 5°)에 두고, 탐지거리가 빔 가장자리가 아니라 레이다 방정식으로 정해지게 했다. 2·3번의 대형 함정에는 선체 길이와 산란점 수를 주어 여러 거리 셀에 걸치는 반사를 만들고 군집화 허용치와 최대 군집 거부를 자극한다. 3번의 HELO-03은 4°/s로 선회하여 공칭 상황에서도 등속 모델 추적기의 기동 지연이 보이게 한다.
9개 시나리오의 구성은 아래 표와 같다(표적 26개). 표적 표기는 "표지: 방위/거리/고도, 침로/속력, RCS, 스월링 모델, 부류"이며, 5번은 ENU 위치·속도로 직접 준다.
표: C62 CSU 내장 검증 시나리오 구성 {w=15,19,46,20}
| 번호·이름 | 환경(해상상태, CNR, 강우, 재밍) | 표적 | 검증 목적 |
|---|---|---|---|
| 00 Noise only (Pfa calibration) | 0, 0 dB, 끔, 끔(해상 클러터 끔) | 없음 | 달성 오경보율 대 설계 Pfa |
| 01 Single inbound aircraft (SW1) | 0, 0 dB, 끔, 끔 | TGT-01 AIR: 45°/18 km/3000 m, 225°/180 m/s, 6 m², SW1, AIR | 기본 탐지·트랙 개시 |
| 02 Maritime picture in sea clutter | 3, 26 dB, 끔, 끔 | SHIP-01: 20°/6.5 km/8 m, 110°/7 m/s, 2000 m², SW1, SURFACE, 선체 150 m·산란점 10<br>SHIP-02: 118°/11.5 km/6 m, 300°/11 m/s, 800 m², SW1, SURFACE, 110 m·8<br>BOAT-03: 250°/4.2 km/3 m, 35°/14 m/s, 25 m², SW3, SURFACE<br>BUOY-04: 305°/8.8 km/2 m, 정지, 10 m², SW0, SURFACE | MTI, R⁻³ 클러터 법칙, 클러터 꺾임점 부근 수상 표적 탐지 |
| 03 Mixed air and surface picture | 2, 20 dB, 끔, 끔 | AIR-01: 30°/20 km/4500 m, 210°/220 m/s, 8 m², SW1, AIR<br>AIR-02: 155°/15 km/2200 m, 20°/160 m/s, 4 m², SW2, AIR<br>HELO-03: 200°/9 km/600 m, 95°/55 m/s, 12 m², SW3, ROTARY, 선회 4°/s<br>SHIP-04: 80°/7.5 km/8 m, 250°/9 m/s, 1500 m², SW1, SURFACE, 140 m·10<br>SHIP-05: 300°/13 km/8 m, 60°/12 m/s, 900 m², SW1, SURFACE, 115 m·8<br>UAV-06: 340°/11 km/1200 m, 160°/38 m/s, 0.6 m², SW3, UAV | 공칭 운용 상황(콘솔 기본), 기동 표적 추적 지연 |
| 04 Resolution pair (range + Doppler) | 0, 0 dB, 끔, 끔 | PAIR-A: 90°/12 km/2000 m, 90°/60 m/s<br>PAIR-B: 90°/(12 km + 1.2·ΔR)/2000 m, 90°/60 m/s<br>DOPP-C: 270°/12 km/2000 m, 90°/120 m/s<br>DOPP-D: 270°/12 km/2000 m, 270°/120 m/s<br>모두 5 m², SW0, AIR | 거리 해상도, OS-CFAR 다중 표적, 동일 거리 거리-도플러 분리 |
| 05 Crossing tracks (association) | 1, 14 dB, 끔, 끔 | CROSS-A: (−14000, 12000, 3000) m, (150, 0, 0) m/s<br>CROSS-B: (0, 23200, 3050) m, (0, −120, 0) m/s<br>CROSS-C: (14000, 12000, 2900) m, (−150, 0, 0) m/s<br>모두 8 m², SW1, AIR | 자료 연관 — t ≈ 93.3 s 3중 교차 |
| 06 High-speed inbound (Doppler fold) | 2, 18 dB, 끔, 끔 | MSL-01: 10°/22 km/1500 m, 190°/300 m/s, 0.3 m², SW0, MISSILE<br>MSL-02: 12°/20 km/120 m, 192°/260 m/s, 0.15 m², SW2, MISSILE<br>SHIP-03: 95°/5 km/8 m, 275°/6 m/s, 1200 m², SW1, SURFACE | 도플러 접힘, 모호성 표시, 접힌 거리변화율에 대한 추적 내성 |
| 07 Rain plus noise jammer (ECM) | 4, 28 dB, 켬, 켬<br>추가: 재머 방위 135°·JNR 22 dB, 강우 12 mm/h·범위 10 km, 다중경로 켬 | AIR-01: 135°/17 km/3000 m, 315°/200 m/s, 10 m², SW1, AIR<br>AIR-02: 60°/12 km/1200 m, 240°/140 m/s, 5 m², SW1, AIR<br>SHIP-03: 190°/9 km/8 m, 10°/10 m/s, 1800 m², SW1, SURFACE | 클러터 경계 CFAR 거동, PPI 재밍 스트로브 |
| 08 Detection-range walk | 1, 12 dB, 끔, 끔 | WALK-01: 0°/2 km/200 m, 0°/200 m/s, 1 m², SW1, AIR<br>WALK-02: 180°/2 km/200 m, 180°/200 m/s, 10 m², SW1, AIR | 실측 탐지거리 대 레이다 방정식 |
입력 데이터는 시나리오 색인과 대상 엔진이며, 출력 데이터는 엔진의 표적 목록·환경(우편함 경유)·리셋된 실행 상태와 적재 로그이다. 지역 데이터로 보조 함수는 `PWR_SimTarget` 1개 또는 `PWR_SimEnvironment` 1개를, 4번 구성 함수는 파생지표 사본을 스택에 둔다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ 다중경로 환경 누수(분석 단계 확인, 본 작성 시 소스로 재확인): 7번 구성 함수는 다중경로를 켠다(pwr_scenario.c:241). 그러나 다른 시나리오가 쓰는 `pwr_env()`(pwr_scenario.c:75-88)는 `enable_multipath`를 건드리지 않고, `pwr_engine_load_scenario()`(pwr_scenario.c:296-307)도 환경을 기본값으로 되돌리지 않는다. 따라서 같은 엔진에서 7번 다음에 적재한 모든 시나리오가 다중경로 로빙(앙각 10° 미만·안테나 높이와 표적 고도 0.1 m 초과 표적에 적용, pwr_sim.c:613-614)을 받은 채 실행되어, 저고도·수상 표적의 탐지 결과가 시나리오 정의와 달라진다. 7번이 바꾼 재머 방위·출력과 강우 범위(pwr_scenario.c:237-240)도 남지만, 다른 시나리오는 재밍·강우를 끄므로 효과가 없다. 같은 원인으로 `pwr_env()`가 다루지 않는 환경 필드(육지 구역, 해면 형상, 클러터 스펙트럼 폭, 굴절계수, 난수 시드 등)는 운용자가 바꾼 값이 시나리오 전환 뒤에도 유지된다. 명령행 채점은 시나리오마다 새 엔진을 만들므로(main.c:271-279) 영향이 없고, 콘솔 툴바에서 시나리오를 전환할 때 나타난다. 권고 조치: `pwr_env()`가 `pwr_sim_environment_default()`로 시작하여(필요하면 난수 시드만 보존) 시나리오별 필드를 덮어쓰게 하거나, 최소한 `enable_multipath`를 0으로 명시한다.
○ 7번 환경 게시 경합(본 작성 시 확인): 7번 구성 함수는 `pwr_env()`로 환경을 게시한 직후 `pwr_engine_get_environment()`로 환경을 다시 읽어 수정·재게시한다(pwr_scenario.c:235-242). 조회 함수는 우편함이 아니라 현재 적용 중인 `sim.env`를 반환하므로, 작업자가 CPI 처리 중이어서 첫 게시의 즉시 반영(try-lock)이 실패했다면 두 번째 게시는 이전 시나리오의 환경을 바탕으로 만들어져 첫 게시를 덮어쓴다. 이 경우 해상상태 4, CNR 28 dB, 강우·재밍 켬이 소실되고 다중경로·재머 방위 등만 반영된다. 실행 중(RUNNING)인 엔진에 적재할 때만 발생하며(툴바, --scenario), 부하율이 높거나 시간배율이 커서 작업자가 잠금 해제 직후 다음 CPI를 시작할수록 확률이 커진다. 권고 조치: 지역 환경 구조체 하나에 `pwr_env()`의 수정과 7번 고유 수정을 모두 적용한 뒤 한 번만 게시하거나, 적재 동안 엔진을 일시정지한다.
○ 비원자적 적재: 실행 중 적재는 표적 삭제·추가·리셋이 각각 따로 `proc_lock`을 획득하므로 그 사이 몇 개의 CPI가 부분 구성된 표적 목록으로 처리될 수 있다(마지막 리셋이 시각·추적 파일을 지우므로 결과에는 남지 않는다). 하위 API의 반환값은 무시되어 적재 함수는 색인이 유효하면 항상 PWR_STATUS_OK를 반환한다.
○ 표적 전체 삭제는 자동 식별번호 카운터를 되돌리지 않으므로, 같은 시나리오라도 적재 이력에 따라 표적 식별번호가 달라진다.
표: C62 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 시나리오 색인 0~8(PWR_SCENARIO_COUNT = 9)<br>○ 엔진은 생성 완료 상태(정지·실행·수동 단계 모드 모두 허용)<br>○ 4번은 적재 시점의 설정(거리 해상도)에 의존 |
| 오류, 예외처리 | ○ 엔진 NULL: PWR_ERR_NULL_POINTER, 색인 초과: PWR_ERR_OUT_OF_RANGE<br>○ 이름 열거: 범위 밖 색인에 NULL 반환(열거 종료 표지)<br>○ 하위 API 실패(용량 초과 등)는 무시 — 보조 함수는 표적 수 0이거나 조회 실패 시 아무것도 하지 않음 |
| 입력에 대한 응답 및 응답시간 | 표적 삭제 1회 + 표적 추가 N회 + 선체·선회 부여 M회 + 리셋 1회의 차단형 호출로 구성되며, 각 호출은 실행 중이면 최대 CPI 1회를 기다린다(최대 시나리오인 3번은 표적 6, 부여 3). 환경은 다음 CPI 경계에서 반영된다. |
| 메모리 사용 | 동적 할당 없음. 등록표는 정적 상수 배열(9행), 표적·환경은 엔진 내장 배열에 기록되며 보조 함수는 구조체 1개를 스택에 둔다. |
| 데이터 전송방법 | C1 공개 API(D-PWR-IEIR-001) 호출 — 표적은 `PWR_SimTarget` 포인터, 환경은 설정 우편함(D-PWR-IEIR-007) 경유, 결과 통지는 진단 로그(D-PWR-IEIR-010) "loaded scenario %u: %s" |
| 인터럽트 처리조건 | 해당 없음 — 호출자 스레드에서 동기 실행되며 비동기 사건을 처리하지 않는다. 작업자 스레드와의 상호작용은 C1의 잠금과 우편함 규칙으로만 이루어진다. |
##### 4.1.6.2.2 함수설명
표: C62 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | typedef struct | PWR_ScenarioDef {name, build} | 시나리오 이름과 구성 함수 포인터 |
| ^^ | static const PWR_ScenarioDef[9] | g_scenarios | 시나리오 등록표 |
| ^^ | 매크로 | PWR_SCENARIO_COUNT | 등록표 크기(9) |
| 함수 | static void | pwr_add() | ENU 위치·속도로 표적 생성·추가(활성, 무한 수명) |
| ^^ | static void | pwr_add_polar() | 방위·거리·고도·침로·속력을 ENU로 변환하여 추가 |
| ^^ | static void | pwr_extent() | 마지막 추가 표적에 선체 길이·산란점 수 부여 |
| ^^ | static void | pwr_turn() | 마지막 추가 표적에 선회율 부여 |
| ^^ | static void | pwr_env() | 해상상태·CNR·강우·재밍 기본 환경 게시 |
| ^^ | static void | pwr_sc_noise_only() | 00 잡음 단독 |
| ^^ | static void | pwr_sc_single_air() | 01 단일 접근 항공기 |
| ^^ | static void | pwr_sc_maritime() | 02 해상 클러터 속 함정 |
| ^^ | static void | pwr_sc_mixed() | 03 공중·해상 혼합 |
| ^^ | static void | pwr_sc_resolution() | 04 거리·도플러 해상도 쌍 |
| ^^ | static void | pwr_sc_crossing() | 05 교차 항적 |
| ^^ | static void | pwr_sc_high_speed() | 06 고속 접근(도플러 접힘) |
| ^^ | static void | pwr_sc_ecm() | 07 강우 + 잡음 재밍 |
| ^^ | static void | pwr_sc_range_walk() | 08 탐지거리 보행 |
| ^^ | const char* | pwr_scenario_name() | 색인의 시나리오 이름(범위 밖 NULL) |
| ^^ | PWR_Status | pwr_engine_load_scenario() | 표적 삭제·시나리오 구성·리셋 |
###### 4.1.6.2.2.1 pwr_engine_load_scenario()
표: pwr_engine_load_scenario() 함수 내역 {kv w=16,84}
| 기능 | 색인으로 지정한 내장 검증 시나리오를 엔진에 적재하고 시나리오 시각 0부터 재개되도록 리셋 |
| 모함수명 | 응용 호출자 — app_create()·app_draw_toolbar()(U12), main()·run_save()·score_scenario()(U11), C82 자체시험(T14) |
| 소스파일명 | PWRadarCore/src/pwr_scenario.c |
| 입 력 | PWR_Engine* eng, uint32_t index |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_OUT_OF_RANGE |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER, index ≥ 9이면 PWR_ERR_OUT_OF_RANGE를 반환한다.<br>2 pwr_engine_target_clear()로 표적을 모두 삭제한다.<br>3 등록표의 구성 함수를 호출하여 환경을 게시하고 표적을 추가한다.<br>4 pwr_engine_reset()으로 시각·통계·추적 파일·전시 이력·모의기를 초기화한다.<br>5 "loaded scenario %u: %s"를 INFO로 기록하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.2.2.2 pwr_env()
표: pwr_env() 함수 내역 {kv w=16,84}
| 기능 | 현재 환경을 바탕으로 해상상태·CNR·강우·재밍 켬·끔만 시나리오 값으로 바꾸어 게시 |
| 모함수명 | pwr_sc_noise_only() ~ pwr_sc_range_walk()(9개 구성 함수) |
| 소스파일명 | PWRadarCore/src/pwr_scenario.c |
| 입 력 | PWR_Engine* e, int sea, double cnr_db, int rain, int jam |
| 출 력 | 없음(void) — 엔진 설정 우편함에 환경 게시 |
| 처 리 | 1 pwr_engine_get_environment()로 현재 적용 중인 환경을 지역 구조체에 복사한다.<br>2 열잡음 켬, 해상 클러터 = (sea ≠ 0), 해상상태 = sea, CNR = cnr_db로 둔다.<br>3 강우 켬 = (rain ≠ 0), 강우율 = 8 mm/h(켬) 또는 0으로 둔다.<br>4 재밍 켬 = (jam ≠ 0), 송신 차폐 켬으로 둔다.<br>5 pwr_engine_set_environment()로 게시한다(그 밖의 필드는 현재 값 유지). |
###### 4.1.6.2.2.3 pwr_add_polar()
표: pwr_add_polar() 함수 내역 {kv w=16,84}
| 기능 | 방위·지상거리·고도와 침로·속력으로 주어진 표적을 ENU 좌표로 변환하여 엔진에 추가 |
| 모함수명 | pwr_sc_single_air(), pwr_sc_maritime(), pwr_sc_mixed(), pwr_sc_resolution(), pwr_sc_high_speed(), pwr_sc_ecm(), pwr_sc_range_walk() |
| 소스파일명 | PWRadarCore/src/pwr_scenario.c |
| 입 력 | PWR_Engine* e, const char* label, double bearing_deg, range_m, alt_m, course_deg, speed_mps, rcs, int32_t swerling, cls |
| 출 력 | 없음(void) — 엔진 표적 1개 추가 |
| 처 리 | 1 방위 β와 침로 χ를 라디안으로 바꾼다.<br>2 x = R·sinβ, y = R·cosβ, z = h, v_x = V·sinχ, v_y = V·cosχ, v_z = 0을 계산한다.<br>3 pwr_add()를 호출한다.<br>  3.1 표적 구조체를 0으로 지우고 위치·속도·RCS·스월링·부류를 넣는다.<br>  3.2 활성 1, 수명 0(무한), 표지(NULL이면 빈 문자열)를 넣는다.<br>  3.3 pwr_engine_target_add()로 추가한다(식별번호 0 → 자동 부여, 결과 무시). |
###### 4.1.6.2.2.4 pwr_sc_ecm()
표: pwr_sc_ecm() 함수 내역 {kv w=16,84}
| 기능 | 7번 시나리오(강우 셀 + 고정 방위 잡음 재머 + 다중경로) 환경과 표적 3개를 구성 |
| 모함수명 | pwr_engine_load_scenario()(등록표 경유) |
| 소스파일명 | PWRadarCore/src/pwr_scenario.c |
| 입 력 | PWR_Engine* e |
| 출 력 | 없음(void) — 환경 2회 게시, 표적 3개 추가 |
| 처 리 | 1 pwr_env(e, 4, 28 dB, 강우 켬, 재밍 켬)으로 기본 환경을 게시한다.<br>2 pwr_engine_get_environment()로 환경을 다시 읽는다(실행 중이면 첫 게시가 아직 반영되지 않았을 수 있음 — 위 제한사항).<br>3 재머 방위 135°, JNR 22 dB, 강우율 12 mm/h, 강우 범위 10 km, 다중경로 켬으로 고쳐 다시 게시한다.<br>4 AIR-01, AIR-02, SHIP-03을 pwr_add_polar()로 추가한다. |
#### 4.1.6.3 C63 설정·시나리오 직렬화 CSU(D-PWR-IDR-002)
##### 4.1.6.3.1 설계 제한사항
C63 CSU는 레이다 설정 단독과 시나리오 전체(레이다 설정·모의 환경·표적 목록)를 `key = value` 평문(D-PWR-IEIR-002 설정·시나리오 파일)으로 저장하고, 그 텍스트를 해석·검증하여 엔진에 적용한다. 주요 설계 결정과 근거는 다음과 같다.
○ 필드 표 기반 직렬화: 실행을 기술하는 레이다 설정·환경·표적은 모두 ABI(PWR_ABI_VERSION)로 고정된 고정폭 스칼라의 단순 집합체이므로, 직렬화를 형식이 아니라 필드 표로 정의한다. 표의 각 행은 {이름, 구조체 내 오프셋, 종류(double·int32·uint32·uint64·문자열)}이며, 작성기와 해석기가 같은 표를 순회하므로 쓰이기만 하고 읽히지 않는 멤버가 생길 수 없다. 중첩 구역 멤버는 `cfar.pfa`처럼 점으로 이은 이름을 쓴다. 필드 수는 `[radar]` 74개(상위 31, CFAR 13, 군집화 6, 추적 17, 전시·실행 7), `[environment]` 24개, `[target]` 18개로 각 구조체의 패딩 외 모든 멤버를 포함한다.
○ 파일 입출력 배제: 라이브러리는 파일을 열지 않고 구조체와 호출자 소유 문자 버퍼 사이만 변환한다. 대상 측 라이브러리를 stdio 의존 없이 유지하고, 호출자가 시나리오를 메모리·리소스·소켓 어디에든 둘 수 있게 하기 위함이다. 필요한 길이는 버퍼가 부족해도 끝까지 계산되어 `out_len`으로 보고되므로, buf = NULL 호출이 크기 질의가 된다.
○ 비트 단위 왕복 정확성: 실수는 먼저 유효자리 15자리(`%.15g`)로 쓰고, 그것을 strtod()로 다시 읽어 원래 값과 비트 단위로 같지 않으면 17자리(`%.17g`)로 쓴다. 저장 후 다시 적재한 설정이 원래 설정과 정확히 같아야, 엔진의 재구성 판정(C15)이 파생 실수를 정확 비교할 때 불필요한 재할당이 일어나지 않기 때문이다. 자체시험 T14는 저장 → 적재 → 재저장 텍스트가 바이트 단위로 같음을 검증한다.
○ 부분 파일 = 패치: 적재는 현재 엔진 설정과 환경을 바탕값으로 시작하므로, 파일이 언급하지 않은 키는 현재 값을 유지한다. 알 수 없는 키와 구역은 무시하여 이후 빌드가 쓴 파일도 적재된다. `#` 또는 `;`로 시작하는 줄은 주석이며, 키와 값의 앞뒤 공백·탭과 줄 끝 CR은 제거되어 CRLF 파일도 읽힌다.
○ 미신뢰 입력: 수기 편집 파일은 다른 입력과 마찬가지로 신뢰하지 않는다. 해석된 설정은 엔진에 닿기 전에 보정·검증(C61)을 거치고, 통과하지 못하면 엔진을 전혀 바꾸지 않은 채 사유와 함께 반환한다.
텍스트 형식의 예(5번 시나리오 저장 결과 발췌)는 다음과 같다.
```
# PWRadarSystem scenario
format = 1
abi = 7

[radar]
carrier_hz = 3050000000
bandwidth_hz = 5000000
pulse_width_s = 2e-05
...
cfar.pfa = 1e-07
cfar.extra_threshold_db = 0
cfar.type = 0
...

[environment]
sea_state = 1
clutter_to_noise_db = 14
...
refraction_k = 1.3333333333333333
...

[target]
label = CROSS-A
x_m = -14000
y_m = 12000
z_m = 3000
vx_mps = 150
...
```
입력 데이터는 엔진(저장 시 cfg·sim.env·sim.targets, 적재 시 현재 설정·환경)과 텍스트이며, 출력 데이터는 텍스트와 길이, 또는 엔진에 적용된 설정·환경·표적 목록과 상태 코드·사유 문자열이다. 지역 데이터로 작성기는 256 B 줄 버퍼와 48 B 수치 버퍼를, 해석기는 설정·환경 사본, 표적 64개 배열, 작성 중 표적 1개, 128 B 값 버퍼를 스택에 둔다.
알려진 제한사항(기준선 v1.0.0, 본 작성 시 소스 검토로 확인)은 다음과 같다.
○ 표적 목록은 패치가 아니다: 적재는 `[target]` 구역이 없어도 표적을 전부 삭제한다(pwr_serial.c:483-491). 따라서 `[radar]`만 담은 부분 파일을 적용하면 표적이 0개가 된다. 공개 API 주석의 "부분 파일은 패치"(pwr_api.h:222-225)는 키 단위로만 성립한다. 권고 조치: 주석에 명시하거나, `[target]`이 하나 이상 있을 때만 표적 목록을 교체한다.
○ 형식·ABI 번호 미검사: 머리의 `format`·`abi` 키는 구역 밖 키로서 무시된다(pwr_serial.c:465-466). 다른 버전의 파일도 이름이 일치하는 키 단위로 적용된다.
○ 값 해석 오류 무시: strtod()·strtol()·strtoul()·strtoull()의 끝 위치를 검사하지 않으므로 숫자가 아닌 값은 0이 되고, 보정·검증만이 이를 걸러낸다. "nan"은 실수로 해석되어 C61의 NaN 제한사항에 따라 엔진에 도달할 수 있다. 127자를 넘는 값과 31자를 넘는 표지는 잘린다. 표적이 64개를 넘으면 초과분은 경고 없이 버려진다(pwr_serial.c:429, 469).
○ 환경·표적 무검증: 레이다 설정만 보정·검증되고, 환경은 `pwr_engine_set_environment()`의 해상상태([0, 9])·굴절계수([0.5, 6], 0.1 이하이면 4/3) 보정만(pwr_engine.c:1445-1450), 표적은 사용 지점의 제한(산란점 수 ≤ 32, RCS 하한 10⁻⁶ m², pwr_sim.c:636, 688)만 받는다.
○ 실행 중 적재의 난수 시드: 환경은 우편함으로 게시되고 리셋은 우편함을 비우지 않으므로, 작업자가 CPI 처리 중이었다면 적재 마지막의 리셋이 이전 환경의 `rng_seed`로 모의기를 재시드한다(pwr_sim.c:234-237). 수동 단계 모드(명령행 채점)에서는 게시가 즉시 반영되어 영향이 없다.
○ 저장의 일관성: 저장 함수는 엔진 상태를 잠금 없이 읽으므로 정지·일시정지 또는 수동 단계 모드에서 호출해야 한다. 저장되는 환경은 적용 중인 값(우편함 대기분 제외)이고, 표적은 현재 전파 위치가 아니라 정의(발진 조건)이므로 저장한 시나리오는 처음 상태에서 다시 시작한다.
○ 작성기 줄 길이: 한 줄은 256 B 임시 버퍼에서 서식화되며, vsnprintf()가 돌려주는 전체 길이만큼 복사하므로 255자를 넘는 줄은 임시 버퍼를 넘어 읽는다(pwr_serial.c:221-230). 현 필드 표의 최장 줄은 키 31자, 값 최대 24자, 표지 최대 31자로 이 한계에 미치지 않지만, 필드 추가 시 지켜야 할 제약이다. 용량이 부족하면 처음으로 넘친 줄 앞까지의 완전한 줄들만 버퍼에 남고(누적 길이가 계속 커지므로 이후 줄은 기록되지 않음) NUL 종결되지 않는다.
○ 서식화와 해석은 C 런타임 로캘의 소수점 문자를 따르므로, 응용이 소수점이 쉼표인 로캘을 설정하면 파일 이식성이 깨진다.
표: C63 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 저장: 엔진이 정지·일시정지 또는 수동 단계 모드, buf가 NULL이면 길이 질의<br>○ 적재: NUL 종결 텍스트, 줄 구분 LF(CR은 제거), 구역 `[radar]`·`[environment]`·`[target]`, `key = value`<br>○ 표적 구역은 나타날 때마다 새 표적(0 초기화, enabled = 1)으로 시작 |
| 오류, 예외처리 | ○ NULL 엔진·설정·텍스트: PWR_ERR_NULL_POINTER<br>○ 버퍼 NULL 또는 부족: PWR_ERR_CAPACITY_EXCEEDED(필요 길이는 out_len으로 보고)<br>○ 설정 검증 실패: 검증 상태 코드와 사유, 엔진 무변경<br>○ 재구성 실패: 그 상태 코드와 사유(엔진 FAULTED 가능), 환경·표적 미적용<br>○ 알 수 없는 키·구역·형식 오류 줄: 무시 |
| 입력에 대한 응답 및 응답시간 | ○ 저장: O(필드 수 + 표적 수 × 18) 서식화<br>○ 적재: O(줄 수 × 필드 수) 선형 탐색 해석 + 재구성(최대 CPI 1회 + 필요 시 재할당) + 표적 삭제·추가·리셋(각 최대 CPI 1회) |
| 메모리 사용 | 동적 할당 없음. 출력은 호출자 버퍼, 필드 표는 정적 상수 배열(74·24·18행). 적재 함수 스택에 설정·환경 사본과 PWR_SimTarget 65개(배열 64 + 작성 중 1) |
| 데이터 전송방법 | ○ 시나리오 파일(D-PWR-IEIR-002): UTF-8/ASCII 평문 key = value, 형식 번호 1, ABI 7<br>○ 엔진 적용은 C1 공개 API(재구성, 환경 우편함, 표적 API, 리셋) 경유<br>○ 파일 입출력은 응용(U11 read_text_file()·write_text_file())이 담당 |
| 인터럽트 처리조건 | 해당 없음 — 호출자 스레드에서 동기 실행되며 비동기 사건을 처리하지 않는다. |
##### 4.1.6.3.2 함수설명
표: C63 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | 매크로 | PWR_SERIAL_FORMAT_VERSION(1) | 텍스트 형식 번호 |
| ^^ | enum PWR_FieldKind | PWR_FK_D, PWR_FK_I32, PWR_FK_U32, PWR_FK_U64, PWR_FK_STR | 필드 종류(double, int32, uint32, uint64, char[32]) |
| ^^ | typedef struct | PWR_Field {name, offset, kind} | 필드 표 행 |
| ^^ | 매크로 | PWR_FD/FI/FU/FQ/FS, PWR_FND/FNI, PWR_F_CFAR_D/I, PWR_F_CLUS_D/I, PWR_F_TRK_D/I | offsetof 기반 필드 행 생성(중첩 구역은 점 이름) |
| ^^ | static const PWR_Field[] | g_radar_fields(74), g_env_fields(24), g_target_fields(18) | 구역별 필드 표 |
| ^^ | 매크로 | PWR_NFIELDS(t) | 필드 표 행 수 |
| ^^ | typedef struct | PWR_TextOut {buf, cap, len} | 출력 버퍼와 누적 길이(용량 초과 시에도 계속 계산) |
| 함수 | static void | pwr_ser_put() | 한 줄 서식화 후 들어가면 복사, 길이 누적 |
| ^^ | static void | pwr_ser_double() | 실수를 왕복 정확 표기(15 또는 17자리)로 기록 |
| ^^ | static void | pwr_ser_fields() | 필드 표를 순회하며 구조체 멤버를 key = value로 기록 |
| ^^ | static void | pwr_ser_trim() | 구간 앞뒤 공백·탭(끝은 CR 포함) 제거 |
| ^^ | static int | pwr_ser_eq() | 구간 문자열과 이름의 정확 일치 판정 |
| ^^ | static int | pwr_ser_assign() | 키로 필드를 찾아 값을 종류별로 변환·대입 |
| ^^ | PWR_Status | pwr_config_save() | 레이다 설정 단독 텍스트 저장 |
| ^^ | PWR_Status | pwr_engine_scenario_save() | 설정·환경·표적 목록 텍스트 저장 |
| ^^ | PWR_Status | pwr_engine_scenario_load() | 텍스트 해석·검증 후 엔진 적용 |
###### 4.1.6.3.2.1 pwr_ser_double()
표: pwr_ser_double() 함수 내역 {kv w=16,84}
| 기능 | 실수 값을 다시 읽었을 때 비트 단위로 같아지는 표기로 `key = value` 줄을 기록 |
| 모함수명 | pwr_ser_fields() |
| 소스파일명 | PWRadarCore/src/pwr_serial.c |
| 입 력 | PWR_TextOut* o, const char* key, double v |
| 출 력 | 없음(void) — o에 한 줄 추가, 누적 길이 증가 |
| 처 리 | 1 48 B 버퍼에 `%.15g`로 v를 서식화한다.<br>2 strtod()로 다시 읽은 값이 v와 다르면 `%.17g`로 다시 서식화한다.<br>3 pwr_ser_put()으로 "key = 값" 줄을 기록한다. |
###### 4.1.6.3.2.2 pwr_engine_scenario_save()
표: pwr_engine_scenario_save() 함수 내역 {kv w=16,84}
| 기능 | 엔진의 레이다 설정·모의 환경·표적 정의 목록 전체를 key = value 텍스트로 호출자 버퍼에 기록 |
| 모함수명 | 응용 호출자 — run_save()(U11), C82 자체시험(T14) |
| 소스파일명 | PWRadarCore/src/pwr_serial.c |
| 입 력 | const PWR_Engine* eng(cfg, sim.env, sim.targets, sim.target_count), char* buf(NULL이면 길이 질의), size_t cap, size_t* out_len(NULL 허용) |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CAPACITY_EXCEEDED. 성공 시 NUL 종결 텍스트, *out_len에 필요 길이(종결 문자 제외) |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다. 출력 상태(buf, cap, len = 0)를 준비한다.<br>2 머리 주석 "# PWRadarSystem scenario", "format = 1", "abi = 7"과 빈 줄을 쓴다.<br>3 "[radar]" 아래 g_radar_fields로 설정 74개 키를 쓴다.<br>4 빈 줄과 "[environment]" 아래 g_env_fields로 환경 24개 키를 쓴다.<br>5 표적마다 빈 줄과 "[target]" 아래 g_target_fields로 18개 키를 쓴다.<br>6 out_len이 있으면 누적 길이를 기록한다.<br>7 buf가 NULL이거나 길이 ≥ cap이면 PWR_ERR_CAPACITY_EXCEEDED를, 아니면 끝에 NUL을 두고 PWR_STATUS_OK를 반환한다. |
`pwr_config_save()`는 머리 주석이 "# PWRadarSystem configuration"이고 `[radar]` 구역만 쓰는 점을 제외하면 같은 절차이다. 현 기준선에서 콘솔과 자체시험은 이 함수를 호출하지 않으며 외부 응용용 공개 API로 제공된다.
###### 4.1.6.3.2.3 pwr_engine_scenario_load()
표: pwr_engine_scenario_load() 함수 내역 {kv w=16,84}
| 기능 | 시나리오 텍스트를 해석하여 현재 값에 패치하고, 설정을 보정·검증한 뒤 재구성·환경·표적 목록·리셋 순으로 엔진에 적용 |
| 모함수명 | 응용 호출자 — main()·run_save()·score_scenario()(U11), C82 자체시험(T14) |
| 소스파일명 | PWRadarCore/src/pwr_serial.c |
| 입 력 | PWR_Engine* eng, const char* text, char* err(NULL 허용), size_t err_cap |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CONFIG_INVALID / 재구성 실패 코드. err에 사유 |
| 처 리 | 1 인자를 검사하고 err[0]을 비운다.<br>2 pwr_engine_get_config(), pwr_engine_get_environment()로 바탕값을 복사하고 표적 배열·작성 중 표적을 0으로 지운다.<br>3 텍스트를 줄 단위로 해석한다.<br>  3.1 앞뒤 공백을 제거하고 빈 줄과 '#'·';' 주석을 건너뛴다.<br>  3.2 '['로 시작하면 구역을 정한다. "target"이면 앞선 [target]이 있었을 때 작성 중 표적을 배열에 넣고(64개 미만일 때) 새 표적을 0 초기화·enabled = 1로 시작한다. 알 수 없는 구역은 무시 구역으로 둔다.<br>  3.3 '='가 없거나 키가 비면 건너뛰고, 키·값 앞뒤 공백을 제거한다.<br>  3.4 현재 구역의 필드 표로 pwr_ser_assign()을 호출한다(무시 구역의 키는 버림).<br>4 마지막 작성 중 표적을 배열에 넣는다(64개 미만일 때).<br>5 pwr_config_clamp() 후 pwr_config_validate()를 수행하고, 실패하면 엔진을 건드리지 않고 반환한다.<br>6 pwr_engine_reconfigure()를 수행하고, 실패하면 반환한다.<br>7 pwr_engine_set_environment()로 환경을 게시한다.<br>8 pwr_engine_target_clear() 후 배열의 표적을 차례로 pwr_engine_target_add()로 추가한다.<br>9 pwr_engine_reset()을 수행하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.6.3.2.4 pwr_ser_assign()
표: pwr_ser_assign() 함수 내역 {kv w=16,84}
| 기능 | 키 구간과 일치하는 필드를 필드 표에서 찾아 값 구간을 종류별로 변환하여 구조체 멤버에 대입 |
| 모함수명 | pwr_engine_scenario_load() |
| 소스파일명 | PWRadarCore/src/pwr_serial.c |
| 입 력 | void* base, const PWR_Field* f, uint32_t n, const char* kb, ke(키 구간), vb, ve(값 구간) |
| 출 력 | int — 1: 키 인식·대입, 0: 미인식 |
| 처 리 | 1 값 구간을 128 B 지역 버퍼로 복사하고(127자 초과분 절단) NUL로 끝낸다.<br>2 필드 표를 순서대로 탐색하여 pwr_ser_eq()로 이름이 정확히 같은 행을 찾는다.<br>3 찾으면 base + offset 위치에 종류별로 대입하고 1을 반환한다.<br>  3.1 double: strtod(), int32: strtol(10진), uint32: strtoul(10진), uint64: strtoull(10진)<br>  3.2 문자열: snprintf()로 PWR_LABEL_LEN(32) 이내 복사<br>4 찾지 못하면 0을 반환한다. |
#### 4.1.6.4 C64 명칭 변환 CSU(D-PWR-ETR-001)
##### 4.1.6.4.1 설계 제한사항
C64 CSU는 상태 코드(`PWR_Status`)와 6개 공개 열거형(창 함수, MTI 모드, CFAR 종류, 스월링 모델, 표적 부류, 트랙 상태)을 사람이 읽을 수 있는 영문 문자열로 변환한다. 표시 계층(UI 콤보 상자, 보고 표, 판독 창, 오류 메시지)이 명칭 표를 따로 두면 열거형 변경 시 표시와 의미가 어긋나므로, 라이브러리가 명칭의 단일 기준을 제공한다.
○ 구현 방식: 상태 코드는 값이 0, 1, 2와 −1~−17로 연속하지 않으므로 switch 문으로, 열거형은 0부터 연속하는 값이므로 함수 안의 정적 상수 문자열 표(크기 = 각 열거형의 *_COUNT)를 색인하는 방식으로 변환한다. 열거형 함수는 0 이상 *_COUNT 미만인지 확인한 뒤 색인하므로 범위 밖 값으로 표 밖을 읽지 않는다.
○ 결과는 결코 NULL이 아니다. 정의되지 않은 상태 코드에는 "unrecognised status"를, 범위 밖 열거값에는 "?"를 반환한다. 반환 포인터는 정적 저장소를 가리키므로 호출자는 해제하거나 수정하지 않는다.
변환 표는 아래와 같다.
표: C64 CSU 명칭 변환 표 {w=22,10,52,16}
| 함수(입력 형식) | 항목 수 | 명칭(값 0부터 순서대로) | 범위 밖 |
|---|---|---|---|
| pwr_status_string()(PWR_Status) | 20 | OK, pending, no data(0~2) / unknown error, invalid argument, null pointer, out of memory, out of range, invalid state, not initialised, already exists, not found, capacity exceeded, ABI mismatch, configuration invalid, thread failure, timeout, not supported, I/O failure, numeric failure(−1~−17) | unrecognised status |
| pwr_window_name()(PWR_WindowType) | 9 | Rectangular, Hann, Hamming, Blackman, Blackman-Harris, Taylor -35 dB, Taylor -50 dB, Kaiser b=6, Chebyshev -60 dB | ? |
| pwr_mti_name()(PWR_MtiMode) | 5 | Off, DC removal, 2-pulse, 3-pulse, 4-pulse | ? |
| pwr_cfar_name()(PWR_CfarType) | 5 | CA-CFAR, GO-CFAR, SO-CFAR, OS-CFAR, TM-CFAR | ? |
| pwr_swerling_name()(PWR_Swerling) | 5 | SW 0 (steady), SW 1 (scan, Ray), SW 2 (pulse, Ray), SW 3 (scan, chi4), SW 4 (pulse, chi4) | ? |
| pwr_class_name()(PWR_TargetClass) | 7 | UNKNOWN, SURFACE, AIR, ROTARY, MISSILE, UAV, CLUTTER | ? |
| pwr_track_state_name()(PWR_TrackState) | 5 | FREE, TENTATIVE, CONFIRMED, COAST, TERMINATED | ? |
입력 데이터는 상태 코드 또는 열거값 하나이고 출력 데이터는 정적 문자열 포인터이며 지역 데이터는 없다.
설계 제약은 다음과 같다. 명칭 표는 `*_COUNT` 크기로 선언되므로, 열거형에 값을 추가하고 명칭 표를 갱신하지 않으면 C의 집합체 초기화 규칙에 따라 새 항목이 NULL이 되어 "결코 NULL이 아니다"라는 계약이 깨진다. 열거형 추가 시 명칭 표를 함께 갱신해야 한다. 명칭은 영문 고정이며 지역화하지 않는다. 트랙 상태 PWR_TRACK_COASTING의 명칭은 "COAST"로 열거자 이름과 다르다.
표: C64 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | 임의의 정수 값(열거형으로 형 변환된 값 포함) |
| 오류, 예외처리 | 정의되지 않은 상태 코드는 "unrecognised status", 범위 밖 열거값은 "?"를 반환한다. 오류 코드를 반환하지 않는다. |
| 입력에 대한 응답 및 응답시간 | O(1) — switch 분기 또는 표 색인 1회 |
| 메모리 사용 | 동적 할당 없음. 함수 내 정적 상수 문자열 표 6개(총 36개 항목)와 상태 문자열 리터럴 20개 |
| 데이터 전송방법 | 공개 C ABI(D-PWR-IEIR-001) 값 전달, 반환은 정적 문자열 포인터(읽기 전용, 엔진 수명과 무관하게 프로세스 수명 동안 유효) |
| 인터럽트 처리조건 | 해당 없음 — 가변 상태가 없는 순수 함수로서 비동기 사건을 처리하지 않으며 모든 스레드에서 동시에 호출할 수 있다. |
##### 4.1.6.4.2 함수설명
표: C64 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | static const char* const[PWR_WIN_COUNT] | names(pwr_window_name 내) | 창 함수 명칭 9개 |
| ^^ | static const char* const[PWR_MTI_COUNT] | names(pwr_mti_name 내) | MTI 모드 명칭 5개 |
| ^^ | static const char* const[PWR_CFAR_COUNT] | names(pwr_cfar_name 내) | CFAR 종류 명칭 5개 |
| ^^ | static const char* const[PWR_SWERLING_COUNT] | names(pwr_swerling_name 내) | 스월링 모델 명칭 5개 |
| ^^ | static const char* const[PWR_CLASS_COUNT] | names(pwr_class_name 내) | 표적 부류 명칭 7개 |
| ^^ | static const char* const[PWR_TRACK_STATE_COUNT] | names(pwr_track_state_name 내) | 트랙 상태 명칭 5개 |
| 함수 | const char* | pwr_status_string() | 상태 코드 명칭 |
| ^^ | const char* | pwr_window_name() | 창 함수 명칭 |
| ^^ | const char* | pwr_mti_name() | MTI 모드 명칭 |
| ^^ | const char* | pwr_cfar_name() | CFAR 종류 명칭 |
| ^^ | const char* | pwr_swerling_name() | 스월링 모델 명칭 |
| ^^ | const char* | pwr_class_name() | 표적 부류 명칭 |
| ^^ | const char* | pwr_track_state_name() | 트랙 상태 명칭 |
###### 4.1.6.4.2.1 pwr_status_string()
표: pwr_status_string() 함수 내역 {kv w=16,84}
| 기능 | 상태 코드를 명칭 문자열로 변환(결코 NULL을 반환하지 않음) |
| 모함수명 | 응용 호출자 — app_create()(U12, 엔진 생성 실패 메시지) 등 |
| 소스파일명 | PWRadarCore/src/pwr_names.c |
| 입 력 | PWR_Status status |
| 출 력 | const char* — 정적 문자열 |
| 처 리 | 1 status 값으로 분기하여 20개 정의 코드에 대응하는 문자열을 반환한다.<br>2 정의되지 않은 값이면 "unrecognised status"를 반환한다. |
###### 4.1.6.4.2.2 pwr_window_name()
표: pwr_window_name() 함수 내역 {kv w=16,84}
| 기능 | 창 함수 열거값을 명칭 문자열로 변환(나머지 5개 열거형 함수도 같은 구조) |
| 모함수명 | 응용 호출자 — app_item_window()(U13, 콤보 상자 항목) |
| 소스파일명 | PWRadarCore/src/pwr_names.c |
| 입 력 | PWR_WindowType w |
| 출 력 | const char* — 정적 문자열 |
| 처 리 | 1 0 ≤ w < PWR_WIN_COUNT(9)이면 정적 명칭 표의 w번째 문자열을 반환한다.<br>2 범위 밖이면 "?"를 반환한다. |
나머지 열거형 함수의 호출자는 `pwr_mti_name()`·`pwr_cfar_name()`·`pwr_swerling_name()`이 각각 `app_item_mti()`·`app_item_cfar()`·`app_item_swerling()`(U13 콤보 상자)이며, `pwr_swerling_name()`·`pwr_class_name()`·`pwr_track_state_name()`은 `app_cell_target()`·`app_cell_track()`·`app_draw_readouts()`(U14 보고 표·판독 창)에서도 호출된다.
