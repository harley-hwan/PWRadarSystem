### 4.1.2 C2 신호 모의 CSC(SIM)
C2 신호 모의 CSC는 PWRC CSCI 안에서 실제 레이다 수신기 전단을 대체하는 신호원이다. `pwr_waveform.c`는 LFM 송신 파형과 스펙트럼 등화 압축필터를 설계하고 그 성능을 실측하며, `pwr_sim.c`는 회전 안테나 감시 레이다의 CPI 단위 복소 기저대역 I/Q(열잡음, 잡음 재밍, 표적 반사신호, 송신 이클립싱)와 압축 영역 분산 클러터(해면, 육지, 강우)를 합성하고 표적 운동을 적분한다. 입력은 C15가 관리하는 표적 목록과 환경(`PWR_SimEnvironment`), C61이 검증·파생한 레이다 설정과 링크 예산 함수 `pwr_snr_single_pulse_db()`, C12가 계산한 보정 상수(σ_pc, STC 이득)이고, 출력은 CPI 데이터 큐브(D-PWR-IEIR-009)의 수신 큐브 `e->rx`와 압축 큐브 `e->pc`에 대한 기록이다. 설계의 공통 원칙은 세 가지이다. 첫째, 열잡음 분산을 복소 표본당 정확히 1.0으로 두어 모든 레벨을 SNR로 직접 표현한다. 둘째, 보정 상수는 가정하지 않고 생성한 필터에서 실측한다. 셋째, CPI 주기 경로에서는 동적 할당을 하지 않고, 잡음·표적과 클러터의 난수열을 분리하여 결정론적 재현성을 보장한다.
표: C2 CSC 구성 {w=15,13,16,22,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C21 파형·정합필터 생성 | D-PWR-SFR-004 | PWRadarCore/src/pwr_waveform.c | `PWR_Waveform` | LFM 처프 생성, 스펙트럼 등화 압축필터 설계, 잡음이득·부정합 손실·PSL·주엽폭 실측 |
| C22 표적 반사신호 모의 | D-PWR-SFR-005 | PWRadarCore/src/pwr_sim.c | `PWR_Pattern`, `PWR_TargetGeom`, `PWR_SimTarget`, `PWR_SimTargetState` | 열잡음·재밍·표적 반사신호 합성, 안테나 패턴·유효지구·다중경로·Swerling·확장 표적·모호성·이클립싱 모의 |
| C23 클러터 모의 | D-PWR-SFR-006 | PWRadarCore/src/pwr_sim.c | `PWR_Simulator`의 클러터 필드, `PWR_SimEnvironment` | 해면·육지·강우 레벨 프로파일, AR(1) 스펙트럼, K-분포 텍스처, 압축 영역 주입 |
| C24 표적 운동·모의기 상태 관리 | D-PWR-SFR-007 | PWRadarCore/src/pwr_sim.c, pwr_core.h | `PWR_Simulator`, `PWR_Rng` | 모의기 버퍼 할당·해제, 난수열·클러터·표적 상태 초기화, 가속·선회 기동 적분 |
#### 4.1.2.1 C21 파형·정합필터 생성 CSU(D-PWR-SFR-004)
##### 4.1.2.1.1 설계 제한사항
C21 CSU는 거리 압축에 쓰이는 송신 파형과 압축필터를 설계하여 엔진에 상주시키고, 후단 보정에 필요한 값을 실측한다. 알고리즘 설계 결정과 근거는 다음과 같다.
○ 송신 파형: 대역폭 B, 펄스폭 T_p의 선형 주파수 변조(LFM, 상향 처프)를 펄스 중심을 시간 원점으로 하여 표본화한다.
$$ s(t) = exp(j·π·K·t²),  K = B / T_p,  |t| ≤ T_p/2
$$ tx[m] = s((m − (N_tx − 1)/2) / f_s),  m = 0, 1, …, N_tx − 1,  N_tx = ⌊T_p·f_s + 0.5⌋ (최소 2)
기본값(B = 5 MHz, T_p = 20 µs, f_s = 6.25 MHz)에서 시간대역폭적은 100, N_tx는 125이다.
○ 주파수 영역 상관: 압축을 주파수 영역 상관으로 수행하므로 출력 표본 번호가 곧 반사파 지연(표본)과 같다. 따라서 거리 빈 i의 거리 r(i) = r_first + i·Δr에는 군지연 보정이 필요 없고, C31·C4·C5 어디에도 거리 오프셋 보정 코드가 없다.
○ 스펙트럼 등화 가중: 시간영역 레플리카에 창을 곱하는 대신 주파수 영역에서 등화와 가중을 함께 적용한다.
$$ H(f) = conj(TX(f))·W(f) / (|TX(f)|² + ε),  ε = 0.02·max_f |TX(f)|²
시간영역 테이퍼는 처프 전 구간에서 시간과 주파수를 대응시키는 정상위상 근사에 의존하며, 그 오차는 1/√(T_p·B)로만 줄어든다. 감시 레이다의 전형적인 시간대역폭적 100 수준에서는 LFM 스펙트럼의 Fresnel 리플이 ±T_p 전 구간에 약 −40 dBc의 평탄한 쌍 에코 받침대를 남기며, 이는 선택한 테이퍼가 약속하는 부엽보다 훨씬 높아 대형 선박의 양쪽 비압축 펄스 길이 거리에 유령 탐지를 만든다. 스펙트럼 크기를 등화하면 리플이 제거되어 설계 부엽레벨이 그대로 달성된다. ε(`PWR_EQ_EPSILON` = 0.02, 최대 송신 스펙트럼 전력 대비)은 등화 동적범위와 그에 따른 잡음 증폭의 상한이며, 소스 설계 근거상 대역 내 리플을 15 dB 이상 평탄화하면서 부정합 손실을 약 0.1 dB 수준으로 묶도록 선택된 값이다.
○ 테이퍼 원형 보간: W(f)는 `cfg.range_window` 종류의 창을 2048점(`PWR_TAPER_POINTS`) 원형으로 생성한 뒤 정규화 주파수 u = 2f/B ∈ [−1, 1]에서 선형 보간하여 얻는다. 표본화율이 대역폭보다 높으므로(기본 1.25배) |f| > B/2인 대역 밖 FFT 빈은 W = 0, 곧 H = 0이 되어 대역 밖 잡음이 차단된다. 창 원형 길이를 FFT 길이와 분리한 것은 처리 격자에 따라 FFT 길이가 바뀌어도 테이퍼의 모양이 동일하게 유지되도록 하기 위함이다.
○ 단위 첨두 정규화: 송신 처프 자신을 필터에 통과시킨 압축 응답의 영지연 표본 크기 g_sig = |IFFT(TX·H)[0]|로 H를 나누어, 진폭 1인 반사파가 압축 후 첨두 1을 내도록 한다. 이 정규화가 있어야 시뮬레이터가 "압축 후 첨두 SNR = S"인 표적을 진폭 √S·σ_pc로 주입할 수 있다.
○ 잡음이득 실측: 순방향 FFT는 비정규화, 역방향 FFT는 1/N 정규화이므로 파스발 관계로 단위분산 백색 입력에 대한 출력 잡음 진폭을 정확히 구한다.
$$ σ_pc = noise_gain = √( (1/N_fft)·Σ_k |H[k]|² )
C12가 이 값을 σ_pc로 채택하므로 C22·C23의 주입 진폭과 C3의 dB 보정이 모두 이 실측값을 공유한다.
○ 부정합 손실: 같은 테이퍼로 가중한 이상적 정합필터의 잡음이득 √(ENBW/N_tx)를 기준으로 등화 비용을 dB로 보고한다.
$$ L_mm = 20·log10( σ_pc / √(ENBW_W / N_tx) ),  ENBW_W = N_w·Σw² / (Σw)²
○ 압축 응답 측정: 정규화된 필터로 압축 응답 y를 다시 계산한다. 지연 1부터 바깥으로 나아가며 응답이 처음 다시 커지는 지연 n0을 첫 영점으로 보고, [n0, N_fft − n0) 구간의 최대 크기를 첨두 부엽으로 취한다. 주엽폭은 응답이 첨두의 0.70794578배(−3 dB) 아래로 처음 떨어지는 지연 i에 대해 2i(출력 표본)로 정한다.
$$ PSL = 20·log10( max_{n0 ≤ i < N_fft − n0} |y[i]| / |y[0]| )   (부엽이 없으면 −120 dB)
측정값(PSL, 주엽폭, 부정합 손실)은 엔진 생성 시와 재구성 시 진단 로그(D-PWR-IEIR-010)로 출력되어, 테이퍼를 바꾼 결과를 운용자가 즉시 확인할 수 있다.
제한사항과 특이 특성은 다음과 같다.
- 파형은 LFM 상향 처프 하나로 고정되며, 비선형 FM, 위상 부호, 펄스 간 파형 다양화는 다루지 않는다.
- 측정값은 정수 표본 지연·영도플러 반사파 기준이다. LFM의 거리-도플러 결합, 분수 지연과 거리 데시메이션에 따른 straddle 손실은 측정값에 포함되지 않는다.
- 주엽폭은 고속시간 출력 표본 단위의 짝수 정수로 양자화된다. 거리 데시메이션 간격이 1보다 크면 거리 빈 단위 폭과 다르다.
- 등화 필터의 임펄스 응답은 N_tx보다 길고 비인과 꼬리를 가지므로, 원형 상관의 감김은 C61의 `pwr_config_derive()`가 FFT 길이를 "표시 창 + 펄스 1개 + 영채움 펄스 2개" 이상으로 정하는 것에 의존한다. 이 함수 자체는 N_tx < N_fft만 검사한다.
- 처프와 필터 스펙트럼은 단정밀도(`pwr_real` = float)로 저장되고, 설계 중간 계산은 배정밀도로 수행한다.
- 인자 `dm`(`PWR_DerivedMetrics`)은 NULL 검사에만 쓰이고 계산에는 쓰이지 않는다.
※ 알려진 제한사항(기준선 v1.0.0): 경량 재구성 중 파형 재생성이 실패하면(현실적으로 메모리 부족) 파형이 해제된 채 엔진이 `PWR_RUN_FAULTED`가 된다. 그러나 `pwr_engine_start()`(pwr_engine.c 1049~1060행)와 `pwr_engine_step()`(1121~1135행)은 이 상태를 검사하지 않으므로, 이후 CPI 처리에서 C31이 해제된 `mf_spectrum`을 참조할 수 있다(pwr_chain.c 53행).
입력·출력·지역 데이터는 다음과 같다. 입력은 `cfg->sample_rate_hz`, `cfg->pulse_width_s`, `cfg->bandwidth_hz`, `cfg->range_window`와 고속시간 FFT 계획 `fast_plan`(길이 N_fft)이다. 출력은 `PWR_Waveform`의 `tx`, `mf_spectrum`, `range_window`, `n_tx`, `n_fft`, `n_win`, `noise_gain`, `mismatch_loss_db`, `sidelobe_db`, `mainlobe_bins`이다. 지역 데이터는 송신 스펙트럼 `txs`[N_fft], 작업 버퍼 `tmp`[N_fft](함수 안에서 할당·해제), 처프율 K, 최대 스펙트럼 전력, ε, g_sig, Σ|H|²이다.
표: C21 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `pwr_config_validate()`를 통과한 설정: f_s ≥ B, N_tx ≥ 2, PRI 표본 수 ≥ N_tx + 4<br>○ `fast_plan->n`은 2의 거듭제곱이며 N_tx보다 커야 함<br>○ `range_window`는 0 ~ `PWR_WIN_COUNT`−1(설정 제한 단계에서 보장) |
| 오류, 예외처리 | ○ 인자 NULL → `PWR_ERR_NULL_POINTER`<br>○ N_tx ≥ N_fft → `PWR_ERR_INVALID_ARGUMENT`<br>○ 버퍼 할당 실패 → `PWR_ERR_OUT_OF_MEMORY`<br>○ 창 생성 실패 → `PWR_ERR_INVALID_ARGUMENT`<br>○ 압축 첨두 g_sig가 0 이하 또는 NaN → `PWR_ERR_NUMERIC`<br>○ 모든 실패 경로에서 임시 버퍼를 해제하고 `pwr_waveform_release()`로 파형을 초기화(noise_gain = 1.0)함. 호출자는 "waveform construction failed"를 기록하며 재구성 경로에서는 엔진을 `PWR_RUN_FAULTED`로 전환 |
| 입력에 대한 응답 및 응답시간 | ○ 동기 호출, 반환 시점에 필터와 측정값이 모두 확정됨<br>○ 연산량: 길이 N_fft의 FFT 3회(순방향 1, 역방향 2)와 O(N_fft) 반복 몇 회 → O(N_fft·log N_fft)<br>○ 엔진 생성·재구성 시에만 실행되어 CPI 실시간 예산에 포함되지 않음. 실행 중에는 호출자가 `proc_lock`을 보유하므로 작업자의 CPI 처리가 1회 지연될 수 있음 |
| 메모리 사용 | ○ 상주: `tx` N_tx×8 B, `mf_spectrum` N_fft×8 B, `range_window` 2048×4 B<br>○ 일시: `txs`, `tmp` 각 N_fft×8 B(반환 전 해제)<br>○ 기본 형상(N_tx = 125, N_fft = 2048): 상주 약 25 KiB, 일시 32 KiB. 모두 `PWR_ALLOC_ARRAY`(64 B 정렬, 0 초기화) |
| 데이터 전송방법 | ○ 엔진 구조체에 내장된 `e->wf`를 참조 전달하며, 같은 `proc_lock` 문맥에서 소비자가 직접 읽음<br>○ C31: `mf_spectrum`, C12: `noise_gain` → `sigma_pc`, C22: `n_tx`(처프 재합성), C23: `n_tx`(이클립싱 경계)<br>○ 측정값은 진단 로그 콜백(D-PWR-IEIR-010)으로 보고 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ `pwr_engine_create()` 또는 `pwr_engine_reconfigure()` 호출자 스레드에서 `proc_lock` 보유 하에 실행되므로 작업자 스레드와 동시에 실행되지 않음 |
##### 4.1.2.1.2 함수설명
아래 표는 C21 CSU의 주요 자료와 귀속 함수 전체이다.
표: C21 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Waveform | e->wf | 송신 파형·압축필터·실측 지표 묶음(엔진 내장) |
| ^^ | PWR_Complex* | wf->tx | [N_tx] 복소 기저대역 LFM 처프 |
| ^^ | PWR_Complex* | wf->mf_spectrum | [N_fft] 등화·가중·정규화된 압축필터 스펙트럼 |
| ^^ | pwr_real* | wf->range_window | [2048] 스펙트럼 테이퍼 원형 |
| ^^ | uint32_t | wf->n_tx, wf->n_fft, wf->n_win | 펄스 표본 수, 고속시간 FFT 길이, 테이퍼 원형 길이 |
| ^^ | double | wf->noise_gain | 단위분산 백색 입력에 대한 진폭 이득(σ_pc) |
| ^^ | double | wf->mismatch_loss_db | 이상 정합필터 대비 SNR 손실 [dB] |
| ^^ | double | wf->sidelobe_db | 실측 첨두 부엽레벨 [dB] |
| ^^ | double | wf->mainlobe_bins | 실측 −3 dB 주엽폭 [출력 표본] |
| ^^ | #define(실수) | PWR_EQ_EPSILON | 등화 하한 비율 0.02(최대 송신 스펙트럼 전력 대비) |
| ^^ | #define(정수) | PWR_TAPER_POINTS | 테이퍼 원형 길이 2048 |
| 함수 | static double | pwr_taper_at() | 테이퍼 원형을 u ∈ [−1, 1]에서 선형 보간 |
| ^^ | PWR_Status | pwr_waveform_build() | 처프·압축필터 생성 및 성능 지표 실측 |
| ^^ | void | pwr_waveform_release() | 파형 버퍼 해제 및 지표 초기화 |
###### 4.1.2.1.2.1 pwr_waveform_build()
표: pwr_waveform_build() 함수 내역 {kv w=16,84}
| 기능 | LFM 송신 처프와 스펙트럼 등화·가중 압축필터를 생성하고, 단위 첨두로 정규화한 뒤 잡음이득·부정합 손실·PSL·주엽폭을 실측 |
| 모함수명 | pwr_engine_alloc_buffers(), pwr_engine_reconfigure() |
| 소스파일명 | PWRadarCore/src/pwr_waveform.c |
| 입 력 | PWR_Waveform* wf(출력 대상), const PWR_RadarConfig* cfg(B, T_p, f_s, range_window), const PWR_DerivedMetrics* dm(NULL 검사용), const PWR_FftPlan* fast_plan(길이 N_fft) |
| 출 력 | PWR_Status — `PWR_STATUS_OK` 또는 오류 코드. 성공 시 wf의 tx, mf_spectrum, range_window, n_tx, n_fft, n_win, noise_gain, mismatch_loss_db, sidelobe_db, mainlobe_bins 확정 |
| 처 리 | 1 인자를 검사하고 기존 파형을 해제한다.<br>2 N_tx = ⌊T_p·f_s + 0.5⌋(최소 2)를 구하고 N_tx ≥ N_fft이면 오류를 반환한다.<br>3 tx[N_tx], range_window[2048], mf_spectrum[N_fft]와 임시 txs·tmp[N_fft]를 할당한다.<br>4 처프 tx[m] = exp(jπK·t²), t = (m − (N_tx−1)/2)/f_s를 생성한다.<br>5 2048점 테이퍼 원형을 생성한다.<br>6 tx를 영채움하여 FFT한 송신 스펙트럼 txs와 최대 전력을 구하고 ε = 0.02·max(최대 전력, 1e−30)으로 정한다.<br>7 각 FFT 빈의 부호 있는 주파수 f로 u = 2f/B를 구해 W를 보간하고, H = conj(TX)·W/(\|TX\|² + ε)(W ≤ 0이면 0)를 만든다.<br>8 TX·H를 역FFT하여 영지연 크기 g_sig를 구하고 g_sig ≤ 0이면 `PWR_ERR_NUMERIC`을 반환, 아니면 H를 1/g_sig로 정규화한다.<br>9 noise_gain = √(Σ\|H\|²/N_fft)와 부정합 손실 20·log10(noise_gain/√(ENBW/N_tx))를 계산한다.<br>10 압축 응답을 다시 계산하여 첫 영점 이후 최대 부엽으로 PSL을, −3 dB 하강 지연 i로 주엽폭 2i를 구한다.<br>11 임시 버퍼를 해제하고 `PWR_STATUS_OK`를 반환한다. |
이 함수의 핵심은 필터 설계와 보정 상수 산출을 한곳에 묶은 점이다. 단계 8의 정규화로 "진폭 1 반사파 → 압축 첨두 1"이 성립하고, 단계 9의 파스발 계산으로 같은 필터가 백색잡음에 가하는 진폭 이득이 정확히 구해지므로, 표적 주입(C22), 클러터 주입(C23), dB 보정(C12·C33)이 서로 독립적으로 가정한 값을 쓰지 않는다. 단계 10의 첫 영점 탐색은 단조 감소가 끝나는 첫 지점을 영점으로 보므로, 주엽 안에 국소 리플이 있는 응답에서는 영점이 앞당겨져 PSL이 주엽 어깨를 포함하여 비관적으로 보고될 수 있다. 주엽폭 탐색은 N_fft/2까지 −3 dB 하강점이 없으면 초기값 1.0을 유지한다.
###### 4.1.2.1.2.2 pwr_taper_at()
표: pwr_taper_at() 함수 내역 {kv w=16,84}
| 기능 | 길이 n의 테이퍼 원형을 정규화 주파수 u ∈ [−1, 1]에서 선형 보간하여 가중값을 반환 |
| 모함수명 | pwr_waveform_build() |
| 소스파일명 | PWRadarCore/src/pwr_waveform.c |
| 입 력 | const pwr_real* w(원형), uint32_t n(원형 길이), double u(정규화 주파수 2f/B) |
| 출 력 | double — 보간된 가중값(대역 밖이면 0.0) |
| 처 리 | 1 u < −1 또는 u > 1이면 0.0을 반환한다.<br>2 x = 0.5·(u + 1)·(n − 1), i0 = ⌊x⌋를 구한다.<br>3 i0 ≥ n − 1이면 w[n−1]을 반환한다.<br>4 (1 − fr)·w[i0] + fr·w[i0+1], fr = x − i0를 반환한다. |
대역 경계(u = ±1)에서도 원형의 끝값을 그대로 쓰므로, 창 함수의 끝값이 0이 아닌 종류(예: 사각, Hamming)는 대역 끝까지 가중이 유지되고 대역 밖에서 계단식으로 0이 된다.
###### 4.1.2.1.2.3 pwr_waveform_release()
표: pwr_waveform_release() 함수 내역 {kv w=16,84}
| 기능 | 파형 버퍼를 해제하고 크기·측정값을 초기 상태로 되돌림 |
| 모함수명 | pwr_waveform_build(), pwr_engine_free_buffers() |
| 소스파일명 | PWRadarCore/src/pwr_waveform.c |
| 입 력 | PWR_Waveform* wf |
| 출 력 | 없음(void) — 포인터 NULL, n_tx·n_fft·n_win = 0, noise_gain = 1.0, 나머지 지표 0 |
| 처 리 | 1 wf가 NULL이면 복귀한다.<br>2 tx, mf_spectrum, range_window를 해제하고 NULL로 둔다.<br>3 크기 필드를 0, noise_gain을 1.0, mismatch_loss_db·sidelobe_db·mainlobe_bins를 0으로 둔다. |
noise_gain을 1.0으로 되돌리는 것은 파형이 없는 상태에서 보정 계산이 0으로 나누지 않게 하는 방어값이다.
#### 4.1.2.2 C22 표적 반사신호 모의 CSU(D-PWR-SFR-005)
##### 4.1.2.2.1 설계 제한사항
C22 CSU는 CPI마다 수신 큐브 `e->rx`를 새로 합성한다. 설계 결정과 근거는 다음과 같다.
○ SNR 정규화: 열잡음은 복소 표본당 분산 1.0(I·Q 각 0.5)의 원형 복소 가우시안으로 주입한다. 압축필터가 단위 첨두로 정규화되어 있고 압축 후 잡음 진폭이 σ_pc이므로, 압축 후 단일 펄스 SNR이 S가 되어야 하는 표적은 표본당 진폭 A로 주입한다.
$$ A = √S · σ_pc
○ 레이다 방정식: S는 C61의 `pwr_snr_single_pulse_db()`가 주는 에너지형 레이다 방정식 값이다. 정합필터 이후의 단일 펄스 SNR은 수신 대역폭이 아니라 송신 에너지 P_t·T_p에 의해 정해지므로 대역폭 항이 없다.
$$ S = P_t·T_p·G_t·G_r·λ²·σ / ( (4π)³·R⁴·k·T_0·F·L )
여기에 고각 패턴과 수평선 음영을 왕복으로 반영하고, Swerling 진폭 인자, 다중경로 인자, STC 이득을 곱한다(RCS 하한 1e−6 m², 로그 인수 하한 1e−30).
$$ S_dB ← S_dB + 20·log10 G_el(θ_el) + 20·log10 F_sh,   A = √S·σ_pc·a_sw·F_mp²·g_STC(R)
이 정규화 때문에 거리 테이퍼의 ENBW 손실과 등화 부정합 손실은 표적 SNR에 따로 부과되지 않는다. 레이다 방정식의 S가 곧 압축 후 첨두 SNR로 정의되므로, 그 손실을 반영하려면 `system_loss_db`에 포함해야 한다.
○ 안테나 방위·고각 패턴(단방향 전력): 주엽은 가우시안으로, 설정 부엽레벨 g_SL에 도달하는 지점부터는 그 점에 고정된 1/θ² 포락선으로 이어 붙인다.
$$ G(θ)/G_0 = exp(−2.7726·(θ/θ_3dB)²),   |θ|/θ_3dB ≤ u_k
$$ G(θ)/G_0 = g_SL·(u_k·θ_3dB/θ)²,   |θ|/θ_3dB > u_k,   u_k = √( ln(1/g_SL) / 2.7726 )
2.7726 = 4·ln 2이므로 θ = θ_3dB/2에서 정확히 −3 dB이고, 기본 부엽레벨 −45 dB에서 교차점 u_k는 약 1.93 빔폭이다. 평탄한 부엽 바닥을 쓰면 재머가 5°에서나 180°에서나 같은 응답을 갖고 큰 근거리 표적 주위에 균일한 부엽 플롯 고리가 생기므로, 실제 개구면의 부엽 첨두가 따르는 1/θ² 감쇠를 택하였다. 교차점을 부엽레벨로부터 계산하므로 두 구간이 정확히 만나 패턴이 연속이다.
○ 고각 cosecant² 충전: 고각 패턴은 기울기(tilt)를 중심으로 같은 가우시안을 쓰되, 충전 상한 θ_f가 상단 −3 dB 경계 θ_e = tilt + θ_el/2보다 크고 θ_e > 0.25°이면 θ_e 위에서 다음 식을 쓴다.
$$ G(θ) = 0.5·( sin θ_e / sin θ )²,   θ_e < θ ≤ θ_f
$$ G(θ) = 0.5·( sin θ_e / sin θ_f )²·exp(−2.7726·((θ − θ_f)/θ_el)²),   θ > θ_f
일정 고도 h의 표적은 sin θ ≈ h/R이므로 G가 R²로, 왕복 G²가 R⁴로 커져 레이다 방정식의 G²/R⁴가 일정해진다. 이것이 감시 안테나를 이렇게 성형하는 이유이며 자체시험 T16이 이를 검증한다. 기본값은 기울기 0°, 충전 없음이다.
○ CPI 내 빔 스윕: 안테나는 한 CPI 동안 정지해 있지 않다(기본 형상에서 CPI당 약 1.54° 회전, 빔폭 1.6°). 따라서 방위 패턴은 펄스마다 그 펄스의 조준선에서 다시 계산하고, `beam_azimuth_deg`는 스윕의 중앙으로 둔다.
$$ Δ = 360°·T_CPI / T_scan,   az_p = az_c − Δ/2 + p·Δ/(N_p − 1)
이 진폭 변조가 드웰 중심 추정의 빔 분할과 표적 도플러 응답의 스캔 변조 확장을 만든다. 고각 패턴은 CPI 동안 고정한다. 단방향 전력 패턴 G_az는 왕복 진폭 인자와 같으므로 펄스 진폭에 그대로 곱한다.
○ 유효지구 기하: 모든 높이에서 지구 팽창량을 빼서 곡면 문제를 평면 문제로 바꾼다(평면지구 등가 변환).
$$ h′ = h − d²/(2·k·a),   a = 6 371 000 m,   k = refraction_k(0.1 이하이면 4/3)
$$ R_s = √( d² + (h′ − h_a)² ),   θ_el = atan2(h′ − h_a, d),   Ṙ = (x·v_x + y·v_y + Δz·v_z) / R_s
기본 24 km 전시 끝에서 팽창량은 약 34 m에 이르러, 보정이 없으면 고각과 다중경로 경로차가 모두 틀어진다. 거리변화율은 발사 조건이 아니라 전파된 현재 속도로 계산한다.
○ 수평선과 회절 음영: 보정만으로는 수평선 아래 표적이 가려지지 않으므로, 매끈한 구면 수평선 d_h를 구하고 그 너머에 경험적 음영을 적용한다.
$$ d_h = √(2·k·a·h_a) + √(2·k·a·h_t),   F_sh = exp(−23·(d − d_h)/d_h)  (d > d_h)
F_sh는 단방향 전력 인자이며 왕복으로 두 번 부과된다(20·log10). 수평선을 10 % 넘으면 왕복 약 −20 dB, 20 % 넘으면 약 −40 dB이다. 회절 계산이 아닌 경험식이지만, 평면지구처럼 수평선 아래 표적을 전력 그대로 보는 것보다 실제에 훨씬 가깝다(자체시험 T15: 안테나 25 m, 표적 5 m에서 수평선 약 29.8 km). 두 높이가 모두 지표여서 d_h ≤ 1 m이면 "수평선 미모델링"으로 보고 음영을 적용하지 않는다.
○ 다중경로: `enable_multipath`가 켜지고 고각 10° 미만, 안테나·표적 높이가 각각 0.1 m를 넘으면 해면 반사파와의 간섭을 적용한다.
$$ Δφ = 4π·h_a·max(h′, 0) / (λ·R_s),   F_mp = |1 + ρ_s·exp(j·Δφ)|,   ρ_s = −0.9,   0 ≤ F_mp ≤ 2
경로차는 원래 고도가 아닌 유효 높이 h′로 계산한다. 17 km 거리의 3 km 고도 표적에서 팽창량은 17 m에 불과하지만 경로차 위상 자체가 수백 라디안에 이르므로, 기하와 다중경로가 서로 다른 높이를 쓰면 로빙 패턴의 위치가 어긋나기 때문이다. 단국 레이다는 간섭 패턴을 왕복 통과하므로 수신 전력에 F⁴, 진폭에 F²를 곱한다.
○ Swerling 변동: 아래 표와 같이 단위 평균 전력 변동의 제곱근을 진폭 인자로 쓴다. 스캔 간 모형은 모의 시각이 다음 갱신 시각을 지나면 다시 뽑고 다음 갱신을 t + max(T_scan, 0.1 s)로 둔다. 펄스 간 모형은 펄스마다 다시 뽑으며 한 펄스 안의 모든 산란점이 같은 값을 공유한다.
표: C22 Swerling 변동 모형 {w=12,20,34,34}
| 모형 | 갱신 주기 | 전력 분포(단위 평균) | 진폭 인자 a_sw |
|---|---|---|---|
| 0 | 스캔당(값 1 유지) | 변동 없음 | 1 |
| 1 | 스캔당 | 지수분포(레일리 진폭) | √E, E ~ Exp(1) |
| 2 | 펄스당 | 지수분포(레일리 진폭) | √E, E ~ Exp(1) |
| 3 | 스캔당 | 자유도 4 카이제곱 / 4 | √((E₁ + E₂)/2) |
| 4 | 펄스당 | 자유도 4 카이제곱 / 4 | √((E₁ + E₂)/2) |
○ 지연·도플러·위상: 지연(표본), 펄스당 지연 변화(거리 이동), 도플러, 반송파 위상을 다음과 같이 둔다. `enable_range_ambiguity`가 켜지면 τ₀를 PRI 표본 수 N_s로 나눈 나머지로 접어 2차 이상 왕복 반사파를 모의한다.
$$ τ₀ = 2·R_s·f_s / c,   τ̇ = 2·Ṙ·f_s·T_PRI / c,   f_d = −2·Ṙ / λ,   φ₀ = −4π·R_s / λ
$$ τ_p = τ₀ + τ̇·p,   φ_p = φ₀ + 2π·f_d·T_PRI·p
○ 정확한 분수지연 처프 주입: 지연된 처프를 보간하지 않고, 표본 n에서 오프셋 u = n − τ의 해석적 위상을 직접 계산한다. 보간 오차가 없으므로 지연 분해능에 제한이 없다.
$$ x_p[n] += a_p·exp( j·(φ_p − 4π·Δr_s/λ) )·exp( j·π·K·((n − τ_s − (N_tx − 1)/2)/f_s)² ),   ⌈τ_s⌉ ≤ n ≤ ⌊τ_s + N_tx − 1⌋
○ 확장 표적: 길이 L > 0이고 산란점 수가 2 이상이면 N = min(scatterers, 32)개의 산란 중심을 몸체 축을 따라 균일하게 배치하고(몸체 축은 현재 수평 속도 방향이며, 수평 속력이 1e−6 m/s 이하인 정지 표적은 북쪽 +y로 둔다), 각 산란점에 자기 지연과 자기 반송파 위상을 준다. 몸체 축의 시선 투영 성분 ĥ·û가 거리 방향 확장을 정한다(정측면이면 거의 0, 선수 방향이면 전체 길이).
$$ Δr_s = ( s/(N − 1) − 0.5 )·L·(ĥ·û),   τ_s = τ_p + 2·Δr_s·f_s / c,   a_p ← a_p / √N
이 방식으로 표적이 여러 거리 셀을 차지하고, 자세 변화에 따라 산란점들이 간섭하여 자세 의존 변동과 글린트가 별도 모형 없이 기하에서 생긴다(자체시험 T19).
○ 잡음 재밍: 재머는 연속 잡음이므로 CPI 중심이 아니라 각 펄스의 조준선에서 본 단방향 방위 패턴으로 반영한다. 이것이 재밍 스트로브의 방위 윤곽을 만든다.
$$ σ²_p = 1.0 + 10^(JNR/10)·β_J·G_az( θ_J − az_p ),   0 ≤ β_J ≤ 1   (열잡음이 꺼져 있으면 1.0 항 제외)
○ 송신 이클립싱: `enable_eclipsing`이 켜지면 잡음·반사파를 모두 더한 뒤 각 펄스의 첫 min(N_tx, N_s) 표본을 0으로 만들어 송신 중 수신기 차단을 모의한다.
○ 합성 창: 잡음과 반사파는 `e->fast_copy` 표본까지만 합성한다. 그 너머의 표본은 압축기가 읽지 않으므로 합성 비용을 줄이기 위함이다.
제한사항과 특이 특성은 다음과 같다.
- 정지-이동 근사: 반송파 위상은 한 펄스 안에서 일정하며, 펄스 내 도플러(LFM 거리-도플러 결합)는 모의하지 않는다. CPI 안의 표적 운동은 거리 이동 τ̇와 도플러 위상 진행으로만 반영되고, 방위 이동과 상태 전진은 CPI 경계(C24)에서만 일어난다.
- 안테나 패턴은 매끈한 포락선이다. 개별 부엽 첨두, 영점, 후엽이 없으므로 부엽 "레벨" 논의는 가능하지만 부엽 차단(SLB)이나 부엽 상쇄(SLC) 평가에는 쓸 수 없다. 충전 상한 위쪽은 가우시안 감쇠만 적용되어 부엽 포락선 하한이 없다.
- 다중경로 반사계수는 −0.9로 고정되어 해상상태, 입사각, 편파, 발산 인자, 표면 거칠기에 따라 변하지 않는다.
- 재밍에는 고각 패턴을 적용하지 않으며(재머가 고각 주축에 있다고 가정), 재밍은 백색 연속 잡음만 다룬다.
- 거리 모호성 접힘 시 PRI 끝에 걸친 반사파 꼬리는 다음 PRI 앞쪽으로 감기지 않고 합성 창 끝에서 잘린다. 모호성 모의가 꺼져 있으면 합성 창 밖 반사파는 접히지 않고 버려진다.
- 확장 표적의 평균 RCS는 산란점 간 상대 위상이 고르게 분포할 때만 보존된다. 시선 투영 ĥ·û가 0에 가까운 정측면 자세에서는 모든 산란점이 같은 지연·위상으로 동상 합산되어 수신 전력이 최대 N배(10·log10 N dB)까지 커진다.
- 컬링 임계: CPI 중심의 양방향 패턴이 1.0e−16 미만이거나 진폭×중심 방위이득이 1.0e−9 이하이면 그 표적은 해당 CPI에서 계산하지 않는다(부엽 바닥의 양방향 값 1.0e−9보다 충분히 낮게 둔 값).
- 수신기 포화, ADC 양자화, I/Q 불균형, 위상잡음은 모의하지 않는다.
※ 알려진 제한사항(기준선 v1.0.0): 펄스 간 모형(Swerling 2·4)에서도 진폭에 `st->amp_scale`을 곱하지만(pwr_sim.c 649행) 이 값은 스캔 간 모형일 때만 갱신된다(603~610행). 공개 API `pwr_engine_target_update()`로 Swerling 1·3 표적을 2·4로 바꾸면 마지막 스캔 간 추첨값이 리셋 전까지 고정 배율로 남는다. 콘솔(UI)은 표적 추가만 사용하므로 이 경로를 쓰지 않는다.
※ 다중경로 스위치가 시나리오 전환 후 해제되지 않는 문제는 C62 CSU의 알려진 제한사항이다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->cfg`(RF·안테나·스캔 설정), `e->dm`(λ, T_CPI, T_scan), `e->sim.targets`/`state`/`env`/`rng`, `e->wf.n_tx`, `e->sigma_pc`, `e->beam_azimuth_deg`, `e->scenario_time_s`, `e->fast_copy`, `e->n_pulses`, `e->n_samples`, `pwr_stc_gain_at()`이다. 출력은 `e->rx`[N_p×N_s]와 표적 상태의 `active`, `amp_scale`, `next_scan_update_s`이다. 지역 데이터는 `PWR_Pattern pat`, `PWR_TargetGeom g`, 잡음·재밍 분산, 스윕 시작각과 펄스당 각 증분이다.
표: C22 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->rx`가 할당되어 있고 N_tx ≥ 2, `fast_copy` ≤ N_s<br>○ 설정은 검증·제한을 통과한 값(부엽레벨 −80 ~ −10 dB, 빔폭 방위 0.2 ~ 30°, 고각 0.5 ~ 90°, 회전수 0 ~ 120 rpm 등)<br>○ 표적 수 ≤ `PWR_MAX_SIM_TARGETS`(64), 산란점 수는 `PWR_MAX_SCATTERERS`(32)로 제한 |
| 오류, 예외처리 | ○ `e->rx`가 NULL이면 즉시 복귀<br>○ 비활성·미등장·수명 만료 표적은 active = 0으로 두고 건너뜀<br>○ 경사거리 ≤ 1 m, 양방향 패턴 < 1.0e−16, 진폭×중심 방위이득 ≤ 1.0e−9인 표적은 건너뜀<br>○ 반사파 표본 범위를 [0, fast_copy−1]로 절단<br>○ 잡음 분산이 0인 펄스 행은 이전 CPI 잔상 방지를 위해 0으로 지움<br>○ 반환값 없음(void) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회, `pwr_engine_process_cpi()`의 첫 단계로 동기 실행<br>○ 연산량: 잡음 O(N_p·fast_copy) + 반사파 O(N_표적·N_p·N_산란점·N_tx)<br>○ 소요시간은 `stats.t_simulate_ms`(EWMA, α = 0.1)로 계측되며, CPI 전체가 T_CPI(기본 10.67 ms) 안에 끝나야 실시간(`stats.load_factor` < 1) |
| 메모리 사용 | ○ 동적 할당 없음. 지역 구조체만 스택 사용<br>○ 출력 `e->rx`: N_p×N_s×8 B(기본 32×2083 → 약 521 KiB)<br>○ 표적 정의·상태는 엔진 구조체 내장 정적 배열(64개) |
| 데이터 전송방법 | ○ CPI 데이터 큐브(D-PWR-IEIR-009): `e->rx`에 기록하고 같은 스레드에서 이어지는 C31이 읽음<br>○ 표적 목록은 C15 공개 API(D-PWR-IEIR-001)가 `proc_lock` 아래 갱신, 환경은 설정 우편함(D-PWR-IEIR-007)으로 CPI 경계에 반영 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트·신호 처리기를 사용하지 않음<br>○ 작업자 스레드(또는 `pwr_engine_step()` 호출자) 문맥에서 `proc_lock` 보유 하에 실행되므로, 다른 스레드의 표적 편집은 `pwr_engine_lock_proc_fair()`로 직렬화되어 CPI 도중에 끼어들지 않음 |
##### 4.1.2.2.2 함수설명
아래 표는 C22 CSU의 주요 자료와 귀속 함수 전체이다.
표: C22 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Pattern(static 구조체) | pat.floor, pat.knee_bw | 부엽 포락선 기준 전력, 가우시안-포락선 교차점(빔폭 단위) |
| ^^ | PWR_TargetGeom | g | 경사·지상거리, 방위, 고각, 거리변화율, 수평선 거리, 음영 인자, 유효 높이 |
| ^^ | PWR_SimTarget[64] | e->sim.targets | 표적 정의(위치·속도·RCS·Swerling·기동·길이·산란점 수·수명) |
| ^^ | PWR_SimTargetState[64] | e->sim.state | 전파된 위치·속도와 amp_scale, next_scan_update_s, active |
| ^^ | PWR_SimEnvironment | e->sim.env | 열잡음·재밍·다중경로·이클립싱·모호성 스위치, 재머 방위·JNR·대역 비율, refraction_k |
| ^^ | PWR_Rng | e->sim.rng | 잡음·Swerling용 PCG32 난수열 |
| ^^ | #define(실수) | PWR_SEA_REFLECTION | 해면 반사계수 −0.9 |
| ^^ | #define(실수) | PWR_SHADOW_RATE | 수평선 너머 음영 감쇠율 23.0 |
| ^^ | #define(정수) | PWR_MAX_SCATTERERS | 표적당 최대 산란점 32 |
| 함수 | static void | pwr_pattern_prepare() | 부엽레벨로부터 포락선 기준과 교차점 계산 |
| ^^ | static double | pwr_pattern_oneway() | 가우시안 + 1/θ² 포락선 단방향 전력 패턴 |
| ^^ | static double | pwr_pattern_elevation() | 기울기·cosecant² 충전을 포함한 고각 패턴 |
| ^^ | static double | pwr_swerling_amp() | Swerling 모형별 진폭 변동 인자 추첨 |
| ^^ | static int | pwr_swerling_is_pulse_to_pulse() | 펄스 간 변동 모형(2·4) 여부 판정 |
| ^^ | static void | pwr_geom_compute() | 유효지구 기하·거리변화율·수평선·음영 계산 |
| ^^ | void | pwr_sim_generate_cpi() | 한 CPI 수신 신호 합성(잡음·재밍·표적·이클립싱) |
###### 4.1.2.2.2.1 pwr_sim_generate_cpi()
표: pwr_sim_generate_cpi() 함수 내역 {kv w=16,84}
| 기능 | 열잡음·광대역 잡음 재밍·표적 반사신호를 합성하고 송신 이클립싱을 적용하여 한 CPI의 복소 기저대역 수신 큐브를 생성 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | struct PWR_Engine* e(cfg, dm, sim, wf.n_tx, sigma_pc, beam_azimuth_deg, scenario_time_s, fast_copy, n_pulses, n_samples) |
| 출 력 | 없음(void) — e->rx[N_p×N_s] 갱신, 표적 state의 active·amp_scale·next_scan_update_s 갱신 |
| 처 리 | 1 e->rx가 NULL이면 복귀하고, 부엽레벨로 패턴 기준점을 준비한다.<br>2 CPI 스윕 Δ = 360·T_CPI/T_scan, 시작각 az_c − Δ/2, 펄스당 증분 Δ/(N_p−1)을 구한다.<br>3 잡음 분산(열잡음 1.0)과 재밍 분산(10^(JNR/10)·β_J)을 정한다.<br>4 잡음 또는 재밍이 있으면 펄스마다 분산 1.0 + 재밍×G_az(재머 방위 − az_p)로 fast_copy 표본을 생성하고, 없으면 큐브 전체를 0으로 지운다.<br>5 표적마다 다음을 수행한다.<br>  5.1 활성화 시각·수명으로 활성 여부를 정하고 비활성이면 건너뛴다.<br>  5.2 `pwr_geom_compute()`로 기하를 구하고 경사거리 1 m 이하면 건너뛴다.<br>  5.3 CPI 중심 방위·고각 패턴의 양방향 값이 1e−16 미만이면 건너뛴다.<br>  5.4 스캔 간 모형이면 갱신 시각 도래 시 진폭 인자를 다시 뽑는다.<br>  5.5 다중경로 조건이면 F_mp를 계산한다.<br>  5.6 레이다 방정식 SNR에 고각 패턴·음영을 더해 진폭 A = √S·σ_pc·a_sw·F_mp²·g_STC를 구하고, A×중심 방위이득 ≤ 1e−9이면 건너뛴다.<br>  5.7 τ₀, τ̇, f_d, φ₀를 구하고 모호성 모의 시 τ₀를 N_s로 접는다.<br>  5.8 확장 표적이면 산란점 수와 시선 투영을 정하고 A를 √N으로 나눈다.<br>  5.9 펄스마다 방위 패턴과(펄스 간 모형이면) 진폭 인자를 곱하고, 산란점마다 분수지연 처프를 [0, fast_copy−1] 범위에 더한다.<br>6 이클립싱이 켜져 있으면 각 펄스의 첫 min(N_tx, N_s) 표본을 0으로 만든다. |
이 함수는 잡음을 먼저 행 단위로 덮어쓰고 반사파를 그 위에 누적하므로, 이전 CPI의 내용이 남지 않는다. 표적 컬링을 두 단계로 둔 것은, 첫 단계(패턴)는 링크 예산 계산 이전에 값싸게 거르되 부엽 영역 전체를 버리지 않도록 부엽 바닥의 양방향 값보다 충분히 낮은 1e−16에 두고, 실질적인 컬링은 링크 예산 이후 펄스 루프 이전의 진폭 검사로 수행하기 위함이다. 펄스별 방위 패턴 재평가 때문에 연산량은 펄스 수에 비례하여 늘지만, 이것이 빔 분할과 스캔 변조의 원천이므로 생략하지 않는다.
###### 4.1.2.2.2.2 pwr_geom_compute()
표: pwr_geom_compute() 함수 내역 {kv w=16,84}
| 기능 | 유효지구 모형에서 표적의 경사·지상거리, 방위, 고각, 거리변화율, 수평선 거리, 음영 인자, 유효 높이를 계산 |
| 모함수명 | pwr_sim_generate_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | const PWR_SimTargetState* st(위치·속도), double antenna_h(안테나 높이), double refraction_k(유효지구 계수), PWR_TargetGeom* g(출력) |
| 출 력 | 없음(void) — g의 모든 필드 |
| 처 리 | 1 지상거리 d = √(x² + y²), k(0.1 이하이면 4/3), a_e = k·6 371 000 m를 구한다.<br>2 팽창량 d²/(2a_e)를 빼서 유효 높이 h′와 높이차 Δz = h′ − h_a를 구한다.<br>3 경사거리 √(d² + Δz²), 방위 atan2(x, y)(나침 방위), 고각 atan2(Δz, d)(d ≤ 1e−6이면 90°)를 구한다.<br>4 거리변화율 (x·v_x + y·v_y + Δz·v_z)/R_s(R_s ≤ 1e−6이면 0)를 구한다.<br>5 수평선 d_h = √(2a_e·h_a) + √(2a_e·z)를 구한다.<br>6 d ≤ d_h이거나 d_h ≤ 1 m이면 음영 1.0, 아니면 exp(−23·(d − d_h)/d_h)로 둔다. |
수평선 계산에는 원래 고도 z를, 기하에는 팽창량을 뺀 유효 높이를 쓴다. 거리변화율 식은 팽창량의 시간 변화를 무시하는 근사이다. 음영 감쇠율 23은 회절 계산이 아닌 경험값으로, 수평선 너머 10 %에서 왕복 약 −20 dB를 준다.
###### 4.1.2.2.2.3 pwr_pattern_oneway()
표: pwr_pattern_oneway() 함수 내역 {kv w=16,84}
| 기능 | 가우시안 주엽과 1/θ² 부엽 포락선을 연속으로 이은 단방향 전력 패턴 값을 반환 |
| 모함수명 | pwr_sim_generate_cpi(), pwr_pattern_elevation() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | const PWR_Pattern* p(floor, knee_bw), double offset_deg(조준선 오프셋), double bw_deg(3 dB 빔폭) |
| 출 력 | double — 단방향 전력 이득 G/G_0(0 ~ 1) |
| 처 리 | 1 빔폭이 양수가 아니면 1.0을 반환한다.<br>2 u = \|오프셋\|/빔폭을 구한다.<br>3 u ≤ knee_bw이면 exp(−2.7726·u²)를 반환한다.<br>4 아니면 floor·(knee_bw/u)²를 반환한다. |
기준점은 `pwr_pattern_prepare()`가 floor = 10^(SLL/10), knee_bw = √(ln(1/floor)/2.7726)(floor 하한 1e−12)로 CPI마다 미리 계산한다. 단방향 전력 패턴이므로 왕복 진폭 인자로도 그대로 쓸 수 있다.
###### 4.1.2.2.2.4 pwr_pattern_elevation()
표: pwr_pattern_elevation() 함수 내역 {kv w=16,84}
| 기능 | 기울기와 선택적 cosecant² 충전을 포함한 고각 단방향 전력 패턴 값을 반환 |
| 모함수명 | pwr_sim_generate_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | const PWR_Pattern* p, const PWR_RadarConfig* cfg(elevation_beamwidth_deg, elevation_tilt_deg, elevation_csc2_deg), double el_deg(표적 고각) |
| 출 력 | double — 고각 단방향 전력 이득 |
| 처 리 | 1 상단 경계 θ_e = tilt + θ_el/2를 구한다.<br>2 충전 상한 ≤ θ_e, 표적 고각 ≤ θ_e, θ_e ≤ 0.25° 중 하나라도 해당하면 `pwr_pattern_oneway()`(고각 − tilt)를 반환한다.<br>3 θ_e < 고각 ≤ 충전 상한이면 0.5·(sin θ_e/sin 고각)²를 반환한다.<br>4 고각 > 충전 상한이면 0.5·(sin θ_e/sin θ_f)²·exp(−2.7726·((고각 − θ_f)/θ_el)²)를 반환한다.<br>  4.1 sin 값이 1e−9 이하이면 비율을 1로 둔다. |
충전 구간에서 G가 R²에 비례하도록 하여 일정 고도 표적의 수신 전력이 거리와 무관하게 유지되도록 한 것이 이 함수의 설계 목적이다. 상단 경계의 값은 정확히 −3 dB(0.5)이므로 가우시안 주엽과 연속이다.
###### 4.1.2.2.2.5 pwr_swerling_amp()
표: pwr_swerling_amp() 함수 내역 {kv w=16,84}
| 기능 | Swerling 모형에 따라 단위 평균 전력 변동의 제곱근(진폭 인자)을 추첨 |
| 모함수명 | pwr_sim_generate_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Rng* rng(잡음·표적 난수열), int32_t model(PWR_Swerling) |
| 출 력 | double — 진폭 인자 |
| 처 리 | 1 모형 1·2이면 √(Exp(1))를 반환한다.<br>2 모형 3·4이면 √(`pwr_rng_chi2_norm`(rng, 2)), 곧 √((E₁ + E₂)/2)를 반환한다.<br>3 모형 0 및 그 밖의 값이면 1.0을 반환한다. |
갱신 시점의 구분은 `pwr_swerling_is_pulse_to_pulse()`가 담당하며 모형 2·4만 펄스 간 변동으로 판정한다. 변동 인자를 진폭에 곱하므로 전력 기준으로 단위 평균이 보존된다.
#### 4.1.2.3 C23 클러터 모의 CSU(D-PWR-SFR-006)
##### 4.1.2.3.1 설계 제한사항
C23 CSU는 분산 클러터를 펄스 압축 이후 영역에 주입한다. 설계 결정과 근거는 다음과 같다.
○ 압축 영역 주입: 표면·체적 클러터는 송신 펄스 반사파의 조밀한 중첩이다. 원시 I/Q에 변조되지 않은 난수를 더하면 정합필터가 이를 압축하지 못하고 펄스 길이로 번지게 하며 레벨도 압축이득만큼 낮아진다. 반사율 필드를 처프와 컨볼루션한 뒤 더하면 정확하지만 펄스당 고속시간 FFT 두 번이 추가되어 펄스 압축 자체만큼의 비용이 든다. 압축이 선형이고 표면 반사율이 백색이므로, 압축된 클러터는 압축 데이터에 직접 더한 백색 필드와 (압축 펄스 하나의 상관 길이 이내에서) 같은 통계를 가진다. 따라서 펄스 압축 직후, 원시 프로파일·MTI 이전에 주입하며, 이는 레벨과 도플러 거동 모두에서 정확하면서 훨씬 싸다.
○ 평균 레벨 프로파일: 거리 셀 i의 거리 r = max(r₀ + i·Δr, Δr)에서 셀별 평균 CNR(선형) P(r)을 기준거리 R_ref = 1000 m의 CNR에서 환산한다. 표면 클러터는 셀 면적이 R에 비례하고 왕복 확산이 R⁻⁴이므로 R⁻³, 체적 클러터는 셀 체적이 R²에 비례하므로 R⁻² 법칙을 쓴다.
$$ P_sea(r) = 10^((CNR + 5·(SS − 2))/10)·(R_ref/r)³,   r > R_h이면 × exp(−3·(r − R_h)/R_h)
$$ R_h = 4120·√(max(h_a, 0.5))   (4/3 지구 기하 수평선, h_a [m] → R_h [m])
$$ P_land(r) = 10^(CNR_land/10)·(R_ref/r)³   (육지 섹터 방위이고 r ≥ 해안선 거리일 때, 수평선 감쇠 없음)
$$ P_rain(r) = 10^((16·log10 RR − 6)/10)·(R_ref/r)²   (r ≤ 강우 범위)
해상상태 SS는 SS 2를 기준으로 상태당 5 dB씩 레벨을 올린다. 육지 섹터 방위에서는 해안선 너머 해면 클러터를 빼고 육지 클러터로 대체하는데, 육지는 해면보다 강하고 거의 정지해 있으며 해면 앞에 서서 그 뒤를 가리기 때문이다. 육지는 지표 위로 솟아 있어 해면 수평선 너머에서도 조사가 유지되므로 수평선 감쇠를 적용하지 않는다. 기본값은 CNR 20 dB(1 km), SS 2, 내부 스펙트럼 폭 12 Hz, 육지 CNR 45 dB·폭 1 Hz·섹터 폭 0°(육지 없음)·해안선 3000 m, 강우 꺼짐(범위 8 km)이다.
○ 클러터 스펙트럼 폭: 내부 운동과 안테나 스캔 변조를 직교 합성한다. 빔이 한 지점을 가로지르며 그 반사를 진폭 변조하므로, 해면이 움직이지 않아도 스펙트럼이 넓어진다.
$$ σ_f = √( σ_int² + σ_scan² ),   σ_scan = 0.265 / t_dwell,   t_dwell = θ_az / (6·rpm) [s]
스캔 변조 항을 빼면 MTI 개선비가 회전 속도와 무관한 해면만의 성질이 되어, 기본 24 rpm에서 약 7 dB 낙관적일 뿐 아니라 "회전 속도는 비용이 없다"는 질적으로 틀린 결론을 낸다(자체시험 T17이 회전이 느릴수록 상쇄가 좋아짐을 검증). 기본 형상에서 t_dwell ≈ 11.1 ms, σ_scan ≈ 23.9 Hz, σ_f ≈ 26.7 Hz이다. 내부 폭 σ_int는 빔 중심이 육지 섹터에 있으면 `land_spread_hz`, 아니면 `clutter_spread_hz`를 쓴다.
○ AR(1) 펄스 간 상관: 가우시안 스펙트럼(표준편차 σ_f)의 PRI 지연 상관계수를 재현하는 1차 자기회귀 과정으로 셀별 스펙클을 만든다. 정상 상태 전력은 1이다.
$$ ρ = exp( −2·(π·σ_f·T_PRI)² ),   0 ≤ ρ ≤ 0.999999
$$ c_i[p] = ρ·c_i[p−1] + √(1 − ρ²)·n_i[p],   n_i[p] ~ CN(0, 1)
○ 평균 도플러 드리프트: 바람을 따라 움직이는 해면은 영도플러 중심이 아니므로, 드리프트 위상을 펄스마다 2π·f_mean·T_PRI씩 누적하여 곱한다. 이 위상은 CPI를 넘어 연속 유지되어 매 CPI마다 0에서 다시 시작하지 않는다. 클러터를 영도플러에 고정하면 MTI 노치가 공짜로 이기게 되는데, 이는 상쇄기를 가장 낙관적으로 만드는 가정이다.
○ K-분포 텍스처: 형상모수 ν > 0이면 단위 평균 Gamma(ν) 텍스처 τ로 가우시안 스펙클을 변조하여 복합 K-분포 해면을 만든다. 텍스처는 8셀(`PWR_TEXTURE_RUN_CELLS`) 단위로 같은 값을 쓰고 max(T_scan, 1 s)마다 다시 뽑는다. 해면 텍스처는 수 초에, 스펙클은 수 ms에 비상관화되므로 스캔 동안 유지하는 것이 시간 척도의 올바른 분리이며, 그래야 스파이크가 CFAR를 속일 만큼 오래 지속된다(자체시험 T18). 셀마다 따로 뽑으면 CFAR 기준창이 독립 텍스처 여러 개를 평균하는 동안 검사 셀은 자기 텍스처를 가지게 되어 실제가 아닌 최악의 경우가 되므로 너울 규모의 상관 길이를 8셀로 대신한다. ν ≤ 0이면 τ = 1(레일리)이다.
○ 최종 주입식: STC는 수신기 앞단 감쇠기이므로 반사파와 같이 클러터에도 적용한다(STC 꺼짐 시 이득 1).
$$ pc_p[i] += √P_i · σ_pc · g_STC[i] · √τ_i · c_i[p] · exp(j·ψ_p),   ψ_{p+1} = (ψ_p + 2π·f_mean·T_PRI) mod 2π
○ 이클립싱 경계: 이클립싱이 켜져 있으면 송신 차단 구간에 걸리는 앞쪽 거리 빈 ⌈(N_tx − o)/D⌉개(o: 거리 시작 오프셋, D: 데시메이션)에는 클러터를 주입하지 않는다.
제한사항과 특이 특성은 다음과 같다.
- 클러터 레벨은 거리만의 함수이며, 방위 의존성은 빔 중심의 육지 섹터 판정 하나뿐이다. 지형 고도·차폐, 방위·고각 안테나 패턴 가중, 부엽 클러터, 클러터의 다중경로는 다루지 않는다.
- 거리 셀 사이가 서로 독립(백색)이므로, 압축 주엽 폭에 따른 셀 간 상관과 클러터의 거리 부엽 누설은 재현되지 않는다.
- 거리 셀당 AR(1) 상태가 하나뿐이므로 해면·육지·강우가 한 스펙트럼, 한 평균 도플러, 한 텍스처를 공유한다. 해안 방위에서는 해안선 앞 해면에도 육지 스펙트럼 폭이 적용되며, 이는 해안이 가깝고 육지가 그 방위를 지배하는 경우에 맞춘 근사이다.
- 클러터 상태는 빔 방위와 무관하게 CPI를 넘어 이어지므로, 빔이 새 지점으로 이동해도 스펙트럼 폭(스캔 변조 항) 이외의 방위 비상관화는 없다.
- 해면 수평선 R_h는 4/3 지구 고정 상수(4120)를 쓰며 `env.refraction_k`를 반영하지 않는다. 표적 수평선(C22)은 refraction_k를 반영하므로 비표준 굴절 조건에서 두 수평선이 서로 다르다.
- 해상상태 효과는 상태당 5 dB의 선형 법칙이며, 입사각에 따른 후방산란 계수 모형은 없다. 스펙트럼은 가우시안 형태만 다룬다.
- 육지 클러터에는 독립 스위치가 없다. `enable_sea_clutter` 또는 `enable_rain`이 켜져 있고 `land_width_deg` > 0일 때만 나타난다.
- 거리 모호성 모의를 켜도 2차 왕복 클러터는 주입하지 않는다.
※ 알려진 제한사항(기준선 v1.0.0): AR(1) 상태가 정상 분포가 아니라 0에서 출발한다(`pwr_sim_reset()`의 memset, pwr_sim.c 239~243행). 따라서 리셋 및 모든 재구성 직후 클러터 전력이 1 − ρ^(2n)(n: 누적 펄스 수)로 서서히 올라온다. 기본 형상(ρ ≈ 0.9984)에서는 시정수가 약 320펄스(약 0.1 s)로 짧지만, 정지응시(0 rpm)에서 육지 폭 1 Hz이면 1/(1 − ρ²)가 약 2.3×10⁵펄스(약 76 s)에 이르러 그동안 클러터가 실제보다 약하게 모의된다. 평균 레벨이 0이었다가 양수가 된 셀(예: 해면 클러터를 나중에 켬)에도 같은 과도가 생긴다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->sim.env`(해상상태, CNR, 스펙트럼 폭, 평균 도플러, 형상모수, 육지·강우 파라미터), `e->cfg`(PRF, 빔폭, 회전수, 안테나 높이), `e->axis_range_first_m`, `e->axis_range_step_m`, `e->beam_azimuth_deg`, `e->scenario_time_s`, `e->dm.scan_period_s`, `e->sigma_pc`, `e->stc_gain`, `e->wf.n_tx`, `e->range_offset`, `e->range_decim`이다. 출력은 `e->pc`[N_p×N_r]에 대한 가산과 모의기의 `clutter_state`, `clutter_power`, `clutter_texture`, `texture_next_s`, `clutter_rho`, `clutter_phase`, `clutter_spread_now_hz` 갱신이다. 지역 데이터는 ρ, β = √(1 − ρ²), 펄스당 드리프트 위상 증분, 이클립싱 첫 빈, 텍스처 값이다.
표: C23 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `pwr_chain_pulse_compress()`가 같은 CPI의 `e->pc`를 채운 뒤 호출되어야 함(MTI·원시 프로파일 이전)<br>○ `clutter_cells` ≥ N_r, `stc_gain` 할당됨<br>○ 해상상태는 0 ~ 9로 제한되어 우편함에 기록됨(`pwr_engine_set_environment()`), PRF > 0 |
| 오류, 예외처리 | ○ 해면 클러터와 강우가 모두 꺼져 있으면 즉시 복귀(육지 클러터도 주입되지 않음)<br>○ `clutter_power`가 NULL이거나 셀 수 부족, `stc_gain`이 NULL이면 주입 생략<br>○ 평균 레벨 ≤ 0인 셀, 이클립싱 구간의 셀은 건너뜀<br>○ ρ는 [0, 0.999999]로 제한, r은 최소 1빈 거리로 제한하여 0 나눗셈 방지<br>○ Gamma 추첨은 256회 시도 후 실패 시 1.0 반환(C72) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회 동기 실행<br>○ 연산량: 레벨 프로파일 O(N_r), 텍스처 O(N_r)(스캔당 1회), 주입 O(N_p·N_r)<br>○ 소요시간은 `stats.t_pulse_compress_ms`에 합산 계측 |
| 메모리 사용 | ○ CPI 경로 동적 할당 없음<br>○ 사용 배열(C24 할당): `clutter_state` N_r×8 B, `clutter_power` N_r×4 B, `clutter_texture` N_r×4 B(기본 N_r = 1000 → 약 16 KB) |
| 데이터 전송방법 | ○ CPI 데이터 큐브(D-PWR-IEIR-009)의 `e->pc`에 제자리 가산, 같은 스레드에서 C31 원시 프로파일과 C32가 이어서 읽음<br>○ 환경 변경은 설정 우편함(D-PWR-IEIR-007)으로 CPI 경계에 반영되며 이때 `pwr_sim_update_clutter_rho()` 재실행 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 작업자 스레드 문맥에서 `proc_lock` 보유 하에 실행. 클러터 전용 난수열 `rng_clutter`를 써서 다른 모형의 켜고 끔이 클러터 난수 계열에 영향을 주지 않음 |
##### 4.1.2.3.2 함수설명
아래 표는 C23 CSU의 주요 자료와 귀속 함수 전체이다.
표: C23 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Complex* | e->sim.clutter_state | [N_r] 셀별 AR(1) 스펙클 상태 |
| ^^ | pwr_real* | e->sim.clutter_power | [N_r] 셀별 평균 CNR(선형) |
| ^^ | pwr_real* | e->sim.clutter_texture | [N_r] 단위 평균 Gamma 텍스처 |
| ^^ | double | e->sim.texture_next_s | 다음 텍스처 갱신 시각(−1: 레일리 고정, −2: 리셋 직후) |
| ^^ | double | e->sim.clutter_rho | 펄스 간 상관계수 ρ |
| ^^ | double | e->sim.clutter_phase | 평균 도플러 드리프트 누적 위상 [rad] |
| ^^ | double | e->sim.clutter_spread_now_hz | 이번 CPI에 적용 중인 내부 스펙트럼 폭(해면 또는 육지) |
| ^^ | uint32_t | e->sim.clutter_cells | 클러터 배열 길이 |
| ^^ | PWR_Rng | e->sim.rng_clutter | 클러터 전용 PCG32 난수열 |
| ^^ | #define(실수) | PWR_CLUTTER_REF_RANGE_M | CNR 기준거리 1000 m |
| ^^ | #define(실수) | PWR_HORIZON_K | 4/3 지구 수평선 상수 4120 |
| ^^ | #define(정수) | PWR_TEXTURE_RUN_CELLS | 텍스처 유지 셀 수 8 |
| 함수 | double | pwr_sim_clutter_spread_hz() | 내부 운동과 스캔 변조를 합성한 클러터 스펙트럼 폭 반환 |
| ^^ | void | pwr_sim_update_clutter_rho() | 스펙트럼 폭·PRF로 AR(1) 계수 ρ 재계산 |
| ^^ | static int | pwr_sim_beam_on_land() | 빔 방위의 육지 섹터 포함 여부 판정 |
| ^^ | static void | pwr_sim_build_clutter_profile() | 스펙트럼 선택과 거리별 평균 CNR 프로파일 생성 |
| ^^ | void | pwr_sim_add_clutter() | 텍스처 갱신과 AR(1) 스펙클 합성, 압축 큐브 주입 |
###### 4.1.2.3.2.1 pwr_sim_add_clutter()
표: pwr_sim_add_clutter() 함수 내역 {kv w=16,84}
| 기능 | 해면·육지·강우 클러터를 AR(1) 스펙클·K 텍스처·평균 도플러 드리프트와 함께 펄스 압축 큐브에 주입 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | struct PWR_Engine* e(sim, cfg.prf_hz, sigma_pc, stc_gain, wf.n_tx, range_offset, range_decim, n_pulses, n_range, scenario_time_s, dm.scan_period_s) |
| 출 력 | 없음(void) — e->pc 가산, 모의기 클러터 상태 갱신 |
| 처 리 | 1 이클립싱이면 첫 주입 빈 ⌈(N_tx − o)/D⌉(N_r 상한)를, 아니면 0을 정한다.<br>2 해면·강우가 모두 꺼졌거나 버퍼가 부족하면 복귀한다.<br>3 `pwr_sim_build_clutter_profile()`로 레벨·스펙트럼·ρ를 갱신하고 β = √(1 − ρ²)를 구한다.<br>4 텍스처를 처리한다.<br>  4.1 ν ≤ 0이면(아직 아니라면) 전 셀을 1.0으로 두고 갱신 시각을 −1로 표시한다.<br>  4.2 ν > 0이고 갱신 시각이 지났거나 음수이면 8셀마다 Gamma(ν)를 뽑아 채우고 다음 갱신을 t + max(T_scan, 1 s)로 둔다.<br>5 펄스마다 드리프트 페이저 exp(jψ)를 구하고, 첫 주입 빈부터 셀마다 다음을 수행한다.<br>  5.1 평균 레벨이 0 이하면 건너뛴다.<br>  5.2 c ← ρ·c + β·n(n ~ CN(0,1))으로 상태를 갱신한다.<br>  5.3 a = √P·σ_pc·g_STC·√τ를 구해 a·c·exp(jψ)를 pc에 더한다.<br>6 펄스마다 ψ ← (ψ + 2π·f_mean·T_PRI) mod 2π로 누적한다. |
상태 갱신을 펄스 루프 안의 셀 단위로 수행하므로, 한 CPI에 소비되는 클러터 난수는 N_p × (주입 셀 수)개의 복소 가우시안이다. 진폭에 σ_pc를 곱하는 것은 압축 후 잡음 진폭이 σ_pc이므로 P가 곧 압축 후 CNR이 되게 하기 위함이다. 텍스처는 진폭에 √τ로 곱해지므로 전력 기준 단위 평균이 보존되어 평균 CNR은 텍스처 유무와 무관하다.
###### 4.1.2.3.2.2 pwr_sim_build_clutter_profile()
표: pwr_sim_build_clutter_profile() 함수 내역 {kv w=16,84}
| 기능 | 빔 방위의 표면 종류에 맞는 스펙트럼 폭과 ρ를 정하고 거리 셀별 평균 CNR 프로파일을 생성 |
| 모함수명 | pwr_sim_add_clutter() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s(env, clutter_power, clutter_cells), const struct PWR_Engine* e(cfg, axis_range_first_m, axis_range_step_m, beam_azimuth_deg) |
| 출 력 | 없음(void) — s->clutter_power[N_cells], clutter_spread_now_hz, clutter_rho |
| 처 리 | 1 해면 수평선 R_h = 4120·√max(h_a, 0.5), 해면 기준 CNR(해상상태 보정 포함), 강우 기준 CNR(강우율 > 0일 때 10^((16·log10 RR − 6)/10)), 육지 기준 CNR을 구한다.<br>2 `pwr_sim_beam_on_land()`로 육지 방위 여부를 정하고 레벨 배열이 없으면 복귀한다.<br>3 내부 스펙트럼 폭을 육지 또는 해면 값으로 정하고 `pwr_sim_update_clutter_rho()`를 호출한다.<br>4 셀마다 r = max(r₀ + iΔr, Δr)에서 해면(육지 구간 제외, R⁻³, 수평선 밖 지수 감쇠), 육지(R⁻³), 강우(R⁻², 범위 이내)를 합산하여 기록한다. |
레벨 프로파일은 빔이 움직일 때마다 바뀌므로(육지 섹터 진입·이탈) CPI마다 다시 계산한다. 해면 기준 CNR은 해상상태 보정과 함께 1 km 기준으로 정의된다.
###### 4.1.2.3.2.3 pwr_sim_update_clutter_rho()
표: pwr_sim_update_clutter_rho() 함수 내역 {kv w=16,84}
| 기능 | 현재 스펙트럼 폭과 PRF로 가우시안 스펙트럼을 재현하는 AR(1) 계수 ρ를 재계산 |
| 모함수명 | pwr_sim_reset(), pwr_sim_build_clutter_profile(), pwr_engine_apply_pending_locked() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s(clutter_spread_now_hz), const PWR_RadarConfig* cfg(prf_hz, azimuth_beamwidth_deg, scan_rate_rpm) |
| 출 력 | 없음(void) — s->clutter_rho |
| 처 리 | 1 T_PRI = 1/PRF를 구한다.<br>2 σ_f = `pwr_sim_clutter_spread_hz`(cfg, clutter_spread_now_hz)를 구한다.<br>3 ρ = exp(−2·(π·σ_f·T_PRI)²)를 [0, 0.999999]로 제한하여 기록한다. |
스펙트럼 폭, PRF, 빔폭, 회전수 중 하나가 바뀌면 반드시 호출되어야 한다. 이에 따라 환경 우편함 반영과 회전수 변경 시에도 엔진이 이 함수를 호출하여, 안테나를 빨리 돌리면 그 즉시 클러터 스펙트럼이 넓어진다. ρ를 0.999999 이하로 제한하므로 혁신 계수 β = √(1 − ρ²)는 항상 양수(약 1.4×10⁻³ 이상)로 남아 스펙클 상태가 고정되지 않는다.
###### 4.1.2.3.2.4 pwr_sim_clutter_spread_hz()
표: pwr_sim_clutter_spread_hz() 함수 내역 {kv w=16,84}
| 기능 | 내부 운동 폭과 안테나 스캔 변조 폭을 직교 합성한 전체 클러터 스펙트럼 폭(Hz)을 반환 |
| 모함수명 | pwr_sim_update_clutter_rho() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | const PWR_RadarConfig* cfg(scan_rate_rpm, azimuth_beamwidth_deg), double internal_hz(내부 운동 폭) |
| 출 력 | double — σ_f [Hz] |
| 처 리 | 1 내부 폭을 0 이상으로 제한한다.<br>2 회전수와 빔폭이 양수이면 t_dwell = θ_az/(6·rpm)를 구하고, t_dwell > 1e−9이면 σ_scan = 0.265/t_dwell로 둔다(정지응시이면 0).<br>3 √(σ_int² + σ_scan²)를 반환한다. |
※ 소스 주석은 이 함수가 콘솔에서 회전 속도의 MTI 비용을 보여주기 위해 노출되어 있다고 적고 있으나(pwr_core.h 445~447행), 실제로는 내부 헤더에만 선언되어 공개 API로 내보내지 않으며 콘솔도 호출하지 않는다.
###### 4.1.2.3.2.5 pwr_sim_beam_on_land()
표: pwr_sim_beam_on_land() 함수 내역 {kv w=16,84}
| 기능 | 빔 방위가 육지 섹터(중심 방위 ± 폭/2) 안에 있는지 판정 |
| 모함수명 | pwr_sim_build_clutter_profile() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | const PWR_Simulator* s(env.land_width_deg, env.land_bearing_deg), double beam_az(빔 중심 방위) |
| 출 력 | int — 1(육지 방위), 0(해면 방위) |
| 처 리 | 1 섹터 폭이 양수가 아니면 0을 반환한다.<br>2 최단 각도차 \|빔 방위 − 섹터 중심\| ≤ 폭/2이면 1, 아니면 0을 반환한다. |
판정은 CPI 중심 방위 하나로 하므로 CPI 동안의 빔 스윕(기본 약 1.54°)이 섹터 경계를 지나더라도 그 CPI 전체가 한쪽 표면으로 처리된다.
#### 4.1.2.4 C24 표적 운동·모의기 상태 관리 CSU(D-PWR-SFR-007)
##### 4.1.2.4.1 설계 제한사항
C24 CSU는 모의기의 수명주기와 표적 운동을 관리한다. 설계 결정과 근거는 다음과 같다.
○ 버퍼 수명주기: 클러터 배열 세 개(상태, 레벨, 텍스처)를 거리 빈 수 N_r 길이로 할당한다. 초기화는 항상 기존 배열을 먼저 해제하고 다시 할당하므로 처리 격자가 바뀌는 전체 재구성에서 그대로 재사용된다. 표적 정의·상태 배열은 크기 64의 정적 배열로 엔진 구조체에 내장하여 CPI 경로에서 할당이 일어나지 않게 하였다.
○ 결정론적 난수: 환경의 씨앗(`env.rng_seed`, 기본 0x5150524152)으로 두 개의 PCG32 난수열을 서로 다른 스트림 번호로 초기화한다. 잡음·표적용은 (씨앗, 스트림 1), 클러터용은 (씨앗 ⊕ 0xD1B54A32, 스트림 2)이다. 두 계열을 분리하였으므로 클러터를 켜고 꺼도 잡음·표적 난수 계열이 바뀌지 않아, 같은 시나리오의 비교 실험이 가능하다.
$$ seed = rng_seed   (deterministic ≠ 0),   seed = rng_seed ⊕ 0x9E3779B97F4A7C15   (deterministic = 0)
○ 리셋 내용: 클러터 상태를 0으로 지우고, 적용 스펙트럼 폭을 해면 값으로, 드리프트 위상을 0으로, 텍스처를 1.0과 갱신 표시 −2로 되돌린 뒤 ρ를 다시 계산한다. 각 표적의 상태는 정의된 초기 위치·속도(발사 조건)로 복원하고 amp_scale = 1, 다음 스캔 갱신 시각 = 0, active = 0으로 둔다. 엔진은 이 리셋을 초기화 직후, 엔진 리셋, 그리고 전체·경량 재구성 경로 모두에서 호출한다.
○ 표적 기동 적분: 수평면의 협조 선회와 진행 방향 가속을 침로·속력 공간에서 적분한 뒤 성분으로 되돌린다. 그래서 선회는 속력을, 가속은 침로를 보존하며, 이것이 두 조작량이 뜻하는 바이자 등속 추적 필터를 시험하는 유일한 방법이다.
$$ v_h = √(v_x² + v_y²),   χ = atan2(v_x, v_y)   (v_h ≤ 1e−9이면 χ = 0, 즉 북쪽)
$$ v_h ← max(0, v_h + a·Δt),   χ ← χ + ω·Δt,   v_x = v_h·sin χ,   v_y = v_h·cos χ
$$ x ← x + v_x·Δt,   y ← y + v_y·Δt,   z ← max(0, z + v_z·Δt)
속도를 먼저 갱신하고 갱신된 속도로 위치를 전진시키는 반암시적 오일러 방식이며, Δt는 CPI 길이(기본 약 10.67 ms)이다. 선회율·가속도가 모두 0인 표적은 속도를 그대로 둔 등속 직선 운동이다.
제한사항과 특이 특성은 다음과 같다.
- 적분은 CPI 경계에서 1차로만 수행되며, 수직 가속·3차원 선회는 다루지 않는다. 고도는 0 아래로 내려가지 않게 자를 뿐 지형은 고려하지 않는다. 속력은 0에서 멈추며 후진하지 않는다.
- 전진은 활성화 시각이 지난 활성 표적에 대해 수행하며 수명 만료 여부는 검사하지 않는다(수명 만료 표적의 비활성 처리는 C22가 담당한다).
- 표적 목록의 추가·수정·삭제·전체 삭제와 자동 식별번호 부여는 C15가 `proc_lock` 아래에서 수행한다. C24는 목록 자체를 바꾸지 않는다.
※ 알려진 제한사항(기준선 v1.0.0): `deterministic` = 0이어도 씨앗은 상수와의 XOR일 뿐 시각 등 외부 엔트로피를 쓰지 않으므로(pwr_sim.c 234~235행), 난수 계열이 매 실행 동일하게 반복된다. 설정 주석의 "1 => fixed RNG stream, repeatable"(pwr_types.h 314행)이 뜻하는 0의 비반복성은 구현되어 있지 않다.
※ 알려진 제한사항(기준선 v1.0.0): `pwr_engine_reconfigure()`는 모의 시각(`scenario_time_s`)과 트랙 파일을 유지한 채 전체·경량 경로 모두에서 `pwr_sim_reset()`을 호출한다(pwr_engine.c 1242·1268행). 리셋은 표적 상태를 발사 조건으로 되돌리므로(pwr_sim.c 256~267행), 운용 중 처리 설정(예: 창 함수, 잔광 시정수)만 바꾸어도 이미 이동한 표적이 초기 위치로 되돌아가고, 의도적으로 보존된 기존 트랙은 표적을 잃는다. 같은 경로에서 난수열도 다시 초기화된다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `cfg->deterministic`, `env.rng_seed`, `env.clutter_spread_hz`, 표적 정의(`targets[]`의 위치·속도·enabled·spawn_time_s·turn_rate_dps·accel_mps2), 거리 빈 수, Δt와 현재 모의 시각이다. 출력은 클러터 배열과 `clutter_cells`, 두 난수열 상태, 클러터 상태 변수, 표적 상태(`state[]`)이다. 지역 데이터는 씨앗, 수평 속력, 침로이다.
표: C24 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 초기화: 셀 수 n_cells ≥ 1(엔진은 N_r을 전달), cfg가 유효<br>○ 전진: Δt > 0, 표적 수 ≤ 64<br>○ 표적의 선회율 [°/s]은 양수가 우현(시계방향) 선회, 가속도 [m/s²]는 양수가 가속 |
| 오류, 예외처리 | ○ `pwr_sim_init()`: 인자 NULL → `PWR_ERR_NULL_POINTER`, n_cells = 0 → `PWR_ERR_INVALID_ARGUMENT`, 할당 실패 → 세 배열 모두 해제 후 `PWR_ERR_OUT_OF_MEMORY`(호출자는 "simulator allocation failed" 기록)<br>○ `pwr_sim_reset()`·`pwr_sim_release()`: 인자 NULL이면 복귀<br>○ `pwr_sim_advance()`: s가 NULL이거나 Δt ≤ 0이면 복귀, 속력 < 0 → 0, 고도 < 0 → 0으로 제한 |
| 입력에 대한 응답 및 응답시간 | ○ 초기화·해제·리셋은 엔진 생성·재구성·리셋 시 동기 실행(CPI 예산 외)<br>○ 전진은 CPI마다 프레임 게시 직후 1회, 연산량 O(N_표적)으로 CPI 예산에 미치는 영향이 무시할 수준 |
| 메모리 사용 | ○ 초기화 시에만 `clutter_state` N_r×8 B, `clutter_power` N_r×4 B, `clutter_texture` N_r×4 B 할당(64 B 정렬)<br>○ `PWR_Simulator`(표적 정의·상태 각 64개, 난수열 2개, 환경 포함)는 엔진 구조체 내장 |
| 데이터 전송방법 | ○ 엔진 구조체 내장 `e->sim`을 참조 전달<br>○ 표적 상태는 C22가 읽고, 프레임 게시(C14)가 실제 위치·속도를 진실값(truth)으로 게시(D-PWR-IEIR-008)<br>○ 표적 정의는 C15 공개 API(D-PWR-IEIR-001)로 입력 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 초기화·리셋은 `proc_lock`을 보유한 호출자 스레드, 전진은 작업자 스레드(또는 `pwr_engine_step()` 호출자)에서 실행되어 서로 겹치지 않음 |
##### 4.1.2.4.2 함수설명
아래 표는 C24 CSU의 주요 자료와 귀속 함수 전체이다.
표: C24 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Simulator | e->sim | 모의기 전체 상태(환경, 표적, 난수열, 클러터 버퍼) |
| ^^ | PWR_SimTarget[64] | e->sim.targets | 표적 정의(발사 조건, 기동, 수명) |
| ^^ | PWR_SimTargetState[64] | e->sim.state | 전파된 위치 x·y·z, 속도 vx·vy·vz, 변동·활성 상태 |
| ^^ | uint32_t | e->sim.target_count | 등록 표적 수 |
| ^^ | int32_t | e->sim.next_auto_id | 다음 자동 표적 식별번호(1 이상 유지) |
| ^^ | PWR_Rng | e->sim.rng, e->sim.rng_clutter | 잡음·표적용(스트림 1), 클러터용(스트림 2) PCG32 |
| ^^ | uint64_t | e->sim.env.rng_seed | 난수 씨앗(기본 0x5150524152) |
| ^^ | #define(정수) | PWR_MAX_SIM_TARGETS | 최대 모의 표적 수 64 |
| 함수 | PWR_Status | pwr_sim_init() | 클러터 배열 할당과 모의기 리셋 |
| ^^ | void | pwr_sim_release() | 클러터 배열 해제 |
| ^^ | void | pwr_sim_reset() | 난수열·클러터·표적 상태 초기화 |
| ^^ | void | pwr_sim_advance() | 표적 가속·선회 기동과 위치 적분 |
###### 4.1.2.4.2.1 pwr_sim_init()
표: pwr_sim_init() 함수 내역 {kv w=16,84}
| 기능 | 거리 셀 수만큼 클러터 상태·레벨·텍스처 배열을 (재)할당하고 모의기를 리셋 |
| 모함수명 | pwr_engine_alloc_buffers() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s, const PWR_RadarConfig* cfg, uint32_t n_cells(= N_r) |
| 출 력 | PWR_Status — `PWR_STATUS_OK`, `PWR_ERR_NULL_POINTER`, `PWR_ERR_INVALID_ARGUMENT`, `PWR_ERR_OUT_OF_MEMORY` |
| 처 리 | 1 인자와 n_cells를 검사한다.<br>2 기존 세 배열을 해제하고 n_cells 길이로 다시 할당한다.<br>3 하나라도 실패하면 세 배열을 모두 해제하고 메모리 부족을 반환한다.<br>4 clutter_cells를 기록하고 next_auto_id가 0 이하이면 1로 둔다.<br>5 `pwr_sim_reset()`을 호출하고 성공을 반환한다. |
환경(`env`)과 표적 목록은 이 함수가 건드리지 않는다. 전체 재구성 경로에서는 엔진이 버퍼 재할당 전 환경과 표적 목록을 보관했다가 재할당 후 복원하고 다시 리셋한다.
###### 4.1.2.4.2.2 pwr_sim_reset()
표: pwr_sim_reset() 함수 내역 {kv w=16,84}
| 기능 | 난수열을 씨앗으로 다시 초기화하고 클러터 상태와 모든 표적 상태를 초기값으로 되돌림 |
| 모함수명 | pwr_sim_init(), pwr_engine_reset(), pwr_engine_reconfigure() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s(env, targets, target_count, clutter 배열), const PWR_RadarConfig* cfg(deterministic, PRF·빔폭·회전수) |
| 출 력 | 없음(void) — rng, rng_clutter, clutter_state, clutter_spread_now_hz, clutter_phase, texture_next_s, clutter_texture, clutter_rho, state[] |
| 처 리 | 1 인자가 NULL이면 복귀한다.<br>2 deterministic이면 rng_seed, 아니면 rng_seed ⊕ 0x9E3779B97F4A7C15를 씨앗으로 정한다.<br>3 rng를 (씨앗, 1), rng_clutter를 (씨앗 ⊕ 0xD1B54A32, 2)로 초기화한다.<br>4 클러터 상태를 0으로 지운다.<br>5 적용 스펙트럼 폭을 env.clutter_spread_hz, 드리프트 위상을 0, 텍스처 갱신 시각을 −2로 두고 텍스처를 1.0으로 채운다.<br>6 `pwr_sim_update_clutter_rho()`로 ρ를 계산한다.<br>7 표적마다 상태 위치·속도를 정의값으로 복원하고 amp_scale = 1, next_scan_update_s = 0, active = 0으로 둔다. |
리셋 후 첫 CPI에서 Swerling 스캔 간 표적은 갱신 시각 0이 이미 지났으므로 즉시 새 진폭을 뽑고, 텍스처는 갱신 표시 −2 때문에 형상모수에 따라 즉시 채워지거나 1.0으로 고정된다.
###### 4.1.2.4.2.3 pwr_sim_advance()
표: pwr_sim_advance() 함수 내역 {kv w=16,84}
| 기능 | 활성 표적을 Δt만큼 전진시키며 선회율·종방향 가속도를 침로·속력에 적분 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s(targets, state), double dt(= T_CPI), double now_s(현재 모의 시각) |
| 출 력 | 없음(void) — state[]의 x·y·z, vx·vy |
| 처 리 | 1 s가 NULL이거나 Δt ≤ 0이면 복귀한다.<br>2 표적마다 enabled = 0이거나 now < 활성화 시각이면 건너뛴다.<br>3 선회율 또는 가속도가 0이 아니면 다음을 수행한다.<br>  3.1 수평 속력과 침로 atan2(vx, vy)를 구한다(속력 ≤ 1e−9이면 침로 0).<br>  3.2 속력에 a·Δt를 더하고(0 하한) 침로에 ω·Δt(라디안 환산)를 더한다.<br>  3.3 vx = 속력·sin(침로), vy = 속력·cos(침로)로 되돌린다.<br>4 위치에 속도×Δt를 더하고 고도를 0 이상으로 제한한다. |
엔진은 이 함수를 해당 CPI 프레임을 게시한 직후 게시 전 시각으로 호출하고 그 다음에 모의 시각을 Δt만큼 늘리므로, 게시된 진실값은 항상 그 CPI의 반사신호를 만든 위치와 같다.
###### 4.1.2.4.2.4 pwr_sim_release()
표: pwr_sim_release() 함수 내역 {kv w=16,84}
| 기능 | 모의기 클러터 배열을 해제 |
| 모함수명 | pwr_engine_free_buffers() |
| 소스파일명 | PWRadarCore/src/pwr_sim.c |
| 입 력 | PWR_Simulator* s |
| 출 력 | 없음(void) — clutter_state·clutter_power·clutter_texture = NULL, clutter_cells = 0 |
| 처 리 | 1 s가 NULL이면 복귀한다.<br>2 세 배열을 해제하고 NULL로 둔다.<br>3 clutter_cells를 0으로 둔다. |
셀 수를 0으로 두므로 해제 후 실수로 클러터 주입이 호출되어도 `pwr_sim_add_clutter()`의 셀 수·NULL 검사에서 걸러진다.
