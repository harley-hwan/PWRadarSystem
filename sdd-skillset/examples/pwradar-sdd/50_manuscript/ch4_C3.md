### 4.1.3 C3 신호처리 CSC(SPC)
C3 신호처리 CSC는 PWRC CSCI의 코히어런트 처리 체인으로, `pwr_chain.c` 한 파일에 펄스 압축(C31), MTI(C32), 도플러 처리·산출물 생성(C33), 전시영상 생성(C34)의 네 CSU가 구현되어 있다. 모든 함수는 `struct PWR_Engine*` 하나를 인자로 받고 반환값이 없으며(void), 엔진 구조체에 상주하는 CPI 데이터 큐브(D-PWR-IEIR-009)를 읽고 써서 서로 데이터를 넘긴다. 큐브의 배치는 [펄스][고속시간 표본]의 `rx`(N_p×N_s), [펄스][거리 빈]의 `pc`(N_p×N_r), [거리 빈][도플러 빈]의 `slow`(N_r×N_d), [도플러 빈][거리 빈]의 `rd_pow`·`rd_db`(N_d×N_r)이며, 두 번의 전치는 모든 FFT가 연속 메모리 한 행 위에서 수행되고 최종 배치가 전시 영상과 거리축 CFAR 창이 원하는 형태가 되도록 의도된 것이다. 체인은 시뮬레이터가 주입한 열잡음 분산 1.0을 끝까지 기준으로 유지하여, 게시되는 거리-도플러 맵, A-scope, RTI의 dB 값이 곧 잡음바닥 0 dB 기준의 SNR이 되게 한다. 이를 떠받치는 두 상수 σ_pc(압축 후 잡음 진폭, C21 실측)와 γ(도플러 FFT 후 정규화 계수)는 C12의 `pwr_engine_refresh_calibration()`이 버퍼 할당·재구성 시 계산한다. C3의 CPI 주기 경로에는 동적 할당이 없으며, 모든 버퍼는 C12가 엔진 생성·전체 재구성 시 64바이트 정렬로 확보한다.
표: C3 CSC 구성 {w=15,13,16,22,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C31 펄스 압축 | D-PWR-SFR-008 | PWRadarCore/src/pwr_chain.c | `e->rx`, `e->pc`, `e->fast_scratch`, `PWR_Waveform` | FFT 고속 상관 펄스 압축, 거리 데시메이션, MTI 전 원시 비디오 프로파일 |
| C32 MTI 처리 | D-PWR-SFR-009 | PWRadarCore/src/pwr_chain.c | `coeff_tab`, `e->pc`, `n_pulses_valid` | 저속시간 평균 제거, 2·3·4펄스 이항 상쇄기, 유효 펄스 수 관리 |
| C33 도플러 처리·산출물 생성 | D-PWR-SFR-010 | PWRadarCore/src/pwr_chain.c | `e->slow`, `e->rd_pow`, `e->rd_db`, `e->profile_pow` | 도플러 창·영채움 FFT, 축 재배열·SNR 정규화, A-scope 프로파일, 잡음바닥 추정 |
| C34 전시영상 생성 | D-PWR-SFR-011 | PWRadarCore/src/pwr_chain.c | `e->ppi_accum`(Q8), `e->rti`(링버퍼) | PPI 잔광 누적·배치 감쇠, RTI 워터폴 기록 |
#### 4.1.3.1 C31 펄스 압축 CSU(D-PWR-SFR-008)
##### 4.1.3.1.1 설계 제한사항
C31 CSU의 알고리즘 설계 결정과 근거는 다음과 같다.
○ FFT 기반 고속 상관: 펄스마다 수신 행을 FFT하여 C21의 압축필터 스펙트럼 H와 곱하고 역FFT한다. 시간영역 직접 상관(N_tx 탭 × 출력 표본)보다 연산량이 작고, 주파수 영역 상관이므로 출력 번호가 반사파 지연(표본)과 같아 거리 오프셋 보정이 필요 없다.
$$ y_p = IFFT_N( FFT_N(x_p) · H ),   x_p[n] = rx_p[n] (n < fast_copy),  0 (fast_copy ≤ n < N_fft)
$$ pc_p[i] = y_p[o + i·D],   r(i) = (o + i·D)·c / (2·f_s),   i = 0, 1, …, N_r − 1
여기서 o는 거리 시작 오프셋(`range_offset`), D는 거리 데시메이션 간격(`range_decim`)이다.
○ 게이트 FFT 길이와 복사 폭: 표시 거리 빈에 도달할 수 있는 표본은 게이트 창과 펄스 하나뿐이므로, FFT는 그 구간만 덮고 펄스 두 개 길이의 영채움을 더해 원형 컨볼루션의 감김(정합 탭과 등화 필터의 비인과 꼬리)이 무음 구간에 떨어지게 한다. 이 값들은 C61(`pwr_config_derive()`)과 C12(`pwr_engine_update_fast_copy()`)가 정하고 C31이 사용한다.
$$ need = o + (N_r − 1)·D + 1 + N_tx
$$ N_fft = min( 2^⌈log2(need + 2·N_tx)⌉, 2^⌈log2(N_s + N_tx)⌉ ),   fast_copy = min(need, N_s, N_fft − N_tx)
짧은 표시 구간은 비례하여 작은 변환을 쓰고 전체 PRI가 상한이 된다. 기본 형상(N_tx = 125, N_s = 2083, N_r = 1000, D = 1)에서 need = 1125, N_fft = 2048(전체 PRI 기준이면 4096), fast_copy = 1125이다. 시뮬레이터(C22)도 같은 `fast_copy`까지만 표본을 합성한다.
○ 거리 데시메이션: 출력에서 D 간격으로 표본을 골라 거리 빈을 만든다. D는 표시 구간 표본 수를 요청 빈 수로 나눈 반올림 값이며(올림이 아님), 반올림을 택해 24.0 km 구간처럼 1001표본이 필요한 경우에도 1000빈 요청이 D = 2로 뛰어 거리 표본화가 절반이 되는 일을 막는다. 기본 형상의 D는 1이다.
○ 압축 우회: `enable_pulse_compression`이 0이면 FFT 없이 원시 표본을 같은 방식으로 데시메이션한다. 이때 C12가 σ_pc를 1로 두므로 dB 척도가 유지된다.
○ STC 미적용: 아날로그 STC 감쇠기는 수신기 앞단에 있어 반사파와 표면 클러터는 감쇠시키지만 수신기 자체의 열잡음은 감쇠시키지 않는다. 압축 큐브에 적용하면 잡음까지 감쇠시키고, 분산 클러터는 이 단계 뒤에 주입되므로 정작 억제 대상인 클러터를 놓친다. 따라서 STC는 에너지가 합성되는 두 지점, 곧 C22(반사파)와 C23(클러터)에서 부과한다.
○ 원시 비디오 프로파일: 클러터 주입 이후의 압축 큐브에서 펄스 방향 비코히어런트 평균을 구한다. 잡음 기준으로 정규화하므로 잡음만 있는 셀은 0 dB로 읽힌다.
$$ P_raw[i] = (1/N_p)·Σ_{p=0}^{N_p−1} |pc_p[i]|² / σ_pc²
이 산출물은 A-scope에서 MTI 이전 "원시 비디오"로 표시되어 MTI 효과 비교의 기준이 된다. 압축 루프 안에서 누적하면 그 뒤에 주입되는 클러터가 빠지므로 별도 단계로 분리하였다.
제한사항과 특이 특성은 다음과 같다.
- 데시메이션은 대역 제한 필터나 최대값 선택 없이 표본을 고르는 방식이므로, D > 1이면 표본 사이에 놓인 첨두의 straddle 손실이 커진다.
- 압축필터는 설정당 하나로 고정되며 도플러 보상 필터뱅크는 없다. LFM의 거리-도플러 결합 영향은 C22가 펄스 내 도플러를 모의하지 않으므로 체인에 나타나지 않는다.
- 거리가 송신 펄스 길이(c·T_p/2, 기본 3 km) 이내인 빈은 C22의 이클립싱으로 반사파 일부가 지워져 압축 이득이 부족하다.
- 원형 상관의 정확성은 N_fft·fast_copy 관계에 의존하며, 이 관계는 C61·C12의 파생 계산이 보장한다. C31 자체는 이를 검사하지 않는다.
- 데이터는 단정밀도(float)로 저장되고 FFT도 단정밀도 버퍼에서 수행된다.
※ 알려진 제한사항(기준선 v1.0.0): 이 CSU는 입력 버퍼·FFT 계획·필터 스펙트럼의 NULL 검사를 하지 않고 엔진 생성·재구성 성공이라는 불변조건에 의존한다. 재구성 실패로 `PWR_RUN_FAULTED`가 된 엔진에 대해 `pwr_engine_start()`·`pwr_engine_step()`이 상태를 검사하지 않으므로, 해제된 `mf_spectrum`이나 `rx`를 참조할 수 있다(pwr_chain.c 46~53행, pwr_engine.c 1049·1121행).
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->rx`, `e->wf.mf_spectrum`, `e->plan_fast`, `e->n_pulses`, `e->n_samples`, `e->n_range`, `e->n_fast_fft`, `e->range_offset`, `e->range_decim`, `e->fast_copy`, `e->cfg.enable_pulse_compression`, `e->sigma_pc`이다. 출력은 `e->pc`[N_p×N_r]와 `e->profile_raw`[N_r]이다. 지역 데이터는 작업 버퍼 `e->fast_scratch`[N_fft](CPI 간 상태 없음), 1/N_p, 1/σ_pc²이다.
표: C31 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `e->rx`가 같은 CPI에 C22로 채워져 있고, `fast_copy` ≤ N_s, `fast_copy` + N_tx ≤ N_fft<br>○ `o + (N_r − 1)·D` < N_s(C12 `pwr_engine_compute_dims()`가 N_r을 줄여 보장)<br>○ `pwr_chain_raw_profile()`은 C23 클러터 주입 뒤에 호출되어야 함 |
| 오류, 예외처리 | ○ 반환값·오류 코드 없음(void). 입력 유효성은 설정 검증과 버퍼 할당 성공이라는 엔진 불변조건으로 보장<br>○ 압축 비활성 시 우회 경로(원시 표본 데시메이션)로 동작 지속<br>○ 위 알려진 제한사항 참조(FAULTED 상태 미차단) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회 동기 실행<br>○ 연산량: 펄스당 N_fft점 FFT·역FFT 각 1회와 N_fft 복소 곱 → O(N_p·N_fft·log N_fft). 기본 형상에서 CPI당 2048점 변환 64회<br>○ 원시 프로파일 O(N_p·N_r)<br>○ 소요시간은 클러터 주입과 합산하여 `stats.t_pulse_compress_ms`(EWMA)로 계측 |
| 메모리 사용 | ○ CPI 경로 동적 할당 없음<br>○ `pc` N_p×N_r×8 B(기본 250 KiB), `fast_scratch` N_fft×8 B(기본 16 KiB), `profile_raw` N_r×4 B<br>○ 입력 `rx` N_p×N_s×8 B(기본 약 521 KiB) |
| 데이터 전송방법 | ○ CPI 데이터 큐브(D-PWR-IEIR-009) 공유 메모리: `rx` 읽기 → `pc` 쓰기. 이후 C23·C32가 같은 스레드에서 `pc`를 이어서 처리<br>○ `profile_raw`는 C14가 `range_profile_raw_db`로 dB 변환하여 프레임 삼중 버퍼(D-PWR-IEIR-008)로 게시 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 작업자 스레드(또는 `pwr_engine_step()` 호출자) 문맥에서 `proc_lock` 보유 하에 실행되며, FFT 계획은 불변 객체이고 작업 버퍼는 단일 스레드 전용 |
##### 4.1.3.1.2 함수설명
아래 표는 C31 CSU의 주요 자료와 귀속 함수 전체이다.
표: C31 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Complex* | e->rx | [N_p×N_s] 수신 큐브(입력) |
| ^^ | PWR_Complex* | e->pc | [N_p×N_r] 압축 큐브(출력) |
| ^^ | PWR_Complex* | e->fast_scratch | [N_fft] 펄스별 FFT 작업 버퍼 |
| ^^ | PWR_FftPlan* | e->plan_fast | 고속시간 N_fft점 FFT 계획 |
| ^^ | PWR_Complex* | e->wf.mf_spectrum | [N_fft] 압축필터 스펙트럼(C21 산출) |
| ^^ | uint32_t | e->n_fast_fft, e->fast_copy | 고속시간 FFT 길이, 펄스당 복사 표본 수 |
| ^^ | uint32_t | e->range_offset, e->range_decim | 거리 시작 오프셋, 데시메이션 간격 |
| ^^ | pwr_real* | e->profile_raw | [N_r] MTI 전 원시 비디오 프로파일(선형, 잡음 = 1) |
| ^^ | double | e->sigma_pc | 압축 후 잡음 진폭(압축 비활성 시 1) |
| 함수 | void | pwr_chain_pulse_compress() | FFT 고속 상관 펄스 압축과 거리 데시메이션 |
| ^^ | void | pwr_chain_raw_profile() | 클러터 주입 후 펄스 방향 비코히어런트 평균 프로파일 산출 |
###### 4.1.3.1.2.1 pwr_chain_pulse_compress()
표: pwr_chain_pulse_compress() 함수 내역 {kv w=16,84}
| 기능 | 펄스마다 수신 행을 주파수 영역 상관으로 거리 압축하고 표시 거리 빈으로 데시메이션 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(rx, wf.mf_spectrum, plan_fast, fast_scratch, n_pulses, n_samples, n_range, n_fast_fft, range_offset, range_decim, fast_copy, cfg.enable_pulse_compression) |
| 출 력 | 없음(void) — e->pc[N_p×N_r] 갱신 |
| 처 리 | 1 펄스 p = 0 … N_p−1에 대해 다음을 반복한다.<br>  1.1 압축이 켜져 있으면 rx 행의 앞 fast_copy 표본을 작업 버퍼에 복사하고 나머지 N_fft − fast_copy 표본을 0으로 채운다.<br>  1.2 순방향 FFT를 수행한다.<br>  1.3 각 빈에 mf_spectrum을 곱한다.<br>  1.4 역방향 FFT(1/N 정규화)를 수행한다.<br>  1.5 pc[p][i] = w[o + i·D], i = 0 … N_r−1로 기록한다.<br>  1.6 압축이 꺼져 있으면 pc[p][i] = rx[p][o + i·D]로 기록한다.<br>2 STC는 적용하지 않는다(C22·C23에서 부과). |
작업 버퍼 하나를 모든 펄스에 재사용하므로 캐시 사용량이 N_fft 하나 분량으로 제한된다. 출력 번호가 곧 지연이므로 데시메이션 시작점 o에 별도의 군지연 보정을 더하지 않는다. 필터가 단위 첨두로 정규화되어 있으므로, 진폭 A로 주입된 정수 지연 반사파는 해당 빈에서 정확히 크기 A로 나타나고 잡음 진폭은 σ_pc가 된다.
###### 4.1.3.1.2.2 pwr_chain_raw_profile()
표: pwr_chain_raw_profile() 함수 내역 {kv w=16,84}
| 기능 | 클러터가 주입된 압축 큐브에서 펄스 방향 평균 전력을 잡음 기준으로 정규화하여 MTI 전 원시 비디오 프로파일을 산출 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(pc, n_pulses, n_range, sigma_pc) |
| 출 력 | 없음(void) — e->profile_raw[N_r](선형, 잡음 = 1) |
| 처 리 | 1 1/N_p와 1/σ_pc²를 구한다.<br>2 profile_raw를 0으로 지운다.<br>3 펄스마다, 거리 빈마다 \|pc\|²·(1/N_p)·(1/σ_pc²)를 누적한다. |
MTI 이전 큐브를 쓰므로 MTI·도플러 처리 이후의 A-scope 프로파일(C33)과 나란히 표시하면 클러터 억제량을 직접 비교할 수 있다. 펄스 순서로 바깥 루프를 돌려 `pc`의 행 우선 배치를 연속 접근한다.
#### 4.1.3.2 C32 MTI 처리 CSU(D-PWR-SFR-009)
##### 4.1.3.2.1 설계 제한사항
C32 CSU의 알고리즘 설계 결정과 근거는 다음과 같다.
○ 이항 지연선 상쇄기: 차수 K(2펄스 K = 1, 3펄스 K = 2, 4펄스 K = 3)의 계수 c = [1, −1], [1, −2, 1], [1, −3, 3, −1]을 저속시간 방향으로 적용하고 1/√Σc²로 정규화한다(각각 1/√2, 1/√6, 1/√20).
$$ y[p − K] = (1/√(Σ_t c_t²))·Σ_{t=0}^{K} c_t·x[p − t],   p = K, K+1, …, N_p − 1
$$ |H(f)|² = (2·sin(π·f·T_PRI))^(2K) / Σ_t c_t²
정규화 덕분에 |H(f)|²의 한 PRF 주기 평균이 1이 되어 백색잡음의 총 전력이 보존되고, 따라서 MTI를 켜도 dB 보정 전체가 바뀌지 않는다.
○ 제자리 순방향 연산: 출력 번호 p − K는 아직 필요한 가장 낮은 입력 번호보다 항상 작으므로 별도 버퍼 없이 `pc`에 제자리로 쓴다.
○ 유효 펄스 수 관리: K차 상쇄기는 K개 펄스를 소비하므로 N_v = N_p − K개만 코히어런트하게 쓸 수 있다. 결과를 0번 행부터 연속으로 기록하고(`mti_offset` = 0) `n_pulses_valid`를 N_v로 줄여, 도플러 단계가 영채움 불연속 없이 연속된 유효 기록만 보게 한다. C12는 같은 N_v 길이로 도플러 창과 정규화 계수 γ를 만든다.
○ 저속시간 평균 제거(DC removal): 거리 빈마다 펄스 평균을 빼서 펄스를 소비하지 않는 영도플러 노치를 만든다. 잡음 이득이 (1 − 1/N_p)로 1에 충분히 가까워(N_p = 32에서 약 −0.14 dB) 보정을 바꾸지 않는다.
○ 기본값은 OFF이다. 기본 형상에서는 도플러 필터뱅크가 클러터 분리를 담당하고, MTI는 그 앞단에 선택적으로 거는 전처리이다.
제한사항과 특이 특성은 다음과 같다.
- 코히어런트 적분 펄스 수가 N_v로 줄어든다(예: N_p = 32에서 4펄스 상쇄기 29펄스).
- 잡음 스펙트럼이 |H(f)|²로 착색되어 도플러 빈별 잡음 레벨이 0 dB에서 벗어난다. 계수식으로부터 ±PRF/2에서 평균 대비 2펄스 +3.0 dB, 3펄스 +4.3 dB, 4펄스 +5.1 dB가 되고 영도플러 부근은 깊게 억압된다. CFAR(C41)는 셀별 국부 잡음 추정으로 이를 흡수하지만, 전시 맵의 0 dB는 도플러 평균 기준이 된다.
- f = m·PRF에서 영점이 생기는 맹목 속도가 있으며, 첫 맹목 속도는 λ·PRF/2(기본 약 147 m/s)이다. 스태거 PRF 등 맹목 속도 회피 수단은 없다.
- 노치는 영도플러에 고정되어 있어(클러터 동기 MTI 아님) 클러터 평균 도플러(`clutter_mean_doppler_hz`)가 0이 아니면 상쇄 잔류가 커진다. 순환형(피드백) 상쇄기나 적응형 계수는 없다.
- 상쇄 후 `pc`의 N_v ~ N_p−1 행에는 MTI 이전 값이 남지만 후단에서 읽지 않는다.
- MTI 모드 변경은 차원 비교(`pwr_dims_equal()`)에 포함되어 전체 재구성을 거치므로, 데이터 큐브와 PPI·RTI 이력이 다시 할당되어 지워진다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->pc`, `e->cfg.mti_mode`, `e->n_pulses`, `e->n_range`이다. 출력은 제자리 갱신된 `e->pc`(앞 N_v행), `e->n_pulses_valid`, `e->mti_offset`이다. 지역 데이터는 정적 계수 표 `coeff_tab[5][4]`, 차수, 정규화 계수, 거리 빈별 평균(DC 제거)이다.
표: C32 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `pc`가 같은 CPI의 압축·클러터 주입·원시 프로파일을 마친 상태<br>○ `mti_mode` ∈ {0 … 4}, 상쇄기 모드이면 N_p > 모드 번호(설정 제한·검증이 보장) |
| 오류, 예외처리 | ○ OFF 또는 알 수 없는 모드 → 처리 생략, N_v = N_p 유지<br>○ N_p ≤ K → 처리 생략, N_v = N_p 유지<br>○ Σc² ≤ 0이면 정규화 계수 1(정적 표상 발생하지 않음)<br>○ 반환값 없음(void) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회 동기 실행<br>○ 연산량: 상쇄기 O((N_p − K)·N_r·(K + 1)), 평균 제거 O(2·N_p·N_r)<br>○ 소요시간 `stats.t_mti_ms`(EWMA) |
| 메모리 사용 | ○ 동적 할당 없음, 추가 버퍼 없이 `pc` 제자리 연산<br>○ 정적 계수 배열 `coeff_tab`(5×4 double, 160 B) |
| 데이터 전송방법 | ○ CPI 데이터 큐브(D-PWR-IEIR-009)의 `pc`를 제자리 갱신하고 `n_pulses_valid`로 유효 행 수를 C33에 전달 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 작업자 스레드 문맥에서 `proc_lock` 보유 하에 실행. 모드는 재구성(잠금 보유)으로만 바뀌므로 CPI 도중 변경되지 않음 |
##### 4.1.3.2.2 함수설명
아래 표는 C32 CSU의 주요 자료와 귀속 함수 전체이다.
표: C32 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | static const double[5][4] | coeff_tab | 모드별 이항 계수(OFF·DC 자리 미사용, 2·3·4펄스) |
| ^^ | int32_t | e->cfg.mti_mode | MTI 모드(`PWR_MtiMode`: OFF, DC_REMOVAL, TWO/THREE/FOUR_PULSE) |
| ^^ | uint32_t | e->n_pulses_valid | MTI 후 유효 펄스 수 N_v |
| ^^ | uint32_t | e->mti_offset | 첫 유효 펄스 번호(항상 0) |
| ^^ | PWR_Complex* | e->pc | [N_p×N_r] 제자리 갱신되는 압축 큐브 |
| 함수 | void | pwr_chain_mti() | 평균 제거 또는 이항 상쇄기 적용과 유효 펄스 수 갱신 |
###### 4.1.3.2.2.1 pwr_chain_mti()
표: pwr_chain_mti() 함수 내역 {kv w=16,84}
| 기능 | 저속시간 방향으로 평균 제거 또는 정규화된 2·3·4펄스 이항 상쇄기를 적용하고 유효 펄스 수를 갱신 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(pc, cfg.mti_mode, n_pulses, n_range) |
| 출 력 | 없음(void) — e->pc 앞 N_v행, e->n_pulses_valid, e->mti_offset |
| 처 리 | 1 n_pulses_valid = N_p, mti_offset = 0으로 초기화한다.<br>2 모드가 OFF이면 복귀한다.<br>3 모드가 DC_REMOVAL이면 거리 빈마다 펄스 평균을 구해 각 펄스에서 빼고 복귀한다.<br>4 2·3·4펄스 모드이면 차수 K = 1·2·3으로 정하고, 그 밖의 모드는 복귀한다.<br>5 N_p ≤ K이면 복귀한다.<br>6 계수 c = coeff_tab[K+1]과 정규화 계수 1/√Σc²를 구한다.<br>7 p = K … N_p−1에 대해 거리 빈마다 Σ c_t·pc[p−t]를 배정밀도로 누적하고 정규화하여 pc[p−K]에 기록한다.<br>8 n_pulses_valid = N_p − K로 둔다. |
계수 곱의 누적은 배정밀도로 수행하고 결과만 단정밀도로 저장하므로, 큰 클러터 성분을 상쇄할 때 단정밀도로 누적하는 경우보다 반올림 오차가 작다. 상쇄 결과의 시간 기준은 입력 대비 K/2 펄스만큼 이동하지만 도플러 단계는 전력만 쓰므로 위상 보정은 하지 않는다.
#### 4.1.3.3 C33 도플러 처리·산출물 생성 CSU(D-PWR-SFR-010)
##### 4.1.3.3.1 설계 제한사항
C33 CSU의 알고리즘 설계 결정과 근거는 다음과 같다.
○ 전치·창·영채움 FFT: 거리 빈마다 유효 펄스 N_v개에 도플러 창 w_d를 곱해 `slow`의 한 행으로 전치하고, N_d까지 영으로 채운 뒤 N_d점 FFT를 수행한다. 창은 C12가 N_v 길이의 대칭형(분모 N_v − 1)으로 만든다.
$$ S_r[k] = Σ_{m=0}^{N_v−1} w_d[m]·pc_m[r]·exp(−j·2π·k·m / N_d),   k = 0, 1, …, N_d − 1
기본 형상은 32펄스를 64빈으로 영채움(2배 과표본화)하여 도플러 첨두의 표본화 손실을 줄이고 첨두 위치 추정을 돕는다.
○ 축 재배열(fftshift와 축 반전의 결합): 게시되는 도플러 축은 거리변화율(양수 = 멀어짐)이 증가하는 방향이어서 0번 행이 가장 빨리 접근하는 표적이다. 출력 행 j는 부호 있는 도플러 번호 m = N_d/2 − 1 − j를 읽는다.
$$ k(j) = (N_d/2 − 1 − j + N_d) mod N_d,   v(j) = (λ·PRF / (2·N_d))·(j − N_d/2 + 1)
영도플러는 j₀ = N_d/2 − 1행(기본 31행)에 놓인다. 별도의 fftshift 패스 없이 이 번호 사상으로 전시 순서의 전력맵에 곧바로 전치 기록한다. 기본 형상에서 도플러 빈 간격은 약 2.30 m/s, 비모호 속도는 ±λ·PRF/4 ≈ ±73.7 m/s이다.
○ SNR 정규화: C12가 계산한 γ를 전력에 곱한다.
$$ γ = 1 / ( σ_pc·√(Σ_{m<N_v} w_d[m]²) ),   rd_pow[j][r] = γ²·|S_r[k(j)]|²
분산 σ_pc²의 백색잡음에서 E|S|² = σ_pc²·Σw²이므로 잡음 평균은 정확히 1(0 dB)이다. 펄스당 압축 진폭 A인 표적이 빈 중앙에 있으면 |S|² = A²(Σw)²이므로 rd_pow = (A²/σ_pc²)·N_v/ENBW_d, 곧 단일 펄스 SNR에 코히어런트 적분 이득을 곱하고 도플러 창 손실을 뺀 적분 후 SNR로 읽힌다. MTI 정규화(1/√Σc²)가 σ_pc 기준을 유지하므로 MTI 여부와 무관하다.
○ 비코히어런트 대체: 도플러 처리가 꺼져 있거나 N_v < 2이면 거리 빈마다 (1/N_v)·Σ|pc|²/σ_pc²를 모든 도플러 행에 복제하여 맵과 A-scope가 계속 같은 척도로 동작하게 한다.
○ A-scope 프로파일: 거리 빈마다 도플러 방향 최대값을 취하는 고전적 최대값 유지 A-scope를 만들고, 그 최대값이 나온 행 번호를 기록한다. C41은 이 행 번호로 A-scope가 실제로 보여주는 셀의 CFAR 임계값을 재탐색 없이 `thresh_prof`에 기록한다.
$$ P_prof[r] = max_j rd_pow[j][r],   j*(r) = argmax_j rd_pow[j][r]
○ dB 변환: 맵 전체를 10·log10으로 변환하며 1e−30 이하 값은 −200 dB(`PWR_DB_FLOOR`)로 바꾸어 전시에 −∞·NaN이 전달되지 않게 한다.
○ 잡음바닥 추정: 맵을 간격 s로 추출한 표본의 중앙값을 ln 2로 나눈다. 잡음 셀 전력은 지수분포이고 그 중앙값은 평균의 ln 2배이므로, 표적과 클러터 능선에 둔감한 중앙값을 불편 평균 추정으로 바꾼 것이다. 깨끗한 맵은 0.0 dB로 읽힌다.
$$ P̂_n = median{ rd_pow[t·s] } / ln 2,   s = max(1, ⌊N_d·N_r / 2048⌋)
추정값은 `stats.measured_noise_floor_db`로 게시되어 콘솔의 상태 표시, 색상 범위, A-scope 기준선에 쓰인다. 커서 거리 빈의 도플러 스펙트럼은 C14가 게시 시 `rd_db`의 해당 열을 잘라 만든다.
제한사항과 특이 특성은 다음과 같다.
- 영채움으로 이웃 도플러 빈 사이에 상관이 생기며, 도플러 창(기본 Hamming)이 주엽을 넓혀 상관 길이를 더 늘린다. 이 상관은 CFAR 기준 셀의 독립성 가정을 약화시키지만 C33에서 보정하지 않는다.
- 단일 PRF이므로 ±λ·PRF/4를 넘는 속도는 접혀 나타나며 모호성 해소는 하지 않는다.
- 잡음바닥 추정은 지수분포(레일리 잡음) 가정에 기반하므로, MTI로 착색된 잡음이나 맵 대부분을 덮는 클러터·K-분포 해면에서는 편향될 수 있다. 이 값은 전시·통계용이며 탐지 임계값에는 쓰이지 않는다(C41은 셀별 국부 추정을 쓴다).
- 잡음바닥 추정은 C41이 할당한 `cfar.train_scratch`(용량 4096 이상)를 빌려 쓰므로 C41 작업영역 할당에 의존한다.
- 비코히어런트 대체 시 모든 도플러 행이 같으므로 CFAR 도플러축 기준 셀은 정보를 더하지 않는다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->pc`(앞 N_v행), `e->n_pulses_valid`, `e->doppler_window`, `e->doppler_norm`(γ), `e->sigma_pc`, `e->plan_slow`, `e->cfg.enable_doppler_processing`, `e->cfar.train_scratch`/`train_capacity`이다. 출력은 `e->slow`[N_r×N_d], `e->rd_pow`·`e->rd_db`[N_d×N_r], `e->profile_pow`·`e->profile_peak_j`[N_r], `e->stats.measured_noise_floor_db`이다. 지역 데이터는 γ², 재배열 번호 k, 추출 간격, 표본 수이다.
표: C33 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ C32가 `n_pulses_valid`와 앞 N_v행을 확정한 상태<br>○ N_d는 2의 거듭제곱이고 N_d ≥ N_p ≥ N_v(설정 검증 보장)<br>○ `doppler_window`와 `doppler_norm`은 같은 N_v로 C12가 계산 |
| 오류, 예외처리 | ○ 도플러 처리 꺼짐 또는 N_v < 2 → 비코히어런트 평균 대체(N_v = 0이면 분모 1로 보호)<br>○ dB 변환에서 1e−30 이하 → −200 dB<br>○ 잡음 추정 버퍼 없음 또는 용량 < 16 → 1.0(0 dB) 반환, 추출 표본 < 8 → 1.0 반환<br>○ 반환값 없음(void) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회 동기 실행(도플러 → 산출물 순)<br>○ 연산량: 전치 O(N_r·N_d), FFT O(N_r·N_d·log N_d), 재배열·정규화·최대값·dB 변환 각 O(N_d·N_r), 잡음 추정 평균 O(2048)(quickselect)<br>○ 기본 형상에서 CPI당 64점 FFT 1000회<br>○ 소요시간 `stats.t_doppler_ms`(EWMA) |
| 메모리 사용 | ○ CPI 경로 동적 할당 없음<br>○ `slow` N_r×N_d×8 B(기본 500 KiB), `rd_pow`·`rd_db` 각 N_d×N_r×4 B(기본 250 KiB), `profile_pow`·`profile_peak_j` 각 N_r×4 B<br>○ 잡음 추정은 기존 CFAR 작업 버퍼를 일시 사용 |
| 데이터 전송방법 | ○ CPI 데이터 큐브(D-PWR-IEIR-009): `rd_pow`·`profile_peak_j` → C41, `profile_pow` → C34, `rd_db` → C14<br>○ C14가 `rd_db`, `profile_pow`(dB), 커서 열 스펙트럼, 잡음바닥을 프레임 삼중 버퍼(D-PWR-IEIR-008)로 게시 |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 작업자 스레드 문맥에서 `proc_lock` 보유 하에 실행. CFAR 작업 버퍼 차용은 C41 실행 이전에 끝나므로 같은 스레드 안에서 충돌하지 않음 |
##### 4.1.3.3.2 함수설명
아래 표는 C33 CSU의 주요 자료와 귀속 함수 전체이다.
표: C33 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Complex* | e->slow | [N_r×N_d] 창 적용·영채움된 저속시간 행과 FFT 결과 |
| ^^ | pwr_real* | e->rd_pow | [N_d×N_r] SNR 정규화 거리-도플러 전력맵(선형) |
| ^^ | pwr_real* | e->rd_db | [N_d×N_r] dB 맵 |
| ^^ | pwr_real* | e->profile_pow | [N_r] 도플러 최대값 A-scope 프로파일 |
| ^^ | uint32_t* | e->profile_peak_j | [N_r] 프로파일 최대값의 도플러 행 번호 |
| ^^ | pwr_real* | e->doppler_window | [N_p] 도플러 창(앞 N_v개 유효, C12 생성) |
| ^^ | double | e->doppler_norm | 도플러 정규화 계수 γ(C12 계산) |
| ^^ | PWR_FftPlan* | e->plan_slow | N_d점 FFT 계획 |
| ^^ | double | e->stats.measured_noise_floor_db | 추정 잡음바닥 [dB] |
| 함수 | void | pwr_chain_doppler() | 전치·창·영채움 도플러 FFT, 축 재배열, SNR 정규화 |
| ^^ | static double | pwr_estimate_noise_floor() | 간격 추출 중앙값/ln 2 잡음바닥 추정 |
| ^^ | void | pwr_chain_products() | A-scope 프로파일·argmax 행, dB 맵, 잡음바닥 산출 |
###### 4.1.3.3.2.1 pwr_chain_doppler()
표: pwr_chain_doppler() 함수 내역 {kv w=16,84}
| 기능 | 유효 펄스를 거리 빈별로 전치·창 적용·영채움하여 도플러 FFT를 수행하고, 전시 순서로 재배열한 SNR 정규화 전력맵을 생성 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(pc, n_pulses_valid, n_range, n_doppler, doppler_window, doppler_norm, sigma_pc, plan_slow, cfg.enable_doppler_processing) |
| 출 력 | 없음(void) — e->slow, e->rd_pow[N_d×N_r] |
| 처 리 | 1 도플러 처리가 꺼져 있거나 N_v < 2이면 거리 빈마다 (1/N_v)·Σ\|pc\|²/σ_pc²를 구해 모든 도플러 행에 기록하고 복귀한다.<br>2 거리 빈 r마다 slow[r][m] = w_d[m]·pc[m][r](m < N_v)로 전치하고, N_d > N_v이면 나머지를 0으로 채운다.<br>3 거리 빈마다 slow 행에 N_d점 순방향 FFT를 수행한다.<br>4 출력 행 j마다 k = (N_d/2 − 1 − j + N_d) mod N_d를 구한다.<br>  4.1 거리 빈마다 rd_pow[j][r] = \|slow[r][k]\|²·γ²로 기록한다. |
전치와 재배열을 각각 한 번의 순회로 처리하여, FFT는 연속 메모리 행에서 수행되고 최종 쓰기는 전시 순서의 연속 행으로 수행된다. 재배열 단계는 `slow`를 열 방향(보폭 N_d)으로 읽어 `rd_pow`의 행으로 연속 기록하는 전치 쓰기이며, 이 번호 사상이 fftshift와 축 반전을 겸하므로 별도의 패스가 없다(C71의 `pwr_fftshift()`는 체인에서 호출되지 않는다).
###### 4.1.3.3.2.2 pwr_estimate_noise_floor()
표: pwr_estimate_noise_floor() 함수 내역 {kv w=16,84}
| 기능 | 거리-도플러 전력맵의 간격 추출 표본 중앙값을 ln 2로 나누어 잡음 평균 전력을 강건하게 추정 |
| 모함수명 | pwr_chain_products() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(rd_pow, n_range, n_doppler, cfar.train_scratch, cfar.train_capacity) |
| 출 력 | double — 잡음 평균 전력 추정(선형, 정상 시 약 1.0) |
| 처 리 | 1 전체 셀 수 N = N_r·N_d와 간격 s = max(1, N/2048)을 구한다.<br>2 작업 버퍼가 없거나 용량 < 16이면 1.0을 반환한다.<br>3 i = 0, s, 2s, …(N 미만, 용량 이내)의 rd_pow를 작업 버퍼에 복사한다.<br>4 표본이 8개 미만이면 1.0을 반환한다.<br>5 quickselect(`pwr_select_kth_f32()`)로 중앙값(⌊n/2⌋번째)을 구해 0.6931471805599453(ln 2)으로 나누어 반환한다. |
quickselect는 작업 버퍼를 재배열하지만, 그 버퍼는 이후 C41이 기준 셀 저장용으로 덮어쓰므로 영향이 없다. 표본을 약 2048개로 제한하여 맵 크기와 무관하게 비용이 거의 일정하다.
###### 4.1.3.3.2.3 pwr_chain_products()
표: pwr_chain_products() 함수 내역 {kv w=16,84}
| 기능 | 거리-도플러 전력맵으로부터 최대값 유지 A-scope 프로파일과 그 도플러 행, dB 맵, 잡음바닥 통계를 산출 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(rd_pow, n_range, n_doppler) |
| 출 력 | 없음(void) — e->profile_pow, e->profile_peak_j, e->rd_db, e->stats.measured_noise_floor_db |
| 처 리 | 1 profile_pow를 0, profile_peak_j를 0으로 초기화한다.<br>2 도플러 행 j마다, 거리 빈 r마다 rd_pow[j][r]이 현재 최대값보다 크면 최대값과 행 번호 j를 갱신한다.<br>3 맵 전체를 rd_db = `pwr_pow_to_db`(rd_pow)로 변환한다(1e−30 이하 → −200 dB).<br>4 `pwr_estimate_noise_floor()` 결과를 dB로 변환하여 stats.measured_noise_floor_db에 기록한다. |
최대값 탐색을 도플러 행 바깥 루프로 수행하여 `rd_pow`의 행 우선 배치를 연속 접근한다. A-scope는 MTI·도플러 처리 이후의 최대값이므로, C31의 원시 프로파일과 비교하면 클러터 억제와 적분 이득이 함께 드러난다.
#### 4.1.3.4 C34 전시영상 생성 CSU(D-PWR-SFR-011)
##### 4.1.3.4.1 설계 제한사항
C34 CSU의 알고리즘 설계 결정과 근거는 다음과 같다.
○ Q8 고정소수점 PPI 누적기: PPI 잔광은 게시용 8비트 영상이 아니라 uint16 Q8(65535 = 255.0 영상 레벨) 누적기에 쌓는다. 8비트로 저장하면 CPI당 감쇠 곱셈이 최대 한 레벨씩 내림되어, 잔광이 CPI당 한 레벨씩 선형으로 떨어지고(1회전당 약 230레벨) 운용자가 고른 시정수와 무관하게 한 스캔 안에 화면이 지워진다. 소수부 8비트를 두면 이 양자화 손실이 1회전당 1/4레벨 미만으로 줄어든다.
○ 지수 잔광과 배치 감쇠: 잔광 시정수 τ_p > 0이면 감쇠 대기 CPI 수 n을 늘리고, n이 배치 크기 B에 이르면 누적된 감쇠를 Q16 계수로 한꺼번에 곱한다.
$$ B = 4 (τ_p ≥ 32·T_CPI),   B = 1 (τ_p < 32·T_CPI)
$$ f = min( max( ⌊65536·exp(−n·T_CPI/τ_p) + 0.5⌋, 0 ), 65536 ),   acc ← (acc·f) ≫ 16
감쇠 패스는 누적기 전 셀(기본 1024×1000)을 건드리므로 4 CPI마다 묶어 수행하되, 시정수가 CPI 32개 이상일 때만 묶어 한 배치 단계의 과도한 밝기 오차를 데시벨의 일부로 제한한다. 짧은 시정수는 매 CPI 감쇠하며, 그 경우 패스 비용은 CPI 예산에 비해 작다. 기본값(τ_p = 6 s, T_CPI ≈ 10.67 ms)에서 B = 4이다.
○ 빔 도장: 빔 중심 방위 셀 c와 반빔폭에 해당하는 도장 범위 s를 구하고, 범위 안의 셀마다 가우시안 방위 가중을 곱한 영상 레벨을 최대값 유지로 기록한다.
$$ Δaz = 360° / N_cell,   c = ⌊wrap360(az_b)/Δaz + 0.5⌋,   s = max(0, ⌊(θ_az/2)/Δaz⌋),   w_k = exp(−2.7726·(k·Δaz/θ_az)²)
$$ v = min( max( (P_dB[r] + 6)·(65535/60)·w_k, 0 ), 65535 ),   acc[(c + k) mod N_cell][r] ← max( acc, ⌊v + 0.5⌋ ),   k = −s … s
영상은 잡음바닥 기준 −6 dB ~ +54 dB의 고정 60 dB 창으로 사상하며, 이는 실제 PPI의 대수 수신기 동작을 본뜬 것이다. 기본 형상에서 Δaz ≈ 0.352°, s = 2이므로 CPI마다 5셀(약 1.76°)을 칠하며 CPI당 빔 회전량(약 1.54°)을 덮는다. 게시 시 C14가 acc ≫ 8로 8비트 영상을 만든다.
○ RTI 링버퍼: 머리 위치를 한 칸 전진시킨 뒤 그 행에 프로파일 dB 값을 기록하므로, `rti_head`는 항상 가장 최근 행을 가리킨다. 소비자는 `rti_head`를 함께 받아 시간 순서로 다시 배열한다.
$$ head ← (head + 1) mod N_rows,   rti[head][r] = 10·log10 P_prof[r]
제한사항과 특이 특성은 다음과 같다.
- 잔광 시정수 0은 "잔광 없음"이 아니라 감쇠 생략, 곧 무한 최대값 유지로 동작한다(콘솔 슬라이더 하한이 0 s). 화면을 지우려면 엔진 리셋이 필요하다.
- 도장은 CPI 중심 방위 ±반빔폭만 칠한다. CPI당 빔 회전량 360°·T_CPI/T_scan이 도장 폭 (2s + 1)·Δaz보다 크면(고속 회전, 좁은 빔, 긴 CPI) PPI에 방위 공백이 생긴다.
- 방위 가중은 전력이 아니라 dB 오프셋에 곱해지는 전시 영역 가중이다.
- PPI는 MTI·도플러 처리 이후의 도플러 최대값 프로파일을 그리며, 원시 비디오나 탐지 결과를 그리지 않는다(플롯·트랙 겹쳐 그리기는 U21이 담당).
- RTI는 스캔이 아니라 CPI마다 한 행을 쌓으므로 기본 256행은 약 2.7 s 이력이다. 회전 안테나에서는 연속된 행이 서로 다른 방위에서 온다.
- PPI·RTI 이력은 엔진 리셋(C11)과 전체 재구성(버퍼 재할당) 시 지워지고, 경량 재구성에서는 유지되며 감쇠 대기 CPI 수만 0으로 초기화된다.
입력·출력·지역 데이터는 다음과 같다. 입력은 `e->profile_pow`, `e->beam_azimuth_deg`, `e->cfg.azimuth_beamwidth_deg`, `e->cfg.ppi_persistence_s`, `e->dm.cpi_duration_s`, `e->ppi_cells`, `e->rti_rows`, `e->n_range`이다. 출력은 `e->ppi_accum`, `e->ppi_decay_pending`, `e->rti`, `e->rti_head`이다. 지역 데이터는 하한 −6 dB, 척도 65535/60, 배치 크기, 감쇠 계수 f, 도장 범위와 가중이다.
표: C34 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ C33이 같은 CPI의 `profile_pow`를 산출한 뒤 호출(추적 처리 후, 프레임 게시 전)<br>○ N_cell ∈ [64, 2048], N_rows ∈ [16, 512], τ_p ∈ [0, 60] s(설정 제한 보장) |
| 오류, 예외처리 | ○ `ppi_accum`이 NULL이면 PPI 갱신 생략<br>○ `rti`가 NULL이거나 행 수 0이면 RTI 갱신 생략<br>○ 영상 레벨 0 ~ 65535 포화, 감쇠 계수 0 ~ 65536 제한(uint32 곱셈 범위 내)<br>○ 방위 셀 번호는 양의 나머지 연산으로 0 ~ N_cell−1에 감음<br>○ 반환값 없음(void) |
| 입력에 대한 응답 및 응답시간 | ○ CPI마다 1회 동기 실행<br>○ 연산량: 감쇠 O(N_cell·N_r)(배치 시 B CPI마다 1회), 도장 O((2s+1)·N_r), RTI O(N_r)<br>○ 별도 단계 계측 없이 `stats.t_total_ms`에 포함 |
| 메모리 사용 | ○ CPI 경로 동적 할당 없음<br>○ `ppi_accum` N_cell×N_r×2 B(기본 1024×1000 → 약 2.0 MB), `rti` N_rows×N_r×4 B(기본 256×1000 → 약 1.0 MB) |
| 데이터 전송방법 | ○ 엔진 내장 누적기·링버퍼에 기록하고, C14가 게시 시 `ppi_video`(acc ≫ 8)와 `rti_db`·`rti_head`로 복사하여 프레임 삼중 버퍼(D-PWR-IEIR-008)로 전달<br>○ 콘솔에서는 U21(PPI)·U15(RTI)가 전시(D-PWR-IEIR-014) |
| 인터럽트 처리조건 | ○ 해당 없음. 하드웨어 인터럽트를 사용하지 않음<br>○ 작업자 스레드 문맥에서 `proc_lock` 보유 하에 실행. 누적기는 게시 시 복사되므로 소비자 스레드가 누적기를 직접 읽지 않음 |
##### 4.1.3.4.2 함수설명
아래 표는 C34 CSU의 주요 자료와 귀속 함수 전체이다.
표: C34 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | uint16_t* | e->ppi_accum | [N_cell×N_r] Q8 PPI 잔광 누적기(65535 = 255.0) |
| ^^ | uint32_t | e->ppi_cells | PPI 방위 셀 수(기본 1024) |
| ^^ | uint32_t | e->ppi_decay_pending | 마지막 감쇠 이후 경과 CPI 수 |
| ^^ | double | e->cfg.ppi_persistence_s | 잔광 시정수 τ_p(기본 6 s, 0이면 감쇠 없음) |
| ^^ | pwr_real* | e->rti | [N_rows×N_r] RTI 링버퍼(dB) |
| ^^ | uint32_t | e->rti_rows, e->rti_head | 링버퍼 행 수(기본 256), 최신 행 번호 |
| ^^ | 지역 상수(double) | lo_db, scale | 영상 사상 하한 −6.0 dB, 척도 65535/60 |
| 함수 | void | pwr_display_update_ppi() | 잔광 배치 감쇠와 빔 도장(최대값 유지) |
| ^^ | void | pwr_display_update_rti() | RTI 링버퍼 전진과 프로파일 dB 기록 |
###### 4.1.3.4.2.1 pwr_display_update_ppi()
표: pwr_display_update_ppi() 함수 내역 {kv w=16,84}
| 기능 | PPI Q8 누적기에 지수 잔광 감쇠를 배치로 적용하고, 빔이 조사한 방위 셀에 A-scope 프로파일을 영상 레벨로 최대값 유지 기록 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(profile_pow, beam_azimuth_deg, cfg.azimuth_beamwidth_deg, cfg.ppi_persistence_s, dm.cpi_duration_s, ppi_cells, n_range, ppi_accum, ppi_decay_pending) |
| 출 력 | 없음(void) — e->ppi_accum, e->ppi_decay_pending |
| 처 리 | 1 Δaz = 360/N_cell, 도장 범위 s, 중심 셀 c를 구하고 누적기가 없으면 복귀한다.<br>2 τ_p > 0이면 다음을 수행한다.<br>  2.1 배치 B(τ_p ≥ 32·T_CPI이면 4, 아니면 1)를 정하고 대기 수를 1 늘린다.<br>  2.2 대기 수 ≥ B이면 f = round(65536·exp(−n·T_CPI/τ_p))를 [0, 65536]으로 제한하여 전 셀에 acc = (acc·f) ≫ 16을 적용하고 대기 수를 0으로 둔다.<br>3 k = −s … s마다 셀 번호 (c + k) mod N_cell과 가중 w_k = exp(−2.7726·(kΔaz/θ_az)²)를 구한다.<br>  3.1 거리 빈마다 v = (P_dB + 6)·(65535/60)·w_k를 0 ~ 65535로 제한하고 반올림한다.<br>  3.2 v가 기존 누적값보다 크면 교체한다. |
감쇠를 먼저 적용하고 도장을 뒤에 하므로 방금 칠한 셀은 이번 CPI에 감쇠되지 않는다. 최대값 유지 방식이므로 강한 반사가 남긴 밝기는 같은 셀에 더 약한 값이 와도 줄지 않고 잔광 감쇠로만 사라지며, 이것이 스캔 간 표적 궤적이 PPI에 꼬리로 남는 원리이다.
###### 4.1.3.4.2.2 pwr_display_update_rti()
표: pwr_display_update_rti() 함수 내역 {kv w=16,84}
| 기능 | RTI 링버퍼의 머리를 한 행 전진시키고 그 행에 현재 A-scope 프로파일의 dB 값을 기록 |
| 모함수명 | pwr_engine_process_cpi() |
| 소스파일명 | PWRadarCore/src/pwr_chain.c |
| 입 력 | struct PWR_Engine* e(profile_pow, rti, rti_rows, rti_head, n_range) |
| 출 력 | 없음(void) — e->rti의 한 행, e->rti_head |
| 처 리 | 1 rti가 NULL이거나 행 수가 0이면 복귀한다.<br>2 rti_head = (rti_head + 1) mod N_rows로 전진한다.<br>3 거리 빈마다 rti[rti_head][r] = `pwr_pow_to_db`(profile_pow[r])를 기록한다. |
링버퍼를 회전시키는 대신 머리 번호만 옮기므로 CPI당 비용이 한 행(N_r) 쓰기로 일정하다. 링버퍼 전체는 게시 때 C14가 통째로 복사하며, 전시 측(U15)이 `rti_head`를 기준으로 시간 순서를 복원한다.
