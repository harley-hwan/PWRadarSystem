### 4.1.5 C5 표적 추적 CSC(TRK)

C5 표적 추적 CSC는 PWRC CSCI의 추적 기능을 담당하며, 단일 소스 파일 `PWRadarCore/src/pwr_track.c`에 3개 CSU(C51 칼만 필터, C52 자료 연관, C53 트랙 관리)로 구현된다. 파일에는 16개 함수가 있으며, 그중 `pwr_tracker_init()`, `pwr_tracker_release()`, `pwr_tracker_reset()`, `pwr_tracker_update()`, `pwr_assign_jv()` 5개는 `pwr_core.h`에 선언된 CSCI 내부 진입점이고 나머지 11개는 파일 범위 정적 함수이다. 추적 자료구조는 `pwr_core.h`의 `PWR_Tracker`(트랙 파일과 연관 작업영역)와 `PWR_TrackInternal`(트랙 1개의 필터 상태와 수명주기 기록)이며, 게시용 보고 구조체 `PWR_Track`(pwr_types.h)으로의 변환은 C14 CSU가 수행한다.

C5의 설계는 다음 결정에 기초한다. 첫째, 상태는 국지 ENU 평면의 4상태 등속 모델로 두고, 예측은 CPI마다 수행하되 측정은 스캔당 1회 도착하는 회전 레이다의 특성에 맞추어 연속시간 백색가속 공정잡음을 쓴다. 둘째, 극좌표 측정은 직교좌표로 변환하고 그 공분산을 야코비안으로 전달하여 원거리의 거리·횡거리 비대칭 게이트를 유지한다. 셋째, 연관은 마할라노비스 거리와 ln det S를 합한 전역 최근접 이웃 비용을 Jonker-Volgenant 해법으로 정확히 최소화한다. 넷째, 회전 안테나에서는 빔이 실제로 트랙을 비춘 경우에만 명중·miss를 기록하고, M-of-N 시도를 스캔당 1회로 한정한다. 다섯째, 트랙 종료는 1프레임 게시 후 슬롯을 해제하는 2단계로 수행하여 소비자에게 명시적 종료 보고를 준다.

