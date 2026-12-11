### 4.1.4 C4 표적 탐지 CSC(DET)

C4 표적 탐지 CSC는 PWRC CSCI의 탐지 기능을 담당하며, 단일 소스 파일 `PWRadarCore/src/pwr_cfar.c`에 3개 CSU(C41 CFAR 검출, C42 피크선택·군집화, C43 드웰 병합)로 구현된다. 파일에는 22개 함수가 있으며, 그중 `pwr_cfar_alloc()`, `pwr_cfar_release()`, `pwr_cfar_run()`, `pwr_cluster_run()`, `pwr_detections_sort()`, `pwr_plots_dwell_merge()` 6개는 `pwr_core.h`에 선언된 CSCI 내부 진입점이고(공개 API D-PWR-IEIR-001에는 노출되지 않음), 나머지 16개는 파일 범위 정적 함수이다. 모든 함수는 엔진 구조체(`struct PWR_Engine`)의 작업영역을 직접 읽고 쓰며 CPI 처리 경로에서 동적 메모리를 할당하지 않는다.

C4의 설계는 다음 네 가지 결정에 기초한다. 첫째, 5종 CFAR 계열마다 자기 추정기의 엄밀한 오경보확률 식에서 임계계수를 구한다. 셀 평균(CA)용 계수를 다른 계열에 빌려 쓰면 기본 창의 절삭 평균에서 설계 Pfa의 약 19배가 나온다는 것이 소스 설계 주석의 근거이며, 이는 운용자 임계 바이어스로 보정할 수 있는 범위를 넘는다. 둘째, 플롯 SNR은 맵 전체 중앙값이 아니라 CFAR가 그 셀에서 실제로 경쟁한 국부 간섭 평균을 기준으로 측정한다. 셋째, 플롯 표 포화 시 래스터 순서가 아니라 신호 세기로 보존 대상을 정한다. 넷째, 회전 안테나에서는 연속 CPI의 플롯을 드웰 단위로 병합하여 표적당 스캔당 하나의 플롯과 빔폭 이하의 방위 정확도를 얻는다.

