### 4.1.7 C7 공통 기반 CSC(LIB)
C7 CSC는 PWRC CSCI의 최하위 계층으로서 고속 푸리에 변환, 공통 수치 연산, 운영체제 추상화, ABI 무결성 검사를 제공한다. 의존 방향은 단방향이며, `pwr_fft.h` → `pwr_math.h` → `pwr_platform.h` → 공개 헤더(`pwradar/pwr_types.h`, `pwradar/pwr_status.h`) 순으로만 포함한다. C7은 다른 CSC의 내부 자료구조를 참조하지 않으므로, 신호처리 사슬(C2~C5)과 엔진 제어(C1)를 운영체제·컴파일러와 분리하는 경계 역할을 한다.
운영체제 의존 코드는 `pwr_platform.c` 한 곳에만 둔다는 것이 이 CSC의 핵심 설계 결정이다(`pwr_platform.h` 머리 주석: PWRadarCore의 다른 파일은 `<windows.h>`·`<pthread.h>`를 포함하지 않는다). 유일한 의도적 예외는 C74의 `pwr_guard.c`로, 매크로 충돌을 검출하려고 `<windows.h>`를 먼저 포함하되 실행 코드를 생성하지 않는다. 수치 라이브러리·외부 FFT 라이브러리를 사용하지 않고 C 표준 라이브러리(libm)와 운영체제 기본 API만으로 구현하여, Windows(MSVC)와 Linux(GCC) 빌드에서 동일한 알고리즘이 실행되도록 하였다.
표: C7 CSC 구성 {w=12,13,21,22,32}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C71 고속 푸리에 변환 | D-PWR-IDR-003 | PWRadarCore/src/pwr_fft.c<br>pwr_fft.h | PWR_FftPlan | radix-4(+radix-2 1단) 시간 솎음 FFT/IFFT, 비트반전·트위들 사전계산, fftshift |
| C72 수치 연산 | D-PWR-IDR-004 | PWRadarCore/src/pwr_math.c<br>pwr_math.h | PWR_Rng, PWR_WindowType(공개) | 창함수 9종·코히어런트 이득·ENBW, PCG32 난수와 정규·지수·카이제곱·감마 분포, 정렬·quickselect, 2×2 선형대수·마할라노비스, I₀·erfc⁻¹, 복소·dB 인라인 연산 |
| C73 플랫폼 추상화 | D-PWR-ECRR-002 | PWRadarCore/src/pwr_platform.c<br>pwr_platform.h | PWR_Mutex, PWR_Cond, PWR_Thread | 스레드·뮤텍스·조건변수·원자연산·단조 시계·수면·64바이트 정렬 할당(Win32/POSIX 양 구현), 컴파일러 이식성 매크로 |
| C74 ABI 무결성 검사 | D-PWR-SSR-002 | PWRadarCore/src/pwr_guard.c<br>tools/check_name_collisions.py | PWR_Status 열거 값, PWR_Complex 배치 | Windows SDK 매크로(PWR_OK 등) 충돌 컴파일 차단, 상태코드 수치·표현 가정 정적 단언, 공개 식별자 전수 대조 게이트 |
#### 4.1.7.1 C71 고속 푸리에 변환 CSU(D-PWR-IDR-003)
##### 4.1.7.1.1 설계 제한사항
C71은 2의 거듭제곱 길이에 대한 시간 솎음(DIT) Cooley–Tukey FFT를 구현한다. log₂n의 짝수 부분은 radix-4 단으로, log₂n이 홀수이면 남는 한 단을 radix-2로 처리한다. 소스 헤더 주석은 이 구성이 순수 radix-2 대비 실수 곱셈을 약 25% 줄인다고 기술한다. 변환 정의는 다음과 같으며 순방향 변환은 정규화하지 않는다.
$$ X[k] = Σ_{m=0}^{n−1} x[m]·e^(−j2πkm/n),   k = 0, 1, …, n−1
$$ x[m] = conj( FFT( conj(X) ) )[m] / n
**계획 사전계산.** 계획(`PWR_FftPlan`)은 비트반전 순열표 `rev[n]`과 트위들 표 `tw[n/2]`를 보관한다. 트위들은 double 정밀도로 계산한 뒤 단정도(`pwr_real` = float)로 축소 저장한다. 변환 실행 함수는 메모리를 할당하지 않고 삼각함수를 호출하지 않으므로, 같은 길이에 대해서는 제어 흐름과 연산 횟수가 입력 값과 무관하게 일정하다. 이는 CPI 주기마다 같은 길이의 변환을 수천 회 반복하는 실시간 처리에서 시간 결정성을 확보하기 위한 설계 결정이다.
$$ W[k] = e^(−j2πk/n) = cos(2πk/n) − j·sin(2πk/n),   k = 0, …, n/2 − 1
**radix-4 나비 연산.** 부분 변환 길이 q(quarter)인 4개 묶음 x₀ = d[b+j], x₁ = d[b+j+q], x₂ = d[b+j+2q], x₃ = d[b+j+3q]에 대해, 트위들 색인 i₁ = j·(n/4q), i₂ = 2i₁, i₃ = 3i₁을 사용하여 다음을 계산한다.
$$ t₀ = x₀,  t₁ = x₂·W[i₁],  t₂ = x₁·W[i₂],  t₃ = x₃·W[i₃]
$$ x₀ ← (t₀ + t₂) + (t₁ + t₃),   x₂ ← (t₀ + t₂) − (t₁ + t₃)
$$ x₁ ← (t₀ − t₂) − j·(t₁ − t₃),   x₃ ← (t₀ − t₂) + j·(t₁ − t₃)
중간 두 피연산자를 교환하여(t₁은 +2q 위치, t₂는 +q 위치에서 읽음) 읽는 것은 의도된 설계이다. 비트반전 순열 뒤에는 4진 자릿수 반전이 남기 때문에, DFT-4의 입력을 (A, C, B, D) 순서로 취해야 반 길이 h와 2h의 radix-2 두 단을 연속 적용한 결과와 정확히 일치한다(`pwr_fft.c` 머리 주석의 유도). 교환하지 않으면 출력은 올바른 주파수 빈(bin)도, 그 재배열도 아니게 된다.
**트위들 표 크기 절감.** i₁ < n/4, i₂ < n/2는 항상 표 범위 안에 있으나 i₃ = 3i₁은 n/2 이상이 될 수 있다. 이때 W[k + n/2] = −W[k] 관계를 이용하여 tw[i₃ − n/2]의 부호를 반전해 사용하므로 트위들 표는 n/2개로 충분하다.
$$ W[k + n/2] = −W[k]
**제한·특이 특성.** 변환 길이는 2의 거듭제곱이며 2 ≤ n ≤ 2²²(`PWR_FFT_MAX_LOG2` = 22)이다. 자료형은 단정도 복소수(`PWR_Complex` = float 2개)이며, C74가 `PWR_Complex`가 실수 두 개로 빈틈없이 배치됨을 정적 단언으로 보장한다. `pwr_fftshift()`·`pwr_fftshift_real()`은 짝수 n을 가정하고 앞뒤 반을 교환하며, 현 기준선(v1.0.0)에서는 라이브러리 내부 호출처가 없는 예비 기능이다. 공개 API `pwr_fft_forward()`/`pwr_fft_inverse()`(C11)는 호출마다 계획을 생성·해제하므로, 같은 길이를 반복 변환하는 용도에는 O(n) 할당·삼각함수 비용이 매번 추가된다.
**이식성.** 플랫폼 의존 코드가 없으며, 포인터 별칭 배제 지시자 `PWR_RESTRICT`(MSVC `__restrict`, GCC `__restrict__`)와 64바이트 정렬 할당(`PWR_ALLOC_ARRAY`)만 C73에서 가져온다.
**입력/출력/지역 데이터.** 입력은 계획과 복소 버퍼(제자리)이며 출력은 같은 버퍼에 기록된 스펙트럼 또는 시간 신호이다. 지역 데이터는 나비 연산의 임시 복소수 8개와 색인뿐이다. 정확도는 자체시험 T1이 n = 2, 4, 8, 16, 32, 64, 256, 1024에 대해 직접 DFT 대비 상대 오차와 왕복(FFT→IFFT) RMS 오차가 모두 1×10⁻⁵ 미만인지로 판정한다.
표: C71 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ pwr_fft_plan_create(): n은 2의 거듭제곱이고 2 ≤ n ≤ 2²²<br>○ pwr_fft_run()/pwr_ifft_run(): 계획과 버퍼가 NULL이 아니고, 버퍼 길이가 계획 길이 n 이상(64바이트 정렬 권장)<br>○ pwr_fftshift()/pwr_fftshift_real(): n은 짝수 |
| 오류, 예외처리 | ○ out이 NULL이면 PWR_ERR_NULL_POINTER, 2의 거듭제곱이 아니거나 n < 2이면 PWR_ERR_INVALID_ARGUMENT, log₂n > 22이면 PWR_ERR_OUT_OF_RANGE를 반환<br>○ 표 할당이 하나라도 실패하면 부분 할당분을 해제하고 PWR_ERR_OUT_OF_MEMORY를 반환하며 *out은 NULL 유지<br>○ 실행 함수는 NULL 인수에 대해 무동작 반환(상태코드 없음)<br>○ 계획 길이와 버퍼 길이의 일치는 검사하지 않으므로 호출자 책임 |
| 입력에 대한 응답 및 응답시간 | ○ 변환 실행은 O(n·log₂n), 메모리 할당·삼각함수 호출 없이 동기 완료<br>○ 계획 생성은 비트반전 O(n·log₂n)와 삼각함수 n/2쌍 계산 후 완료<br>○ 같은 길이에 대해 자료 값과 무관한 일정한 제어 흐름 |
| 메모리 사용 | ○ 계획 1개 = PWR_FftPlan 구조체 + rev 4·n 바이트 + tw 8·(n/2) 바이트(약 8·n 바이트), 모두 64바이트 정렬 할당<br>○ 엔진은 plan_fast(n_fast_fft)와 plan_slow(n_doppler) 2개 계획을 보유<br>○ 변환 실행 중 추가 메모리 없음(제자리 변환) |
| 데이터 전송방법 | ○ 호출자 버퍼 포인터를 통한 제자리(in-place) 변환<br>○ 계획은 const 포인터로 전달되어 읽기 전용 공유 |
| 인터럽트 처리조건 | ○ 해당 없음. 순수 계산 함수로 비동기 사건을 처리하지 않음<br>○ 계획이 불변이므로 여러 스레드가 서로 다른 버퍼로 동시에 호출 가능 |
##### 4.1.7.1.2 함수설명
표: C71 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct PWR_FftPlan | PWR_FftPlan | 변환 계획(길이, 단 수, 순열표, 트위들 표) |
| ^^ | uint32_t | n, log2n | 변환 길이(2의 거듭제곱)와 log₂n |
| ^^ | uint32_t* | rev | [n] 비트반전 순열표 |
| ^^ | PWR_Complex* | tw | [n/2] 트위들 W[k] = e^(−j2πk/n) |
| ^^ | #define (22u) | PWR_FFT_MAX_LOG2 | 허용 최대 log₂n |
| 함수 | static uint32_t | pwr_bit_reverse() | bits 비트 폭에서 값의 비트 순서 반전 |
| ^^ | PWR_Status | pwr_fft_plan_create() | 길이 검증, 계획 할당, 순열표·트위들 사전계산 |
| ^^ | void | pwr_fft_plan_destroy() | 계획과 내부 표 해제 |
| ^^ | static void | pwr_fft_permute() | 비트반전 순열을 제자리 교환으로 적용 |
| ^^ | static void | pwr_fft_radix2_stage() | radix-2 나비 연산 1단 수행 |
| ^^ | static void | pwr_fft_radix4_stage() | radix-4 나비 연산 1단 수행(중간 피연산자 교환, i₃ 부호 접기) |
| ^^ | static void | pwr_fft_core() | 단 일정 실행(radix-2 0~1단 + radix-4 반복) |
| ^^ | void | pwr_fft_run() | 제자리 순방향 FFT |
| ^^ | void | pwr_ifft_run() | 제자리 역방향 FFT(켤레 기법, 1/n 정규화) |
| ^^ | void | pwr_fftshift() | 복소 스펙트럼 앞뒤 반 교환(DC 중앙화) |
| ^^ | void | pwr_fftshift_real() | 실수 배열 앞뒤 반 교환 |
###### 4.1.7.1.2.1 pwr_fft_plan_create()
표: pwr_fft_plan_create() 함수 내역 {kv w=16,84}
| 기능 | 길이 n의 FFT 계획을 생성하고 비트반전 순열표와 트위들 표를 사전 계산 |
| 모함수명 | pwr_engine_alloc_buffers(), pwr_fft_forward(), pwr_fft_inverse(), pwr_test_fft() |
| 소스파일명 | PWRadarCore/src/pwr_fft.c |
| 입 력 | PWR_FftPlan** out(생성 계획 수신 위치), uint32_t n(변환 길이) |
| 출 력 | PWR_Status(PWR_STATUS_OK 또는 오류 코드), *out에 생성된 계획(실패 시 NULL) |
| 처 리 | 1 out이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 *out을 NULL로 초기화하고, n이 2의 거듭제곱이 아니거나 2 미만이면 PWR_ERR_INVALID_ARGUMENT를 반환한다.<br>3 n을 오른쪽으로 이동하며 log2n을 구하고, 22를 넘으면 PWR_ERR_OUT_OF_RANGE를 반환한다.<br>4 계획 구조체를 64바이트 정렬로 0 초기화 할당하고 rev[n], tw[n/2]를 할당한다.<br>  4.1 어느 하나라도 실패하면 pwr_fft_plan_destroy()로 해제하고 PWR_ERR_OUT_OF_MEMORY를 반환한다.<br>5 k = 0…n−1에 대해 rev[k] = pwr_bit_reverse(k, log2n)을 기록한다.<br>6 k = 0…n/2−1에 대해 a = −2πk/n을 double로 계산하여 cos a, sin a를 float로 축소 저장한다.<br>7 *out에 계획을 기록하고 PWR_STATUS_OK를 반환한다. |
계획 생성은 변환에 필요한 모든 삼각함수 값을 미리 계산해 두는 유일한 지점이다. 트위들을 double로 계산한 뒤 단정도로 줄이는 이유는, 소스 주석에 따르면 레이다가 사용하는 모든 길이에서 스퓨리어스 바닥을 −150 dBc 아래로 유지하기 위해서이다. 계획은 생성 후 수정되지 않으므로 const 포인터로만 사용된다.
###### 4.1.7.1.2.2 pwr_fft_radix4_stage()
표: pwr_fft_radix4_stage() 함수 내역 {kv w=16,84}
| 기능 | 부분 변환 길이 quarter의 결과 네 개를 길이 4·quarter로 결합하는 radix-4 나비 연산 1단 |
| 모함수명 | pwr_fft_core() |
| 소스파일명 | PWRadarCore/src/pwr_fft.c |
| 입 력 | PWR_Complex* d(데이터), const PWR_Complex* tw(트위들 표), uint32_t n(전체 길이), uint32_t quarter(입력 부분 변환 길이) |
| 출 력 | 없음(void), d 제자리 갱신 |
| 처 리 | 1 len = 4·quarter, stride = n/len, nhalf = n/2를 계산한다.<br>2 블록 시작 base = 0, len, 2·len, …와 블록 내 j = 0…quarter−1에 대해 x0~x3 = d[base + j + {0, 1, 2, 3}·quarter]를 지정한다.<br>3 i1 = j·stride, i2 = 2·i1, i3 = 3·i1을 구하고, i3 ≥ nhalf이면 i3에서 nhalf를 빼고 부호 반전 표시를 설정한다.<br>4 t0 = x0, t1 = x2·tw[i1], t2 = x1·tw[i2], t3 = x3·tw[i3]를 계산하고 표시가 있으면 t3의 부호를 반전한다.<br>5 s0 = t0 + t2, s1 = t0 − t2, s2 = t1 + t3, s3 = t1 − t3를 구한다.<br>6 x0 = s0 + s2, x2 = s0 − s2, x1 = s1 − j·s3, x3 = s1 + j·s3를 제자리에 기록한다. |
−j·s3는 복소 곱셈 없이 (s3.im, −s3.re)로 계산하여 곱셈 수를 줄인다. 트위들 색인은 stride 배수로 표를 건너뛰어 읽으므로 단마다 별도 표가 필요 없다.
###### 4.1.7.1.2.3 pwr_fft_run()
표: pwr_fft_run() 함수 내역 {kv w=16,84}
| 기능 | 계획을 사용한 제자리 순방향 FFT |
| 모함수명 | pwr_chain_pulse_compress(), pwr_chain_doppler(), pwr_waveform_build(), pwr_fft_forward(), pwr_test_fft() |
| 소스파일명 | PWRadarCore/src/pwr_fft.c |
| 입 력 | const PWR_FftPlan* p(계획), PWR_Complex* data(길이 n 버퍼) |
| 출 력 | 없음(void), data에 비정규화 스펙트럼 X[k] 기록 |
| 처 리 | 1 p 또는 data가 NULL이면 반환한다.<br>2 pwr_fft_permute()로 rev[i] > i인 쌍만 교환하여 비트반전 순열을 적용한다.<br>3 pwr_fft_core()를 호출한다.<br>  3.1 log2n이 홀수이면 pwr_fft_radix2_stage(half = 1)를 수행하고 half = 2로 둔다.<br>  3.2 half < n인 동안 pwr_fft_radix4_stage(quarter = half)를 수행하고 half를 4배로 늘린다. |
교환 조건 rev[i] > i는 각 쌍을 한 번만 교환하도록 보장한다. 단 일정은 log₂n의 홀짝만으로 결정되므로 분기 예측과 무관하게 동일 길이에서 동일한 연산 순서를 따른다.
###### 4.1.7.1.2.4 pwr_ifft_run()
표: pwr_ifft_run() 함수 내역 {kv w=16,84}
| 기능 | 켤레 기법을 이용한 제자리 역방향 FFT(1/n 정규화 포함) |
| 모함수명 | pwr_chain_pulse_compress(), pwr_waveform_build(), pwr_fft_inverse(), pwr_test_fft() |
| 소스파일명 | PWRadarCore/src/pwr_fft.c |
| 입 력 | const PWR_FftPlan* p(계획), PWR_Complex* data(길이 n 스펙트럼) |
| 출 력 | 없음(void), data에 시간 영역 신호 x[m] 기록 |
| 처 리 | 1 p 또는 data가 NULL이면 반환한다.<br>2 모든 표본의 허수부 부호를 반전한다.<br>3 pwr_fft_permute()와 pwr_fft_core()로 순방향 변환을 수행한다.<br>4 inv = 1/n을 double로 계산하여 단정도로 축소한다.<br>5 실수부에 inv를 곱하고, 허수부는 부호를 반전한 뒤 inv를 곱한다. |
역변환 전용 트위들 표를 두지 않고 순방향 계획을 재사용하므로 계획 메모리가 절반으로 유지된다. 정규화는 역변환에서만 수행하여, 펄스 압축의 FFT→곱→IFFT 경로에서 이득이 정확히 1배로 보존된다.
#### 4.1.7.2 C72 수치 연산 CSU(D-PWR-IDR-004)
##### 4.1.7.2.1 설계 제한사항
**(1) 진폭 창함수.** `pwr_window_generate()`는 공개 열거형 `PWR_WindowType`의 9종(값 0~8)을 생성한다. 모든 창은 MATLAB 창함수의 기본 'symmetric' 관례와 같은 분모 n−1 대칭 정의를 사용하며, 최대값이 1이 되도록 정규화된 형태로 비교 가능하게 하였다. 생성 후에는 0 이하 값을 0으로 고정한다. 주석에 따르면 3항 코사인 계열은 단정도에서 끝점이 몇 ulp 음수가 되어 정합필터에서 위상 반전으로 나타나기 때문이다. n = 1이면 1.0 하나를 기록한다.
$$ 직사각형: w[i] = 1
$$ Hann: w[i] = 0.5 − 0.5·cos(2πi/(n−1))
$$ Hamming: w[i] = 0.54 − 0.46·cos(2πi/(n−1))
$$ Blackman: w[i] = 0.42 − 0.5·cos t + 0.08·cos 2t,   t = 2πi/(n−1)
$$ Blackman–Harris: w[i] = 0.35875 − 0.48829·cos t + 0.14128·cos 2t − 0.01168·cos 3t
$$ Kaiser(β = 6): w[i] = I₀(β·√(1 − r²)) / I₀(β),   r = 2i/(n−1) − 1
Taylor 창은 부엽 준위 SLL과 n̄에 대해 폐형 계수 F_m으로 계산한다. `PWR_WIN_TAYLOR_35DB`는 SLL = 35 dB·n̄ = 4, `PWR_WIN_TAYLOR_50DB`는 SLL = 50 dB·n̄ = 5를 사용하며, n̄는 2~8로 제한된다(계수 배열 `Fm[8]`). 계산 후 음수는 0으로 하고 최대값으로 정규화한다.
$$ A = acosh(10^(SLL/20)) / π,   σ² = n̄² / (A² + (n̄ − 0.5)²)
$$ F_m = (−1)^(m+1) · Π_{k=1}^{n̄−1} [1 − m²/(σ²·(A² + (k − 0.5)²))] / (2 · Π_{k≠m} [1 − m²/k²])
$$ w(x) = 1 + 2·Σ_{m=1}^{n̄−1} F_m·cos(2πmx),   x = i/(n−1) − 0.5
Dolph–Chebyshev 창(`PWR_WIN_CHEBYSHEV_60DB`, SLL = 60 dB)은 Chebyshev 다항식 표본의 역 DFT로 계산하고 최대 절대값으로 정규화한다. |x| > 1 구간은 cosh, 그 밖은 cos 분기를 사용한다. 이 계산은 n²회의 삼각·쌍곡함수 호출이 필요한 O(n²) 연산이므로 보정 갱신 시점에만 사용하고 CPI 처리 경로에서는 호출하지 않는다.
$$ x₀ = cosh(acosh(r)/(n−1)),   r = 10^(SLL/20)
$$ w[i] = Σ_{k=0}^{n−1} T_{n−1}(x₀·cos(π(k + 0.5)/n)) · cos(2πk·(i/n − 0.5 + 0.5/n))
창의 이득 지표는 다음과 같이 계산한다. 헤더 주석에 따르면 코히어런트 이득(CG)은 피크 신호 진폭 손실이고, 등가 잡음 대역폭(ENBW, 빈 단위)은 SNR 손실 인자이다. C12 `pwr_engine_refresh_calibration()`은 도플러 창의 CG와 ENBW를 모두 계산하고, C21 `pwr_waveform_build()`는 거리 창의 ENBW만 계산한다. w가 NULL이거나 n = 0이면 두 함수 모두 1.0을 반환하며, ENBW는 Σw = 0일 때에도 1.0을 반환한다.
$$ CG = (1/n)·Σ w[i],   ENBW = n·Σ w[i]² / (Σ w[i])²
**(2) 난수 발생.** PCG32(XSH-RR 출력 변환)를 채택하였다. 헤더 주석에 따르면 상태가 작고 통계적 품질이 우수하며, libc에 의존하지 않아 컴파일러가 달라도 정수 난수열이 정확히 재현되기 때문이다. 시드 설정은 state = 0, inc = 2·stream + 1로 둔 뒤 1회 전진, state += seed, 다시 1회 전진한다.
$$ s_(k+1) = s_k · 6364136223846793005 + inc   (mod 2⁶⁴)
$$ out = rotr32( ((s_k ≫ 18) ⊕ s_k) ≫ 27,  s_k ≫ 59 )
균등 난수는 두 번의 32비트 추출에서 27비트와 26비트를 취해 53비트 가수를 만든다. 주석은 정규 분포 꼬리의 품질을 위해서라고 밝힌다. `pwr_rng_uniform_pos()`는 0을 2⁻⁵³으로 바꾸어 log 인수로 안전한 (0, 1] 값을 준다.
$$ U = (h·2²⁶ + l) / 2⁵³ ∈ [0, 1),   h = u₁ ≫ 5 (27비트),  l = u₂ ≫ 6 (26비트)
정규 난수는 Marsaglia 극좌표법으로 생성하며 한 번에 얻는 두 편차 중 하나를 `spare`에 저장해 다음 호출에서 반환한다. 지수 난수는 −ln U이고, 카이제곱(2k 자유도, 단위 평균)은 지수 난수 k개의 평균이다(k = 1은 Swerling 1/2, k = 2는 Swerling 3/4). 원형 복소 가우스는 총전력 P를 I·Q에 반씩 나눈다.
$$ u, v ~ U(−1, 1),  s = u² + v² ∈ (0, 1),   z₁ = u·√(−2 ln s / s),  z₂ = v·√(−2 ln s / s)
$$ z = √(P/2)·(N₁ + j·N₂),   E[|z|²] = P
감마 난수(단위 평균, 임의 비정수 형상 a)는 Marsaglia–Tsang 압착 기각법으로 생성한다. 주석에 따르면 시도당 정규·균등 난수 각 1개를 쓰고 모든 형상에서 수락률이 95%를 넘는다. a < 1이면 U^(1/a)를 곱하는 승수 기법을 적용한다. 결과를 형상으로 나누어 평균을 1로 만들어, K-분포 클러터의 텍스처로 곱해도 클러터 준위가 변하지 않게 한다. 256회 시도 안에 수락되지 않으면 평균값 1.0을 반환한다.
$$ d = a − 1/3,  c = 1/√(9d),  t = 1 + c·x (x ~ N(0,1), t > 0),  v = t³
$$ 수락: U < 1 − 0.0331·x⁴  또는  ln U < 0.5·x² + d·(1 − v + ln v),   결과 = d·v·승수 / a
**(3) 순서통계.** `pwr_sort_f32()`는 삽입 정렬이다. 헤더 주석은 CFAR 창이 8~64셀 규모여서 이 크기에서는 삽입 정렬이 퀵정렬보다 빠르다고 설명한다. `pwr_select_kth_f32()`는 세 값 중앙 피벗을 쓰는 Hoare 분할 quickselect로 k번째(0부터) 최소값을 구하며, 평균 O(n), 최악 O(n²)이고 입력 배열을 재배열한다.
**(4) 소규모 선형대수.** 행렬은 행 우선 n×n 배열이며 헤더 계약상 n ≤ 4(4상태 등속 칼만 필터)이다. C = A·B, C = A·Bᵀ, 대칭화 M = (M + Mᵀ)/2(공분산 표류 방지), 2×2 역행렬, 2차 마할라노비스 거리를 제공한다. |det| < 10⁻¹⁸이면 특이로 판단한다.
$$ A⁻¹ = (1/det)·[a₃  −a₁; −a₂  a₀],   det = a₀a₃ − a₁a₂
$$ d² = dᵀ·S⁻¹·d = d₀(s₀d₀ + s₁d₁) + d₁(s₂d₀ + s₃d₁)
**(5) 특수함수·기타.** I₀는 Abramowitz & Stegun 9.8.1/9.8.2 다항식 근사(|x| < 3.75 구분, 주석상 상대오차 2×10⁻⁷ 미만)이다. erfc⁻¹는 유리식 초기값에 다음 갱신을 3회 적용한다(1.12837916709551257 = 2/√π). `pwr_pow2_ceil()`은 비트 번짐으로 v 이상의 최소 2의 거듭제곱을 구한다.
$$ x ← x + e / (1.12837916709551257·e^(−x²) − x·e),   e = erfc(x) − p
헤더 인라인 함수는 dB 변환(전력 ≤ 10⁻³⁰이면 −200 dB 하한 `PWR_DB_FLOOR`로 대체하여 화면에 −∞·NaN이 가지 않게 함), 각도 정규화([0, 360), (−180, 180]), 복소 연산, 3점 포물선 보간, 지수 가중 이동평균을 제공한다.
$$ δ = 0.5·(y₋₁ − y₊₁) / (y₋₁ − 2y₀ + y₊₁),   δ ∈ [−0.5, 0.5]  (|분모| < 10⁻¹²이면 0)
**알려진 제한사항(기준선 v1.0.0).**
○ `pwr_erfc_inv()`는 p ∈ (1, 2)에서 부호가 틀린 값을 반환한다. 초기값은 반사값 2 − p 기준으로 잡지만 갱신식의 오차를 원래 p로 계산하므로(`pwr_math.c`:519 `err = erfc(x) - p;`), 반복이 erfc⁻¹(p)(음수)로 수렴한 뒤 마지막 부호 반전으로 −erfc⁻¹(p)가 반환된다. p ∈ (0, 1]에서는 정상이며, 현 기준선에는 호출처가 없어 기능 영향은 없다.
○ 헤더 주석과 구현이 다른 항목이 있다. `pwr_rng_uniform()`은 주석상 24비트이나 실제 53비트 해상도이다. `pwr_mat2_inv()`는 주석상 'In-place'이나 out과 A가 같은 배열이면 out[0]을 먼저 덮어써 out[3]이 틀리므로 반드시 별도 배열을 써야 한다(현 호출처는 모두 별도 배열 사용).
○ `pwr_pow2_ceil()`은 v > 2³¹이면 0을 반환한다(32비트 넘침). 설정 정규화 범위에서는 발생하지 않는다.
○ PCG32 정수열은 플랫폼 간 동일하나, 분포 변환에 쓰이는 libm 함수(log, sqrt, pow, cos)의 구현 차이로 실수 결과의 최하위 비트 차이는 배제되지 않는다.
○ `pwr_rng_phasor()`, `pwr_erfc_inv()`는 현 기준선에서 호출처가 없는 예비 기능이다.
표: C72 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ pwr_window_generate(): type ∈ PWR_WindowType 0~8, dst는 n개 이상, n ≥ 1<br>○ 난수 함수: pwr_rng_seed()로 초기화된 PWR_Rng(호출자 소유, 스레드 간 공유 금지)<br>○ pwr_rng_gamma(): shape > 0(아니면 1.0 반환), pwr_rng_chi2_norm(): k ≥ 1(0이면 1.0)<br>○ pwr_select_kth_f32(): k는 0부터, k ≥ n이면 n−1로 제한<br>○ 행렬 함수: 행 우선 배열, n ≤ 4, 출력 배열은 입력과 별개 |
| 오류, 예외처리 | ○ pwr_window_generate(): dst NULL이면 PWR_ERR_NULL_POINTER, n = 0 또는 알 수 없는 type이면 PWR_ERR_INVALID_ARGUMENT<br>○ pwr_mat2_inv(): 행렬식 절대값이 10⁻¹⁸ 미만이면 PWR_ERR_NUMERIC(출력 미기록)<br>○ CG·ENBW: w NULL·n = 0·Σw = 0이면 1.0 반환<br>○ pwr_erfc_inv(): p ≤ 0이면 +∞, p ≥ 2이면 −∞<br>○ dB 변환: 10⁻³⁰ 이하 입력은 −200 dB 하한값 |
| 입력에 대한 응답 및 응답시간 | ○ 모든 함수는 동기 완료, 반복 상한 고정(감마 256회, erfc⁻¹ 3회)<br>○ 창함수: Chebyshev O(n²), Taylor O(n·n̄), 그 밖 O(n)<br>○ 정렬 O(n²)(소규모 창 전제), quickselect 평균 O(n)<br>○ 정규 난수는 2회 호출마다 1회 극좌표 기각 루프 수행 |
| 메모리 사용 | ○ 동적 할당 없음<br>○ PWR_Rng 1개 32바이트(state·inc 각 8, spare 8, has_spare·_pad0 각 4)<br>○ Taylor 계수 지역 배열 double 8개 |
| 데이터 전송방법 | ○ 값 인수와 반환값, 호출자 버퍼 포인터(창 출력, 정렬·선택 제자리 재배열, 행렬 출력)<br>○ 난수 상태는 PWR_Rng 포인터로 전달·갱신 |
| 인터럽트 처리조건 | ○ 해당 없음. 비동기 사건을 처리하지 않는 순수 계산 함수<br>○ 전역 가변 상태가 없어 서로 다른 객체에 대해 재진입 가능 |
##### 4.1.7.2.2 함수설명
표: C72 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct PWR_Rng | PWR_Rng | PCG32 난수 상태(state, inc(홀수), spare, has_spare, _pad0) |
| ^^ | #define | PWR_PCG_MULT | PCG 곱수 6364136223846793005 |
| ^^ | #define | PWR_DB_FLOOR, PWR_EPS_F, PWR_EPS_D | dB 하한 −200, 단정도 ε 10⁻³⁰, 배정도 ε 10⁻³⁰⁰ |
| ^^ | enum(공개) | PWR_WindowType | 창 종류 0~8(RECTANGULAR, HANN, HAMMING, BLACKMAN, BLACKMAN_HARRIS, TAYLOR_35DB, TAYLOR_50DB, KAISER_B6, CHEBYSHEV_60DB) |
| 함수 | static void | pwr_window_taylor() | Taylor n̄ 창 계수 계산·정규화 |
| ^^ | static void | pwr_window_chebyshev() | Dolph–Chebyshev 창 계산·정규화 |
| ^^ | PWR_Status | pwr_window_generate() | 창 종류별 진폭 테이퍼 생성 |
| ^^ | double | pwr_window_coherent_gain() | 코히어런트 이득 Σw/n 계산 |
| ^^ | double | pwr_window_enbw() | 등가 잡음 대역폭 n·Σw²/(Σw)² 계산 |
| ^^ | void | pwr_rng_seed() | 시드·스트림으로 PCG32 초기화 |
| ^^ | uint32_t | pwr_rng_u32() | PCG32 32비트 출력 생성 |
| ^^ | double | pwr_rng_uniform() | [0, 1) 균등 난수(53비트) |
| ^^ | double | pwr_rng_uniform_pos() | (0, 1] 균등 난수 |
| ^^ | double | pwr_rng_normal() | 표준 정규 난수(Marsaglia 극좌표, 여분 캐시) |
| ^^ | double | pwr_rng_exponential() | 단위 평균 지수 난수 |
| ^^ | double | pwr_rng_chi2_norm() | 2k 자유도 단위 평균 카이제곱 난수 |
| ^^ | double | pwr_rng_gamma() | 단위 평균 감마 난수(Marsaglia–Tsang) |
| ^^ | PWR_Complex | pwr_rng_cgauss() | 총전력 P의 원형 복소 가우스 난수 |
| ^^ | PWR_Complex | pwr_rng_phasor() | 단위 크기 임의 위상 페이저 |
| ^^ | void | pwr_sort_f32() | 단정도 배열 오름차순 삽입 정렬 |
| ^^ | pwr_real | pwr_select_kth_f32() | k번째 최소값 선택(quickselect) |
| ^^ | void | pwr_mat_mul() | n×n 행렬 곱 C = A·B |
| ^^ | void | pwr_mat_mul_t() | n×n 행렬 곱 C = A·Bᵀ |
| ^^ | PWR_Status | pwr_mat2_inv() | 2×2 역행렬(특이 검사) |
| ^^ | void | pwr_mat_symmetrise() | 행렬 대칭화 (M + Mᵀ)/2 |
| ^^ | double | pwr_mahalanobis2() | 2차 이차형식 dᵀA⁻¹d 계산 |
| ^^ | uint32_t | pwr_pow2_ceil() | v 이상 최소 2의 거듭제곱 계산 |
| ^^ | double | pwr_bessel_i0() | 0차 제1종 변형 베셀 함수 근사 |
| ^^ | double | pwr_erfc_inv() | 역 상보 오차함수(뉴턴형 갱신 3회) |
| ^^ | static inline double | pwr_clampd(), pwr_maxd(), pwr_mind() | 배정도 범위 제한·최대·최소(헤더 인라인, 이하 같음) |
| ^^ | static inline float | pwr_clampf() | 단정도 범위 제한 |
| ^^ | static inline int32_t | pwr_clampi(), pwr_maxi(), pwr_mini() | 32비트 정수 범위 제한·최대·최소 |
| ^^ | static inline uint32_t | pwr_clampu32(), pwr_maxu(), pwr_minu() | 부호 없는 32비트 정수 범위 제한·최대·최소 |
| ^^ | static inline float | pwr_pow_to_db(), pwr_mag_to_db() | 전력·진폭 → dB 변환(하한 −200 dB) |
| ^^ | static inline double | pwr_db_to_pow(), pwr_db_to_amp() | dB → 전력·진폭 변환 |
| ^^ | static inline double | pwr_deg_to_rad(), pwr_rad_to_deg(), pwr_wrap360(), pwr_wrap180(), pwr_angle_diff() | 각도 변환, [0, 360)·(−180, 180] 정규화, 최단 각차 |
| ^^ | static inline PWR_Complex | pwr_c(), pwr_cadd(), pwr_csub(), pwr_cmul(), pwr_cmul_conj(), pwr_cscale(), pwr_cconj(), pwr_cexpj() | 복소수 생성·가감·곱·켤레곱·실수배·켤레, e^(jθ) |
| ^^ | static inline pwr_real | pwr_cabs2(), pwr_cabs() | 복소수 크기 제곱·크기 |
| ^^ | static inline int | pwr_is_pow2() | 2의 거듭제곱 판정 |
| ^^ | static inline double | pwr_parabolic_peak(), pwr_ewma() | 3점 포물선 피크 보간, 지수 가중 이동평균 |
###### 4.1.7.2.2.1 pwr_window_generate()
표: pwr_window_generate() 함수 내역 {kv w=16,84}
| 기능 | 요청한 종류의 대칭 진폭 테이퍼를 생성 |
| 모함수명 | pwr_engine_refresh_calibration(), pwr_waveform_build(), pwr_window_fill(), pwr_test_windows() |
| 소스파일명 | PWRadarCore/src/pwr_math.c |
| 입 력 | PWR_WindowType type(창 종류), pwr_real* dst(출력 버퍼), uint32_t n(길이) |
| 출 력 | PWR_Status(성공 시 PWR_STATUS_OK), dst[0…n−1]에 창 계수 |
| 처 리 | 1 dst가 NULL이면 PWR_ERR_NULL_POINTER, n = 0이면 PWR_ERR_INVALID_ARGUMENT를 반환한다.<br>2 n = 1이면 dst[0] = 1.0을 기록하고 성공을 반환한다.<br>3 분모 n−1로 종류별 식을 계산한다.<br>  3.1 직사각형·Hann·Hamming·Blackman·Blackman–Harris는 코사인 합 식을 직접 계산한다.<br>  3.2 Taylor 35 dB(n̄ = 4)·50 dB(n̄ = 5)는 pwr_window_taylor()를 호출한다.<br>  3.3 Kaiser는 β = 6에서 pwr_bessel_i0()로 I₀(β√(1−r²))/I₀(β)를 계산한다.<br>  3.4 Chebyshev 60 dB는 pwr_window_chebyshev()를 호출한다.<br>  3.5 그 밖의 값은 PWR_ERR_INVALID_ARGUMENT를 반환한다.<br>4 0 이하(및 NaN) 값을 0으로 고정한다.<br>5 PWR_STATUS_OK를 반환한다. |
4단계의 비교식 !(dst[i] > 0)은 음수뿐 아니라 NaN도 0으로 바꾼다. 자체시험 T2는 64점에서 9종 모두에 대해 값이 0 이상 1.0001 이하, 피크 0.5 초과, CG가 0.15 초과 1.0001 이하, ENBW가 0.999 이상 3.0 미만인지 확인한다.
###### 4.1.7.2.2.2 pwr_rng_u32()
표: pwr_rng_u32() 함수 내역 {kv w=16,84}
| 기능 | PCG32(XSH-RR) 상태 전진과 32비트 난수 출력 |
| 모함수명 | pwr_rng_seed(), pwr_rng_uniform() |
| 소스파일명 | PWRadarCore/src/pwr_math.c |
| 입 력 | PWR_Rng* r(state, inc) |
| 출 력 | uint32_t 난수, r->state 갱신 |
| 처 리 | 1 이전 상태 old를 보관한다.<br>2 state = old·6364136223846793005 + inc(2⁶⁴ 모듈러)로 전진한다.<br>3 xorshifted = ((old ≫ 18) ⊕ old) ≫ 27을 32비트로 취한다.<br>4 rot = old ≫ 59를 구한다.<br>5 xorshifted를 rot만큼 오른쪽 순환 이동하여 반환한다(왼쪽 이동량은 (32 − rot) & 31로 제한). |
출력은 이전 상태에서 만들어지므로 상태 갱신과 출력 계산이 서로 의존하지 않는다. 순환 이동량을 & 31로 마스킹하여 rot = 0일 때 32비트 이동이라는 정의되지 않은 동작을 피한다. r은 NULL 검사를 하지 않으므로 호출자가 유효한 상태를 보장한다.
###### 4.1.7.2.2.3 pwr_rng_gamma()
표: pwr_rng_gamma() 함수 내역 {kv w=16,84}
| 기능 | 임의 형상의 단위 평균 감마 난수 생성(K-분포 클러터 텍스처) |
| 모함수명 | pwr_sim_add_clutter() |
| 소스파일명 | PWRadarCore/src/pwr_math.c |
| 입 력 | PWR_Rng* r(난수 상태), double shape(형상 a) |
| 출 력 | double 감마 변량(평균 1) |
| 처 리 | 1 shape가 0 이하(또는 NaN)이면 1.0을 반환한다.<br>2 a < 1이면 승수 = U^(1/a)(U ∈ (0, 1])를 구하고 a에 1을 더한다.<br>3 d = a − 1/3, c = 1/√(9d)를 계산한다.<br>4 최대 256회 반복한다.<br>  4.1 x ~ N(0, 1), t = 1 + c·x를 구하고 t ≤ 0이면 다시 시도한다.<br>  4.2 v = t³, U ∈ (0, 1]를 구한다.<br>  4.3 U < 1 − 0.0331·x⁴ 또는 ln U < 0.5·x² + d·(1 − v + ln v)이면 d·v·승수/shape를 반환한다.<br>5 반복이 소진되면 1.0을 반환한다. |
압착 조건(U < 1 − 0.0331x⁴)을 먼저 검사하여 대부분의 경우 로그 계산을 생략한다. 형상이 정수가 아닌 K-분포 해상 클러터를 표현하려면 지수 난수의 합으로는 불가능하므로 이 방법을 택하였다(소스 주석).
###### 4.1.7.2.2.4 pwr_select_kth_f32()
표: pwr_select_kth_f32() 함수 내역 {kv w=16,84}
| 기능 | 배열에서 k번째(0부터) 최소값을 quickselect로 선택 |
| 모함수명 | pwr_cfar_run(), pwr_estimate_noise_floor(), pwr_test_order_stats() |
| 소스파일명 | PWRadarCore/src/pwr_math.c |
| 입 력 | pwr_real* a(배열, 재배열됨), uint32_t n(원소 수), uint32_t k(순위) |
| 출 력 | pwr_real k번째 최소값(a가 NULL이거나 n = 0이면 0) |
| 처 리 | 1 a가 NULL이거나 n = 0이면 0을 반환하고, k ≥ n이면 k = n−1로 둔다.<br>2 lo = 0, hi = n−1에서 lo < hi인 동안 반복한다.<br>  2.1 mid의 세 값(lo, mid, hi)을 정렬하여 a[mid]를 피벗으로 한다.<br>  2.2 i는 피벗보다 작은 원소를, j는 큰 원소를 건너뛰며 i ≤ j이면 교환하는 Hoare 분할을 수행한다(j가 0에서 멈추도록 하한 검사).<br>  2.3 k ≤ j이면 hi = j, k ≥ i이면 lo = i, 그 사이이면 a[k]를 반환한다.<br>3 a[k]를 반환한다. |
OS-CFAR는 기준 셀 전력 중 k번째 값을 잡음 추정치로 쓰고, C33 잡음 바닥 추정은 중앙값을 ln 2로 나누어 지수 분포 평균으로 환산한다. 세 값 중앙 피벗은 이미 정렬된 입력에서의 최악 성능을 피하기 위한 것이다. 자체시험 T3은 97개 난수 표본에서 7 간격의 k마다 전체 정렬 결과와 일치하는지 확인한다.
###### 4.1.7.2.2.5 pwr_erfc_inv()
표: pwr_erfc_inv() 함수 내역 {kv w=16,84}
| 기능 | 역 상보 오차함수 erfc⁻¹(p) 계산 |
| 모함수명 | 없음(현 기준선 호출처 없음, 예비 기능) |
| 소스파일명 | PWRadarCore/src/pwr_math.c |
| 입 력 | double p(0 < p < 2) |
| 출 력 | double x(erfc(x) = p인 x), p ≤ 0이면 +∞, p ≥ 2이면 −∞ |
| 처 리 | 1 p ≤ 0이면 +∞, p ≥ 2이면 −∞를 반환한다.<br>2 t = min(p, 2 − p)로 두고 t = √(−2·ln(t/2))를 계산한다.<br>3 초기값 x = −0.70711·((2.30753 + 0.27061t)/(1 + t(0.99229 + 0.04481t)) − t)를 구한다.<br>4 3회 반복하여 e = erfc(x) − p, x ← x + e/(1.12837916709551257·e^(−x²) − x·e)로 갱신한다.<br>5 p < 1이면 x, 아니면 −x를 반환한다. |
p ∈ (0, 1]에서는 초기값과 갱신이 같은 목표 t = p를 쓰므로 정상 수렴한다. p ∈ (1, 2)에서는 4단계가 2 − p가 아닌 p를 목표로 하여 erfc⁻¹(p)로 수렴한 뒤 5단계에서 다시 부호를 바꾸므로 부호가 틀린 값이 반환된다(알려진 제한사항). 이 함수를 사용하려면 4단계의 목표값을 t(반사값)로 바꾸어야 한다.
#### 4.1.7.3 C73 플랫폼 추상화 CSU(D-PWR-ECRR-002)
##### 4.1.7.3.1 설계 제한사항
C73은 PWRC CSCI의 운영체제 의존성을 한 번역 단위에 격리한다. `_WIN32` 정의 시 Win32 구현, 그 밖에는 POSIX 구현이 컴파일되며, 두 구현은 동일한 헤더(`pwr_platform.h`) 계약을 따른다. POSIX 경로는 엄격한 `-std=c17`(GNU 확장 없음)에서도 pthread·단조 시계·정렬 할당 선언이 보이도록 모든 시스템 헤더보다 먼저 `_GNU_SOURCE`, `_POSIX_C_SOURCE` = 200809L, `_XOPEN_SOURCE` = 700을 정의한다.
**동기화 객체.** `PWR_Mutex`와 `PWR_Cond`는 64바이트 불투명 저장소(포인터 정렬 공용체)와 `initialised` 플래그로 구성되어 별도 할당 없이 엔진 구조체에 내장된다. 헤더 주석은 CRITICAL_SECTION(x64 40 B)과 glibc x86-64의 pthread_mutex_t(40 B)를 담을 크기로 정했다고 기술한다. 뮤텍스는 계약상 비재귀이다. Win32는 회전 횟수 2000의 CRITICAL_SECTION을, POSIX는 `PTHREAD_MUTEX_NORMAL` 유형을 사용한다. CRITICAL_SECTION은 동일 스레드 재진입을 허용하지만 POSIX NORMAL 뮤텍스는 교착되므로, 상위 CSC는 재진입 잠금을 하지 않는다. 조건변수는 Win32 CONDITION_VARIABLE(`SleepConditionVariableCS`)과 pthread_cond_t를 쓰며, 깨어남이 가짜일 수 있으므로 호출자는 조건식을 루프로 재검사한다(`pwr_worker_main()`의 `while` 대기).
**스레드.** Win32는 C 런타임과 안전하게 공존하도록 `_beginthreadex`와 `__stdcall` 중계 함수를, POSIX는 `pthread_create`와 중계 함수를 사용한다. 스레드 이름은 Linux(GNU)에서만 `pthread_setname_np`로 설정하고(실패 무시), Win32에서는 무시한다. 조인 함수는 종료 대기 후 핸들 메모리까지 해제한다. 스택 크기는 운영체제 기본값을 쓴다.
**단조 시계.** 반환값은 최초 호출 시점을 원점으로 한 초 단위 double이다. Win32는 QueryPerformanceCounter/Frequency를 쓰고, 원점·주기 초기화를 3상태 플래그(0 미초기화, 1 진행 중, 2 완료)와 `InterlockedCompareExchange`로 1회만 수행하며, 경합한 스레드는 `YieldProcessor()`로 완료를 기다린다. 필드 기록 뒤 `MemoryBarrier()`로 공개한다. POSIX는 `pthread_once`로 원점을 정하고 `CLOCK_MONOTONIC_RAW`(NTP 조정의 영향을 받지 않음)를 우선 사용하며, 실패하면 `CLOCK_MONOTONIC`, 그것도 실패하면 0.0을 반환한다.
**수면.** Win32 `Sleep()`은 스케줄러 양자(주석상 기본 15.6 ms) 단위로만 해상되므로, 남은 시간이 1.5 ms를 넘는 동안 (남은 시간 − 1 ms)만큼 `Sleep()`하고 마지막 구간은 `YieldProcessor()`로 바쁜 대기하여 CPI 페이싱 정밀도를 확보한다. 그 대가로 수면 끝 약 1~1.5 ms 동안 CPU를 점유한다. POSIX는 `nanosleep()`을 쓰고 시그널로 중단되면(EINTR) 남은 시간으로 재수면한다. s ≤ 0이면 양 구현 모두 양보(SwitchToThread/sched_yield)만 한다.
**원자연산.** MSVC의 C11 원자형이 `/experimental:c11atomics` 옵션 뒤에 있으므로(헤더 주석) `<stdatomic.h>` 대신 내장함수를 사용한다. POSIX는 GCC/Clang `__atomic` 내장함수로 적재 acquire, 저장 release, 가감·비교교환 acq_rel, 펜스 seq_cst 의미를 명시한다. Win32 저장·가감·비교교환은 Interlocked 내장함수(전체 장벽)이고, 적재는 volatile 읽기 뒤 컴파일러 장벽(`_ReadWriteBarrier`)만 둔다.
$$ pwr_atomic_add_i32(p, δ) = (*p ← *p + δ) 의 새 값,   pwr_atomic_cas_i32(p, e, d) = 교환 이전 값
**정렬 할당.** 모든 대용량 신호 버퍼는 `PWR_ALLOC_ARRAY(type, n)`(0 초기화, `PWR_SIMD_ALIGN` = 64바이트 정렬, 주석상 AVX-512 친화)으로 할당하고 `PWR_FREE()`(해제 후 포인터 NULL)로 해제한다. 0바이트 요청은 1바이트로, 정렬은 최소 포인터 크기로 올린다. `pwr_aligned_calloc()`은 count × size 곱의 넘침을 사전 검사한다. Win32에서는 `_aligned_malloc`으로 얻은 메모리를 반드시 `_aligned_free`로 해제해야 하므로 C7 이외의 코드도 `PWR_FREE()`만 사용한다.
**컴파일러 이식성 매크로.** `PWR_INLINE`, `PWR_FORCEINLINE`, `PWR_RESTRICT`, `PWR_ALIGN(n)`, `PWR_LIKELY/UNLIKELY`(MSVC에서는 무효과), `PWR_UNUSED`, `PWR_CACHELINE`(64)을 제공한다.
**알려진 제한사항(기준선 v1.0.0).**
○ Win32 `pwr_atomic_load_i32()`·`pwr_atomic_load_u64()`(_WIN64)는 하드웨어 장벽 없이 컴파일러 장벽만 두므로 acquire 의미를 x86/x64의 메모리 순서 모델에 의존한다. ARM64 Windows를 대상으로 하려면 획득 장벽이 있는 적재로 바꾸어야 한다.
○ POSIX `pwr_cond_wait_timed()`는 `CLOCK_REALTIME` 절대 시각으로 기한을 계산하므로 벽시계 조정에 영향을 받는다(Win32는 상대 ms). 현 기준선에는 호출처가 없다.
○ 64바이트 불투명 저장소가 실제 CRITICAL_SECTION·pthread_mutex_t·pthread_cond_t 크기 이상인지 검사하는 정적 단언이 없다.
○ Win32 `pwr_mutex_init()`은 초기화 결과를 검사하지 않고 항상 성공을 반환한다. 초기화되지 않은 객체에 대한 잠금은 무동작이므로 상위 CSC는 생성 시 초기화 상태 코드를 확인해야 한다(`pwr_engine_create()`가 확인함).
○ `pwr_cond_wait_timed()`, `pwr_cond_signal()`, `pwr_cpu_count()`, `pwr_atomic_cas_i32()`, `pwr_atomic_fence()`는 현 기준선에서 호출처가 없는 예비 기능이다.
표: C73 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 동기화 객체는 사용 전 pwr_mutex_init()/pwr_cond_init()으로 초기화하고 파괴 후 재사용 금지<br>○ 뮤텍스 재진입 잠금 금지(계약상 비재귀), 조건 대기 시 해당 뮤텍스를 보유<br>○ 정렬 값은 2의 거듭제곱이며 포인터 크기의 배수(POSIX posix_memalign 요구)<br>○ 정렬 할당 메모리는 pwr_aligned_free()/PWR_FREE()로만 해제<br>○ 원자 변수는 32비트 정렬 int32_t 또는 64비트 정렬 uint64_t |
| 오류, 예외처리 | ○ NULL 객체 초기화는 PWR_ERR_NULL_POINTER, POSIX 초기화·스레드 생성 실패는 PWR_ERR_THREAD, 핸들 할당 실패는 PWR_ERR_OUT_OF_MEMORY<br>○ 미초기화·NULL 객체에 대한 잠금·해제·대기·신호는 무동작 반환, trylock은 0 반환<br>○ 정렬 할당 실패·크기 넘침은 NULL 반환<br>○ clock_gettime 실패 시 0.0 반환<br>○ nanosleep EINTR은 남은 시간으로 재시도 |
| 입력에 대한 응답 및 응답시간 | ○ 시계 해상도: Win32 QPC 주기, POSIX 나노초 단위(clock_gettime)<br>○ 수면: Win32는 요청 시간 이상, 끝 1~1.5 ms를 바쁜 대기로 보정, POSIX는 nanosleep 해상도<br>○ 뮤텍스: Win32는 2000회 회전 후 커널 대기<br>○ 시간 제한 대기: Win32는 ms 반올림, POSIX는 CLOCK_REALTIME 절대 기한 |
| 메모리 사용 | ○ PWR_Mutex·PWR_Cond: 64바이트 저장소 + int32_t 플래그(구조체 내장, 할당 없음)<br>○ PWR_Thread: 스레드당 calloc 1회(Win32 HANDLE·함수·인수, POSIX pthread_t·함수·인수·started), 조인 시 해제<br>○ 전역: Win32 g_qpc_period·g_qpc_origin·g_clock_ready, POSIX g_origin_s·g_clock_once<br>○ 정렬 할당은 요청 크기 + 운영체제 정렬 오버헤드 |
| 데이터 전송방법 | ○ 객체 포인터 인수로 상태 전달<br>○ 스레드 진입 인수는 void* 하나(엔진 포인터)로 전달<br>○ 공유 플래그·카운터는 원자연산 함수로 읽기·쓰기 |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 처리 없음<br>○ POSIX: nanosleep이 시그널로 중단되면 남은 시간으로 재수면, pthread_cond_wait의 시그널·가짜 깨어남은 호출자가 조건식 재검사로 처리<br>○ Win32: 비동기 사건 처리 없음(SleepConditionVariableCS의 가짜 깨어남도 동일하게 호출자 재검사) |
##### 4.1.7.3.2 함수설명
표: C73 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct PWR_Mutex | PWR_Mutex | 뮤텍스 불투명 저장소(storage.raw[64])와 initialised |
| ^^ | struct PWR_Cond | PWR_Cond | 조건변수 불투명 저장소(storage.raw[64])와 initialised |
| ^^ | struct PWR_Thread | PWR_Thread | 스레드 핸들(Win32 HANDLE / POSIX pthread_t), 진입 함수·인수, started(POSIX) |
| ^^ | typedef | PWR_ThreadFn | 스레드 진입 함수형 void (*)(void*) |
| ^^ | static double, LONGLONG, LONG | g_qpc_period, g_qpc_origin, g_clock_ready | Win32 QPC 주기·원점·초기화 상태(0/1/2) |
| ^^ | static double, pthread_once_t | g_origin_s, g_clock_once | POSIX 시계 원점과 1회 초기화 제어 |
| ^^ | #define | PWR_CACHELINE, PWR_SIMD_ALIGN | 캐시 라인 64, 버퍼 정렬 64바이트 |
| ^^ | #define | PWR_ALLOC_ARRAY(), PWR_FREE() | 0 초기화 정렬 배열 할당, 해제 후 NULL |
| ^^ | #define | PWR_INLINE, PWR_FORCEINLINE, PWR_RESTRICT, PWR_ALIGN(), PWR_LIKELY(), PWR_UNLIKELY(), PWR_UNUSED() | MSVC/GCC 컴파일러 이식성 지시자 |
| 함수 | void* | pwr_aligned_alloc() | 정렬 할당(Win32 _aligned_malloc / POSIX posix_memalign) |
| ^^ | void | pwr_aligned_free() | 정렬 해제(Win32 _aligned_free / POSIX free) |
| ^^ | void* | pwr_aligned_calloc() | 넘침 검사 후 정렬 할당·0 초기화(양 플랫폼 공통) |
| ^^ | static void | pwr_clock_init() | Win32 QPC 주기·원점 1회 초기화(3상태 플래그) |
| ^^ | static double | pwr_raw_now_s() | POSIX 원시 단조 시각(MONOTONIC_RAW 우선, MONOTONIC 대체) |
| ^^ | static void | pwr_clock_once_fn() | POSIX 원점 기록(pthread_once 콜백) |
| ^^ | double | pwr_plat_now_s() | 원점 기준 단조 경과 초(Win32 QPC / POSIX clock_gettime) |
| ^^ | void | pwr_plat_sleep_s() | 수면(Win32 Sleep + 끝 1 ms 바쁜 대기 / POSIX nanosleep EINTR 재시도) |
| ^^ | void | pwr_plat_yield() | 양보(Win32 SwitchToThread / POSIX sched_yield) |
| ^^ | PWR_Status | pwr_mutex_init() | 뮤텍스 초기화(Win32 CRITICAL_SECTION 회전 2000 / POSIX NORMAL 유형) |
| ^^ | void | pwr_mutex_destroy() | 뮤텍스 파괴(DeleteCriticalSection / pthread_mutex_destroy) |
| ^^ | void | pwr_mutex_lock() | 잠금(EnterCriticalSection / pthread_mutex_lock) |
| ^^ | int | pwr_mutex_trylock() | 비차단 잠금 시도, 획득 시 1(TryEnterCriticalSection / pthread_mutex_trylock) |
| ^^ | void | pwr_mutex_unlock() | 해제(LeaveCriticalSection / pthread_mutex_unlock) |
| ^^ | PWR_Status | pwr_cond_init() | 조건변수 초기화(InitializeConditionVariable / pthread_cond_init) |
| ^^ | void | pwr_cond_destroy() | 조건변수 파괴(Win32 플래그만 해제 / pthread_cond_destroy) |
| ^^ | void | pwr_cond_wait() | 무기한 대기(SleepConditionVariableCS INFINITE / pthread_cond_wait) |
| ^^ | void | pwr_cond_wait_timed() | 시간 제한 대기(Win32 상대 ms / POSIX CLOCK_REALTIME 절대 기한) |
| ^^ | void | pwr_cond_signal() | 대기자 1개 깨움(WakeConditionVariable / pthread_cond_signal) |
| ^^ | void | pwr_cond_broadcast() | 모든 대기자 깨움(WakeAllConditionVariable / pthread_cond_broadcast) |
| ^^ | static unsigned __stdcall / static void* | pwr_thread_trampoline() | 운영체제 스레드 진입점에서 PWR_ThreadFn 호출 |
| ^^ | PWR_Status | pwr_thread_create() | 스레드 생성(_beginthreadex / pthread_create, Linux는 이름 설정) |
| ^^ | void | pwr_thread_join() | 종료 대기 후 핸들 해제(WaitForSingleObject·CloseHandle / pthread_join) |
| ^^ | uint32_t | pwr_cpu_count() | 논리 프로세서 수(GetSystemInfo / sysconf), 최소 1 |
| ^^ | int32_t | pwr_atomic_load_i32() | 32비트 적재(Win32 volatile + 컴파일러 장벽 / POSIX acquire) |
| ^^ | void | pwr_atomic_store_i32() | 32비트 저장(_InterlockedExchange / POSIX release) |
| ^^ | int32_t | pwr_atomic_add_i32() | 원자 가산 후 새 값 반환(_InterlockedExchangeAdd + δ / __atomic_add_fetch) |
| ^^ | int32_t | pwr_atomic_cas_i32() | 비교교환 후 이전 값 반환(_InterlockedCompareExchange / __atomic_compare_exchange_n) |
| ^^ | uint64_t | pwr_atomic_load_u64() | 64비트 적재(_WIN64 volatile + 장벽, 32비트 Win32 CAS64 / POSIX acquire) |
| ^^ | void | pwr_atomic_store_u64() | 64비트 저장(_InterlockedExchange64 / POSIX release) |
| ^^ | void | pwr_atomic_fence() | 전체 장벽(MemoryBarrier / __atomic_thread_fence SEQ_CST) |
###### 4.1.7.3.2.1 pwr_plat_now_s()
표: pwr_plat_now_s() 함수 내역 {kv w=16,84}
| 기능 | 프로세스 최초 호출 시점을 원점으로 한 단조 경과 시간(초) 반환 |
| 모함수명 | pwr_worker_main(), pwr_engine_process_cpi(), pwr_engine_create(), pwr_engine_reset(), pwr_time_now_s(), pwr_plat_sleep_s()(Win32) |
| 소스파일명 | PWRadarCore/src/pwr_platform.c |
| 입 력 | 없음 |
| 출 력 | double 경과 초(원점 기준) |
| 처 리 | 1 (Win32) pwr_clock_init()을 호출한다.<br>  1.1 g_clock_ready를 0→1로 바꾸는 데 성공한 스레드가 QPC 주파수와 원점을 읽고 g_qpc_period = 1/주파수로 둔 뒤 MemoryBarrier() 후 상태를 2로 공개한다.<br>  1.2 경합한 스레드는 상태가 2가 될 때까지 YieldProcessor()로 대기한다.<br>2 (Win32) 현재 QPC 값에서 원점을 빼고 주기를 곱해 반환한다.<br>3 (POSIX) pthread_once로 pwr_clock_once_fn()을 1회 실행하여 원점을 기록한다.<br>4 (POSIX) pwr_raw_now_s()로 CLOCK_MONOTONIC_RAW(실패 시 CLOCK_MONOTONIC) 시각을 읽어 원점을 빼고 반환한다. |
Win32 구현은 호출할 때마다 `pwr_clock_init()`을 거치며, 초기화가 끝난 뒤에는 Interlocked 비교 연산만 하고 곧바로 반환한다. 초기화는 뮤텍스 없이 원자 연산만으로 한 번 수행되므로, UI 스레드와 작업자 스레드 중 어느 쪽이 먼저 호출해도 안전하다. 엔진은 생성·초기화 시점의 값을 `wall_origin_s`로 저장해 두고, 그 뒤의 차이를 `wall_time_s` 통계로 게시한다.
###### 4.1.7.3.2.2 pwr_plat_sleep_s()
표: pwr_plat_sleep_s() 함수 내역 {kv w=16,84}
| 기능 | 요청 시간 이상 현재 스레드를 수면(Win32는 끝 구간 정밀 보정) |
| 모함수명 | pwr_worker_main(), pwr_sleep_s() |
| 소스파일명 | PWRadarCore/src/pwr_platform.c |
| 입 력 | double s(수면 시간, 초) |
| 출 력 | 없음(void) |
| 처 리 | 1 s ≤ 0이면 양보(Win32 SwitchToThread, POSIX sched_yield)만 하고 반환한다.<br>2 (Win32) deadline = 현재 + s로 두고 남은 시간이 1.5 ms를 넘는 동안 반복한다.<br>  2.1 ms = (남은 시간 − 1 ms)를 정수 ms로 구해 0이면 반복을 끝내고, 아니면 Sleep(ms) 후 남은 시간을 다시 계산한다.<br>  2.2 이후 현재 시각이 deadline에 이를 때까지 YieldProcessor()로 바쁜 대기한다.<br>3 (POSIX) s를 초·나노초로 분해하고 나노초를 [0, 999999999]로 제한한다.<br>  3.1 nanosleep()이 EINTR로 중단되면 남은 시간으로 다시 호출한다. |
작업자 스레드는 CPI 주기 페이싱에서 이 함수를 최대 5 ms(`PWR_PACE_SLICE_S`) 조각으로 나누어 호출하며, 마지막 조각은 정확한 나머지이다. 따라서 종료 플래그 확인 지연은 한 조각 이하로 제한되고, 마지막 조각에서 Win32 바쁜 대기 보정이 페이싱 정밀도를 보장한다.
###### 4.1.7.3.2.3 pwr_thread_create()
표: pwr_thread_create() 함수 내역 {kv w=16,84}
| 기능 | 진입 함수와 인수로 운영체제 스레드를 생성하고 핸들 반환 |
| 모함수명 | pwr_engine_start_worker() |
| 소스파일명 | PWRadarCore/src/pwr_platform.c |
| 입 력 | PWR_Thread** out(핸들 수신), PWR_ThreadFn fn(진입 함수), void* arg(인수), const char* name(스레드 이름) |
| 출 력 | PWR_Status(PWR_STATUS_OK, PWR_ERR_NULL_POINTER, PWR_ERR_OUT_OF_MEMORY, PWR_ERR_THREAD), *out에 핸들 |
| 처 리 | 1 out 또는 fn이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 *out을 NULL로 초기화하고 PWR_Thread를 calloc으로 할당하며, 실패하면 PWR_ERR_OUT_OF_MEMORY를 반환한다.<br>3 fn, arg를 기록한다.<br>4 (Win32) _beginthreadex(기본 스택, 즉시 실행)로 pwr_thread_trampoline을 시작하고, 핸들이 NULL이면 해제 후 PWR_ERR_THREAD를 반환한다.<br>5 (POSIX) pthread_create로 중계 함수를 시작하고 실패하면 해제 후 PWR_ERR_THREAD를 반환한다. 성공하면 started = 1로 두고, Linux(GNU)에서 name이 있으면 pthread_setname_np를 호출한다.<br>6 *out에 핸들을 기록하고 PWR_STATUS_OK를 반환한다. |
엔진은 이름 "pwradar-dsp"로 작업자 스레드 하나만 생성한다. 중계 함수를 두는 이유는 운영체제별 진입 함수 서명(`unsigned __stdcall (void*)`, `void* (void*)`)을 공통 `PWR_ThreadFn`으로 맞추기 위함이다. Win32에서 `CreateThread` 대신 `_beginthreadex`를 쓰는 것은 작업자 스레드가 C 런타임 함수(수학 함수, snprintf 등)를 사용하기 때문이다.
###### 4.1.7.3.2.4 pwr_aligned_calloc()
표: pwr_aligned_calloc() 함수 내역 {kv w=16,84}
| 기능 | 곱셈 넘침을 검사하고 정렬된 0 초기화 메모리를 할당 |
| 모함수명 | PWR_ALLOC_ARRAY 매크로 사용처 전반(pwr_fft_plan_create(), pwr_engine_alloc_buffers() 등) |
| 소스파일명 | PWRadarCore/src/pwr_platform.c |
| 입 력 | size_t count(원소 수), size_t elem_size(원소 크기), size_t alignment(정렬 바이트) |
| 출 력 | void* 정렬 메모리(실패 시 NULL) |
| 처 리 | 1 elem_size ≠ 0이고 count > SIZE_MAX / elem_size이면 NULL을 반환한다.<br>2 bytes = count·elem_size를 계산한다.<br>3 pwr_aligned_alloc(bytes, alignment)를 호출한다(0바이트는 1바이트, 정렬은 최소 포인터 크기로 보정).<br>4 할당에 성공하면 max(bytes, 1)바이트를 0으로 채워 반환한다. |
0 초기화를 보장하는 것은 신호 버퍼·누적 영상이 이전 실행의 잔여값 없이 시작되도록 하기 위함이다. 이 함수만 양 플랫폼 공통 코드이며, 실제 할당·해제는 플랫폼별 `pwr_aligned_alloc()`/`pwr_aligned_free()`가 담당한다.
#### 4.1.7.4 C74 ABI 무결성 검사 CSU(D-PWR-SSR-002)
##### 4.1.7.4.1 설계 제한사항
**위험 요인.** `<winuser.h>`는 구형 WM_POWER 방송용 상수를 객체형 매크로로 정의한다(`PWR_OK` 1, `PWR_FAIL` (−1), `PWR_SUSPENDREQUEST` 1, `PWR_CRITICALRESUME` 3). 매크로는 범위와 무관하게 열거자보다 우선하므로, 열거자를 `PWR_OK`로 이름 지으면 `<windows.h>`를 포함하는 모든 번역 단위에서 `1`로 치환된다. 이 경우 `return PWR_OK;`가 `return 1;`(= `PWR_STATUS_PENDING`)이 되고 호출자의 성공 검사가 모두 실패로 판정되지만, -Werror에서도 경고 없이 컴파일되고 Linux 빌드에는 나타나지 않는다. 스크립트 주석에는 이 결함이 정상 초기화된 뮤텍스에 대해 "engine creation failed: thread failure"로 나타났던 이력이 기록되어 있다. 따라서 라이브러리는 성공 코드를 `PWR_STATUS_OK`로 명명하고, C74로 재발을 차단한다.
**검사 위치 선정 근거.** `pwr_status.h` 안에 `#if defined(PWR_OK)` 검사를 두는 방식은 효과가 없다. 실제 번역 단위들은 공개 헤더를 `<windows.h>`보다 먼저 포함하므로 검사 시점에 매크로가 아직 없고, 하위 사용자 코드에 포함 순서를 강제할 수도 없기 때문이다. 그래서 포함 순서를 통제할 수 있는 전용 번역 단위 `pwr_guard.c`를 라이브러리에 컴파일해 넣어, 다른 번역 단위의 포함 순서와 무관하게 충돌 시 빌드가 실패하도록 하였다.
**pwr_guard.c 검사 항목.**
○ 포함 순서: (Win32 대상) `WIN32_LEAN_AND_MEAN` 정의 후 `<windows.h>`, `<winuser.h>` → `<limits.h>`, `<stddef.h>`, `<stdint.h>` → `pwradar/pwr_api.h`.
○ 이름 충돌: 상태코드 이름 20개(`PWR_STATUS_OK`, `PWR_STATUS_PENDING`, `PWR_STATUS_NO_DATA`, `PWR_ERR_UNKNOWN` ~ `PWR_ERR_NUMERIC`)가 매크로로 정의되어 있으면 `#error`로 중단한다. 오류 문구는 "열거자 이름을 바꾸고 매크로를 #undef하지 말 것"을 지시한다. #undef는 그 매크로를 정당하게 쓰는 하위 사용자를 깨뜨리고, 포함 순서가 바뀌면 충돌이 다시 나타나기 때문이다.
○ ABI 수치 고정: `_Static_assert` 20개로 `PWR_STATUS_OK` = 0, `PWR_STATUS_PENDING` = 1, `PWR_STATUS_NO_DATA` = 2, `PWR_ERR_UNKNOWN` = −1 … `PWR_ERR_NUMERIC` = −17을 고정한다. 상태코드 값은 공개 ABI의 일부로서 재번호 없이 추가만 허용된다(`pwr_status.h`).
○ 부호 규약: `PWR_SUCCEEDED(PWR_STATUS_OK)`, `PWR_SUCCEEDED(PWR_STATUS_NO_DATA)`, `PWR_FAILED(PWR_ERR_THREAD)`, `PWR_FAILED(PWR_ERR_NUMERIC)` 4개를 단언한다(0 이상 성공, 음수 실패).
○ 표현 가정: `CHAR_BIT` = 8, `sizeof(pwr_real)` ∈ {4, 8}, `sizeof(PWR_Complex)` = 2·`sizeof(pwr_real)`, `offsetof(PWR_Complex, re)` = 0, `offsetof(PWR_Complex, im)` = `sizeof(pwr_real)`. FFT·정합필터·I/Q 모의기가 `PWR_Complex` 배열을 실수 평면 배열로 별칭 접근하므로 빈틈 없는 배치가 필수이다.
○ 코드 미생성: ISO C는 빈 번역 단위를 금지하므로 내부 연결 typedef `pwr_guard_translation_unit_is_not_empty` 하나만 선언하여 바이너리에 아무것도 남기지 않는다.
**check_name_collisions.py와의 역할 분담.** `pwr_guard.c`는 컴파일러가 직접 판정하므로 오탐이 없으나, 검사 대상이 상태코드 20개이고 매크로 검사(#if 부분)는 Windows 대상 빌드에서만 의미가 있다. 스크립트는 공개 헤더 디렉터리(`PWRadarCore/include/pwradar`)의 모든 식별자를 SDK 헤더 전체의 객체형 매크로와 대조하므로 범위가 넓고 Linux에서도(mingw-w64 헤더로) 실행할 수 있으나, 전처리기가 아닌 정규식 기반이므로 조건부 컴파일을 해석하지 않는다. 스크립트는 역슬래시-개행 이음(번역 단계 2)을 먼저 수행한 뒤 주석·문자열·문자 상수를 제거하여 주석 속 "PWR_OK" 같은 서술이 식별자로 잡히지 않게 하고, C 키워드·전처리 지시어·컴파일러 사전 정의 이름(`_WIN32`, `__cdecl` 등)과 자체 #define 이름을 제외한다.
**알려진 제한사항(기준선 v1.0.0).**
○ 스크립트 머리 주석은 종료 코드 2를 "SDK 헤더를 찾지 못함"으로 설명하지만, 구현은 SDK를 찾지 못하면 안내문을 출력하고 0(건너뜀)을 반환하며, 2는 공개 헤더를 찾지 못한 경우에 반환한다(`check_name_collisions.py`:38 대 268~280행).
○ 스크립트는 CMake 빌드 절차에 연결되어 있지 않다(`CMakeLists.txt`에 참조 없음). `tools/check_windows_build.sh`의 Gate 0(python3가 있을 때) 또는 수동 실행에 의존한다.
○ 런타임 ABI 판별(`pwr_abi_version()`과 `PWR_ABI_VERSION` = 7 비교)은 C11·U1의 기능이며 C74 범위가 아니다.
표: C74 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ pwr_guard.c: PWRadarCore 라이브러리 소스로 컴파일(CMake GLOB 포함), C11 이상(_Static_assert)<br>○ 스크립트: Python 3, 공개 헤더 디렉터리 존재, Windows Kits 10 Include·INCLUDE 환경변수 경로 또는 mingw-w64 include 트리(또는 --sdk DIR 지정) |
| 오류, 예외처리 | ○ 상태코드 이름이 매크로이면 #error로 컴파일 중단, 수치·표현 가정 위반은 _Static_assert 컴파일 오류<br>○ 스크립트: 충돌 발견 시 식별자·선언 헤더·매크로 위치(파일:행) 출력 후 종료 코드 1, 공개 헤더 없음 2, SDK 미발견 시 안내 후 0, 읽을 수 없는 SDK 파일은 건너뜀 |
| 입력에 대한 응답 및 응답시간 | ○ 컴파일 시점에 즉시 판정(실행 시간 비용 없음)<br>○ 스크립트 실행 시간은 스캔하는 SDK 헤더 파일 수에 비례 |
| 메모리 사용 | ○ pwr_guard.c: 실행 코드·자료 0바이트(typedef만 존재)<br>○ 스크립트: 식별자 집합과 매크로 사전을 메모리에 보유 |
| 데이터 전송방법 | ○ 컴파일러 진단 메시지와 빌드 종료 상태<br>○ 스크립트 표준출력·표준오류와 프로세스 종료 코드(0/1/2) |
| 인터럽트 처리조건 | ○ 해당 없음(빌드 시점 검사로 실행 중 비동기 사건 없음) |
##### 4.1.7.4.2 함수설명
`pwr_guard.c`에는 함수가 없으며 전처리 검사와 정적 단언만 존재한다. 아래 표의 함수는 빌드 게이트 도구 `tools/check_name_collisions.py`의 구성 함수이다.
표: C74 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | #if/#error | 상태코드 매크로 충돌 검사 | 상태코드 이름 20개의 매크로 정의 여부 검사(pwr_guard.c) |
| ^^ | _Static_assert | 정적 단언 29개 | 상태코드 수치 20, 성공·실패 부호 규약 4, 표현 가정 5(CHAR_BIT, pwr_real 크기, PWR_Complex 크기·re/im 오프셋) |
| ^^ | typedef int | pwr_guard_translation_unit_is_not_empty | 빈 번역 단위 회피용 선언 |
| ^^ | list[Path] | PUBLIC_HEADER_DIRS | 검사 대상 공개 헤더 디렉터리 |
| ^^ | list[str] | SDK_CANDIDATES_POSIX | Linux mingw-w64 헤더 후보 경로 4개 |
| ^^ | re.Pattern | RE_OBJECT_MACRO, RE_OWN_DEFINE, RE_IDENTIFIER | 객체형 매크로·자체 #define·식별자 추출 정규식 |
| ^^ | re.Pattern | RE_LINE_SPLICE, RE_BLOCK_COMMENT, RE_LINE_COMMENT, RE_STRING, RE_CHAR | 이음·주석·문자열·문자 상수 제거 정규식 |
| ^^ | frozenset | C_KEYWORDS, PP_WORDS, COMPILER_PREDEFINED | 대조에서 제외할 키워드·전처리어·컴파일러 사전 정의 이름 |
| 함수 | str | splice_continuations() | 역슬래시-개행 이음(번역 단계 2) |
| ^^ | str | strip_noise() | 이음 후 주석·문자열·문자 상수 제거(행 구조 보존) |
| ^^ | tuple | collect_public_identifiers() | 공개 헤더의 식별자→헤더 사전과 자체 #define 집합 수집 |
| ^^ | list[Path] | discover_sdk_roots() | SDK 헤더 루트 탐색(명시 경로, Windows Kits 최신판·INCLUDE, mingw-w64) |
| ^^ | tuple | collect_sdk_macros() | SDK 헤더의 객체형 매크로 이름→최초 정의 위치 수집 |
| ^^ | int | main() | 인수 해석, 수집·대조, 결과 출력, 종료 코드 결정 |
###### 4.1.7.4.2.1 main()
표: main() 함수 내역 {kv w=16,84}
| 기능 | 공개 식별자와 Windows SDK 객체형 매크로의 충돌을 검사하여 빌드 게이트 판정 |
| 모함수명 | 스크립트 진입점(__main__), tools/check_windows_build.sh(Gate 0) |
| 소스파일명 | tools/check_name_collisions.py |
| 입 력 | 명령행 --sdk DIR(반복 가능, 자동 탐색 대체), --quiet(실패 시에만 출력) |
| 출 력 | 종료 코드 0(충돌 없음 또는 SDK 미발견 건너뜀), 1(충돌), 2(공개 헤더 없음), 표준출력 보고 |
| 처 리 | 1 argparse로 --sdk, --quiet를 해석한다.<br>2 collect_public_identifiers()로 공개 식별자와 자체 #define 이름을 수집하고, 비어 있으면 오류를 출력하고 2를 반환한다.<br>3 discover_sdk_roots()로 SDK 루트를 찾고, 없으면 건너뜀 안내를 표준오류에 출력하고 0을 반환한다.<br>4 collect_sdk_macros()로 객체형 매크로 사전을 만든다.<br>5 공개 식별자 중 매크로 사전에 있고 자체 #define이 아닌 이름을 정렬하여 충돌 목록으로 만든다.<br>6 --quiet가 아니면 식별자 수, 매크로 수, 스캔 파일 수, 루트 목록을 출력한다.<br>7 충돌이 있으면 이름·선언 헤더·매크로 위치와 "#undef 금지, 식별자 이름 변경" 지침을 출력하고 1을 반환한다.<br>8 충돌이 없으면 OK를 출력하고 0을 반환한다. |
자체 #define 이름을 제외하는 것은, 프로젝트가 스스로 정의한 매크로의 재정의는 컴파일러의 재정의 진단과 헤더 내부 검사가 처리하기 때문이다(스크립트 주석). 함수형 매크로는 값으로 쓰이는 열거자를 가릴 수 없으므로 객체형 매크로만 대상으로 한다.
###### 4.1.7.4.2.2 strip_noise()
표: strip_noise() 함수 내역 {kv w=16,84}
| 기능 | 헤더 원문에서 이음 처리 후 주석·문자열·문자 상수를 제거하여 식별자 추출용 본문 생성 |
| 모함수명 | collect_public_identifiers() |
| 소스파일명 | tools/check_name_collisions.py |
| 입 력 | str text(헤더 원문) |
| 출 력 | str 정제된 본문 |
| 처 리 | 1 splice_continuations()로 역슬래시-개행을 제거한다.<br>2 블록 주석을 같은 수의 개행 문자로 치환하여 행 구조를 보존한다.<br>3 행 주석(//…)을 제거한다.<br>4 문자열 상수를 ""로, 문자 상수를 ''로 치환한다(이스케이프가 개행을 포함하는 경우까지 처리). |
이음을 먼저 수행하는 것이 핵심이다. 여러 행에 걸친 `#error "… \` 문자열은 컴파일러에게 하나의 상수이지만, 개행을 모르는 정규식은 첫 행 끝에서 멈추어 나머지 서술 단어를 식별자로 노출시키고, 그 단어가 우연히 SDK 매크로와 같으면 근거 없는 빌드 실패가 발생한다(스크립트 주석).
###### 4.1.7.4.2.3 collect_sdk_macros()
표: collect_sdk_macros() 함수 내역 {kv w=16,84}
| 기능 | SDK 헤더 루트들에서 객체형 매크로 이름과 최초 정의 위치를 수집 |
| 모함수명 | main() |
| 소스파일명 | tools/check_name_collisions.py |
| 입 력 | list[Path] roots(SDK 헤더 루트) |
| 출 력 | (매크로 이름 → "파일:행" 사전, 스캔한 파일 수) |
| 처 리 | 1 각 루트 아래 모든 파일을 재귀 순회한다.<br>2 확장자가 .h, .hpp가 아니고, 확장자 없는 파일 중 stdio·stdlib가 아니면 건너뛴다.<br>3 UTF-8(오류 치환)로 읽고, 읽기 실패 시 건너뛴다.<br>4 "define"을 포함하는 행에 대해 RE_OBJECT_MACRO(이름 뒤에 '('가 바로 오지 않는 #define)로 매크로 이름을 추출한다.<br>5 처음 발견한 정의 위치만 사전에 기록한다. |
문자열 포함 여부를 먼저 확인하여 대부분의 행에서 정규식 비용을 생략한다. SDK 버전은 Windows Kits 10 Include 아래 이름 역순 최신 하나와 INCLUDE 환경변수의 디렉터리들을 사용하며, 중복 루트는 실경로 기준으로 제거한다.