표: C5 CSC 구성 {w=14,13,15,24,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C51 칼만 필터 CSU | D-PWR-SFR-015 | PWRadarCore/src/pwr_track.c | `PWR_TrackInternal`(X, P) | CV 모델 예측(연속 백색가속 Q), 극좌표 측정 공분산 변환, 마할라노비스 게이트 통계량, Joseph 형식 갱신 |
| C52 자료 연관 CSU | D-PWR-SFR-016 | PWRadarCore/src/pwr_track.c | `PWR_Tracker`(cost, row_assign, col_assign, dual_u/v, jv_*, cand) | 연관 후보 선정, 직사각·마할라노비스·도플러 3단 게이트, 비용 d²+ln det S, JV(GLOBAL)·탐욕(NEAREST) 할당 |
| C53 트랙 관리 CSU | D-PWR-SFR-017 | PWRadarCore/src/pwr_track.c | `PWR_Tracker`(tracks[128], next_id), `PWR_TrackerConfig` | 추적 1주기 주관, M-of-N 확정·coasting·종료, 스캔당 시도 기록과 소급 수정, 노후·발산 퇴역, 트랙 생성(억제 반경, 속도 초기화 규칙), 속도 기반 분류, 항적 |

#### 4.1.5.1 C51 칼만 필터 CSU(D-PWR-SFR-015)

##### 4.1.5.1.1 설계 제한사항

○ 상태와 예측 모델

상태는 국지 ENU 평면(x: 동, y: 북)의 위치·속도이며, 상태천이는 등속(CV) 모델이다.

$$ X = [x  y  v_x  v_y]ᵀ,   F(Δt) = [[I₂, Δt·I₂], [0, I₂]]

$$ X⁻ = F·X,   P⁻ = F·P·Fᵀ + Q(Δt)

$$ Q(Δt) = σ_a²·[[Δt³/3·I₂, Δt²/2·I₂], [Δt²/2·I₂, Δt·I₂]]   (σ_a = `process_noise_accel`)

- 공정잡음은 이산형이 아닌 연속 백색가속형이다. 예측은 CPI마다 수행되지만 회전 시 측정은 스캔당 1회 도착한다. 이산형은 단계마다 독립 가속을 뽑으므로 적분되지 않아, 2.5 s 재방문을 234개 CPI로 나누면 속도 분산이 q·T²가 아니라 q·T²/234만 누적된다. 그 결과 필터는 운용자가 요청한 6 m/s² 기동 허용치의 일부만 갖게 되어 선회한 표적에서 게이트가 닫히고, 그 비율이 `pulses_per_cpi`에 따라 달라진다. 연속형은 하위 단계에 대해 정확히 합성되므로(Δt 단계 N회 = N·Δt 단계 1회) 예측 빈도와 무관하게 σ_a가 같은 의미를 갖는다(소스 설계 주석, T20 이력).

- 예측과 갱신 후 공분산은 (P + Pᵀ)/2로 대칭화한다.

○ 측정 모델과 측정 공분산

- 플롯(R, θ)을 직교좌표 z = [R·sinθ, R·cosθ]ᵀ로 변환하여 위치를 직접 측정하는 선형 모델 H = [I₂ 0]을 쓴다. θ는 북 기준 시계방향 방위이다.

- 극좌표 측정 정확도(σ_R = `meas_sigma_range_m`, σ_θ = `meas_sigma_azimuth_deg`)는 야코비안으로 직교좌표에 전달한다. 이렇게 하면 원거리 레이다의 특징인 거리 방향으로 좁고 횡방향으로 넓은 게이트("바나나" 형)가 올바르게 형성된다.

$$ J = [[sinθ, R·cosθ], [cosθ, −R·sinθ]],   R_xy = J·diag(σ_R², σ_θ²)·Jᵀ

$$ R_xy = [[σ_R²·sin²θ + σ_c²·cos²θ, (σ_R² − σ_c²)·sinθ·cosθ], [(σ_R² − σ_c²)·sinθ·cosθ, σ_R²·cos²θ + σ_c²·sin²θ]],   σ_c = R·σ_θ(rad)

- 기본값(σ_R = 20 m, σ_θ = 0.5°)에서 거리 20 km의 횡거리 표준편차 σ_c는 약 175 m로, 거리 방향보다 한 자릿수 크다.

○ 게이트 통계량과 갱신

$$ S = H·P·Hᵀ + R_xy,   ν = z − H·X,   d² = νᵀ·S⁻¹·ν

$$ K = P·Hᵀ·S⁻¹,   X ← X + K·ν

$$ P ← (I − K·H)·P·(I − K·H)ᵀ + K·R_xy·Kᵀ

- 공분산 갱신은 Joseph 형식이다. 단순형 (I − KH)P는 측정 없이 긴 coasting이 이어진 뒤 대칭성과 양의 정부호성을 잃는 것으로 알려져 있으므로, 수치적으로 안정한 Joseph 형식을 택하였다.

- H = [I₂ 0]이므로 S는 P의 좌상단 2×2에 R_xy를 더한 것이고, P·Hᵀ는 P의 첫 두 열이다. 이를 이용하여 행렬곱을 생략한다.

- 게이트 함수는 연관 비용에 쓰일 ln det S도 계산하며, det S ≤ 0이면 0을 돌려준다.

○ 설정 매개변수(기본값, 허용 범위): `process_noise_accel` 6.0 m/s²(0.01~200), `meas_sigma_range_m` 20 m(0.5~5000), `meas_sigma_azimuth_deg` 0.5°(0.01~20), `init_velocity_sigma` 150 m/s(1~1000).

○ 제한·한계

- 2차원 수평면 추적기이며 고도를 상태로 갖지 않는다. 경사거리를 수평거리로 그대로 쓰므로 고도가 있는 표적에는 지상면 투영 편의가 남는다. T20 형상(초기 수평거리 약 12.7 km, 고도 2 km)에서 이 편의는 약 150 m로, 추적 오차의 하한이 된다(소스 시험 주석).

- 변환측정 선형 칼만 필터이며 변환 편의 보정(debiasing)은 하지 않는다. 거리변화율(도플러)은 필터 측정에 포함되지 않고 C52의 도플러 게이트와 C53의 속도 초기화에만 쓰인다.

- 등속 모델이며 기동은 공정잡음으로만 흡수한다. T20에서 6°/s 선회 표적의 RMS 오차는 157 m, 추적 유지율 78 %로 직선 비행(167 m, 78 %)과 차이가 없었다.

- 갱신은 플롯의 `time_s`가 아니라 현재 CPI 시각(예측이 이미 맞추어진 시각)에서 수행된다. 회전 시 드웰 플롯은 피크 CPI보다 1 CPI 이상 늦게 도착하므로 그만큼 측정 시각 편차가 있다.

표: C51 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 트랙 상태 X·P: 유한값이며 P는 대칭 양의 준정부호<br>○ Δt: 마지막 예측 시각부터 현재 시나리오 시각까지의 경과 시간(0 이하면 예측 생략)<br>○ 측정: 플롯 거리(m)·방위(deg), 정확도 매개변수는 `pwr_config_clamp()` 범위 내 값 |
| 오류, 예외처리 | ○ Δt ≤ 0: 예측 생략<br>○ S 특이(행렬식 절대값 < 1e−18): 게이트 함수는 −1 반환(연관 불가 처리), 갱신 함수는 상태 변경 없이 반환<br>○ det S ≤ 0: ln det S를 0으로 처리<br>○ 필터 발산(속력·분산 과대, 비수)은 C53 운동학 검사가 트랙을 종료하여 처리 |
| 입력에 대한 응답 및 응답시간 | ○ 트랙당 고정 연산량(4×4 행렬곱 2회와 대칭화, 2×2 역행렬)으로 동기 처리<br>○ 예측은 생존 트랙 수, 게이트는 사전게이트 통과 쌍 수, 갱신은 할당 쌍 수에 비례<br>○ 처리 시간은 C5 전체로 `stats.t_track_ms`에 계측 |
| 메모리 사용 | ○ 모든 행렬은 함수 지역(스택) 배열(예측: 4×4 행렬 4개, 갱신: 4×4 행렬 3개와 4×2·2×2 행렬)<br>○ 트랙 상태 X(4)·P(16)는 엔진 구조체의 트랙 파일에 있음<br>○ 힙 할당 없음 |
| 데이터 전송방법 | ○ 트랙 구조체 포인터와 측정 배열(z[2], R2[4])을 인수로 전달하여 직접 갱신(같은 스레드)<br>○ 결과 위치 공분산(P 좌상단 2×2)은 C14가 `PWR_Track.pos_cov`로 게시 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않는 사용자 모드 라이브러리 함수임<br>○ `proc_lock`을 보유한 작업자 스레드 또는 `pwr_engine_step()` 호출자 스레드에서 실행 |

##### 4.1.5.1.2 함수설명

표: C51 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | double[4] | `tk->X` | 상태 [x y vx vy], ENU m·m/s |
| ^^ | double[16] | `tk->P` | 4×4 공분산(행 우선) |
| ^^ | double | `tk->last_predict_time_s` | 마지막 예측 시각 |
| ^^ | float | `tk->innovation_norm` | 마지막 정규화 혁신 √d² |
| ^^ | double[4] | `R2`(지역) | 직교좌표 측정 공분산 R_xy |
| ^^ | double[4] | `S`, `Sinv`(지역) | 혁신 공분산과 역행렬 |
| ^^ | double[8] | `K`(지역) | 칼만 이득(4×2) |
| ^^ | double[16] | `F`, `Q`, `IKH`(지역) | 상태천이, 공정잡음, I−KH |
| 함수 | static void | `pwr_kf_predict()` | CV 예측과 연속형 Q 공분산 전파 |
| ^^ | static void | `pwr_meas_cov()` | 극좌표 정확도의 직교좌표 공분산 변환 |
| ^^ | static double | `pwr_kf_gate()` | 마할라노비스 거리 제곱과 ln det S 계산(특이 시 −1) |
| ^^ | static void | `pwr_kf_update()` | 칼만 이득 상태 갱신과 Joseph 형식 공분산 갱신 |

###### 4.1.5.1.2.1 pwr_kf_predict()

표: pwr_kf_predict() 함수 내역 {kv w=16,84}
| 기능 | 등속 모델로 상태를 Δt만큼 외삽하고 연속 백색가속 공정잡음으로 공분산을 전파 |
| 모함수명 | pwr_tracker_update() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | PWR_TrackInternal* tk(X, P), double dt, double sigma_a |
| 출 력 | 없음(void) — `tk->X`, `tk->P` 갱신 |
| 처 리 | 1 dt ≤ 0이면 반환한다.<br>2 x ← x + v_x·dt, y ← y + v_y·dt로 상태를 외삽한다.<br>3 F와 연속형 Q(q = σ_a²)를 구성한다.<br>4 `pwr_mat_mul()`, `pwr_mat_mul_t()`로 F·P·Fᵀ를 계산하고 Q를 더한다.<br>5 `pwr_mat_symmetrise()`로 대칭화한다. |

호출자는 예측 후 `last_predict_time_s`를 현재 시각으로 갱신한다. 연속형 Q는 하위 단계에 대해 정확히 합성되므로, CPI 길이가 바뀌어도 한 스캔 동안 누적되는 속도 분산은 σ_a²·T_scan으로 같다.

###### 4.1.5.1.2.2 pwr_meas_cov()

표: pwr_meas_cov() 함수 내역 {kv w=16,84}
| 기능 | 극좌표 측정 정확도(σ_R, σ_θ)를 측정 거리·방위에서 2×2 ENU 직교좌표 공분산으로 변환 |
| 모함수명 | pwr_tracker_update(), pwr_track_init_from_detection() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | double range_m, double az_deg, double sig_r, double sig_az_deg, double* R2 |
| 출 력 | 없음(void) — R2[4](행 우선 2×2) |
| 처 리 | 1 s = sinθ, c = cosθ, σ_R², σ_c² = (R·σ_θ[rad])²를 구한다.<br>2 R11 = σ_R²s² + σ_c²c², R12 = R21 = (σ_R² − σ_c²)sc, R22 = σ_R²c² + σ_c²s²를 기록한다. |

J·diag(σ_R², σ_θ²)·Jᵀ를 전개한 폐형식이며 행렬곱 없이 계산한다. 같은 함수를 연관 비용 계산, 갱신, 트랙 생성의 초기 위치 공분산에 공통으로 사용하여 게이트와 필터가 같은 측정 모델을 쓰도록 한다.

###### 4.1.5.1.2.3 pwr_kf_gate()

표: pwr_kf_gate() 함수 내역 {kv w=16,84}
| 기능 | 측정 혁신의 마할라노비스 거리 제곱 d²와 ln det S를 계산 |
| 모함수명 | pwr_tracker_update() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | const PWR_TrackInternal* tk, const double* z, const double* R2, double* out_Sinv(선택), double* out_logdet(선택) |
| 출 력 | double — d²(S 특이 시 −1.0), 요청 시 S⁻¹과 ln det S |
| 처 리 | 1 S = P[0:2, 0:2] + R2를 구성한다.<br>2 `pwr_mat2_inv()`가 실패하면 −1.0을 돌려준다.<br>3 ν = z − [x y]ᵀ를 구한다.<br>4 요청 시 S⁻¹을 복사하고, det S > 0이면 ln det S를, 아니면 0을 기록한다.<br>5 `pwr_mahalanobis2(S⁻¹, ν)`를 돌려준다. |

음수 반환은 호출자에서 "d² ≥ 0" 조건으로 걸러져 연관 불가가 된다. 비용 계산에서는 ln det S만, 갱신 직전에는 S⁻¹만 요청한다.

###### 4.1.5.1.2.4 pwr_kf_update()

표: pwr_kf_update() 함수 내역 {kv w=16,84}
| 기능 | 칼만 이득으로 상태를 갱신하고 Joseph 형식으로 공분산을 갱신 |
| 모함수명 | pwr_tracker_update() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | PWR_TrackInternal* tk, const double* z, const double* R2 |
| 출 력 | 없음(void) — `tk->X`, `tk->P` 갱신 |
| 처 리 | 1 S를 구성하고 역행렬이 없으면 갱신 없이 반환한다.<br>2 K = P·Hᵀ·S⁻¹(4×2)를 P의 첫 두 열로 계산한다.<br>3 ν를 구하고 X ← X + K·ν를 계산한다.<br>4 I − K·H를 구성하고 (I − KH)·P·(I − KH)ᵀ를 계산한다.<br>5 K·R2·Kᵀ를 더해 P에 기록한다.<br>6 `pwr_mat_symmetrise()`로 대칭화한다. |

Joseph 형식은 이득이 최적이 아닐 때에도 양의 정부호성을 보존하므로, 긴 coasting 후의 첫 갱신처럼 P가 크게 부풀어 있는 경우에도 안정하다. 혁신 노름은 이 함수 호출 직전에 호출자가 `pwr_kf_gate()`로 계산하여 기록한다.

#### 4.1.5.2 C52 자료 연관 CSU(D-PWR-SFR-016)

##### 4.1.5.2.1 설계 제한사항

○ 연관 후보 선정(`pwr_tracker_update()` 3단계)

빔이 실제로 비출 수 있는 트랙만 연관에 참여시킨다. 모든 트랙을 매 CPI 연관에 참여시켜 miss를 기록하면 2.5 s 스캔 주기의 회전 레이다에서는 한 바퀴도 돌기 전에 모든 트랙이 소멸하기 때문이다.

- 정지 지향: 트랙 예측 방위가 빔 지향 방위로부터 다음 호(arc) 안에 있으면 후보이다. 정지 지향에서는 회전 속도가 0이므로 호는 0.8·θ_bw(기본 1.28°)이다.

$$ arc = 0.5·θ_bw·1.6 + 0.5·T_CPI·6·Ω_rpm   [deg]

- 회전 안테나: 이번 CPI의 플롯 중 하나라도 예측 위치의 직사각 사전게이트(±`gate_max_range_m`) 안에 있으면 후보이다. 고정 방위창은 통계적 게이트보다 좁아 빠른 횡단 표적을 자기 트랙에서 떼어 놓기 때문이다. 예를 들어 반경 방향으로 초기화된 트랙은 방위가 고정된 채 예측되는데, 2 km 거리에서 150 m/s 횡단 표적은 스캔당 10° 움직이지만 예측 위치와는 375 m밖에 떨어지지 않는다(소스 설계 주석).

○ 3단 게이트와 비용(`pwr_tracker_update()` 4단계)

후보 트랙 i와 플롯 j의 쌍에 대해 아래 세 조건을 차례로 검사하고, 모두 통과한 쌍에만 유한 비용을 준다. 앞 단계가 값싼 검사이므로 대부분의 쌍은 이차형식 계산 전에 걸러진다.

$$ (1) 직사각 사전게이트:  |z_x − x| ≤ L,  |z_y − y| ≤ L   (L = gate_max_range_m)

$$ (2) 마할라노비스 게이트:  d² = νᵀ·S⁻¹·ν ≤ γ²   (γ = gate_sigma)

$$ (3) 도플러 검정:  |Δv − 2V_ua·round(Δv/(2V_ua))| ≤ γ·(σ_v + √(P_vxvx + P_vyvy)),   Δv = v_x·sinθ + v_y·cosθ − v_meas

$$ c_ij = d²_ij + ln det S_ij   (통과),   c_ij = 1e18 (`PWR_ASSOC_INFEASIBLE`, 불통과)

- 도플러 검정(`use_doppler_in_gate`≠0)은 플롯 시선 방향으로 투영한 예측 거리변화율과 측정 거리변화율을 비교한다. 측정값은 비모호 구간 ±V_ua 안으로 접혀 도착하므로 차이를 2·V_ua 모듈로로 접는다. 접지 않으면 실제 거리변화율이 모호 경계를 넘는 표적에서 수렴한 트랙이 이후 모든 플롯을 거부하여 굶게 된다(소스 설계 주석). 허용폭은 속도 분산의 합을 쓰므로 시선 방향 투영 분산보다 크며, 보수적으로 넓다.

- 비용 d² + ln det S는 가우시안 우도의 −2 ln 값(상수 제외)으로, 전역 최근접 이웃의 표준 척도이다. ln det S 항은 불확실성이 큰 트랙이 작은 d²만으로 플롯을 가져가는 것을 억제한다.

○ 할당

- `assoc_mode`가 GLOBAL(기본)이고 후보 수 ≤ 플롯 수이면 `pwr_assign_jv()`로 Σc를 정확히 최소화한다. 그 밖의 경우(NEAREST 설정 또는 후보 수 > 플롯 수)는 탐욕 최근접 할당으로, 미할당 행·열 중 비용이 `PWR_ASSOC_REJECT`(1e17) 미만인 전역 최소 쌍을 반복하여 고른다. 정확해는 행 ≤ 열을 요구하며, 실제 규모(각 수 개)에서 두 해법은 거의 항상 같고 차이는 많아야 한 번의 연관 지연이라는 것이 전환의 근거이다(소스 설계 주석).

- Jonker-Volgenant 해법은 쌍대변수 u, v를 유지하는 최단 증가경로법으로 시간복잡도 O(n²·m)이다. 불가 쌍도 1e18의 유한 비용으로 두므로 행 ≤ 열이면 모든 행이 열에 배정되고, 이후 비용이 1e17 이상인 배정을 제거하여 게이트 밖 연관을 막는다. 제거 후 행 배정으로부터 열 배정(플롯→후보)을 다시 만든다.

- T4는 탐욕해가 8, 최적해가 6인 3×4 문제로 해법이 실제로 증가경로 탐색을 수행함을 확인하며, 기준선 실측에서 최적 6을 얻었다.

○ 설정 매개변수(기본값, 허용 범위): `assoc_mode` GLOBAL(0~1), `gate_sigma` 4.0(1~12), `gate_max_range_m` 2500 m(50~50000), `meas_sigma_velocity_mps` 3.0 m/s(0.1~200), `use_doppler_in_gate` 1.

○ 제한·한계

- 1:1 할당만 수행하며 다중가설(MHT)이나 확률적 자료연관(JPDA)은 지원하지 않는다. 트랙에 할당되지 않은 플롯은 C53의 트랙 생성 후보가 된다.

- 후보 수는 `PWR_MAX_TRACKS`(128), 플롯 수는 `PWR_MAX_DETECTIONS`(512) 이하이다.

- 후보가 플롯보다 많으면 GLOBAL 설정이어도 탐욕 할당이 쓰이므로 전역 최적이 보장되지 않는다.

표: C52 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 예측이 끝난 생존 트랙(C51 1단계 이후)<br>○ `e->detections[]`(회전 시 드웰 플롯), `detection_count` ≤ 512<br>○ `e->cfg.tracker`의 게이트·정확도·연관 방식 설정, `dm.unambiguous_velocity_mps`<br>○ `pwr_assign_jv()`: 행 ≤ 열, 작업 배열은 열 수+2개 이상 |
| 오류, 예외처리 | ○ 후보 또는 플롯이 0이면 할당 생략(모두 미할당)<br>○ `pwr_assign_jv()`: NULL 인수, 행·열 0, 행 > 열이면 모든 행을 −1로 두고 반환, 도달 열이 없으면 해당 행 미할당<br>○ 후보 > 플롯이면 탐욕 할당으로 전환<br>○ 불가 비용 쌍에 놓인 배정은 사후 제거<br>○ S 특이 쌍은 게이트 단계에서 불가 처리 |
| 입력에 대한 응답 및 응답시간 | ○ CPI당 1회 동기 처리, 결과는 같은 CPI의 5·6단계에서 사용<br>○ 비용행렬 O(후보×플롯), JV O(후보²×플롯), 탐욕 O(min(후보, 플롯)×후보×플롯)<br>○ 처리 시간은 C5 전체로 `stats.t_track_ms`에 계측 |
| 메모리 사용 | ○ `cost` 128×512 double(524,288바이트), `row_assign` 128개, `col_assign` 512개, `dual_u`·`dual_v`·`jv_minv` 각 514 double, `jv_way`·`jv_pcol` 각 514 int32, `jv_used` 514바이트, `cand` 128개: 합계 544,322바이트<br>○ `pwr_tracker_init()`이 엔진 생성 시 일괄 할당, CPI 처리 중 할당 없음<br>○ `pwr_assign_jv()` 자체는 할당·정적 상태가 없어 재진입 가능 |
| 데이터 전송방법 | ○ 트래커 구조체의 작업 배열을 통해 같은 함수 내 단계 간 전달(`row_assign`: 후보→플롯, `col_assign`: 플롯→후보)<br>○ `pwr_assign_jv()`는 비용행렬·작업 배열 포인터를 인수로 받는 순수 계산 함수 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ `proc_lock`을 보유한 작업자 스레드 또는 `pwr_engine_step()` 호출자 스레드에서 실행(T4는 자체시험 호출자 스레드에서 직접 호출) |

##### 4.1.5.2.2 함수설명

표: C52 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | double* | `tr->cost` | 비용행렬 [후보×플롯], 열 간격 = 플롯 수 |
| ^^ | int32_t* | `tr->row_assign` | 후보별 할당 플롯 색인(−1: 미할당) |
| ^^ | int32_t* | `tr->col_assign` | 플롯별 할당 후보 색인(−1: 미할당) |
| ^^ | double* | `tr->dual_u`, `tr->dual_v` | JV 행·열 쌍대변수 |
| ^^ | double*, int32_t*, uint8_t* | `tr->jv_minv`, `tr->jv_way`, `tr->jv_pcol`, `tr->jv_used` | JV 최소 감소비용, 경로, 열 배정, 사용 표시 |
| ^^ | int32_t* | `tr->cand` | 이번 CPI 연관 후보 트랙 슬롯 색인 |
| ^^ | uint32_t | `tr->cost_rows`, `tr->cost_cols` | 비용행렬 크기 |
| ^^ | 매크로 | `PWR_ASSOC_INFEASIBLE`(1e18) | 게이트 불통과 비용 |
| ^^ | 매크로 | `PWR_ASSOC_REJECT`(1e17) | 배정 수락 비용 상한 |
| ^^ | 매크로 | `PWR_ASSOC_DIM` | max(`PWR_MAX_TRACKS`, `PWR_MAX_DETECTIONS`) = 512 |
| 함수 | void | `pwr_assign_jv()` | 직사각 선형 할당(Jonker-Volgenant 최단 증가경로) |
※ 후보 선정, 비용행렬 구성, 할당 방식 선택, 탐욕 할당은 별도 함수가 아니라 C53 CSU의 `pwr_tracker_update()` 3·4단계에 구현되어 있다. 함수 정의는 C53 CSU에 기술한다.

###### 4.1.5.2.2.1 pwr_assign_jv()

표: pwr_assign_jv() 함수 내역 {kv w=16,84}
| 기능 | 직사각 비용행렬(행 ≤ 열)의 총비용 최소 1:1 할당을 Jonker-Volgenant 최단 증가경로법으로 계산 |
| 모함수명 | pwr_tracker_update(), pwr_test_assignment()(C82 T4) |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | const double* cost, uint32_t n(행), uint32_t m(열), uint32_t stride, int32_t* row_assign, double* u, double* v, double* minv, int32_t* way, int32_t* p, uint8_t* used(작업 배열은 m+2개 이상) |
| 출 력 | 없음(void) — row_assign[i]: 배정 열 또는 −1 |
| 처 리 | 1 cost 또는 row_assign이 NULL이거나 n=0, m=0, n>m이면 row_assign을 −1로 채우고 반환한다.<br>2 v, p, way(0…m)와 u(0…n)를 0으로 초기화한다.<br>3 행 i = 1 … n을 차례로 추가한다.<br>  3.1 p[0] = i로 두고 minv를 `PWR_ASSOC_INFEASIBLE`×10, used를 0으로 초기화한다.<br>  3.2 현재 열 j0을 사용 표시하고, 미사용 열마다 감소비용 cost − u − v로 minv와 way를 갱신하여 최소값 δ와 그 열 j1을 찾는다.<br>  3.3 도달 가능한 열이 없으면(j1 = 0) 이 행의 탐색을 끝낸다.<br>  3.4 사용 열은 u[p[j]] += δ, v[j] −= δ, 미사용 열은 minv −= δ로 갱신하고 j0 = j1로 이동하며, p[j0] = 0(자유 열)이 될 때까지 반복한다.<br>  3.5 자유 열에 도달하면 way를 따라 교대경로를 증가시킨다.<br>4 p[]로부터 row_assign을 만든다. |

쌍대변수는 감소비용이 음이 되지 않도록 유지되므로 각 행 추가 단계는 Dijkstra형 최단경로 탐색이 되며, 전체 시간복잡도는 O(n²·m)이다. 함수는 메모리를 할당하지 않고 정적 상태도 갖지 않아 재진입 가능하다. 함수 선언 주석(pwr_core.h:497)은 작업 배열 크기를 "cols+2개 이상"으로 요구하며, `pwr_tracker_init()`은 `PWR_ASSOC_DIM`+2(514)개로 할당한다(pwr_track.c:75-80). 구조체 필드 주석(pwr_core.h:203-208)은 "+1"로 적고 있어 문서상 불일치가 있으나 실제 할당은 계약을 만족한다.

###### 4.1.5.2.2.2 pwr_tracker_update() 연관 단계

표: pwr_tracker_update() 연관 단계(3·4단계) 처리 내역 {kv w=16,84}
| 기능 | 연관 후보 트랙을 선정하고 후보×플롯 비용행렬을 구성하여 1:1 할당을 결정(함수 귀속은 C53, 논리는 본 CSU에서 정의) |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | struct PWR_Engine* e — 예측된 `tracker.tracks[]`, `detections[]`, `cfg.tracker`, `beam_azimuth_deg`, `dm` |
| 출 력 | `tr->cand[]`, `tr->cost`, `tr->row_assign[]`, `tr->col_assign[]`, `cost_rows`·`cost_cols` |
| 처 리 | 1 생존 트랙마다 후보 여부를 판정한다.<br>  1.1 정지 지향: 예측 방위와 빔 지향 방위의 차가 arc 이하이면 후보로 한다.<br>  1.2 회전: 플롯 중 하나라도 직사각 사전게이트 안에 있으면 후보로 한다.<br>2 플롯 수를 min(`detection_count`, 512)로 하고 배정 배열을 −1로 초기화한다.<br>3 후보·플롯이 모두 있으면 쌍마다 비용을 계산한다.<br>  3.1 직사각 사전게이트 밖이면 1e18로 둔다.<br>  3.2 `pwr_meas_cov()`, `pwr_kf_gate()`로 d²와 ln det S를 구하고, d² < 0 또는 d² > γ²이면 1e18로 둔다.<br>  3.3 도플러 검정이 켜져 있으면 2·V_ua 모듈로로 접은 속도차를 허용폭과 비교하고, 초과하면 1e18로 둔다.<br>  3.4 통과하면 d² + ln det S로 둔다.<br>4 GLOBAL이고 후보 수 ≤ 플롯 수이면 `pwr_assign_jv()`를, 아니면 1e17 미만 전역 최소 쌍을 반복 선택하는 탐욕 할당을 수행한다.<br>5 비용 ≥ 1e17인 배정을 제거하고 행 배정으로부터 열 배정을 다시 만든다. |

비용행렬은 후보 행 우선으로 열 간격을 이번 CPI의 플롯 수로 두어 연속 메모리에 채운다. 탐욕 할당은 매 반복에서 전체 미할당 쌍을 훑으므로 SNR 정렬 순서와 무관하게 전역 최소 쌍부터 배정된다.

#### 4.1.5.3 C53 트랙 관리 CSU(D-PWR-SFR-017)

##### 4.1.5.3.1 설계 제한사항

○ 트랙 파일과 2단계 퇴역

- 트랙 파일은 `PWR_MAX_TRACKS`(128)개의 `PWR_TrackInternal` 고정 배열이며, 트랙 번호는 `next_id`(초기화 시 1)부터 1씩 증가한다. 누적 생성·삭제 수를 `created_total`·`deleted_total`에 유지한다.

- 소멸 규칙은 트랙을 즉시 해제하지 않고 `PWR_TRACK_TERMINATED`로 옮긴다(`deleted_total` 증가). C14가 이 상태로 1프레임 게시하고, 다음 갱신의 0단계에서 슬롯을 FREE로 해제한다. 소비자가 자체 트랙 파일을 유지할 때 보고가 끊긴 것으로 종료를 추정하지 않고 명시적 종료 보고로 삭제하게 하기 위함이다. 종료된 트랙은 생존 트랙이 아니므로 예측, 연관, 시도 기록, 생성 억제에 참여하지 않는다.

○ 추적 1주기(`pwr_tracker_update()`) 단계

표: pwr_tracker_update() 처리 단계 {w=10,22,68}
| 단계 | 명칭 | 내용 |
|---|---|---|
| 0 | 슬롯 해제 | 직전 갱신에서 종료된 트랙을 FREE로 해제. 추적기 비활성이면 생존 트랙을 모두 종료하고 반환 |
| 1 | 예측·타당성 | 생존 트랙의 `dwell_state`를 IDLE로 두고 현재 시각까지 예측(C51). 속력 > 2·`max_speed_mps` 또는 P[0]·P[5]가 1e12 미만이 아니면(비수 포함) 종료 |
| 2 | 스캔 노후 | 회전 시 마지막 측정 후 경과 스캔 수로 TENTATIVE 종료, 장기 미측정 종료, CONFIRMED→COASTING 전환 |
| 3 | 후보 선정 | 정지 시 빔 호, 회전 시 플롯 사전게이트로 연관 후보 선정(C52) |
| 4 | 비용·할당 | 3단 게이트 비용행렬과 JV 또는 탐욕 할당(C52) |
| 5 | 갱신·명중 | 할당 트랙의 칼만 갱신(C51), 플롯 표지, 명중 기록(소급 수정 또는 스캔 명중 플래그), SNR 평활, COASTING→CONFIRMED. 정지 시 CPI당 시도 기록. 분류·항적 갱신 |
| 5b | 스캔당 시도 | 회전 시 빔 교차 또는 1.25 스캔 경과 트랙에 스캔당 1회 시도 기록 |
| 6 | 트랙 생성 | 미할당 플롯 중 SNR·억제 반경 조건을 만족하는 플롯으로 TENTATIVE 트랙 생성 |

○ 운동학적 타당성과 스캔 노후 퇴역

- 발산한 필터가 연관을 오염시키지 않도록, 예측 후 속력이 `max_speed_mps`의 2배(기본 1200 m/s)를 넘거나 위치 분산 P[0], P[5]가 1e12 미만이 아니면 종료한다. 비교를 부정형으로 작성하여 비수(NaN)도 종료 대상이 된다.

- 회전 안테나에서 트랙은 빔이 비출 때만 명중·miss를 얻으므로, M-of-N 계수만으로는 빔이 영영 다시 비추지 않는 트랙(예: 오경보 1회로 생성된 트랙)을 퇴역시키지 못한다. 마지막 실제 측정 이후 경과 시간을 스캔 수로 환산한 m으로 이 공백을 닫는다.

$$ m = (t_now − t_last_meas)/T_scan

- TENTATIVE이고 m > 1.5이면 종료, m > max(2, `delete_misses`+2)(기본 8)이면 상태와 무관하게 종료, CONFIRMED이고 m > 1이면 COASTING으로 전환한다. 스캔당 시도 기록이 있으므로 장기 규칙은 운용자의 삭제 설정을 앞지르지 않는 긴 퓨즈의 보조 장치이다. 정지 지향(T_scan = 0)에서는 적용하지 않는다.

○ M-of-N 판정(`pwr_track_book_attempt()`)

$$ h ← (h ≪ 1) ∨ hit,   CONFIRMED ⇔ popcount(h ∧ (2^N − 1)) ≥ M   (N = confirm_n, M = confirm_m)

- 시도마다 시도 수를 늘리고 이력 비트를 왼쪽으로 민 뒤 명중이면 최하위 비트를 1로 한다. miss이면 miss 수와 연속 miss 수를 늘리고, 이번 CPI 빔 상태가 IDLE이면 MISS로 표시한다.

- TENTATIVE에서 최근 N회 중 명중이 M회 이상이면 CONFIRMED가 된다. 연속 miss ≥ `delete_misses`이거나, TENTATIVE이면서 연속 miss ≥ `coast_misses`이고 명중 수 < 2이면 종료한다. 그렇지 않고 CONFIRMED이면서 연속 miss ≥ `coast_misses`이면 COASTING이 된다. COASTING에서 CONFIRMED로의 복귀는 5단계에서 플롯이 연관될 때 일어난다.

- 기본값은 3-of-5 확정, coasting 2, 삭제 6이다. `confirm_n`은 1~31로 제한되어 32비트 이력 레지스터 안에 있다.

○ 회전 안테나의 스캔당 시도 기록(5b단계)

드웰 병합 플롯은 빔이 표적을 지난 뒤에 도착하므로, 시도의 판정은 빔 조사 중 CPI 단위로 할 수 없다. 대신 빔 지향이 트랙 방위를 LAG만큼 지나는 CPI에서 스캔당 1회 시도를 기록한다. 그 시점에는 표적이 만든 드웰 플롯이 이미 방출·연관되어 스캔 명중 플래그(`hit_this_scan`)가 설정되어 있다.

$$ LAG = 1.6·θ_bw + 2·Δθ_CPI,   Δθ_CPI = 360°·T_CPI/T_scan   (기본 2.56° + 3.07° = 5.63°)

$$ 교차 ⇔ 0 < wrap360(θ_track + LAG − θ_prev) ≤ wrap360(θ_beam − θ_prev)

- 기하학적 교차는 회전 방향과 반대로 움직이는 게이트(겉보기 역행)나 칼만 방위 도약으로 건너뛰어질 수 있으므로, 마지막 시도 후 1.25 스캔이 지나면 교차 없이도 시도를 기록한다(catch-up).

- 교차했지만 마지막 시도 후 0.5 스캔 미만이면 같은 회전의 두 번째 교차(생성 직후, 소급 수정 직후, 방위 도약)로 보고 시도를 기록하지 않고 명중 플래그만 해제한다.

- 소급 수정: 회전 시 플롯이 연관되었는데 마지막 시도 후 0.5 스캔 미만이고 최근 시도가 miss(최하위 비트 0)였다면, 지연된 예측 때문에 드웰 플롯 방출 전에 교차가 먼저 일어나 miss로 기록된 것이다. 이때 최하위 비트를 1로 고치고 miss 수와 연속 miss 수를 1씩 줄인 뒤 확정 조건을 다시 판정한다. 그렇지 않으면 스캔 명중 플래그를 설정한다.

○ 트랙 생성(6단계, `pwr_track_init_from_detection()`)

- 어느 트랙에도 할당되지 않았고, SNR ≥ `cluster.min_snr_db`(기본 8 dB)이며, 모든 생존 트랙(이번 CPI에 생성된 트랙 포함)으로부터 `init_inhibit_m`(기본 600 m) 밖에 있는 플롯만 첫 빈 슬롯에 TENTATIVE 트랙을 만든다. 강한 표적은 드웰마다 부엽 잔류, 확장 산란체, 분할 군집 등으로 둘 이상의 플롯을 내는데 그중 하나만 할당될 수 있으므로, 억제 반경이 없으면 남은 플롯마다 중복 트랙이 생긴다.

$$ X₀ = [R·sinθ, R·cosθ, v_r·sinθ, v_r·cosθ]ᵀ (V_ua ≥ v_max일 때),   그 외 v₀ = 0

$$ P₀ = diag(R_xy, σ_v0²·I₂),   σ_v0 = init_velocity_sigma

- 속도 초기화 규칙: 도플러 축은 정확히 ±V_ua를 덮으므로 모든 거리변화율은 이미 접힌 채 도착하고, 단일 플롯은 어느 접힘에서 왔는지 알려 주지 않는다. 접힌 값으로 초기화하면 정확도를 잃을 뿐 아니라 방향이 반대가 될 수 있다. 판단할 수 있는 것은 이 레이다가 허용 표적을 접을 수 있는지 여부이므로, V_ua ≥ `max_speed_mps`일 때만 측정 거리변화율로 시선 방향 속도를 초기화하고, 그 밖에는 속도 0과 큰 초기 속도 분산(기본 150 m/s)으로 시작한다. 기본 형상(V_ua 약 73.7 m/s, `max_speed_mps` 600 m/s)에서는 초기화하지 않는다(소스 설계 주석). T21에서 모호 레이다의 생성 속력 0.0 m/s, 비모호 설정(−40 m/s 표적)의 생성 속력 39.3 m/s였다.

- 생성 시 명중 1, 시도 1, 이력 비트 1, 빔 상태 HIT, 스캔 명중 플래그 0(생성 시도가 이미 기록됨), 마지막 시도·측정·갱신·예측 시각 = 현재, 분류 UNKNOWN으로 두고 항적 첫 점을 기록한다.

○ 분류·항적·SNR

표: C53 속도 기반 분류 규칙 {w=30,30,40}
| 수평 속력 v(m/s) | 분류 | 열거값 |
|---|---|---|
| v < 18 | 수상(SURFACE) | `PWR_CLASS_SURFACE` |
| 18 ≤ v < 60 | 회전익(ROTARY) | `PWR_CLASS_ROTARY` |
| 60 ≤ v < 120 | 무인기(UAV) | `PWR_CLASS_UAV` |
| 120 ≤ v < 400 | 고정익 항공기(AIR) | `PWR_CLASS_AIR` |
| v ≥ 400 | 미사일(MISSILE) | `PWR_CLASS_MISSILE` |

- 분류는 운동학(필터 속력)만으로 수행하며, 5단계 후보 처리와 5b단계 시도 기록 때마다 갱신한다. `PWR_CLASS_CLUTTER`는 추적기가 부여하지 않는다.

- 항적은 64점 원형 버퍼이며, 마지막 점 이후 0.25 s(`PWR_TRAIL_PERIOD_S`) 미만이면 새 점을 만들지 않고 최신 점만 현재 위치로 고친다.

- 트랙 SNR은 연관 시 snr ← 0.7·snr + 0.3·SNR_plot으로 평활한다.

○ 설정 매개변수(기본값, 허용 범위): `enable` 1, `confirm_m` 3(1~`confirm_n`), `confirm_n` 5(1~31), `coast_misses` 2(1~60), `delete_misses` 6(`coast_misses`~120), `init_inhibit_m` 600 m(0~20000), `max_speed_mps` 600 m/s(5~2000), `min_speed_for_course` 1.5 m/s(C14 침로 산출에서 사용).

○ 성능 확인(기준선 v1.0.0): T9(정지 지향) 확정 1개, T12(회전) 5스캔 동안 시도 5회(234 CPI/스캔)로 스캔당 1회 기록과 종료 보고 정확히 1회 확인, T20 직선·선회 모두 추적 유지율 78 %, `--score 30` 9개 시나리오 26개 표적 실패 0.

○ 제한·한계

- 트랙 파일이 가득 차면 새 트랙을 만들지 못하며 이를 집계하는 통계는 없다.

- 억제 반경(600 m)보다 가까운 두 표적은 설계상 트랙 수준에서 분리되지 않는다. `--score`는 이 경우를 미추적이 아닌 병합으로 판정한다.

- 분류는 수평 속력만 사용하므로 같은 속력대의 서로 다른 기종을 구분하지 못한다.

- 5b단계에서 시도 기록으로 방금 종료된 트랙에도 분류·항적 갱신이 수행된다. 해당 트랙은 종료 보고 1프레임만 게시되므로 운용 영향은 없다.

표: C53 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->detections[]`(C4 산출, 회전 시 드웰 병합), `e->cfg.tracker`(clamp 완료), `e->cfg.cluster.min_snr_db`<br>○ 시나리오 시각, 빔 지향 방위, `dm.scan_period_s`·`cpi_duration_s`·`unambiguous_velocity_mps`, 방위 빔폭·회전 속도<br>○ `pwr_tracker_init()` 성공 후에만 갱신 호출 |
| 오류, 예외처리 | ○ NULL 트래커: `pwr_tracker_init()`은 `PWR_ERR_NULL_POINTER`, `release`·`reset`은 무동작<br>○ 할당 실패: 10개 배열 모두 해제 후 `PWR_ERR_OUT_OF_MEMORY`(엔진 생성 실패)<br>○ 추적기 비활성: 전 트랙 종료 후 반환<br>○ 필터 발산(속력·분산 과대, 비수): 트랙 종료<br>○ 트랙 파일 포화: 생성 함수가 0 반환, 플롯은 미표지로 남음 |
| 입력에 대한 응답 및 응답시간 | ○ CPI당 1회 동기 처리, 결과는 같은 CPI의 C14 게시에 반영<br>○ 종료 보고는 종료 판정 CPI의 프레임에 1회, 슬롯은 다음 CPI에 해제<br>○ M-of-N 시도는 회전 시 스캔당 1회(빔이 트랙 방위를 LAG 지난 CPI), 정지 시 CPI당 1회<br>○ 생성 억제 검사 O(미할당 플롯×128), 5b단계 O(128) |
| 메모리 사용 | ○ 트랙 파일 `tracks[128]`(상태·공분산·항적 64점 포함)은 엔진 구조체 내장<br>○ 연관 작업영역 10개 배열 합계 544,322바이트를 `pwr_tracker_init()`이 할당, `pwr_tracker_release()`가 해제<br>○ 갱신 중 힙 할당 없음 |
| 데이터 전송방법 | ○ 엔진 구조체 공유 메모리 직접 접근(같은 스레드)<br>○ 연관 결과를 플롯의 `assoc_track_id`에 기록하여 C14·콘솔에 전달<br>○ 트랙 파일은 C14가 `PWR_Track`(극좌표, 속력·침로, 품질 = 명중/시도)으로 변환하여 프레임 삼중 버퍼(D-PWR-IEIR-008)로 게시 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ 갱신은 `proc_lock`을 보유한 작업자 스레드 또는 `pwr_engine_step()` 호출자 스레드에서 실행<br>○ `pwr_tracker_reset()`은 `pwr_engine_reset()`이 `proc_lock`을 획득한 상태에서 호출 |

##### 4.1.5.3.2 함수설명

표: C53 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Tracker | `e->tracker` | 트랙 파일과 연관 작업영역 |
| ^^ | PWR_TrackInternal[128] | `tracks` | 트랙 파일 |
| ^^ | uint32_t | `next_id`, `created_total`, `deleted_total` | 다음 트랙 번호, 누적 생성·삭제 수 |
| ^^ | double | `last_beam_az_deg` | 직전 CPI 빔 지향 방위(교차 판정) |
| ^^ | uint32_t | `hits`, `misses`, `consecutive_misses`, `update_attempts` | 명중·miss·연속 miss·시도 수 |
| ^^ | uint32_t | `history_bits` | M-of-N 이력(최하위 비트가 최신) |
| ^^ | int32_t | `state`, `target_class`, `dwell_state`, `hit_this_scan` | 상태, 분류, CPI 빔 상태, 스캔 명중 플래그 |
| ^^ | double | `last_attempt_time_s`, `last_meas_time_s`, `last_update_time_s`, `first_time_s` | 시도·측정·갱신·생성 시각 |
| ^^ | float, double | `snr_db`, `radial_velocity_mps` | 평활 SNR, 최근 측정 거리변화율 |
| ^^ | PWR_TrackPoint[64] | `trail`, `trail_count`, `trail_head`, `trail_last_time_s` | 항적 원형 버퍼 |
| ^^ | PWR_TrackerConfig | `e->cfg.tracker` | 추적 설정 |
| ^^ | 매크로 | `PWR_TRAIL_PERIOD_S`(0.25) | 항적 점 간격(s) |
| 함수 | static int | `pwr_track_is_live()` | FREE·TERMINATED가 아니면 1 |
| ^^ | static void | `pwr_track_retire()` | 생존 트랙을 TERMINATED로 전환, 삭제 수 증가 |
| ^^ | PWR_Status | `pwr_tracker_init()` | 연관 작업영역 할당과 초기화 |
| ^^ | void | `pwr_tracker_release()` | 연관 작업영역 해제 |
| ^^ | void | `pwr_tracker_reset()` | 전 슬롯 FREE, 번호·집계 초기화 |
| ^^ | static int32_t | `pwr_classify()` | 속력 기반 표적 분류 |
| ^^ | static uint32_t | `pwr_popcount32()` | 32비트 1의 개수 계산 |
| ^^ | static void | `pwr_track_book_attempt()` | M-of-N 시도 기록과 확정·coasting·종료 판정 |
| ^^ | static void | `pwr_trail_push()` | 항적 점 추가 또는 최신 점 갱신 |
| ^^ | static uint32_t | `pwr_track_init_from_detection()` | 플롯으로부터 TENTATIVE 트랙 생성(번호 반환, 포화 시 0) |
| ^^ | void | `pwr_tracker_update()` | 추적 1주기(0~6단계) 수행 |

###### 4.1.5.3.2.1 pwr_tracker_update()

표: pwr_tracker_update() 함수 내역 {kv w=16,84}
| 기능 | CPI마다 트랙 예측, 노후·발산 퇴역, 플롯 연관과 칼만 갱신, M-of-N 판정, 트랙 생성을 수행하는 추적 1주기 처리 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | struct PWR_Engine* e — `tracker`, `cfg.tracker`, `cfg.cluster.min_snr_db`, `cfg.azimuth_beamwidth_deg`, `cfg.scan_rate_rpm`, `detections[]`, `scenario_time_s`, `beam_azimuth_deg`, `dm` |
| 출 력 | 없음(void) — `tracker.tracks[]`, `created_total`·`deleted_total`, `last_beam_az_deg`, `detections[].assoc_track_id` 갱신 |
| 처 리 | 1 TERMINATED 슬롯을 FREE로 해제한다.<br>2 `enable`=0이면 생존 트랙을 모두 종료하고 반환한다.<br>3 생존 트랙마다 다음을 수행한다.<br>  3.1 `dwell_state`를 IDLE로 두고, Δt > 0이면 `pwr_kf_predict()`로 예측한다.<br>  3.2 속력 > 2·`max_speed_mps`이거나 P[0]·P[5]가 1e12 미만이 아니면 종료한다.<br>  3.3 회전 시 스캔 노후 규칙을 적용한다.<br>  3.4 후보 조건을 만족하면 `cand[]`에 넣는다.<br>4 비용행렬을 구성하고 할당한다(C52).<br>5 후보마다 다음을 수행한다.<br>  5.1 할당 플롯이 있으면 혁신 노름을 구하고 `pwr_kf_update()`로 갱신하며, 플롯에 트랙 번호를 표지하고 빔 상태를 HIT로 한다.<br>  5.2 회전 시 0.5 스캔 내 miss 기록이면 소급 수정하고, 아니면 `hit_this_scan`을 1로 한다.<br>  5.3 명중 수를 늘리고 연속 miss를 0으로, SNR을 평활하고, 측정·갱신 시각과 거리변화율을 기록하며, COASTING이면 CONFIRMED로 한다.<br>  5.4 정지 지향이면 `pwr_track_book_attempt()`로 시도를 기록한다.<br>  5.5 생존 트랙이면 분류와 항적을 갱신한다.<br>6 회전 시 생존 트랙마다 기록 방위 교차 또는 1.25 스캔 경과를 검사하여, 중복 교차가 아니면 `pwr_track_book_attempt()`로 스캔 시도를 기록하고 시도 시각·분류·항적을 갱신한 뒤, `last_beam_az_deg`를 저장한다.<br>7 미할당 플롯 중 SNR ≥ `min_snr_db`이고 억제 반경 밖인 플롯으로 `pwr_track_init_from_detection()`을 호출하고, 성공하면 플롯에 새 트랙 번호를 표지한다. |

회전·정지 분기는 `dm.scan_period_s` > 0 여부 하나로 결정된다. 정지 지향에서는 스캔 노후 규칙과 5b단계가 실행되지 않고 CPI당 시도 기록만 남는다. 후보가 아닌 트랙은 이번 CPI에 명중·miss를 얻지 않으며, 회전 시에는 5b단계가 스캔당 한 번 miss를 기록한다.

###### 4.1.5.3.2.2 pwr_track_book_attempt()

표: pwr_track_book_attempt() 함수 내역 {kv w=16,84}
| 기능 | M-of-N 시도 1회를 기록하고 확정·coasting·종료 규칙을 적용 |
| 모함수명 | pwr_tracker_update() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | PWR_Tracker* tr, PWR_TrackInternal* tk, const PWR_TrackerConfig* cfg, int hit |
| 출 력 | 없음(void) — 시도 수, 이력 비트, miss 수, 상태 갱신(종료 시 `deleted_total` 증가) |
| 처 리 | 1 시도 수를 늘리고 이력 비트를 왼쪽으로 1비트 민다.<br>2 hit이면 최하위 비트를 1로 하고, 아니면 빔 상태가 IDLE일 때 MISS로 표시하고 miss 수와 연속 miss 수를 늘린다.<br>3 마스크 = `confirm_n` ≥ 32이면 전 비트, 아니면 2^N − 1로 하고 최근 명중 수를 `pwr_popcount32()`로 센다.<br>4 TENTATIVE이고 최근 명중 수 ≥ `confirm_m`이면 CONFIRMED로 한다.<br>5 연속 miss ≥ `delete_misses`이거나, TENTATIVE이고 연속 miss ≥ `coast_misses`이며 명중 수 < 2이면 `pwr_track_retire()`로 종료한다.<br>6 그 밖에 CONFIRMED이고 연속 miss ≥ `coast_misses`이면 COASTING으로 한다. |

명중 측 기록(칼만 갱신, 명중 수 증가, 연속 miss 초기화)은 호출 전에 호출자가 수행한다는 것이 이 함수의 전제이다. 확정 판정이 종료 판정보다 먼저 수행되므로, 같은 시도에서 두 조건이 모두 성립하면 종료가 우선한다.

###### 4.1.5.3.2.3 pwr_track_init_from_detection()

표: pwr_track_init_from_detection() 함수 내역 {kv w=16,84}
| 기능 | 미할당 플롯으로부터 첫 빈 슬롯에 TENTATIVE 트랙을 생성하고 상태·공분산·수명주기 기록을 초기화 |
| 모함수명 | pwr_tracker_update() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | PWR_Tracker* tr, const PWR_Detection* det, const PWR_TrackerConfig* cfg, double time_s, double vua |
| 출 력 | uint32_t — 새 트랙 번호(트랙 파일 포화 시 0) |
| 처 리 | 1 첫 FREE 슬롯을 찾고, 없으면 0을 돌려준다.<br>2 슬롯을 0으로 초기화하고 위치를 [R·sinθ, R·cosθ]로 둔다.<br>3 vua ≥ `max_speed_mps`이면 속도를 측정 거리변화율의 시선 방향 성분으로 두고, 아니면 0으로 둔다.<br>4 `pwr_meas_cov()`로 위치 공분산을, `init_velocity_sigma`²로 속도 분산을 둔다.<br>5 번호(`next_id`++), TENTATIVE, 명중 1, 시도 1, 이력 1, 빔 상태 HIT, 스캔 명중 0, 각 시각 = 현재, SNR, 거리변화율, 분류 UNKNOWN을 기록한다.<br>6 항적 첫 점을 기록하고 `created_total`을 늘린 뒤 번호를 돌려준다. |

생성 시도는 생성 순간 이미 명중 1회로 기록되므로, 이후 같은 스캔에서 빔 교차가 일어나도 5b단계의 0.5 스캔 중복 규칙에 의해 다시 기록되지 않는다. 초기 위치 공분산은 측정 공분산과 같고 위치-속도 상관은 0이다.

###### 4.1.5.3.2.4 pwr_tracker_init()

표: pwr_tracker_init() 함수 내역 {kv w=16,84}
| 기능 | 연관 작업영역(비용행렬, 할당 배열, JV 작업 배열, 후보 목록)을 할당하고 트랙 파일을 초기화 |
| 모함수명 | pwr_engine_create() |
| 소스파일명 | PWRadarCore/src/pwr_track.c |
| 입 력 | PWR_Tracker* t |
| 출 력 | PWR_Status — `PWR_STATUS_OK`, `PWR_ERR_NULL_POINTER`, `PWR_ERR_OUT_OF_MEMORY` |
| 처 리 | 1 t가 NULL이면 `PWR_ERR_NULL_POINTER`를 돌려준다.<br>2 `pwr_tracker_release()`로 기존 배열을 해제한다.<br>3 `cost`(128×512), `row_assign`(128), `col_assign`(512), `dual_u`·`dual_v`·`jv_minv`·`jv_way`·`jv_pcol`·`jv_used`(각 `PWR_ASSOC_DIM`+2), `cand`(128)를 할당한다.<br>4 하나라도 실패하면 모두 해제하고 `PWR_ERR_OUT_OF_MEMORY`를 돌려준다.<br>5 `pwr_tracker_reset()`으로 전 슬롯을 FREE, `next_id`를 1, 집계와 직전 빔 방위를 0으로 한다. |

작업영역을 최대 크기로 한 번 할당하여 CPI 처리 경로가 메모리를 할당하지 않도록 한다. `pwr_tracker_release()`는 NULL을 허용하고 해제 후 포인터를 NULL로 두므로 반복 호출해도 안전하다.