표: C4 CSC 구성 {w=14,13,15,24,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C41 CFAR 검출 CSU | D-PWR-SFR-012 | PWRadarCore/src/pwr_cfar.c | `PWR_CfarWork`, `PWR_CfarLaw`, `PWR_CfarConfig` | CA/GO/SO(2-D 창)·OS/TM(1-D 거리창) CFAR 판정, 계열별 엄밀 Pfa 식의 임계계수 해와 기준 셀 수별 메모, 영도플러 검열, A-scope 임계 궤적 |
| C42 피크선택·군집화 CSU | D-PWR-SFR-013 | PWRadarCore/src/pwr_cfar.c | `PWR_ClusterAcc`, `PWR_ClusterConfig`, `PWR_Detection` | 가드영역 국부최대 선택, 범람 채움 연결성분 군집화, 국부 잡음 기준 SNR 검사, 포물선 보간 부빈 중심, 포화 시 최약 플롯 축출, SNR 정렬 |
| C43 드웰 병합 CSU | D-PWR-SFR-014 | PWRadarCore/src/pwr_cfar.c | `PWR_DwellPlot` | 회전 안테나 전용 연속 CPI 플롯 병합(거리 1.25빈·속도 1.5스텝 게이트), 전력가중 거리·속도·단위벡터 방위 중심 |

#### 4.1.4.1 C41 CFAR 검출 CSU(D-PWR-SFR-012)

##### 4.1.4.1.1 설계 제한사항

C41 CSU는 CPI마다 거리-도플러 전력맵 P(j, r)(j: 도플러 행, r: 거리 빈)의 n_doppler×n_range 셀 전부를 판정한다. 모든 계열은 국부 간섭 추정값 Z에 임계계수 α와 운용자 임계 바이어스 b(`extra_threshold_db`)를 곱한 임계값으로 셀을 판정한다.

$$ T(j, r) = α(N) · Z(j, r) · 10^(b/10)

$$ hit(j, r) = 1  ⇔  P(j, r) > T(j, r)   (영도플러 검열 행 제외)

○ 기준창 구조

- 거리축 반창 H_r = G_r + T_r, 도플러축 반창 H_d = min(G_d + T_d, 32)이다(G: 가드 셀 수, T: 기준 셀 수, 상한 `PWR_CFAR_MAX_HD`). 기준 셀은 (2H_d+1)×(2H_r+1) 외곽 사각형 안, (2G_d+1)×(2G_r+1) 가드 사각형 밖의 셀이다. G_d·T_d는 설정 단계에서 각각 16으로 제한되므로 H_d는 32를 넘지 않는다.

- 거리축은 맵 경계에서 창을 잘라(clamp) 기준 셀 수가 줄어들고, 도플러축은 순환(wrap)한다. 도플러 스펙트럼은 PRF 주기로 반복되므로 순환이 물리적으로 맞고, 거리축 경계 밖에는 측정이 없으므로 절단한다.

- 기본값(G_r=3, G_d=2, T_r=12, T_d=4)에서 내부 셀의 2-D 기준 셀 수는 N = 13×31 − 5×7 = 368이다.

○ CA/GO/SO의 2-D 기준 합 — 접두합과 슬라이딩 합

셀마다 기준창을 직접 합산하면 셀당 O(H_d·H_r)의 연산이 든다. 이를 피하기 위해 도플러 행마다 거리축 접두합 I_j를 만들고, 도플러 창에 속한 접두합 행들의 합 W와 가드 행들의 합 G를 행이 진행할 때마다 진입 행을 더하고 이탈 행을 빼서 증분 갱신한다. 그 결과 도플러 행당 O(n_range), 셀당 O(1)로 기준 합을 얻는다. 증분 갱신의 배정밀도 누적 오차는 수 ulp 수준으로 통계적 임계값에 영향을 주지 않는다(소스 설계 주석).

$$ I_j(r) = Σ_{q=0}^{r−1} P(j, q),   W(r) = Σ_{|Δ|≤H_d} I_{j+Δ}(r),   G(r) = Σ_{|Δ|≤G_d} I_{j+Δ}(r)

$$ W ← W + I_{j+H_d} − I_{j−1−H_d},   G ← G + I_{j+G_d} − I_{j−1−G_d}   (도플러 색인은 n_doppler 모듈로)

거리 경계 색인을 r_lo = max(0, r−H_r), r_hi = min(n_r−1, r+H_r), g_lo = max(0, r−G_r), g_hi = min(n_r−1, r+G_r)로 두면, 후행(lag)·선행(lead) 반창의 합과 셀 수는 다음과 같다. 가드 열 구간 중 가드 행 밖의 부분(중간 구간)은 양쪽 반창에 절반씩 배분한다.

$$ S_mid = [W(g_hi+1) − W(g_lo)] − [G(g_hi+1) − G(g_lo)]

$$ S_lag = W(g_lo) − W(r_lo) + ½·S_mid,   S_lead = W(r_hi+1) − W(g_hi+1) + ½·S_mid

$$ n_lag = (2H_d+1)(g_lo − r_lo) + n_mid·⌊c/2⌋,   n_lead = (2H_d+1)(r_hi − g_hi) + n_mid·(c − ⌊c/2⌋),   n_mid = 2(H_d − G_d),   c = g_hi − g_lo + 1

- CA: N = n_lag + n_lead, Z = (S_lag + S_lead)/N.

- GO/SO: Z = max 또는 min(S_lead/n_lead, S_lag/n_lag), 반창 셀 수 M = min(n_lead, n_lag). 엄밀식은 두 반창의 크기가 같다고 가정하는데, 실제 두 셀 수는 가드 열 중간 구간의 홀짝 배분만큼만 다르므로 작은 쪽을 택하는 것이 잘 정의되고 보수적이다. 한쪽 반창이 맵 밖으로 완전히 나가면(셀 수 0) 남은 반창에 대한 CA로 강등하여 N = max(n_lead, n_lag), Z = max(평균), α = CA 폐형식을 쓴다.

○ OS/TM의 1-D 거리창

- OS와 TM은 같은 도플러 행의 거리축 기준 셀(내부 셀에서 2·T_r개)만 사용한다. 완전한 2-D 순서통계는 셀마다 수백 개 표본의 순위를 매겨야 하여 실시간 처리기에서 쓰지 않으며, OS의 장점(근접 다중 표적에 대한 강인성)이 실제로 발휘되는 축이 거리축이라는 것이 설계 근거이다(소스 설계 주석).

- OS: 기준 셀을 `train_scratch`에 모은 뒤 `pwr_select_kth_f32()`(빠른 선택)로 k번째 작은 값을 Z로 한다. k는 `os_rank`>0이면 그 값, 0이면 round(0.75·N)이며 [1, N]으로 제한한다.

- TM: 기준 셀을 `pwr_sort_f32()`(삽입 정렬)로 정렬하고 아래쪽 t₁=`trim_low`개, 위쪽 t₂=`trim_high`개를 버린 나머지의 평균을 Z로 한다. t₁+t₂ ≥ N이면 절삭하지 않는다(CA와 같아짐).

○ 임계계수 α — 계열별 엄밀 오경보확률 식

기준 셀 전력이 평균 μ의 지수분포를 따른다고 할 때, 각 계열의 Pfa(α)는 다음과 같다. CA는 폐형식으로 α를 직접 구하고, 나머지는 아래 식을 수치적으로 풀어 구한다.

$$ CA:  Pfa = (1 + α/N)^(−N)   ⇒   α = N·(Pfa^(−1/N) − 1)

$$ OS:  Pfa = Π_{i=0}^{k−1} (N − i)/(N − i + α)

$$ TM:  Pfa = Π_{j=1}^{N−t₂} [1 + (α/K)·c_j]^(−1),   c_j = min(K, N−t₂−j+1)/(N−j+1),   K = N − t₁ − t₂

$$ SO:  Pfa = 1 − (t/(t+2))·Σ_{n=0}^{2M−2} u_n·r^n,   t = α/M,   r = 2/(t+2)

$$ GO:  Pfa = 2·(1 + t)^(−M) − Pfa_SO

$$ u_n = P(max(0, n−M+1) ≤ X ≤ min(n, M−1)),   X ~ Binomial(n, 1/2)

- TM 식은 순서통계의 Rényi 표현 x_(i) = μ·Σ_{j≤i} e_j/(N−j+1)에서 각 e_j가 min(K, N−t₂−j+1)회 수집된다는 사실로부터 유도된다. t₁=t₂=0이면 c_j=1이 되어 CA 폐형식과 정확히 일치하며, 이것이 유도의 검증 조건이다.

- SO 식은 Q(w) = P(Gamma(M) > w)의 제곱을 급수 전개한 뒤 각 항에 2^n을 곱해 이항확률 u_n ∈ [0, 1]로 정규화한 형태여서 수치적으로 안정하다. u_n은 n < M에서 1이고 α와 무관하므로 M마다 한 번만 만들면 된다(`pwr_so_weights()`). GO 식은 ∫e^(−tw)·Q(w)dw = [1 − (1+t)^(−M)]/t로부터 얻는다. 두 식 모두 M이 커지면 CA 식으로 수렴한다.

- 기본 설정(CA, N=368, Pfa=1e−7)에서 위 식으로 계산한 α는 약 16.48(12.17 dB)로, 기준 셀이 무한할 때의 −ln Pfa = 16.12(12.07 dB) 대비 CFAR 손실은 약 0.1 dB이다.

○ α 해법과 메모이즈

- OS·TM·SO·GO의 Pfa(α)는 α에 대해 순감소하므로 구간 확장·이분법으로 푼다. 하한 0, 상한 1에서 시작하여 Pfa(상한)이 설계 Pfa 이하가 되거나 상한이 1e12에 이를 때까지 상한을 4배씩 늘리고, 이어 80회 이분한다. 80회 이분은 구간 폭을 2^(−80)배로 줄이므로 배정밀도 분해능보다 정밀하다.

- α는 기준 셀 수 N과 계열 매개변수에만 의존하며, N은 거리축 경계에서만 달라지므로 소수의 값만 갖는다. 따라서 N을 색인으로 하는 메모(`alpha_tab`, `bias_tab`, `alpha_set`)를 작업영역에 두어 CPI가 바뀌어도 유지하고, 이분법은 엔진 수명 동안 서로 다른 N마다 한 번만 수행한다. 메모 색인 상한은 alpha_cap = (2(G_d+T_d)+1)·(2(G_r+T_r)+1) + 4(기본 407)이며, N ≥ alpha_cap이면 메모하지 않고 매번 계산한다. GO/SO의 메모 색인은 반창 셀 수 M이다.

- `pwr_cfar_tuning_sync()`는 CPI마다 Pfa, 계열, `os_rank`, `trim_low`, `trim_high`를 메모 계산 당시 값과 비교하여 하나라도 다르면 메모 전체를 무효화한다. 운용자 바이어스 `extra_threshold_db`는 α와 분리하여 곱하므로 메모에 영향을 주지 않는다.

○ 평균 비편향 제수 β — 보고용 국부 간섭 평균

k번째 순위 셀은 평균보다 크고 절삭 평균은 평균보다 작으므로, 보정 없이 Z를 그대로 보고하면 같은 표적의 SNR이 계열에 따라 달라진다. 따라서 계열마다 E[Z]/μ에 해당하는 제수 β로 나눈 값을 `noise_est`에 기록하여 C42가 SNR 기준으로 사용한다. β는 임계값에는 쓰이지 않는다. GO/SO는 평균으로부터의 편차가 약 1/√(πn), 실용 창 크기에서 0.2 dB 미만이어서 제수를 두지 않는다(소스 설계 주석).

$$ Ẑ = Z/β,   β_OS = Σ_{j=1}^{k} 1/(N − j + 1),   β_TM = (1/K)·Σ_j c_j,   β_CA = β_GO = β_SO = 1

○ 영도플러 검열과 임계 궤적

- 공개 속도축은 v_j = Δv·(j + 1 − n_doppler/2)이므로 0 m/s 행은 zero_row = n_doppler/2 − 1이다. `censor_zero_doppler`≠0이면 |j − zero_row| ≤ `zero_doppler_guard`인 행(기본 3개 행)은 임계값과 잡음 추정은 계산하되 판정하지 않으며, 시험 셀 수 `cells_tested`에도 넣지 않는다. 검열 셀을 분모에 넣으면 측정 Pfa가 검열 비율만큼 낮게 편향되기 때문이다.

- 모든 판정 후 `thresh_prof[r]`에 C33이 기록한 프로파일 최대 도플러 행 `profile_peak_j[r]`의 임계값을 dB로 기록한다. A-scope가 실제로 표시하는 셀의 임계값을 맵 재탐색 없이 얻기 위함이다.

○ 설정 매개변수와 기본값

표: C41 CSU 설정 매개변수 {w=24,12,20,44}
| 필드(`PWR_CfarConfig`) | 기본값 | 허용 범위(clamp) | 의미·근거 |
|---|---|---|---|
| `type` | CA | 0~4 | 추정기 계열(CA, GOCA, SOCA, OS, TM) |
| `pfa` | 1.0e−7 | 1e−12 ~ 0.1 | 셀당 설계 Pfa. 1000×64 셀/CPI, 스캔당 약 234 CPI이면 스캔당 약 1.5e7 셀이 시험되므로, 스캔당 허위 플롯 1개 수준을 목표로 1e−7을 택함(1e−6이면 스캔당 약 15개) |
| `extra_threshold_db` | 0 dB | −20 ~ 40 dB | 운용자 임계 바이어스 |
| `guard_range` / `train_range` | 3 / 12 | 0~32 / 1~64 | 거리축 가드·기준 셀 수(한쪽). 변경 시 전체 재구성 |
| `guard_doppler` / `train_doppler` | 2 / 4 | 0~16 / 0~16 | 도플러축 가드·기준 셀 수(한쪽). 설정 우편함 경로로 반영 |
| `os_rank` | 0 | 제한 없음(실행 시 [1, N]) | OS 순위 k, 0이면 0.75·N |
| `trim_low` / `trim_high` | 2 / 4 | 실행 시 합 < N | TM 하위·상위 절삭 수 |
| `censor_zero_doppler` / `zero_doppler_guard` | 1 / 1 | 0~1 / 0~16 | 영도플러 검열 사용, 검열 반폭 |
| `peak_selection` | 1 | 0~1 | 가드영역 국부최대 선택(C42) 사용 |

※ 설정 검증(`pwr_config_validate()`)은 2-D 창 크기 2(G_d+T_d)+1이 도플러 빈 수를, 2(G_r+T_r)+1이 거리 빈 수를 넘지 않을 것과 0 < Pfa < 1을 요구한다.

○ 성능 확인(기준선 v1.0.0 자체시험)

- T8(설계 Pfa 1e−4, 잡음만, 기본 과표본 형상): 614,400 셀에서 달성 Pfa 8.63e−5.

- T10(임계 표본화 형상, 거리축 24셀 기준창, 설계 Pfa 1e−3): 달성/설계 비 CA 1.00, GO 1.03, SO 0.97, OS 0.98, TM 1.04로 5개 계열 모두 설계값과 일치한다.

○ 제한·한계

- 임계계수는 기준 셀이 서로 독립인 지수분포(Rayleigh 진폭)라는 가정에서 유도된다. 기본 구성은 거리 과표본과 도플러 2배 과표본(펄스 32개에 도플러 빈 64개), 진폭 테이퍼를 사용하므로 인접 셀이 상관되어 달성 Pfa가 설계값에서 벗어날 수 있다. T10이 임계 표본화 형상에서 시험하고 T8이 한 decade의 허용폭을 두는 이유이다.

- 스파이키한 해면(K-분포)에서는 같은 설계 Pfa로도 허위 플롯이 증가한다. T18에서 3스캔 허위 플롯 수는 Rayleigh 3022, 형상계수 ν=2 3548, 0.6 6843, 0.2 9125였다.

- 거리축 경계 부근에서는 기준 셀 수가 줄어 α가 커지므로 CFAR 손실이 증가한다. OS/TM은 1-D 창(기본 24셀)만 사용하므로 2-D 창(기본 368셀)의 CA 계열보다 기준 셀 수가 적다.

- TM은 셀마다 삽입 정렬을 수행하므로 연산량이 O((2T_r)²)로 증가한다(T_r 상한 64).

- `cells_hit`은 CSC 내부 진단값이며 다른 구성요소가 사용하지 않는다. 엔진 통계의 측정 Pfa(`stats.measured_pfa`)는 군집화·드웰 병합 후의 플롯 수를 시험 셀 수로 나눈 값이므로, 군집화가 켜진 운용 상태에서는 셀 단위 Pfa가 아니라 플롯 발생률이다.

○ 알려진 제한사항(기준선 v1.0.0) — GO/SO-CFAR `so_scratch` 힙 범위 초과 기록

- 근거: `pwr_cfar_alloc()`은 할당 시점의 도플러 가드·기준 셀 수로 alpha_cap을 정하고(pwr_cfar.c:255-261), GO/SO 가중치 버퍼 `so_scratch`를 2·alpha_cap개로 할당한다(pwr_cfar.c:273). `pwr_so_weights()`는 반창 셀 수 M에 대해 2M−1개를 기록하며(pwr_cfar.c:151-172), `pwr_cfar_tuning()`은 M의 크기를 검사하지 않고 이를 호출한다(pwr_cfar.c:389-396). 그런데 `pwr_engine_set_cfar()`는 거리축 가드·기준 셀 수가 바뀔 때만 작업영역을 재할당하는 전체 재구성으로 보내고 도플러축 변경은 설정 우편함으로 반영하며(pwr_engine.c:1320-1331, 799-807), 전체 재구성의 재할당 판정 `pwr_dims_equal()`도 거리축 CFAR 필드만 비교한다(pwr_engine.c:1187-1188). 따라서 런타임에 도플러 창을 넓혀 M > alpha_cap이 되면 `so_scratch` 끝을 넘어 기록한다. pwr_cfar.c:391-393의 주석("so_scratch is sized for the widest window the configuration allows")은 이 경로에서 성립하지 않는다.

- 재현조건: 기본 구성으로 생성된 엔진(alpha_cap=407, `so_scratch` 814개)에서 CFAR 계열을 GOCA 또는 SOCA로 두고 `train_doppler`를 12로 변경한다(콘솔 탐지 패널의 "train D" 슬라이더 최대값, PWRadarUI/src/ui_app.c:750-753, 767). H_d=14, 창 행 29개가 되어 내부 셀의 M = min(29·12+24·4, 29·12+24·3) = 420 > 407이므로 `pwr_so_weights()`가 839개를 기록하여 25개(200바이트)를 초과한다. 도플러 필드가 다른 시나리오 파일 적재(`pwr_engine_scenario_load()` → `pwr_engine_reconfigure()`, pwr_serial.c:480)에서도 처리 격자가 같으면 재할당되지 않아 동일하게 발생한다.

- 영향: 인접 힙 블록 손상으로 인한 비정상 종료 또는 무증상 자료 손상이 일어날 수 있다. 또한 M ≥ alpha_cap이면 메모에 저장되지 않으므로(pwr_cfar.c:364, 408) 내부 셀마다, CPI마다 가중치 생성과 이분법이 반복되어 처리 시간이 급증하고 부하율(`load_factor`)이 1을 넘을 수 있다.

- 권고 조치: (1) `pwr_engine_set_cfar()`의 재구성 판정과 `pwr_dims_equal()`에 `guard_doppler`·`train_doppler`를 포함하거나, (2) `pwr_cfar_alloc()`에서 alpha_cap을 설정 상한(도플러 가드·기준 각 16)으로 산정하고, (3) `pwr_cfar_tuning()`에서 M > alpha_cap일 때 가중치 생성을 거부하는 방어 검사를 추가한다. 조치 전까지 운용 절차로는 GO/SO 사용 중 도플러 창 변경을 금지하거나, 변경 후 거리축 값을 함께 바꿔 전체 재구성을 유도한다.

표: C41 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->rd_pow`: n_doppler×n_range 선형 전력(float), 같은 CPI에 C33이 갱신을 마친 상태<br>○ `e->cfg.cfar`: `pwr_config_clamp()`·`pwr_config_validate()`를 통과한 값(Pfa 1e−12~0.1, 2-D 창 ≤ 맵 크기)<br>○ CFAR 작업영역: 현재 맵 차원과 거리축 창으로 `pwr_cfar_alloc()`이 완료된 상태<br>○ `e->profile_peak_j`: C33 `pwr_chain_products()`가 기록한 거리 빈별 최대 도플러 행 |
| 오류, 예외처리 | ○ 기준 셀 0개(맵 경계): T·Z를 1e30으로 두고 판정과 시험 셀 집계를 생략<br>○ GO/SO 반창 소실: 남은 반창의 CA 폐형식으로 강등<br>○ α 해: 구간 확장 상한 1e12, 이분법 80회 고정으로 반복 유한<br>○ 할당 실패: 11개 배열 모두 해제 후 `PWR_ERR_OUT_OF_MEMORY` 반환(엔진 생성·재구성 실패 처리)<br>○ 알려진 제한사항: GO/SO 사용 중 도플러 창을 런타임에 넓히면 `so_scratch` 범위 초과 기록(검출·방어 로직 없음, 위 본문 참조) |
| 입력에 대한 응답 및 응답시간 | ○ CPI당 1회 동기 처리하며, 결과는 같은 CPI의 C42·C5에서 즉시 사용<br>○ 연산량: CA 계열 O(n_d·n_r)(셀당 상수), OS O(n_d·n_r·2T_r) 선택, TM O(n_d·n_r·(2T_r)²) 정렬<br>○ α 이분법은 계열·매개변수·N 조합마다 엔진 수명 중 1회(메모)<br>○ 처리 시간은 `stats.t_cfar_ms`로 계측되며, CPI 전체 처리 시간이 CPI 길이(기본 32/3000 s)를 넘으면 `load_factor` > 1로 나타남 |
| 메모리 사용 | ○ `hit` n_d·n_r 바이트, `threshold`·`noise_est` 각 n_d·n_r×4바이트, `integral` n_d·(n_r+1)×8바이트, `win_psum`·`gband_psum` 각 (n_r+1)×8바이트<br>○ `train_scratch` max(2(T_r+G_r)+4, 4096)×4바이트, `alpha_tab`·`bias_tab` 각 alpha_cap×8바이트, `alpha_set` alpha_cap바이트, `so_scratch` 2·alpha_cap×8바이트<br>○ 기본 구성(1000×64, alpha_cap 407) 합계 1,134,343바이트(정렬 여유 제외)<br>○ 모두 엔진 생성·재구성 시 정렬 할당(0 초기화), CPI 처리 중 할당 없음 |
| 데이터 전송방법 | ○ 엔진 구조체 공유 메모리를 포인터로 직접 접근(같은 스레드 내 함수 호출)<br>○ 판정 맵·국부 간섭 맵은 `e->cfar`에 남겨 C42가 읽고, 임계 궤적 `thresh_prof`는 C14가 프레임의 `cfar_threshold_db`로 복사 게시 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않는 사용자 모드 라이브러리 함수임<br>○ `proc_lock`을 보유한 작업자 스레드(또는 `pwr_engine_step()` 호출자 스레드)에서 실행되며, 운영체제 선점이 일어나도 작업영역은 `proc_lock`으로 보호됨<br>○ 설정 변경은 설정 우편함을 통해 CPI 경계에서만 반영 |

##### 4.1.4.1.2 함수설명

표: C41 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_CfarWork | `e->cfar` | CFAR 작업영역(아래 필드의 묶음) |
| ^^ | uint8_t* | `hit` | 탐지 셀 맵 [n_d·n_r], 1이면 임계 초과 |
| ^^ | pwr_real* | `threshold` | 임계값 맵(선형 전력) |
| ^^ | pwr_real* | `noise_est` | 국부 간섭 평균 맵 Z/β(C42 SNR 기준) |
| ^^ | double* | `integral` | 행별 거리축 접두합 [n_d·(n_r+1)] |
| ^^ | double* | `win_psum`, `gband_psum` | 도플러 창·가드 행 접두합 누계 [n_r+1] |
| ^^ | pwr_real*, uint32_t | `train_scratch`, `train_capacity` | OS/TM 1-D 기준 셀 버퍼와 용량 |
| ^^ | double*, uint8_t* | `alpha_tab`, `bias_tab`, `alpha_set` | 기준 셀 수별 α·β 메모와 유효 표시 [alpha_cap] |
| ^^ | double* | `so_scratch` | GO/SO 가중치 u_n 버퍼 [2·alpha_cap] |
| ^^ | uint32_t | `alpha_cap` | 메모 색인 상한 |
| ^^ | double, int32_t | `tuned_pfa`, `tuned_type`, `tuned_os_rank`, `tuned_trim_low`, `tuned_trim_high`, `tuned_valid` | 메모를 계산한 설정과 유효 여부 |
| ^^ | uint32_t | `cells_tested`, `cells_hit` | CPI당 시험 셀 수, hit 셀 수 |
| ^^ | PWR_CfarLaw | `law`(지역) | 계열·N·k·t₁·t₂·가중치 포인터 묶음 |
| ^^ | PWR_CfarConfig | `e->cfg.cfar` | CFAR 설정 |
| ^^ | pwr_real* | `e->thresh_prof` | A-scope 임계 궤적 [n_r], dB |
| ^^ | 매크로 | `PWR_CFAR_MAX_HD`(32) | 도플러 반창 상한 |
| 함수 | static double | `pwr_alpha_ca()` | CA 폐형식 α = N(Pfa^(−1/N)−1) 계산(N=0이면 1e12) |
| ^^ | static double | `pwr_os_pfa()` | OS-CFAR 엄밀 Pfa(α; N, k) 계산 |
| ^^ | static double | `pwr_os_bias()` | k번째 순서통계 기대값(비편향 제수) 계산 |
| ^^ | static void | `pwr_tm_trim()` | TM 절삭 수 t₁·t₂ 결정(합 ≥ N이면 0) |
| ^^ | static double | `pwr_tm_pfa()` | TM-CFAR 엄밀 Pfa(α; N, t₁, t₂) 계산 |
| ^^ | static double | `pwr_tm_bias()` | TM 비편향 제수 Σc_j/K 계산 |
| ^^ | static void | `pwr_so_weights()` | SO/GO 급수 가중치 u_n(2M−1개) 생성 |
| ^^ | static double | `pwr_so_pfa()` | SO-CFAR 엄밀 Pfa 계산 |
| ^^ | static double | `pwr_go_pfa()` | GO-CFAR 엄밀 Pfa 계산 |
| ^^ | static double | `pwr_cfar_pfa_of()` | 계열별 Pfa(α) 분기 |
| ^^ | static double | `pwr_cfar_solve_alpha()` | 구간 확장·이분법으로 α 해 계산 |
| ^^ | PWR_Status | `pwr_cfar_alloc()` | CFAR 작업영역 할당 |
| ^^ | void | `pwr_cfar_release()` | CFAR 작업영역 해제와 집계 초기화 |
| ^^ | static uint32_t | `pwr_os_rank()` | OS 순위 k 결정(0이면 0.75·N 반올림, [1, N]) |
| ^^ | static void | `pwr_cfar_tuning_sync()` | 설정 변경 시 임계계수 메모 무효화 |
| ^^ | static void | `pwr_cfar_tuning()` | 기준 셀 수별 α·β 메모 조회 또는 계산 |
| ^^ | void | `pwr_cfar_run()` | 전 셀 CFAR 판정과 임계 궤적 생성 |

###### 4.1.4.1.2.1 pwr_cfar_run()

표: pwr_cfar_run() 함수 내역 {kv w=16,84}
| 기능 | 거리-도플러 전력맵 전 셀에 대해 설정된 CFAR 계열의 국부 간섭 추정값과 임계값을 계산하고 탐지 셀을 표시 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | struct PWR_Engine* e — `rd_pow`, `profile_peak_j`, `cfg.cfar`, `n_range`, `n_doppler`, `cfar` 작업영역 |
| 출 력 | 없음(void) — `e->cfar.hit`·`threshold`·`noise_est`·`cells_tested`·`cells_hit`, `e->thresh_prof` 갱신 |
| 처 리 | 1 `cells_tested`·`cells_hit`를 0으로 하고 hit 맵을 지운다.<br>2 `pwr_cfar_tuning_sync()`로 임계계수 메모의 유효성을 확인한다.<br>3 도플러 행마다 거리축 접두합 `integral[j][0…n_r]`을 계산한다.<br>4 도플러 행 j = 0 … n_d−1에 대하여 다음을 수행한다.<br>  4.1 영도플러 검열 대상 행인지 판정한다.<br>  4.2 CA 계열이면 j=0에서 창 합 W·G를 전체 합산하고, 이후 행에서는 진입 행을 더하고 이탈 행을 뺀다.<br>  4.3 셀 r마다 CA는 전체 평균, GO/SO는 반창 평균의 최대·최소, OS는 k번째 선택, TM은 정렬 후 절삭 평균으로 Z를 구하고 `pwr_cfar_tuning()`으로 α·β를 얻는다.<br>  4.4 기준 셀이 없으면 T와 Z를 1e30으로 두고 다음 셀로 간다.<br>  4.5 T = α·Z·10^(b/10)과 Z/β를 기록하고, 검열 행이 아니면 시험 셀 수를 늘리고 P > T일 때 hit를 표시한다.<br>5 `peak_selection`≠0이면 `pwr_cfar_peak_select()`를 호출한다.<br>6 거리 빈마다 `profile_peak_j[r]` 행의 임계값을 dB로 변환하여 `thresh_prof[r]`에 기록한다. |

계열 분기는 셀마다가 아니라 도플러 행마다 한 번 수행하고, 순환 도플러 색인도 행마다 한 번 계산하여 내부 루프의 분기를 줄인다. CA 계열의 창 합 갱신은 계열 분기 전에 수행되며, OS/TM에서는 접두합을 만들지만 창 합은 갱신하지 않는다. OS/TM의 기준 셀 수집은 `train_capacity`를 넘지 않도록 검사한다. 판정 비교는 배정밀도로 수행하고 결과 맵은 단정밀도로 저장한다.

###### 4.1.4.1.2.2 pwr_cfar_tuning()

표: pwr_cfar_tuning() 함수 내역 {kv w=16,84}
| 기능 | 기준 셀 수 N(GO/SO는 반창 셀 수 M)에 대한 임계계수 α와 평균 비편향 제수 β를 메모에서 조회하거나 계산 |
| 모함수명 | pwr_cfar_run() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | PWR_CfarWork* w(메모), const PWR_CfarConfig* cf, uint32_t n, double* out_alpha, double* out_bias |
| 출 력 | 없음(void) — `*out_alpha`, `*out_bias`, 메모(`alpha_tab`, `bias_tab`, `alpha_set`) 갱신 |
| 처 리 | 1 n=0이면 α=1e12, β=1을 돌려준다.<br>2 n < alpha_cap이고 `alpha_set[n]`이 설정되어 있으면 메모 값을 돌려준다.<br>3 계열별로 계산한다.<br>  3.1 OS: k = `pwr_os_rank()`, α = `pwr_cfar_solve_alpha()`, β = `pwr_os_bias(n, k)`.<br>  3.2 TM: `pwr_tm_trim()`으로 t₁·t₂를 정하고, α = 이분법 해, β = `pwr_tm_bias()`.<br>  3.3 GO/SO: `pwr_so_weights(n, so_scratch)`로 u_n을 만들고, α = 이분법 해, β = 1.<br>  3.4 CA(기본): α = `pwr_alpha_ca(n, Pfa)`, β = 1.<br>4 n < alpha_cap이면 결과를 메모에 저장한다. |

메모의 키는 기준 셀 수 하나뿐이며, 계열과 계열 매개변수는 `pwr_cfar_tuning_sync()`가 메모를 무효화하는 방식으로 일관성을 보장한다. TM은 절삭 후 셀 수가 아니라 원래 기준 셀 수를 키로 사용한다. 엄밀식이 창 크기와 절삭량을 모두 필요로 하기 때문이다. GO/SO의 3.3 단계는 n의 상한을 검사하지 않으므로, 앞 절의 알려진 제한사항이 이 단계에서 발생한다.

###### 4.1.4.1.2.3 pwr_cfar_solve_alpha()

표: pwr_cfar_solve_alpha() 함수 내역 {kv w=16,84}
| 기능 | 계열별 엄밀 Pfa(α) 식이 설계 Pfa와 같아지는 α를 구간 확장과 이분법으로 계산 |
| 모함수명 | pwr_cfar_tuning() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | const PWR_CfarLaw* L(`type`, `n`, `k`, `t1`, `t2`, `w`), double pfa |
| 출 력 | double — 임계계수 α(n=0이면 1e12) |
| 처 리 | 1 n=0이면 1e12를 돌려준다.<br>2 lo=0, hi=1로 두고 `pwr_cfar_pfa_of(L, hi)` > pfa이고 hi < 1e12인 동안 hi를 4배 한다.<br>3 80회 반복하며 mid=(lo+hi)/2의 Pfa가 pfa보다 크면 lo=mid, 아니면 hi=mid로 둔다.<br>4 (lo+hi)/2를 돌려준다. |

`pwr_cfar_pfa_of()`는 계열에 따라 `pwr_os_pfa()`, `pwr_tm_pfa()`, `pwr_so_pfa()`, `pwr_go_pfa()` 또는 CA 식 (1+α/N)^(−N)을 호출한다. 모든 식이 α에 대해 순감소하므로 이분법은 항상 단일 해로 수렴하며, 기울기를 쓰지 않으므로 계열마다 도함수를 따로 구현할 필요가 없다. 비용은 기준 셀 수마다 엔진 수명 중 한 번이다.

###### 4.1.4.1.2.4 pwr_so_weights()

표: pwr_so_weights() 함수 내역 {kv w=16,84}
| 기능 | SO/GO-CFAR 엄밀 Pfa 급수의 α 무관 가중치 u_n(n = 0 … 2M−2)을 생성 |
| 모함수명 | pwr_cfar_tuning() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | uint32_t m(반창 셀 수 M), double* w(출력 배열, 2M−1개 이상 필요) |
| 출 력 | 없음(void) — `w[0 … 2M−2]` |
| 처 리 | 1 n < M에 대해 w[n] = 1로 둔다.<br>2 M < 2이면 종료한다.<br>3 q = 0, p = 2^(−(M−1))로 두고, n = M−1 … 2M−3에 대해 다음을 반복한다.<br>  3.1 q ← q + p/2(이항분포 상측 누적 갱신).<br>  3.2 p ← p·(n+1)/(2(n+2−M))(다음 차수의 경계 확률).<br>  3.3 w[n+1] = clamp(1 − 2q, 0, 1)로 둔다. |

u_n은 X ~ Binomial(n, 1/2)가 [max(0, n−M+1), min(n, M−1)]에 있을 확률이며, 대칭성에 의해 1 − 2·P(X ≥ M)과 같다. 초기 확률 2^(−(M−1))은 매우 큰 M에서 0으로 언더플로하는데, 이 경우 급수는 u_n ≡ 1, 즉 CA 극한으로 수렴하며 이는 큰 M에서 SO/GO가 수렴하는 지점과 같으므로 안전하다. 출력 배열의 크기는 호출자가 보장해야 한다.

###### 4.1.4.1.2.5 pwr_cfar_alloc()

표: pwr_cfar_alloc() 함수 내역 {kv w=16,84}
| 기능 | CFAR 작업영역(판정·임계·잡음 맵, 접두합, 창 합, 정렬 버퍼, 임계계수 메모, GO/SO 가중치 버퍼)을 할당 |
| 모함수명 | pwr_engine_alloc_buffers() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | PWR_CfarWork* w, uint32_t n_doppler, uint32_t n_range, const PWR_CfarConfig* cfg |
| 출 력 | PWR_Status — `PWR_STATUS_OK`, `PWR_ERR_NULL_POINTER`, `PWR_ERR_OUT_OF_MEMORY` |
| 처 리 | 1 w 또는 cfg가 NULL이면 `PWR_ERR_NULL_POINTER`를 돌려준다.<br>2 `pwr_cfar_release()`로 기존 작업영역을 해제한다.<br>3 train_cap = max(2(T_r+G_r)+4, 4096)으로 정한다.<br>4 alpha_cap = (2(G_d+T_d)+1)·(2(G_r+T_r)+1) + 4로 정한다.<br>5 11개 배열을 `PWR_ALLOC_ARRAY`로 정렬 할당(0 초기화)한다(`so_scratch`는 2·alpha_cap개).<br>6 하나라도 실패하면 모두 해제하고 `PWR_ERR_OUT_OF_MEMORY`를 돌려준다.<br>7 `train_capacity`를 기록하고 메모를 무효(`tuned_valid`=0)로 둔다. |

alpha_cap은 도플러 창의 모든 행에 거리 창 전체 폭을 곱한 값으로, 할당 시점의 설정에서 검출기가 제시할 수 있는 어떤 기준 셀 수보다 크다. 그러나 이 값은 할당 시점의 도플러 가드·기준 셀 수에 고정되므로, 재할당 없이 도플러 창이 넓어지는 경로가 앞 절의 알려진 제한사항을 일으킨다. 해제 함수 `pwr_cfar_release()`는 NULL을 허용하고 모든 포인터를 NULL로, 용량과 집계를 0으로 되돌리므로 반복 호출해도 안전하다.

#### 4.1.4.2 C42 피크선택·군집화 CSU(D-PWR-SFR-013)

##### 4.1.4.2.1 설계 제한사항

○ 피크 선택(`pwr_cfar_peak_select()`)

- hit 셀 (j, r)은 거리 ±G'_r, 도플러 ±G'_d(순환) 가드영역 안에 자신보다 엄밀히 큰 전력의 셀이 하나도 없을 때만 유지된다. 여기서 G'_r = max(1, `guard_range`), G'_d = max(1, `guard_doppler`)이며 거리축은 맵 경계에서 자른다. 가드가 0으로 설정되어도 최소 ±1 셀 이웃과 비교한다.

- 강한 표적 하나가 거리 부엽과 도플러 부엽 위에 십자 모양의 플롯 열을 만드는 것을 막기 위한 것으로, 운용 처리기의 표준 기법이다(`PWR_CfarConfig` 설계 주석). 판정은 hit 맵이 아니라 원본 전력맵 `rd_pow`를 기준으로 하므로 주사 순서와 무관하다.

- 비교가 엄밀 부등호(>)이므로 같은 전력의 인접 셀은 함께 유지되어 이후 군집화에서 하나로 묶인다. 제거된 셀 수만큼 `cells_hit`를 줄인다.

○ 군집화(`pwr_cluster_run()`)

- 군집 표지 배열 `cluster_label`을 지운 뒤 맵을 [도플러][거리] 래스터 순으로 훑어 미표지 hit 셀을 시드로 삼는다. 명시적 스택 `cluster_stack`(n_d·n_r개)을 이용한 범람 채움으로, 꺼낸 셀의 거리 ±`range_tolerance`, 도플러 ±`doppler_tolerance`(순환) 사각형 이웃 중 미표지 hit 셀을 표지하고 스택에 넣는다. 재귀를 쓰지 않으므로 군집 크기와 무관하게 호출 스택이 넘치지 않는다. `enable`=0이면 이웃 확장을 하지 않아 hit 셀 하나가 곧 플롯 하나가 된다.

- 군집마다 전력합 Σp, 거리 가중합 Σp·r, 시드 행 기준 도플러 가중합 Σp·δj(δj는 [−n_d/2, n_d/2) 범위로 접음), 피크 전력·위치, 셀 수를 누적한다. 도플러 상대값을 시드 기준으로 누적하는 것은 순환 경계를 걸친 군집도 올바르게 중심을 구하기 위함이다.

- 수락 조건: `min_cells` ≤ 셀 수 ≤ `max_cells`이고 Σp > 0이며 SNR ≥ `min_snr_db`이어야 한다. `max_cells`보다 큰 군집은 클러터로 간주하여 버린다.

$$ SNR = 10·log10 P(j_pk, r_pk) − 10·log10 Ẑ(j_pk, r_pk)

- SNR의 기준은 C41이 피크 셀에서 계산한 국부 간섭 평균 Ẑ(`noise_est`)이다. 맵 전체 중앙값은 MTI 필터의 도플러 의존 잡음 바닥, STC 경사, 송신 차폐(eclipsing), 클러터 능선 등 맵 전반에 걸쳐 변하는 요인에 편향되므로 쓰지 않는다(소스 설계 주석). 이 SNR은 운용자에게 보고되고 수락 판정과 C5 트랙 생성 하한에도 쓰인다.

- 부빈 중심: 피크와 양 이웃의 dB 값 y₋₁, y₀, y₊₁에 포물선을 맞춘다. 거리축은 피크가 맵 내부(0 < r_pk < n_r−1)이면 r̂ = r_pk + δ, 경계이면 전력가중 중심 r̂ = Σp·r/Σp를 쓴다. 도플러축은 순환 이웃으로 항상 ĵ = j_pk + δ를 쓴다.

$$ δ = ½·(y₋₁ − y₊₁)/(y₋₁ − 2y₀ + y₊₁),   |δ| ≤ ½   (분모 절대값 < 1e−12이면 δ = 0)

- 플롯 필드: 거리 R = `axis_range_first_m` + r̂·ΔR, 속도 v = `axis_vel_first_mps` + ĵ·Δv, 방위 = 해당 CPI의 빔 지향 방위(0~360°), 시각 = 시나리오 시각, 진폭 = 피크 dB, 임계값 = 피크 셀 임계 dB, 셀 수, 모호 표시(R > 비모호 거리 또는 |v| > 비모호 속도 Vua), 연관 트랙 번호 0.

○ 플롯 표 포화 처리

- 플롯 표는 `PWR_MAX_DETECTIONS`(512)개이다. 가득 찬 상태에서 새 플롯이 생기면 표를 선형 탐색하여 SNR 최소 플롯을 찾고 `stats.detections_dropped`를 1 증가시킨 뒤, 새 플롯이 더 강할 때만 그 자리를 교체한다.

- 군집화는 [도플러][거리] 래스터 순으로 진행되므로, 포화 시 중단하면 낮은 도플러 행(가장 빠르게 접근하는 표적)부터 체계적으로 보존되고 나머지가 잘린다. 재밍, 채프, 잘못 설정된 Pfa처럼 포화가 일어나는 상황일수록 남는 플롯이 가장 강한 것이어야 한다는 것이 축출 방식의 근거이다.

○ 정렬

- `pwr_detections_sort()`는 SNR 내림차순 안정 삽입 정렬이다. 최악 O(n²)이며 n ≤ 512이다. 군집화 끝과 C43 드웰 병합 끝에서 호출된다.

○ 기본값과 범위: `enable` 1, `range_tolerance` 3(0~16), `doppler_tolerance` 3(0~16), `min_cells` 1(1~64), `max_cells` 400(1~100000), `min_snr_db` 8.0 dB(−10~60 dB).

○ 제한·한계

- 연결 반경(기본 거리·도플러 ±3 셀) 안에서 함께 임계를 넘는 두 표적은 하나의 플롯으로 병합되고, 중심은 더 강한 피크에 놓인다. 피크 선택이 켜져 있으면 가드영역 안의 약한 표적은 군집화 전에 이미 제거된다.

- 전력가중 도플러 누적값(Σp·δj)은 계산되지만 도플러 중심은 항상 포물선 보간값으로 대체되고, 전력가중 거리 중심도 피크가 거리 경계에 있을 때만 사용된다(pwr_cfar.c:911-931). 즉 실효 중심 추정은 피크 기준 포물선 보간이다.

- 플롯 방위는 CPI의 빔 지향 방위이므로 회전 시 CPI당 회전각(기본 1.536°) 단위로 양자화된다. 이를 보정하는 것이 C43이다. 속도는 공개 축(±Vua) 안으로 접힌 값으로 보고되며, 단일 플롯으로는 접힘 여부를 판단하지 않는다.

표: C42 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->cfar.hit`·`noise_est`·`threshold`: 같은 CPI에 C41이 생성<br>○ `e->rd_pow`·`e->rd_db`: C33 산출 맵<br>○ `e->cfg.cluster`: clamp를 거친 값<br>○ 축 정의·빔 방위·시나리오 시각·비모호 거리/속도: 엔진 상태값 |
| 오류, 예외처리 | ○ `cluster_label`이 NULL이면 플롯 0개로 반환<br>○ 스택 적재는 맵 셀 수 미만일 때만 수행(각 셀은 1회만 표지되므로 초과하지 않음)<br>○ 셀 수·전력합·SNR 조건 미달 군집은 버림<br>○ 포물선 분모가 1e−12 미만이면 보정량 0<br>○ 플롯 표 포화: 최약 플롯 축출, `stats.detections_dropped` 누적(재밍·채프·Pfa 오설정의 지표) |
| 입력에 대한 응답 및 응답시간 | ○ CPI당 1회 동기 처리, 결과는 같은 CPI의 C43·C5에서 사용<br>○ 피크 선택 O(hit 수·(2G'_d+1)(2G'_r+1)), 군집화 O(n_d·n_r + hit 수·(2tol_d+1)(2tol_r+1)), 정렬 최악 O(512²)<br>○ 처리 시간은 C43과 합산하여 `stats.t_cluster_ms`로 계측 |
| 메모리 사용 | ○ `cluster_label`·`cluster_stack`: 각 n_d·n_r×4바이트(기본 1000×64에서 각 256,000바이트), C12가 엔진 버퍼와 함께 할당<br>○ `e->detections[]`: 엔진 구조체 내장 512개 고정 배열<br>○ `PWR_ClusterAcc`: 군집당 지역 변수, 힙 할당 없음 |
| 데이터 전송방법 | ○ 엔진 구조체 공유 메모리 직접 접근(같은 스레드)<br>○ 플롯 표 `e->detections[]`/`detection_count`를 C43·C5가 읽고 C14가 프레임으로 복사 게시 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ `proc_lock`을 보유한 작업자 스레드 또는 `pwr_engine_step()` 호출자 스레드에서 실행 |

##### 4.1.4.2.2 함수설명

표: C42 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_ClusterAcc | `acc`(지역) | 군집 누적값(Σp, Σp·r, Σp·δj, 피크 전력·거리·도플러, 셀 수) |
| ^^ | int32_t* | `e->cluster_label` | 군집 표지 [n_d·n_r] |
| ^^ | int32_t* | `e->cluster_stack` | 범람 채움 스택 [n_d·n_r] |
| ^^ | PWR_Detection[512] | `e->detections` | 플롯 표 |
| ^^ | uint32_t | `e->detection_count` | 플롯 수 |
| ^^ | PWR_ClusterConfig | `e->cfg.cluster` | 군집화 설정 |
| ^^ | uint32_t | `e->stats.detections_dropped` | 포화로 잃은 플롯 누계 |
| 함수 | static void | `pwr_cfar_peak_select()` | 가드영역 국부최대가 아닌 hit 제거 |
| ^^ | static int | `pwr_detection_cmp_desc()` | 두 플롯의 SNR 내림차순 비교(−1/0/1) |
| ^^ | void | `pwr_detections_sort()` | 플롯 표 SNR 내림차순 안정 정렬 |
| ^^ | void | `pwr_cluster_run()` | 연결성분 군집화와 플롯 생성 |

###### 4.1.4.2.2.1 pwr_cluster_run()

표: pwr_cluster_run() 함수 내역 {kv w=16,84}
| 기능 | CFAR hit 맵을 연결성분으로 묶어 군집별 수락 검사와 부빈 중심 추정을 거쳐 플롯 표를 생성 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | struct PWR_Engine* e — `cfar.hit`·`noise_est`·`threshold`, `rd_pow`, `rd_db`, `cfg.cluster`, 축 정의, `beam_azimuth_deg`, `scenario_time_s`, `dm` |
| 출 력 | 없음(void) — `e->detections[]`, `detection_count`, `cluster_label`, `stats.detections_dropped` |
| 처 리 | 1 `detection_count`를 0으로 하고 `cluster_label`이 NULL이면 반환한다.<br>2 `cluster_label`을 0으로 지운다.<br>3 맵 색인을 래스터 순으로 순회하며 미표지 hit 셀을 시드로 삼는다.<br>  3.1 시드를 스택에 넣고 표지한 뒤, 스택이 빌 때까지 꺼낸 셀의 Σp, Σp·r, Σp·δj, 피크를 누적한다.<br>  3.2 `enable`≠0이면 ±`doppler_tolerance`(순환)×±`range_tolerance` 이웃 중 미표지 hit 셀을 표지하여 스택에 넣는다.<br>4 셀 수가 [`min_cells`, `max_cells`] 밖이거나 Σp ≤ 0이면 버린다.<br>5 SNR = 피크 dB − 피크 셀 `noise_est` dB를 구하고 `min_snr_db` 미만이면 버린다.<br>6 거리·도플러 중심을 구하고 dB 면 포물선 보간으로 정밀화한다.<br>7 표에 여유가 있으면 추가하고, 가득 차면 최약 플롯을 찾아 `detections_dropped`를 늘리고 새 플롯이 더 강할 때만 교체한다.<br>8 거리·속도·방위·시각·진폭·SNR·임계·모호 표시를 기록한다.<br>9 `pwr_detections_sort()`로 SNR 내림차순 정렬한다. |

군집 표지는 시드 셀과 확장 셀 모두에 스택 적재 전에 설정되므로, 각 셀은 정확히 한 번만 스택에 들어가고 스택 깊이는 맵 셀 수를 넘지 않는다. 플롯 레코드는 기록 전에 0으로 초기화하므로 연관 트랙 번호는 0으로 시작하며, C5가 연관 시 채운다.

###### 4.1.4.2.2.2 pwr_cfar_peak_select()

표: pwr_cfar_peak_select() 함수 내역 {kv w=16,84}
| 기능 | 가드영역 안에서 국부최대가 아닌 CFAR hit 셀을 제거 |
| 모함수명 | pwr_cfar_run() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | struct PWR_Engine* e — `cfar.hit`, `rd_pow`, `cfg.cfar.guard_range`·`guard_doppler` |
| 출 력 | 없음(void) — `e->cfar.hit` 일부 해제, `cells_hit` 감소 |
| 처 리 | 1 G'_r = max(1, `guard_range`), G'_d = max(1, `guard_doppler`)로 둔다.<br>2 모든 hit 셀에 대하여 다음을 수행한다.<br>  2.1 도플러 ±G'_d(순환), 거리 ±G'_r(경계 절단) 이웃 중 자신을 제외한 셀의 전력이 자신보다 크면 유지하지 않는다.<br>  2.2 유지하지 않는 셀의 hit를 0으로 하고 제거 수를 센다.<br>3 제거 수가 `cells_hit` 이하이면 그만큼 뺀다. |

원본 전력맵을 비교 대상으로 하므로, 이미 제거된 셀이 다른 셀의 판정에 영향을 주지 않는다. 이웃 탐색은 더 큰 셀을 찾는 즉시 종료한다.

###### 4.1.4.2.2.3 pwr_detections_sort()

표: pwr_detections_sort() 함수 내역 {kv w=16,84}
| 기능 | 플롯 배열을 SNR 내림차순으로 안정 정렬 |
| 모함수명 | pwr_cluster_run(), pwr_plots_dwell_merge() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | PWR_Detection* d, uint32_t n |
| 출 력 | 없음(void) — d[0 … n−1] 재배열 |
| 처 리 | 1 i = 1 … n−1에 대하여 d[i]를 키로 꺼낸다.<br>2 `pwr_detection_cmp_desc()`로 앞 원소보다 SNR이 큰 동안 앞 원소를 한 칸씩 뒤로 옮긴다.<br>3 빈 자리에 키를 넣는다. |

같은 SNR의 플롯은 원래 순서를 유지한다. 정렬 결과는 C5의 탐욕 연관과 트랙 생성 순서, 그리고 콘솔 플롯 표의 기본 순서가 된다.

#### 4.1.4.3 C43 드웰 병합 CSU(D-PWR-SFR-014)

##### 4.1.4.3.1 설계 제한사항

○ 적용 조건과 근거

- CPI 플롯은 빔 지향 방위를 방위로 갖고, 강한 표적은 빔이 지나가는 동안 여러 연속 CPI에서 임계를 넘는다. 병합하지 않으면 한 표적이 스캔마다 수 도에 걸친 플롯 열을 만들어, 남은 플롯이 C5의 생성 억제 반경을 벗어나 중복 트랙을 만들고, CPI 간 방위 계단이 트랙에 가짜 접선 속도를 주입한다(소스 설계 주석). 운용 플롯 추출기와 같이 거리·속도가 일치하는 연속 CPI 탐지를 하나의 드웰 플롯으로 누적하고, 빔이 지나가면(기여 없는 CPI 1개) 닫아 방출한다.

- 안테나가 정지 지향(`dm.scan_period_s` ≤ 0)이면 드웰의 끝이 없으므로 즉시 반환하여 CPI 플롯을 그대로 통과시킨다.

○ 병합 게이트

- 거리 게이트 r_tol = 1.25·ΔR(`axis_range_step_m`), 속도 게이트 v_tol = 1.5·|Δv|(`axis_vel_step_mps`)이며, 비교 기준은 드웰의 현재 가중 평균 거리·속도이다. 게이트를 약 한 출력 셀로 좁게 둔 것은 분해된 표적(시나리오 4의 1.2 거리 셀 간격 쌍, 같은 거리의 도플러 분리 쌍)이 병합되지 않도록 하기 위함이다.

- 직전 CPI(cpi−1)에 갱신된 드웰만 성장할 수 있다. 같은 CPI의 플롯끼리는 정의상 서로 다른 표적이므로 병합하지 않고, 간격이 생기면 빔이 떠난 것으로 본다. 게이트를 만족하는 드웰이 여럿이면 거리차가 가장 작은 드웰을 택한다.

○ 가중 중심

- 가중치는 선형 SNR w = 10^(SNR/10)이다. 방위는 0°/360° 경계를 안전하게 처리하도록 단위벡터 성분을 가중 평균한 뒤 atan2로 되돌린다. 빔의 양방향 패턴에 걸친 전력가중 방위 중심은 고전적 빔 분할 추정기로, 빔폭의 일부 수준 정확도를 준다.

$$ R̂ = Σ w_i·R_i / Σ w_i,   v̂ = Σ w_i·v_i / Σ w_i

$$ θ̂ = atan2(Σ w_i·sin θ_i, Σ w_i·cos θ_i)   (0~360°로 정규화)

- 방출 플롯은 최대 가중 CPI 플롯(피크)의 사본에 R̂, v̂, θ̂, 합산 셀 수를 덮어쓰고 연관 트랙 번호를 0으로 한다. 따라서 시각, 진폭, SNR, 임계값, 거리·도플러 빈 색인, 모호 표시는 피크 CPI의 값이다.

○ 방출과 폐기

- 이번 CPI에 기여가 없는 열린 드웰 중 마지막 기여가 정확히 1 CPI 전이고 Σw > 0이면 방출한다. 그보다 오래된 드웰은 스캔 속도가 0을 거쳐 전환되어 병합이 생략된 기간의 잔존물이므로, 정지 지향 CPI로 이미 게시된 플롯을 다시 내보내지 않도록 방출 없이 폐기한다.

- 방출된 플롯으로 `e->detections[]`를 교체하고 SNR 순으로 정렬한다. 따라서 회전 시 C5는 빔이 표적을 지난 다음 CPI에 표적당 하나의 플롯을 받는다.

○ 성능 확인: T11(24 rpm, 빔폭 1.6°, CPI당 1.536° 회전, 4스캔)에서 표적당 스캔당 1개(4 플롯/4 스캔), 방위 오차 평균 0.15°, 최대 0.30°였다.

○ 제한·한계

- 방출 지연: 드웰 플롯은 마지막 기여 CPI의 다음 CPI에 방출되고 시각은 피크 CPI의 값이다. C5는 플롯의 `time_s`가 아니라 현재 CPI 시각으로 측정 갱신을 수행하므로(pwr_track.c:810-817, 856), 방출 지연만큼 측정 시각 편차가 생긴다(기본 CPI 길이 32/3000 s 단위).

- 드웰 표(512) 포화 시 새 CPI 플롯을 버리는 경로(pwr_cfar.c:1049)와 방출 수 상한(pwr_cfar.c:1078-1079)에서 잃는 플롯은 `stats.detections_dropped`에 집계되지 않는다.

- 같은 거리·속도 게이트 안에서 연속 CPI에 걸쳐 탐지되는 방위가 다른 두 표적은 하나의 드웰 플롯으로 병합된다. 방위 분해능은 빔폭 수준이다.

- 탐색은 플롯마다 드웰 표 전체(512개)를 선형 탐색하므로 CPI당 O(플롯 수×512)이다.

표: C43 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->detections[]`: 같은 CPI에 C42가 생성한 CPI 플롯(방위 = 빔 지향 방위)<br>○ `e->stats.cpi_count`: 현재 CPI 순번(갱신 전 값)<br>○ `e->dm.scan_period_s` > 0(회전 안테나)일 때만 동작<br>○ 축 간격 `axis_range_step_m`, `axis_vel_step_mps` |
| 오류, 예외처리 | ○ 정지 지향: 즉시 반환(통과)<br>○ 드웰 표 포화: 새 플롯 버림(통계 미집계)<br>○ 2 CPI 이상 끊긴 드웰: 방출 없이 폐기<br>○ Σw ≤ 0인 드웰: 방출하지 않음<br>○ `pwr_engine_reset()`이 드웰 표를 0으로 초기화 |
| 입력에 대한 응답 및 응답시간 | ○ CPI당 1회 동기 처리, 출력은 같은 CPI의 C5 입력<br>○ 드웰 플롯은 빔이 표적을 지난 다음 CPI에 방출(1 CPI 지연)<br>○ 연산량 O(플롯 수×512 + 512)<br>○ 처리 시간은 C42와 합산하여 `stats.t_cluster_ms`로 계측 |
| 메모리 사용 | ○ `e->dwell[]`: `PWR_DwellPlot` 512개, `e->dwell_emit[]`: `PWR_Detection` 512개, 모두 엔진 구조체 내장 고정 배열<br>○ 힙 할당 없음 |
| 데이터 전송방법 | ○ 엔진 구조체 공유 메모리 직접 접근(같은 스레드)<br>○ 결과를 `e->detections[]`에 덮어써서 C5와 C14에 전달 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ `proc_lock`을 보유한 작업자 스레드 또는 `pwr_engine_step()` 호출자 스레드에서 실행 |

##### 4.1.4.3.2 함수설명

표: C43 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_DwellPlot[512] | `e->dwell` | 열린 드웰 플롯 표 |
| ^^ | PWR_Detection | `peak` | 드웰 내 최대 가중 CPI 플롯 |
| ^^ | double | `peak_w`, `w_sum` | 피크 가중치, 가중치 합 |
| ^^ | double | `waz_e`, `waz_n` | 가중 방위 단위벡터 성분 Σw·sinθ, Σw·cosθ |
| ^^ | double | `wrange_sum`, `wvel_sum` | 가중 거리 합, 가중 속도 합 |
| ^^ | uint32_t | `cpi_count`, `last_cpi`, `cells` | 기여 CPI 수, 마지막 기여 CPI, 합산 셀 수 |
| ^^ | int32_t | `active` | 드웰 사용 중 표시 |
| ^^ | PWR_Detection[512] | `e->dwell_emit` | 방출 드웰 플롯 버퍼 |
| ^^ | const double | `r_tol`, `v_tol`(지역) | 거리 1.25·ΔR, 속도 1.5·Δv 게이트 |
| ^^ | const uint32_t | `cpi`(지역) | 현재 CPI 순번 |
| 함수 | void | `pwr_plots_dwell_merge()` | CPI 플롯의 드웰 병합과 닫힌 드웰 방출 |

###### 4.1.4.3.2.1 pwr_plots_dwell_merge()

표: pwr_plots_dwell_merge() 함수 내역 {kv w=16,84}
| 기능 | 회전 안테나에서 연속 CPI 플롯을 드웰 플롯으로 병합하고, 빔이 지나간 드웰을 전력가중 중심 플롯으로 방출하여 플롯 표를 교체 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_cfar.c |
| 입 력 | struct PWR_Engine* e — `detections[]`, `detection_count`, `stats.cpi_count`, `dm.scan_period_s`, `axis_range_step_m`, `axis_vel_step_mps`, `dwell[]` |
| 출 력 | 없음(void) — `e->dwell[]` 갱신, `e->detections[]`·`detection_count`를 방출 드웰 플롯으로 교체 |
| 처 리 | 1 `scan_period_s` ≤ 0이면 반환한다.<br>2 이번 CPI 플롯마다 다음을 수행한다.<br>  2.1 w = 10^(SNR/10), θ = 방위(rad)를 구한다.<br>  2.2 `last_cpi` = cpi−1인 활성 드웰 중 거리차 ≤ r_tol, 속도차 ≤ v_tol이고 거리차가 가장 작은 드웰을 찾는다.<br>  2.3 없으면 빈 슬롯을 0으로 초기화하여 새 드웰을 열고, 빈 슬롯이 없으면 플롯을 버린다.<br>  2.4 w, w·sinθ, w·cosθ, w·R, w·v, 셀 수, 기여 CPI 수를 누적하고 `last_cpi`를 cpi로 하며, w가 최대이면 피크 플롯을 갱신한다.<br>3 이번 CPI에 기여가 없는 활성 드웰마다 다음을 수행한다.<br>  3.1 간격이 정확히 1 CPI이고 Σw > 0이며 방출 수 < 512이면 피크 사본에 R̂, v̂, θ̂, 합산 셀 수를 기록하고 연관 번호를 0으로 하여 방출한다.<br>  3.2 드웰을 비활성화한다.<br>4 방출 플롯을 `e->detections[]`로 복사하고 `detection_count`를 방출 수로 한다.<br>5 `pwr_detections_sort()`로 SNR 순 정렬한다. |

CPI 순번은 `stats.cpi_count`를 32비트로 줄인 값이며, 간격 계산은 부호 없는 차로 수행한다. 엔진 초기화로 순번이 0으로 돌아가도 드웰 표가 함께 초기화되므로 잘못된 간격 판정이 생기지 않는다. 정렬 후의 플롯 순서는 C5의 연관·생성 순서에 그대로 반영된다.
