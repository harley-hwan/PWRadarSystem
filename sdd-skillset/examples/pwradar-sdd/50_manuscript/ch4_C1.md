### 4.1.1 C1 엔진 제어 CSC(ENG)
C1 엔진 제어 CSC는 PWRC CSCI의 실행 골격이다. 엔진 객체 `struct PWR_Engine`(pwr_core.h)에 설정·파생지표·캐시 차원·데이터 큐브·모의기·추적기·프레임 저장소·동기화 객체·통계를 모두 담고, 이 객체에 대한 수명주기·실행 제어·자원 관리·실시간 처리·게시·런타임 변경을 5개 CSU로 나누어 구현한다. 소스는 pwr_engine.c 한 파일(함수 67개)이며 내부 선언은 pwr_core.h에 있다. 공개 함수는 pwr_api.h에 `PWR_EXPORT`로 선언되어 D-PWR-IEIR-001 C ABI를 이룬다.
C1 CSC의 설계는 "작업자 스레드는 결코 호출자 때문에 멈추지 않고, 호출자는 CPI 1회 이상 기다리지 않는다"는 원칙을 따른다. 이를 위해 CPI 처리 상태 전체를 하나의 처리 잠금(`proc_lock`)으로 보호하되, 버퍼 크기를 바꾸지 않는 변경은 설정 우편함으로 비차단 전달하고, 산출물은 삼중 버퍼로 게시하며, 차단형 변경자는 공정성 게이트로 대기 시간을 제한한다.
표: C1 CSC 구성 {w=15,13,13,27,32}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C11 엔진 수명주기 관리 | D-PWR-SFR-001 | pwr_engine.c, pwr_core.h | `PWR_Engine`(cfg, dm, worker, ctrl_lock, ctrl_cond, run_state, quit_flag, log_fn, err) | 엔진 생성·소멸, 작업자 스레드 기동·종료, 실행 상태 전이, 리셋·수동 단계, 진단 로그, 유틸리티 공개 함수 |
| C12 처리자원·보정 관리 | D-PWR-ECRR-001 | pwr_engine.c | 캐시 차원(n_pulses 등), 데이터 큐브(rx, pc, slow, rd_pow 등 16종), `PWR_Waveform`, sigma_pc, doppler_norm, stc_gain | 처리 격자 차원 계산, 처리 자원 일괄 할당·해제, dB 보정·속도축·STC 이득표 산출, 드웰 유효성 점검 |
| C13 실시간 CPI 처리 제어 | D-PWR-SFR-002 | pwr_engine.c, pwr_core.h | proc_lock, mutator_waiting, pending_* 우편함, `PWR_PENDING_*`, `PWR_Stats` | 작업자 루프·벽시계 페이싱, CPI 처리 순서·처리시간 측정, 우편함 반영, 공정 잠금 획득 |
| C14 프레임 게시 | D-PWR-IDR-001 | pwr_engine.c, pwr_core.h | `PWR_FrameStore`[3], publish/write/held_index, frame_lock, `PWR_Frame` | 삼중 버퍼 할당·게시, 소비자 획득·반환, 게시 순번·통계 조회 |
| C15 런타임 설정·표적 관리 | D-PWR-SFR-003 | pwr_engine.c | `PWR_RadarConfig`, `PWR_SimEnvironment`, `PWR_SimTarget`[64], `PWR_SimTargetState`[64] | 설정 조회·전체 재구성, 핫 세터, 환경 설정·조회, 모의 표적 추가·수정·삭제·조회 |
C1 CSC가 쓰는 동기화 객체와 잠금 규칙은 아래 표와 같다. 잠금 순서는 작업자가 "ctrl_lock → (해제) → proc_lock → pending_lock", 변경자가 "proc_lock → (해제) → ctrl_lock" 또는 "pending_lock 단독"이다. `pending_lock`과 `frame_lock`은 보유한 채 다른 잠금을 획득하지 않는 말단(leaf) 잠금이므로, 유일한 중첩 방향(proc_lock → pending_lock, proc_lock → frame_lock)에서 교착이 생기지 않는다.
표: C1 CSC 동기화 객체와 잠금 규칙 {w=20,30,50}
| 객체 | 보호 대상 | 획득 주체·규칙 |
|---|---|---|
| ctrl_lock + ctrl_cond | run_state, quit_flag | 작업자는 루프 머리에서 획득해 상태 확인·대기 후 proc_lock 획득 전에 해제한다. 변경자는 상태 전이(pwr_engine_set_state())와 종료 요청(pwr_engine_stop_worker())에서 단독 획득한다. |
| proc_lock | 데이터 큐브·설정·모의기·추적기 등 CPI 처리 상태 전체 | 작업자는 CPI 1회(우편함 반영 포함) 동안 보유한다. 차단형 변경자는 pwr_engine_lock_proc_fair()로 획득하고, 핫 세터는 try-lock만 시도한다. |
| pending_lock | 설정 우편함(pending_* 필드, pending_flags) | 구조체 복사 동안만 보유하는 말단 잠금이다. 핫 세터가 단독으로, 작업자·재구성은 proc_lock 보유 중에 획득한다. |
| frame_lock | publish_index, write_index, held_index, refcount, frames_published 증가 | 생산자(proc_lock 보유 중)와 소비자 모두 인덱스 교환 동안만 보유하는 말단 잠금이다. |
| mutator_waiting(원자 정수) | proc_lock 공정성 게이트 | 차단형 변경자가 proc_lock 대기 동안 1 증가시키고, 작업자는 0보다 크면 CPI 사이에서 양보한다. |
#### 4.1.1.1 C11 엔진 수명주기 관리 CSU(D-PWR-SFR-001)
##### 4.1.1.1.1 설계 제한사항
C11 CSU는 엔진 객체의 생성·소멸, 작업자 스레드 기동·종료, 실행 상태 전이, 리셋·수동 단계 실행, 진단 로그와 오류 문자열, 그리고 버전·시각·창 함수·FFT 유틸리티 공개 함수를 구현한다. 주요 설계 결정과 근거는 다음과 같다.
○ 이중 실행 모델: 작업자 스레드 모드(`worker_thread`=1)는 벽시계에 맞춘 실시간 처리를, 수동 단계 모드(`worker_thread`=0)는 호출자 스레드에서 CPI를 하나씩 진행하는 결정론적 처리를 제공한다. 두 모드가 같은 CPI 처리 함수(`pwr_engine_process_cpi()`)를 공유하므로, 명령행 채점과 자체시험이 실시간 운용과 동일한 처리 경로를 검증한다. RUNNING 상태에서는 작업자가 처리 파이프라인을 소유하므로 `pwr_engine_step()`은 PWR_ERR_INVALID_STATE로 거부된다.
○ 작업자 상주: 정지·일시정지는 작업자 스레드를 종료하지 않고 `ctrl_cond`에 대기시킨다. 스레드 생성·합류가 실행 제어 경로에서 빠지므로 상태 전이가 가볍고, 스레드 종료는 소멸 시 한 곳(`pwr_engine_stop_worker()`)에서만 일어난다. 정지와 일시정지는 `run_state` 값만 다르며 어느 쪽도 처리 데이터를 지우지 않는다(데이터 초기화는 `pwr_engine_reset()`의 역할이다).
○ 보정 후 검증: 생성 시 입력 설정은 지역 사본에서 `pwr_config_clamp()`로 정의역에 맞춘 뒤 `pwr_config_validate()`로 상호 정합성을 검사한다. 범위를 벗어난 단일 값은 보정되어 수용되고, 상호 모순(PRI보다 긴 펄스, CFAR 창이 맵보다 넓음 등)만 거부되므로 호출자가 모든 범위를 알 필요가 없다.
○ 오류 보고: 공개 함수는 `PWR_Status`를 반환하고, 상세 사유는 엔진별 256 B(`PWR_ERRMSG_LEN`) 문자열과 로그 콜백으로 제공한다. `pwr_log()`는 콜백이 없거나 수준이 문턱 미만이면 서식화 없이 즉시 반환하므로 작업자 경로의 로그 호출 비용이 문턱으로 제어된다.
○ 유틸리티 공개 함수: `pwr_window_fill()`·`pwr_next_pow2()`·`pwr_fft_forward()`·`pwr_fft_inverse()`·`pwr_time_now_s()`·`pwr_sleep_s()`는 UI가 별도 구현 없이 엔진과 같은 창 함수·FFT·시계를 쓰도록 C7 공통 기반을 얇게 감싼 것이다. FFT 공개 함수는 호출마다 계획을 생성·해제하므로 UI 보조 기능용이며 CPI 경로에서는 쓰지 않는다.
실행 상태와 작업자 동작의 관계는 아래 표와 같다.
표: C11 CSU 실행 상태 전이 {w=16,28,30,26}
| 상태(값) | 진입 계기 | 작업자 스레드 동작 | pwr_engine_step() |
|---|---|---|---|
| STOPPED(0) | pwr_engine_create() 직후, pwr_engine_stop() | ctrl_cond 대기 | 허용 |
| RUNNING(1) | pwr_engine_start(), pwr_engine_resume() | CPI 반복 처리·페이싱 | PWR_ERR_INVALID_STATE |
| PAUSED(2) | pwr_engine_pause() | ctrl_cond 대기 | 허용 |
| FAULTED(3) | pwr_engine_reconfigure()의 자원 할당·파형 생성 실패 | ctrl_cond 대기 | 허용(아래 제한사항 참조) |
입력 데이터는 `PWR_RadarConfig`(NULL이면 기본값), 실행 제어 호출, 로그 콜백 등록 정보(함수 포인터·사용자 인자·최소 수준)이다. 출력 데이터는 엔진 핸들, 상태 코드, 실행 상태, 로그 메시지, 마지막 오류 문자열이다. 지역 데이터로 생성 함수는 설정 사본과 256 B 검증 오류 버퍼를, 로그 함수는 256 B 서식화 버퍼를 스택에 둔다.
알려진 제한사항(기준선 v1.0.0, 본 작성 시 소스 검토로 확인)은 다음과 같다.
○ FAULTED 상태 무검사: 재구성의 자원 할당이 실패하면 엔진은 일부 버퍼가 NULL인 채 FAULTED가 된다(pwr_engine.c:1277-1285). 그러나 `pwr_engine_start()`(pwr_engine.c:1049-1060)와 `pwr_engine_step()`(pwr_engine.c:1121-1137)은 RUNNING 여부만 검사하므로, 재구성 성공 없이 시작·단계 실행하면 NULL 버퍼로 CPI를 처리할 수 있다. 영향은 메모리 부족 뒤 복구를 시도하는 경우의 비정상 종료이다. 권고 조치: 두 함수가 FAULTED에서 PWR_ERR_INVALID_STATE를 반환하고, 재구성이 성공하면 STOPPED로 되돌린다.
○ 생성 실패 사유 미반환: `pwr_engine_create()`는 검증 오류 문자열을 지역 버퍼로 받은 뒤 버린다(pwr_engine.c:970, 978-979). 호출자는 PWR_ERR_CONFIG_INVALID만 받으므로 사유가 필요하면 생성 전에 `pwr_config_validate()`를 직접 호출해야 한다.
○ 로그 콜백 문맥: 콜백은 메시지를 만든 스레드에서 동기 호출되며, 작업자 스레드에서는 `proc_lock`을 보유한 채 호출될 수 있다(예: 주사율 변경 반영 시 드웰 경고, pwr_engine.c:827→410). 뮤텍스는 비재귀로 규정되어 있으므로(pwr_platform.h:59, POSIX 구현은 PTHREAD_MUTEX_NORMAL) 콜백 안에서 `proc_lock`을 획득하는 엔진 API를 부르면 교착된다. 콜백은 메시지 복사만 하고 즉시 반환해야 한다.
표: C11 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ cfg는 NULL(기본값) 또는 임의의 `PWR_RadarConfig` — 범위 이탈값은 보정, 상호 모순은 거부<br>○ 생성·소멸은 호출자가 직렬화해야 함(같은 엔진에 대한 동시 호출 금지, pwr_api.h 스레딩 규약)<br>○ `pwr_engine_step()`은 run_state가 RUNNING이 아닐 때만 유효<br>○ 엔진 인자 NULL은 허용되며 각 함수가 PWR_ERR_NULL_POINTER 또는 안전한 기본값(STOPPED, "null engine")을 반환 |
| 오류, 예외처리 | ○ 검증 실패: 검증 상태 코드 반환, 엔진 미생성<br>○ 동기화 객체 초기화 실패: PWR_ERR_THREAD, 추적기·처리 자원 할당 실패: 해당 상태 코드 — 부분 생성분은 `pwr_engine_destroy()`로 회수<br>○ 작업자 생성 실패: "failed to create the processing thread" 기록, `pwr_thread_create()` 상태 코드 반환<br>○ RUNNING 중 단계 실행: PWR_ERR_INVALID_STATE<br>○ 소멸 함수는 NULL 엔진·미초기화 뮤텍스·NULL 버퍼를 허용 |
| 입력에 대한 응답 및 응답시간 | ○ start·stop·pause·resume: ctrl_lock 보유 동안의 상태 기록과 브로드캐스트만 수행하고 즉시 반환 — 작업자는 진행 중 CPI와 페이싱 수면(최대 1주기)을 마친 뒤 다음 루프 머리에서 새 상태를 반영<br>○ reset·set_log: proc_lock 공정 획득으로 최대 CPI 1회 처리 시간 대기<br>○ step(n): n회 CPI 처리 시간(각 CPI 사이에 다른 변경자가 끼어들 수 있음)<br>○ destroy: 진행 중 CPI 1회 + 최대 5 ms(PWR_PACE_SLICE_S) + 자원 해제 |
| 메모리 사용 | ○ 엔진 구조체 1개를 `pwr_aligned_calloc()`으로 64 B(PWR_CACHELINE) 정렬·0 초기화 할당 — 검출 512, 드웰 플롯 512, 추적 128, 모의 표적 64 등 고정 크기 배열을 내장<br>○ 처리 버퍼는 C12, 추적기 작업영역은 C53이 할당하며 소멸 시 이 CSU가 해제를 지휘<br>○ 스택: 설정 사본 1개, 256 B 오류·로그 버퍼<br>○ FFT 공개 함수는 호출마다 계획을 생성·해제 |
| 데이터 전송방법 | ○ 공개 C ABI(D-PWR-IEIR-001) 함수 호출 — 구조체 포인터 전달, 핸들은 불투명 포인터<br>○ 실행 제어: ctrl_lock·ctrl_cond(D-PWR-IEIR-006)<br>○ 진단: `PWR_LogFn(user, level, message)` 콜백(D-PWR-IEIR-010) 동기 호출 |
| 인터럽트 처리조건 | 하드웨어 인터럽트는 사용하지 않는다. 실행 상태 변경과 종료 요청은 ctrl_cond 브로드캐스트로 작업자에게 전달되며, 작업자는 루프 머리의 조건 대기와 페이싱 수면 조각(5 ms)마다 quit_flag를 확인한다. CPI 처리 도중에는 중단 요청을 확인하지 않는다. |
##### 4.1.1.1.2 함수설명
표: C11 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct PWR_Engine | PWR_Engine(불투명 핸들) | 엔진 전체 상태를 담는 단일 객체 |
| ^^ | PWR_RadarConfig, PWR_DerivedMetrics | e->cfg, e->dm | 적용 중인 설정과 파생지표 |
| ^^ | PWR_Thread* | e->worker | 작업자 스레드 핸들(없으면 NULL) |
| ^^ | PWR_Mutex, PWR_Cond | e->ctrl_lock, e->ctrl_cond | 실행 상태·종료 플래그 보호, 작업자 대기 |
| ^^ | volatile int32_t | e->run_state | 실행 상태(PWR_RunState: STOPPED 0, RUNNING 1, PAUSED 2, FAULTED 3) |
| ^^ | volatile int32_t | e->quit_flag, e->worker_alive | 작업자 종료 요청, 작업자 생존 표시(기록 전용) |
| ^^ | PWR_LogFn, void*, int32_t | e->log_fn, e->log_user, e->log_level | 로그 콜백, 사용자 인자, 최소 수준(기본 PWR_LOG_INFO) |
| ^^ | char[PWR_ERRMSG_LEN] | e->err | 마지막 오류 문자열(256 B, 초기값 "no error") |
| ^^ | double | e->wall_origin_s, e->last_cpi_wall_s, e->rate_ewma | 벽시계 기준점, 직전 CPI 종료 시각, CPI 율 평활값 |
| ^^ | 매크로 | PWR_ABI_VERSION(7), PWR_VERSION_STRING("1.0.0") | ABI 버전, 구현 버전 문자열 |
| 함수 | void | pwr_log() | 수준 문턱 판정 후 메시지를 서식화하여 로그 콜백 호출 |
| ^^ | void | pwr_set_error() | 마지막 오류 문자열 갱신 및 ERROR 수준 로그 |
| ^^ | const char* | pwr_engine_last_error() | 마지막 오류 문자열 반환(NULL 엔진은 "null engine") |
| ^^ | PWR_Status | pwr_engine_set_log() | proc_lock 공정 획득 후 로그 콜백·수준 교체 |
| ^^ | PWR_Status | pwr_engine_create() | 설정 보정·검증, 엔진 생성, 자원 할당, 작업자 기동 |
| ^^ | void | pwr_engine_destroy() | 작업자 종료·합류 및 전 자원 해제 |
| ^^ | static void | pwr_engine_set_state() | ctrl_lock 아래 실행 상태 기록·브로드캐스트 |
| ^^ | PWR_Status | pwr_engine_start() | 필요 시 작업자 기동, RUNNING 전이 |
| ^^ | PWR_Status | pwr_engine_stop() | STOPPED 전이 |
| ^^ | PWR_Status | pwr_engine_pause() | PAUSED 전이 |
| ^^ | PWR_Status | pwr_engine_resume() | pwr_engine_start()와 동일 동작 |
| ^^ | PWR_RunState | pwr_engine_run_state() | 실행 상태 원자 적재 |
| ^^ | PWR_Status | pwr_engine_reset() | 모의 시각·통계·추적·전시 이력 초기화(설정·표적 보존) |
| ^^ | PWR_Status | pwr_engine_step() | 호출자 스레드에서 지정 횟수만큼 CPI 처리 |
| ^^ | static PWR_Status | pwr_engine_start_worker() | 작업자 스레드 생성("pwradar-dsp") |
| ^^ | static void | pwr_engine_stop_worker() | 종료 플래그 설정·브로드캐스트·합류 |
| ^^ | uint32_t | pwr_abi_version() | PWR_ABI_VERSION 반환 |
| ^^ | const char* | pwr_version_string() | 버전과 컴파일러 식별 문자열 반환 |
| ^^ | double | pwr_time_now_s() | 엔진과 같은 단조 시계(초) 반환 |
| ^^ | void | pwr_sleep_s() | 지정 시간 이상 수면 |
| ^^ | PWR_Status | pwr_window_fill() | 창 함수 계수 생성(pwr_window_generate() 위임) |
| ^^ | uint32_t | pwr_next_pow2() | v 이상 최소 2의 거듭제곱 반환 |
| ^^ | PWR_Status | pwr_fft_forward() | 제자리 복소 FFT(호출마다 계획 생성·해제) |
| ^^ | PWR_Status | pwr_fft_inverse() | 제자리 복소 IFFT(호출마다 계획 생성·해제) |
###### 4.1.1.1.2.1 pwr_engine_create()
표: pwr_engine_create() 함수 내역 {kv w=16,84}
| 기능 | 설정을 보정·검증하여 엔진 객체를 생성하고 처리 자원을 할당하며, 설정에 따라 작업자 스레드를 기동 |
| 모함수명 | 응용 호출자 — app_create()(U12), run_save()·score_scenario()(U11), C82 자체시험 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | const PWR_RadarConfig* cfg(NULL이면 기본 설정), PWR_Engine** out_engine |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CONFIG_INVALID / PWR_ERR_OUT_OF_MEMORY / PWR_ERR_THREAD 및 하위 할당 실패 코드. 성공 시 *out_engine에 핸들, 실패 시 NULL |
| 처 리 | 1 out_engine이 NULL이면 PWR_ERR_NULL_POINTER를 반환하고, 아니면 *out_engine을 NULL로 초기화한다.<br>2 cfg를 지역 사본에 복사하고(NULL이면 pwr_config_default()), pwr_config_clamp()로 보정한 뒤 pwr_config_validate()로 검증한다. 실패하면 그 상태를 반환한다.<br>3 pwr_aligned_calloc()으로 엔진 구조체를 64 B 정렬·0 초기화 할당한다. 실패하면 PWR_ERR_OUT_OF_MEMORY를 반환한다.<br>4 기본 필드를 설정한다.<br>  4.1 cfg=지역 사본, log_level=PWR_LOG_INFO, publish_index=held_index=−1, run_state=STOPPED, wall_origin_s=현재 시각<br>  4.2 모의 환경을 pwr_sim_environment_default()로 채우고 next_auto_id=1, err="no error"로 둔다.<br>5 frame·ctrl·proc·pending 뮤텍스와 ctrl_cond를 초기화한다. 하나라도 실패하면 pwr_engine_destroy() 후 PWR_ERR_THREAD를 반환한다.<br>6 pwr_config_derive()로 파생지표를 계산한다.<br>7 pwr_tracker_init()(C53), pwr_engine_alloc_buffers()(C12)를 차례로 수행하고, 실패하면 소멸 후 그 상태를 반환한다.<br>8 pwr_engine_check_dwell()로 CPI 길이의 빔 체류 초과 여부를 경고한다.<br>9 cfg.worker_thread≠0이면 pwr_engine_start_worker()로 작업자 스레드를 기동하고, 실패하면 소멸 후 반환한다.<br>10 *out_engine에 엔진을 기록하고 PWR_STATUS_OK를 반환한다(상태는 STOPPED). |
###### 4.1.1.1.2.2 pwr_engine_destroy()
표: pwr_engine_destroy() 함수 내역 {kv w=16,84}
| 기능 | 작업자 스레드를 종료·합류시키고 엔진의 모든 자원과 동기화 객체를 해제 |
| 모함수명 | 응용 호출자 — app_destroy()(U12), run_save()·score_scenario()(U11), C82 자체시험; pwr_engine_create() 실패 경로 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng(NULL 허용, 부분 생성 상태 허용) |
| 출 력 | 없음(void) |
| 처 리 | 1 eng이 NULL이면 반환한다.<br>2 pwr_engine_stop_worker()를 호출한다.<br>  2.1 작업자가 없으면 건너뛴다.<br>  2.2 ctrl_lock 아래 quit_flag=1로 두고 ctrl_cond를 브로드캐스트한다.<br>  2.3 pwr_thread_join()으로 작업자 종료를 기다린 뒤 핸들을 NULL로 한다.<br>3 pwr_engine_free_buffers()로 데이터 큐브·FFT 계획·파형·CFAR 작업영역·모의기·프레임 저장소를 해제한다.<br>4 pwr_tracker_release()로 추적기 작업영역을 해제한다.<br>5 ctrl_cond와 pending·proc·ctrl·frame 뮤텍스를 파기한다(미초기화 객체는 무시).<br>6 pwr_aligned_free()로 엔진 구조체를 해제한다. |
###### 4.1.1.1.2.3 pwr_engine_start()
표: pwr_engine_start() 함수 내역 {kv w=16,84}
| 기능 | 필요 시 작업자 스레드를 기동하고 실행 상태를 RUNNING으로 전이시켜 작업자를 깨움 |
| 모함수명 | 응용 호출자 — app_create()·app_draw_toolbar()·app_hotkeys()(U1); pwr_engine_resume() |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / 작업자 생성 실패 코드 |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 cfg.worker_thread≠0이고 작업자가 없으면 pwr_engine_start_worker()를 호출한다.<br>  2.1 quit_flag=0, worker_alive=1로 두고 pwr_thread_create()로 pwr_worker_main()을 기동한다.<br>  2.2 실패하면 worker_alive=0, 오류 문자열을 기록하고 그 상태를 반환한다.<br>3 last_cpi_wall_s=0으로 두어 CPI 율 측정을 새로 시작한다.<br>4 pwr_engine_set_state(RUNNING)으로 ctrl_lock 아래 상태를 기록하고 ctrl_cond를 브로드캐스트한다.<br>5 PWR_STATUS_OK를 반환한다. |
`worker_thread`가 0인 엔진에서 이 함수를 호출하면 작업자 없이 RUNNING이 되어 `pwr_engine_step()`도 거부되므로, 수동 단계 모드의 호출자는 시작 함수를 호출하지 않는다(명령행 채점 경로가 이 방식을 따른다).
###### 4.1.1.1.2.4 pwr_engine_reset()
표: pwr_engine_reset() 함수 내역 {kv w=16,84}
| 기능 | 설정과 표적 목록을 보존한 채 모의 시각·빔 방위·통계·추적 파일·모의기 상태·PPI 잔상·RTI 이력을 초기화 |
| 모함수명 | 응용 호출자 — app_draw_toolbar()·app_hotkeys()(U1); pwr_engine_load_scenario()(C62), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 pwr_engine_lock_proc_fair()로 proc_lock을 공정 획득한다.<br>3 scenario_time_s, beam_azimuth_deg, rti_head, ppi_decay_pending, detection_count를 0으로, 드웰 플롯 배열을 0으로 지운다.<br>4 last_cpi_wall_s=0, rate_ewma=0, wall_origin_s=현재 시각으로 두고 PWR_Stats 전체를 0으로 지운다.<br>5 pwr_tracker_reset()으로 추적 파일을, pwr_sim_reset()으로 모의기(난수 재시드·클러터 상태·표적 발진 상태)를 초기화한다.<br>6 PPI Q8 누적기를 0으로, RTI 링 버퍼를 PWR_DB_FLOOR(−200 dB)로 채운다.<br>7 proc_lock을 해제하고 "engine reset"을 INFO로 기록한 뒤 PWR_STATUS_OK를 반환한다. |
설정 우편함은 리셋 대상이 아니므로 대기 중인 게시는 다음 CPI 경계에서 반영된다. 또한 게시 인덱스를 바꾸지 않으므로 리셋 직후 첫 CPI가 게시되기 전까지는 리셋 이전 프레임이 획득된다.
###### 4.1.1.1.2.5 pwr_engine_step()
표: pwr_engine_step() 함수 내역 {kv w=16,84}
| 기능 | 작업자가 파이프라인을 소유하지 않을 때 호출자 스레드에서 지정 횟수만큼 CPI를 처리 |
| 모함수명 | 응용 호출자 — app_step()(U12, 단계 실행 대기열 소진), score_scenario()(U11), C82 자체시험 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, uint32_t cpi_count |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_INVALID_STATE(RUNNING 중) |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 run_state를 원자 적재하여 RUNNING이면 PWR_ERR_INVALID_STATE를 반환한다.<br>3 cpi_count회 반복한다.<br>  3.1 pwr_engine_lock_proc_fair()로 proc_lock을 공정 획득한다.<br>  3.2 pwr_engine_apply_pending_locked()로 우편함을 반영한다.<br>  3.3 pwr_engine_process_cpi()로 CPI 1회를 처리·게시한다.<br>  3.4 proc_lock을 해제한다.<br>4 PWR_STATUS_OK를 반환한다. |
CPI마다 잠금을 놓기 때문에 긴 단계 실행 도중에도 다른 스레드의 차단형 변경이 CPI 1회 지연으로 끼어들 수 있다. 수동 단계 모드에는 페이싱이 없으므로 처리 속도는 호출자가 정한다.
#### 4.1.1.2 C12 처리자원·보정 관리 CSU(D-PWR-ECRR-001)
##### 4.1.1.2.1 설계 제한사항
C12 CSU는 설정·파생지표로부터 처리 격자 차원을 계산하고, 데이터 큐브·FFT 계획·파형·CFAR 작업영역·모의기·프레임 저장소를 한 번에 할당·해제하며, dB 보정 상수와 게시 축, STC 이득표를 산출한다. 핵심 설계 결정은 "실행 중에는 할당하지 않는다"와 "게시되는 거리-도플러 맵의 dB 값이 곧 적분 후 SNR이 되도록 보정한다"이다.
○ 차원 캐시: 처리 경로가 분기 없이 쓰도록 펄스 수 N_p, PRI당 표본 수 N_s, 거리 빈 N_r, 도플러 빈 N_d, 고속시간 FFT 크기 N_fft, PPI 방위 셀, RTI 행 수를 엔진에 캐시한다. 거리 빈은 고속시간 표본을 데시메이션 D와 시작 오프셋 n_off로 대응시킨다.
$$ ΔR_raw = c / (2·f_s),   D = max(1, round(ΔR_bin / ΔR_raw)),   n_off = min(round(R_start / ΔR_raw), N_s − 1)
마지막 거리 빈이 수신창 안에 들도록 n_off + (N_r − 1)·D < N_s가 될 때까지 N_r을 줄이고(최소 1), 그 결과를 파생지표의 `range_bins`에 되써서 게시 지표와 처리 격자를 일치시킨다. 거리 빈 0의 거리 R_0 = n_off·ΔR_raw와 빈 간격 ΔR_bin이 게시 거리축의 단일 기준이 된다.
○ 고속시간 복사 폭: 모의기는 수신 출력을, 펄스 압축기는 입력을 `fast_copy` 표본까지만 다루고 FFT의 나머지는 원형 컨볼루션의 감김을 흡수하는 영 채움으로 남긴다. 펄스 길이 N_tx = max(2, round(T_p·f_s))에 대해 다음과 같이 정하며, 최소 한 펄스 길이의 영 채움이 항상 남는다.
$$ N_copy = min(n_off + (N_r − 1)·D + 1 + N_tx,  N_s,  N_fft − N_tx)
○ MTI 유효 펄스: MTI 차수 k(2펄스 1, 3펄스 2, 4펄스 3, 그 외 0)만큼 펄스가 소모되므로 도플러 창과 보정은 N_valid = N_p − k개 펄스에 대해 계산하고, 나머지 창 계수는 0으로 둔다.
○ dB 보정(dB = SNR): 모의기는 복소 표본당 분산 1의 열잡음을 주입한다. 펄스 압축 후 잡음 진폭은 σ_pc가 되며, σ_pc는 가정값이 아니라 파형 생성(C21)이 정규화된 정합필터가 단위분산 백색 입력에 실제로 가하는 진폭 이득을 측정한 값(`wf.noise_gain`)이다. 도플러 창 w_d로 가중한 FFT 후 빈당 잡음 전력은 σ_pc²·Σw_d²이므로, 다음 계수 γ(`doppler_norm`)를 곱하면 잡음 바닥이 0 dB가 되어 게시 맵의 dB 값이 그대로 적분 후 SNR이 된다. 거리 테이퍼나 등화기를 바꾸어도 σ_pc가 측정값이므로 보정이 유지된다.
$$ σ_pc = g_n (펄스 압축 사용),  1 (미사용)
$$ γ = 1 / (σ_pc · √(max(Σ_(i<N_valid) w_d[i]², 10⁻³⁰)))
○ 속도축: 반송파만 바뀌는 재구성은 경량 경로를 타므로, 파장에 의존하는 속도축은 차원 계산이 아니라 보정 갱신에서 계산한다. 도플러 FFT는 2배 과표본(N_d ≥ N_p)이 가능하므로 축 간격은 N_d 기준이다.
$$ Δv = λ·PRF / (2·N_d),   v_0 = Δv·(1 − N_d/2)
○ STC: STC는 수신기 앞단 감쇠기를 모델링하므로 표적 반사와 클러터에는 적용되고 열잡음에는 적용되지 않는다. 진폭 법칙 R²(전력 R⁴)는 레이다 방정식의 근거리 거리 의존성을 평탄화한다. 거리 빈별 이득표와 표적별 이득이 모두 `pwr_stc_gain_at()` 하나에서 나오므로 두 값이 어긋날 수 없고, 꺼져 있으면 1을 반환하여 클러터 주입기가 무조건 곱할 수 있다.
$$ g_STC(R) = clamp((R / R_STC)², 10⁻³, 1)   (enable_stc≠0이고 R_STC > 1 m일 때, 그 외 1)
○ 드웰 유효성: 빔이 표적에 머무는 펄스 수 N_bw보다 CPI가 길면 코히어런트 이득과 방위 무게중심 추정이 저하된다. 이는 유효 영역의 한계이지 잘못된 설정이 아니므로(응시형·저속 회전 레이다는 영향 없음) 경고 로그만 남긴다.
데이터 큐브는 아래 표와 같이 할당된다. 바이트 수는 기본 설정(N_p 32, N_s 2083, N_r 1000, N_d 64, N_fft 2048, PPI 1024셀, RTI 256행)에 대해 원소 크기(PWR_Complex 8 B, pwr_real 4 B)로 산출한 설계값이다.
표: C12 CSU 데이터 큐브 할당 {w=20,30,22,28}
| 버퍼 | 형식·크기 | 기본 설정 산출값 | 용도 |
|---|---|---|---|
| rx | PWR_Complex[N_p×N_s] | 533,248 B | 수신 복소 기저대역 |
| pc | PWR_Complex[N_p×N_r] | 256,000 B | 펄스 압축 출력 |
| slow | PWR_Complex[N_r×N_d] | 512,000 B | 저속시간(도플러) 처리 |
| fast_scratch | PWR_Complex[N_fft] | 16,384 B | 펄스별 FFT 작업영역 |
| rd_pow, rd_db | pwr_real[N_d×N_r] ×2 | 512,000 B | 거리-도플러 전력(선형·dB) |
| profile_pow, profile_raw, thresh_prof, stc_gain, profile_peak_j | pwr_real·uint32_t[N_r] ×5 | 20,000 B | 거리 프로파일·원시 프로파일·임계값 추적선·STC 이득·최대 도플러 행 |
| ppi_accum | uint16_t[N_az×N_r] | 2,048,000 B | PPI 잔상 Q8 누적기 |
| rti | pwr_real[N_rti×N_r] | 1,024,000 B | RTI 링 버퍼 |
| cluster_label, cluster_stack | int32_t[N_d×N_r] ×2 | 512,000 B | 군집 라벨·플러드필 스택 |
| doppler_window | pwr_real[N_p] | 128 B | 도플러 창 계수 |
입력 데이터는 엔진의 `cfg`·`dm`과 파형 생성 결과(`wf.noise_gain`)이며, 출력 데이터는 캐시 차원, 할당된 버퍼, `sigma_pc`·`doppler_norm`·도플러 창의 코히어런트 이득·ENBW, 게시 거리·속도축, STC 이득표이다. 지역 데이터는 반복 변수와 창 제곱합 누적값뿐이다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ 할당 실패 시 부분 할당 상태가 남는다. 생성 경로는 엔진을 소멸시키지만, 재구성 경로는 엔진을 FAULTED로 두고 다음 전체 할당 또는 소멸 때 회수한다(C11 제한사항 참조).
○ 설정 검증(C61)은 PRI당 표본 수를 1×10⁷까지 허용하지만(pwr_config.c:343) FFT 계획은 2²²점까지만 생성된다(pwr_fft.c:24). 표시 거리 범위가 매우 넓은 고표본화율 설정은 검증을 통과한 뒤 여기서 "fast-time FFT plan (%u) failed"로 실패할 수 있다.
○ 경량 경로는 차원 계산을 다시 하지 않으므로, 차원에 영향을 주는 값의 변경 판정은 전적으로 C15의 `pwr_dims_equal()`에 의존한다.
표: C12 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ cfg는 C61 보정·검증을 통과한 값, dm은 그 cfg로 계산된 파생지표<br>○ 모든 함수(pwr_stc_gain_at() 제외)는 proc_lock 보유 중 또는 작업자 기동 전에만 호출<br>○ pwr_stc_gain_at()은 엔진 상태를 읽기만 하며 CPI 처리 중(C22·C23) 호출 가능, e가 NULL이면 1 반환 |
| 오류, 예외처리 | ○ FFT 계획 실패: "fast-time FFT plan (%u) failed" / "Doppler FFT plan (%u) failed"<br>○ 파형 생성 실패: "waveform construction failed"<br>○ 큐브 할당 실패: "out of memory allocating the data cube", PWR_ERR_OUT_OF_MEMORY<br>○ CFAR·모의기·프레임 저장소 실패: 각각 "CFAR workspace allocation failed", "simulator allocation failed", "frame store allocation failed"<br>○ 드웰 초과: WARN 로그만 기록, 설정 유지 |
| 입력에 대한 응답 및 응답시간 | ○ 전체 할당: 해제·FFT 계획·파형 생성·할당·초기화를 포함하여 CPI 수 회 분량의 일회성 지연(재구성 호출자가 proc_lock 보유 중 부담)<br>○ 보정 갱신: O(N_p + N_r)<br>○ STC 이득 조회: O(1) |
| 메모리 사용 | ○ 모든 버퍼는 PWR_ALLOC_ARRAY(64 B 정렬, 0 초기화)로 할당, PWR_FREE로 해제 후 NULL화<br>○ 기본 설정에서 데이터 큐브 약 5.4 MB(위 표 합계), 프레임 저장소는 C14 참조<br>○ CPI 처리 중 동적 할당 없음 |
| 데이터 전송방법 | 엔진 구조체 필드를 통한 공유 메모리 전달. C2~C5 CSC는 같은 엔진 포인터로 버퍼와 보정 상수를 직접 읽고 쓴다(CPI 데이터 큐브, D-PWR-IEIR-009). |
| 인터럽트 처리조건 | 해당 없음 — 이 CSU는 호출 문맥(생성·재구성·우편함 반영)에서만 동기 실행되며 비동기 사건을 처리하지 않는다. |
##### 4.1.1.2.2 함수설명
표: C12 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | uint32_t | n_pulses, n_samples, n_range, n_doppler, n_fast_fft | 캐시 차원(N_p, N_s, N_r, N_d, N_fft) |
| ^^ | uint32_t | range_offset, range_decim, fast_copy | 첫 처리 표본, 거리 데시메이션, 펄스당 복사 표본 수 |
| ^^ | uint32_t | ppi_cells, rti_rows, n_pulses_valid, mti_offset | PPI 방위 셀, RTI 행, MTI 후 유효 펄스, 첫 유효 펄스(0) |
| ^^ | PWR_FftPlan* | plan_fast, plan_slow | 고속시간·도플러 FFT 계획 |
| ^^ | PWR_Waveform | wf | 송신 칩·정합필터 스펙트럼, 측정 잡음이득·PSL·주엽폭·부정합 손실 |
| ^^ | pwr_real*, double | doppler_window, doppler_win_cg, doppler_win_enbw | 도플러 창 계수, 코히어런트 이득, 등가잡음대역폭 |
| ^^ | double | sigma_pc, doppler_norm | 펄스 압축 후 잡음 진폭, 도플러 출력 정규화 계수 |
| ^^ | double | axis_range_first_m, axis_range_step_m, axis_vel_first_mps, axis_vel_step_mps | 게시 거리·속도축 정의 |
| ^^ | PWR_Complex* | rx, pc, slow, fast_scratch | 데이터 큐브(앞 절 표) |
| ^^ | pwr_real*, uint32_t* | rd_pow, rd_db, profile_pow, profile_raw, thresh_prof, profile_peak_j, stc_gain | 거리-도플러 맵, 프로파일, 임계값, STC 이득 |
| ^^ | uint16_t*, pwr_real*, int32_t* | ppi_accum, rti, cluster_label, cluster_stack | 전시 누적기, 군집 작업영역 |
| ^^ | 매크로 | PWR_SIMD_ALIGN(64), PWR_DB_FLOOR(−200.0f) | 버퍼 정렬 단위, log10(0) 대체값 |
| 함수 | static void | pwr_engine_free_buffers() | 데이터 큐브·FFT 계획·파형·CFAR·모의기·프레임 저장소 해제 |
| ^^ | static void | pwr_engine_update_fast_copy() | 고속시간 복사 폭 N_copy 계산 |
| ^^ | static void | pwr_engine_compute_dims() | 캐시 차원·데시메이션·오프셋·유효 펄스·거리축 계산 |
| ^^ | double | pwr_stc_gain_at() | 경사거리에서의 STC 진폭 이득 반환 |
| ^^ | static void | pwr_engine_update_stc_gain() | 거리 빈별 STC 이득표 재구성 |
| ^^ | static void | pwr_engine_refresh_calibration() | 도플러 창·σ_pc·γ·속도축·STC 이득표 갱신 |
| ^^ | static PWR_Status | pwr_engine_alloc_buffers() | 처리 자원 전체 해제 후 재할당·초기화 |
| ^^ | static void | pwr_engine_check_dwell() | CPI 길이의 빔 체류 펄스 수 초과 경고 |
###### 4.1.1.2.2.1 pwr_engine_alloc_buffers()
표: pwr_engine_alloc_buffers() 함수 내역 {kv w=16,84}
| 기능 | 현재 설정으로 처리 격자를 다시 계산하고 처리 자원 전체를 해제·재할당·초기화 |
| 모함수명 | pwr_engine_create()(C11), pwr_engine_reconfigure()(C15, 처리 격자 변경 시) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e(cfg, dm 확정 상태, proc_lock 보유 또는 작업자 기동 전) |
| 출 력 | PWR_Status — PWR_STATUS_OK / FFT·파형·할당 실패 코드. 엔진의 버퍼·차원·보정 상수 갱신 |
| 처 리 | 1 pwr_engine_free_buffers()로 기존 자원을 모두 해제한다.<br>2 pwr_engine_compute_dims()로 캐시 차원을 계산한다.<br>3 열린 드웰 플롯은 이전 격자 단위를 담고 있으므로 0으로 지운다.<br>4 고속시간(N_fft)·도플러(N_d) FFT 계획을 생성한다.<br>5 pwr_waveform_build()(C21)로 송신 파형과 정합필터를 생성한다.<br>6 데이터 큐브 16종을 PWR_ALLOC_ARRAY로 할당하고, 하나라도 NULL이면 오류 문자열을 남기고 PWR_ERR_OUT_OF_MEMORY를 반환한다.<br>7 pwr_engine_refresh_calibration()으로 보정 상수·속도축·STC 이득표를 계산한다.<br>8 pwr_cfar_alloc()(C41), pwr_sim_init()(C24), pwr_frames_alloc()(C14)을 차례로 수행한다.<br>9 첫 UI 그리기가 정의되도록 중립값을 채운다.<br>  9.1 profile_pow=1, profile_raw=0, thresh_prof=0<br>  9.2 rd_pow=1, rd_db=0, rti=PWR_DB_FLOOR<br>10 형상(펄스×표본 → 거리 빈×도플러 빈, FFT 크기, 데시메이션)과 압축 성능(PSL, 주엽폭, 부정합 손실)을 INFO로 기록한다. |
###### 4.1.1.2.2.2 pwr_engine_compute_dims()
표: pwr_engine_compute_dims() 함수 내역 {kv w=16,84}
| 기능 | 설정·파생지표로부터 캐시 차원, 거리 데시메이션·오프셋, 고속시간 복사 폭, MTI 유효 펄스 수, 게시 거리축을 계산 |
| 모함수명 | pwr_engine_alloc_buffers() |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e(cfg, dm) |
| 출 력 | 없음(void) — n_pulses, n_samples, n_range, n_doppler, n_fast_fft, ppi_cells, rti_rows, range_decim, range_offset, fast_copy, n_pulses_valid, mti_offset, axis_range_*, dm.range_bins, cursor_range_bin 갱신 |
| 처 리 | 1 ΔR_raw = c/(2f_s)를 구하고 N_p, N_s, N_r, N_d, N_fft, PPI 셀, RTI 행을 cfg·dm에서 복사한다.<br>2 D = round(ΔR_bin/ΔR_raw)(최소 1), n_off = round(R_start/ΔR_raw)를 구하고 n_off ≥ N_s이면 N_s−1로 고정한다.<br>3 N_r > 1인 동안 n_off + (N_r−1)·D ≥ N_s이면 N_r을 하나씩 줄이고, 결과를 dm.range_bins에 되쓴다.<br>4 pwr_engine_update_fast_copy()로 N_copy를 계산한다.<br>5 MTI 모드로 차수 k를 정하고 N_valid = N_p − k(N_p ≤ k이면 N_p), mti_offset=0으로 둔다.<br>6 거리축 R_0 = n_off·ΔR_raw, 간격 = dm.range_bin_spacing_m를 기록한다.<br>7 커서 거리 빈이 N_r 이상이면 N_r/2로 옮긴다. |
###### 4.1.1.2.2.3 pwr_engine_refresh_calibration()
표: pwr_engine_refresh_calibration() 함수 내역 {kv w=16,84}
| 기능 | 버퍼 차원과 무관하게 테이퍼·정합필터·반송파·STC 설정에 의존하는 보정 상수와 속도축, STC 이득표를 갱신 |
| 모함수명 | pwr_engine_alloc_buffers(), pwr_engine_reconfigure()(C15, 경량 경로) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e(cfg.doppler_window, cfg.enable_pulse_compression, wf.noise_gain, dm.wavelength_m, cfg.prf_hz, n_pulses_valid, n_doppler) |
| 출 력 | 없음(void) — doppler_window, doppler_win_cg, doppler_win_enbw, sigma_pc, doppler_norm, axis_vel_*, stc_gain 갱신 |
| 처 리 | 1 pwr_window_generate()로 N_valid개 도플러 창 계수를 생성하고 나머지(N_valid~N_p−1)를 0으로 둔다.<br>2 창의 코히어런트 이득과 ENBW를 계산한다.<br>3 펄스 압축 사용 시 σ_pc = wf.noise_gain, 미사용 시 1로 둔다.<br>4 Σw_d²을 누적하여 γ = 1/(σ_pc·√max(Σw_d², 10⁻³⁰))을 doppler_norm에 기록한다.<br>5 Δv = λ·PRF/(2N_d), v_0 = Δv·(1 − N_d/2)로 속도축을 갱신한다.<br>6 pwr_engine_update_stc_gain()으로 STC 이득표를 다시 만든다. |
이 함수가 차원과 분리되어 있기 때문에 창 함수·대역폭·반송파 변경은 PPI 잔상·RTI 이력·추적 파일을 버리지 않는 경량 재구성으로 처리된다.
###### 4.1.1.2.2.4 pwr_stc_gain_at()
표: pwr_stc_gain_at() 함수 내역 {kv w=16,84}
| 기능 | 경사거리 R에서 STC 감쇠기가 가하는 진폭 이득을 반환(STC 꺼짐이면 1) |
| 모함수명 | pwr_engine_update_stc_gain()(C12), C22 표적 반사신호 모의, C23 클러터 모의 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c(선언 pwr_core.h) |
| 입 력 | const struct PWR_Engine* e(cfg.enable_stc, cfg.stc_range_m), double range_m |
| 출 력 | double — 진폭 이득, 범위 [10⁻³, 1] |
| 처 리 | 1 e가 NULL이거나 enable_stc=0이면 1을 반환한다.<br>2 stc_range_m이 1 m 이하(또는 NaN)이면 1을 반환한다.<br>3 g = (R/R_STC)²를 계산한다.<br>4 g를 [10⁻³, 1]로 제한하여 반환한다. |
#### 4.1.1.3 C13 실시간 CPI 처리 제어 CSU(D-PWR-SFR-002)
##### 4.1.1.3.1 설계 제한사항
C13 CSU는 작업자 스레드의 주 루프와 벽시계 페이싱, CPI 1회의 처리 순서 제어와 단계별 처리시간 측정, 설정 우편함의 CPI 경계 반영, 차단형 변경자의 공정한 `proc_lock` 획득을 구현한다. 주요 설계 결정과 근거는 다음과 같다.
○ CPI 단위 원자성: CPI 처리 상태 전체를 `proc_lock` 하나로 보호하고, 작업자는 우편함 반영과 CPI 처리를 한 번의 잠금 구간에서 수행한다. 따라서 어떤 설정 변경도 CPI 도중에 적용되지 않으며, 한 CPI의 모든 단계는 동일한 설정을 본다.
○ 설정 우편함(D-PWR-IEIR-007): 부하가 높으면 작업자가 `proc_lock`을 거의 계속 쥐고 있으므로, 슬라이더 눈금마다 CPI를 기다리는 차단형 세터는 UI 스레드를 수십 ms씩 멈추게 한다. 핫 세터는 검증한 구역을 `pending_*` 필드에 넣고 `pending_flags`에 비트를 세운 뒤 즉시 반환하며, 작업자가 다음 CPI 머리에서 일괄 반영한다. 같은 구역이 반영 전에 여러 번 게시되면 마지막 값만 남는다(최신값 우선 합병). 엔진이 유휴이면 세터가 try-lock으로 즉시 반영한다.
○ 공정성 게이트: Win32 CRITICAL_SECTION과 POSIX 뮤텍스는 해제 시 대기자에게 소유권을 넘기지 않고 깨우기만 하므로, 부하율이 1을 넘는 작업자는 해제 후 수 ns 안에 다시 잠금을 차지하여 차단형 변경자를 수 초간 굶길 수 있다. 차단형 변경자는 대기 전에 `mutator_waiting`을 원자적으로 증가시키고(획득 후 감소), 작업자는 CPI를 마친 뒤 그 값이 0보다 크면 스레드 양보를 반복한다. 이로써 모든 차단형 변경자의 대기 시간은 CPI 1회로 제한된다.
○ 벽시계 페이싱: 목표 주기 T와 기준시각 t_d를 다음과 같이 갱신한다. t_d가 아직 미래이면 최대 5 ms(`PWR_PACE_SLICE_S`) 조각으로 나누어 수면하면서 조각마다 `quit_flag`를 확인하고, 마지막 조각은 정확한 잔여 시간으로 잔다. 한 번에 길게 자면 시간배율 0.05에서 0.2 s, `max_cpi_per_second`=1에서 1 s 동안 소멸이 막혀 창 닫기가 멈춘 것처럼 보이기 때문이다. 0.25 s 이상 늦었으면 밀린 CPI를 무한히 쌓지 않도록 손실로 계상하고 재동기하며, 그보다 덜 늦었으면 수면 없이 이어서 처리하여 따라잡는다. 조건변수에서 깨어날 때마다 t_d를 현재로 재설정하므로 재개 직후 몰아서 처리하지 않는다.
$$ T = T_CPI / max(s_t, 10⁻⁶),   T ← max(T, 1/N_max)  (N_max = max_cpi_per_second > 0일 때)
$$ t_d ← t_d + T,   t_now − t_d > 0.25 s이면 N_drop ← N_drop + ⌊(t_now − t_d)/T⌋, t_d ← t_now
○ 처리시간 측정: 단계별 시간은 단조 시계로 측정하여 평활계수 α=0.1의 지수가중이동평균으로 누적하고, CPI 율은 CPI 종료 간격의 역수를 α=0.05로 평활한다. 부하율은 평활된 CPI 전체 시간을 CPI 길이로 나눈 값이며 1 미만이면 1배속 실시간을 유지한다.
$$ x̄_k = x̄_(k−1) + α·(x_k − x̄_(k−1)),   ρ_load = t̄_total / T_CPI,   P̂fa = Σ검출 수 / Σ시험 셀 수
○ 시각·빔 전진: 프레임 게시 뒤 표적을 T_CPI만큼 전파하고(C24), 회전 중이면 빔 방위를 360·T_CPI/T_scan만큼 전진시키며 360°를 넘으면 주사 횟수를 증가시킨다. 게시가 전진보다 먼저이므로 프레임의 시각·빔 방위는 그 CPI가 실제로 관측한 값이다.
CPI 처리 순서와 처리시간 통계의 대응은 아래 표와 같다.
표: C13 CSU CPI 처리 단계 {w=8,46,22,24}
| 순서 | 호출 함수 | 담당 CSU | 처리시간 통계 |
|---|---|---|---|
| 1 | pwr_sim_generate_cpi() | C22 | t_simulate_ms |
| 2 | pwr_chain_pulse_compress(), pwr_sim_add_clutter(), pwr_chain_raw_profile() | C31, C23, C31 | t_pulse_compress_ms |
| 3 | pwr_chain_mti() | C32 | t_mti_ms |
| 4 | pwr_chain_doppler(), pwr_chain_products() | C33 | t_doppler_ms |
| 5 | pwr_cfar_run() | C41 | t_cfar_ms |
| 6 | pwr_cluster_run(), pwr_plots_dwell_merge() | C42, C43 | t_cluster_ms |
| 7 | pwr_tracker_update() | C53 | t_track_ms |
| 8 | pwr_display_update_ppi(), pwr_display_update_rti() | C34 | (t_total_ms에 포함) |
| 9 | 통계 갱신, pwr_frame_publish() | C13, C14 | (t_total_ms에 포함) |
| 10 | pwr_sim_advance(), 시각·빔 방위 전진, 부하율·CPI 율 산정 | C24, C13 | t_total_ms, load_factor, cpi_rate_hz |
우편함 반영 시 구역별 처리는 다음과 같다. CFAR 구역은 거리축 기준·가드 셀 수를 현재 값으로 덮어쓴 뒤 반영한다(이 둘은 CFAR 작업영역 크기를 정하므로 전체 재구성 경로로만 바뀌어야 하며, 오래된 게시가 할당된 버퍼와 어긋나게 바꾸지 못하게 한다). 환경 구역은 모의기 환경을 교체하고 클러터 펄스 간 상관계수를 다시 계산한다. 주사율 구역은 설정을 바꾸고 파생지표를 다시 계산하되 `dm.range_bins`는 현재 N_r로 되돌리며, 주사 변조가 클러터 스펙트럼 폭을 바꾸므로 상관계수를 다시 계산하고 드웰 유효성을 점검한다. STC 구역은 설정을 바꾸고 이득표를 다시 만든다. 군집화·추적·시간배율 구역은 설정 필드만 교체한다.
입력 데이터는 엔진 상태 전체와 우편함, 실행 상태·종료 플래그이며, 출력 데이터는 갱신된 처리 상태·통계와 게시 프레임(C14 경유)이다. 지역 데이터로 우편함 반영 함수는 구역 사본(`PWR_CfarConfig`, `PWR_ClusterConfig`, `PWR_TrackerConfig`, `PWR_SimEnvironment` 각 1개와 스칼라 4개)과 플래그를 스택에 두고, 작업자 루프는 기준시각 t_d를 지역 변수로 유지한다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ CPI 처리 단계 함수는 모두 void이며 단계별 오류 반환이나 수치 이상(NaN) 검출이 없다. 수치 건전성은 상위 입력 보정·검증(C61)에 의존한다.
○ 부하율은 시간배율을 반영하지 않는 1배속 기준이다. 시간배율 s_t로 운용할 때의 실제 여유는 ρ_load·s_t < 1 여부로 판단해야 한다.
○ 게시 프레임에 실린 t_total_ms·load_factor·cpi_rate_hz는 게시 뒤에 갱신되므로 직전 CPI의 값이다.
○ 우편함에 게시된 값은 반영 전까지 `pwr_engine_get_config()`·`pwr_engine_get_environment()` 결과에 나타나지 않는다. 게시 직후 같은 값을 읽어 수정·재게시하는 호출자는 먼저 게시한 내용을 잃을 수 있다(사례: C62 알려진 제한사항).
○ 0~0.25 s 지연 구간에서는 수면 없이 연속 처리하므로 순간 CPU 점유가 100 %가 된다. 종료 요청은 CPI 사이에서만 확인된다.
표: C13 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ pwr_engine_apply_pending_locked()·pwr_engine_process_cpi()는 proc_lock 보유 중에만 호출<br>○ 작업자 루프는 run_state=RUNNING이고 quit_flag=0일 때만 CPI를 처리<br>○ 시간배율 s_t는 세터가 [0.01, 100]으로 제한하며 페이싱 계산은 추가로 10⁻⁶ 하한을 둠 |
| 오류, 예외처리 | ○ CPI 처리 중 오류 경로 없음(하위 CSU는 할당 없이 동작)<br>○ 지연 0.25 s 초과: frames_dropped 가산 후 재동기<br>○ 우편함 비어 있음(flags=0): 즉시 반환<br>○ try-lock 실패(작업자 CPI 중): 게시는 다음 CPI 경계에서 반영 |
| 입력에 대한 응답 및 응답시간 | ○ 핫 세터 게시: 반영까지 최대 1 페이싱 주기 + CPI 1회(유휴 시 즉시)<br>○ 차단형 변경자: 최대 CPI 1회 처리 시간(공정성 게이트)<br>○ 실시간 조건: t̄_total < T_CPI/s_t(기본 설정 T_CPI = 32/3000 s ≈ 10.67 ms)<br>○ 종료 요청 응답: 진행 중 CPI + 최대 5 ms |
| 메모리 사용 | ○ 동적 할당 없음 — CPI 처리는 C12가 미리 할당한 버퍼만 사용<br>○ 스택: 우편함 구역 사본(설정 3구역 + 환경 + 스칼라)<br>○ 우편함 필드는 엔진 구조체에 내장 |
| 데이터 전송방법 | ○ 설정 우편함(D-PWR-IEIR-007): pending_lock 아래 구조체 값 복사 + 비트 플래그<br>○ CPI 데이터 큐브(D-PWR-IEIR-009): 엔진 구조체를 통한 C2~C5 공유 메모리<br>○ 공정성 게이트: 원자 정수 mutator_waiting |
| 인터럽트 처리조건 | 하드웨어 인터럽트는 사용하지 않는다. 작업자는 ctrl_cond 신호(실행 상태 변경·종료 요청)로 깨어나며, 페이싱 수면 조각(5 ms)과 양보 루프마다 quit_flag를 확인한다. 공정성 게이트는 원자 변수 폴링(양보)으로 구현된다. |
##### 4.1.1.3.2 함수설명
표: C13 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Mutex | e->proc_lock | CPI 처리 상태 전체 보호 |
| ^^ | volatile int32_t | e->mutator_waiting | 공정성 게이트(대기 중인 차단형 변경자 수) |
| ^^ | PWR_Mutex | e->pending_lock | 설정 우편함 보호(말단 잠금) |
| ^^ | PWR_CfarConfig, PWR_ClusterConfig, PWR_TrackerConfig, PWR_SimEnvironment | e->pending_cfar, pending_cluster, pending_tracker, pending_env | 게시된 구역 사본 |
| ^^ | double, int32_t | e->pending_time_scale, pending_scan_rpm, pending_stc_range_m, pending_stc_enable | 게시된 스칼라 설정 |
| ^^ | uint32_t | e->pending_flags | 게시 구역 비트마스크 |
| ^^ | 매크로 | PWR_PENDING_CFAR(1<<0), _CLUSTER(1<<1), _TRACKER(1<<2), _ENV(1<<3), _TIME_SCALE(1<<4), _SCAN_RATE(1<<5), _STC(1<<6) | 우편함 구역 플래그 7종 |
| ^^ | 매크로 | PWR_PACE_SLICE_S(0.005) | 페이싱 수면 조각 상한[s] |
| ^^ | PWR_Stats | e->stats(t_*_ms, load_factor, cpi_rate_hz, cpi_count, scan_count, detection_total, cells_tested_total, measured_pfa, frames_dropped) | 처리시간·부하·검출·손실 통계 |
| ^^ | double | e->scenario_time_s, e->beam_azimuth_deg | 모의 시각, 빔 방위 |
| 함수 | static void | pwr_engine_lock_proc_fair() | 공정성 게이트를 거친 proc_lock 획득 |
| ^^ | static void | pwr_engine_process_cpi() | CPI 1회 처리·시간 측정·게시·시각 전진·부하 산정 |
| ^^ | static void | pwr_engine_apply_pending_locked() | 우편함 구역을 설정·모의기·이득표에 반영(proc_lock 전제) |
| ^^ | static void | pwr_engine_try_apply_pending() | proc_lock try-lock 성공 시 우편함 즉시 반영 |
| ^^ | static void | pwr_worker_main() | 작업자 스레드 주 루프(대기·처리·양보·페이싱) |
###### 4.1.1.3.2.1 pwr_worker_main()
표: pwr_worker_main() 함수 내역 {kv w=16,84}
| 기능 | 작업자 스레드 진입 함수 — 실행 상태 대기, CPI 처리, 변경자 양보, 벽시계 페이싱을 종료 요청까지 반복 |
| 모함수명 | pwr_engine_start_worker()(C11)가 pwr_thread_create()(C73)로 기동 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | void* arg(PWR_Engine*) — run_state, quit_flag, cfg.time_scale, cfg.max_cpi_per_second, dm.cpi_duration_s, mutator_waiting |
| 출 력 | 없음(void) — 종료 시 worker_alive=0, 실행 중 stats.frames_dropped 갱신 |
| 처 리 | 1 기준시각 t_d를 현재 시각으로 둔다.<br>2 무한 반복한다.<br>  2.1 ctrl_lock을 잡고 quit_flag=0이고 RUNNING이 아닌 동안 ctrl_cond에서 대기하며, 깨어날 때마다 t_d를 현재로 재설정한다. 상태를 읽고 ctrl_lock을 놓는다.<br>  2.2 quit_flag≠0이면 반복을 끝내고, RUNNING이 아니면 2.1로 돌아간다.<br>  2.3 proc_lock을 잡고 pwr_engine_apply_pending_locked(), pwr_engine_process_cpi()를 수행한 뒤 해제한다.<br>  2.4 mutator_waiting > 0이고 quit_flag=0인 동안 스레드를 양보한다.<br>  2.5 T = T_CPI/max(s_t, 10⁻⁶)를 구하고 max_cpi_per_second > 0이면 T를 그 역수 이상으로 늘린다. t_d에 T를 더한다.<br>  2.6 t_d가 현재보다 미래이면 quit_flag=0인 동안 min(잔여, 5 ms)씩 수면한다.<br>  2.7 현재가 t_d보다 0.25 s 넘게 늦었으면 ⌊지연/T⌋를 frames_dropped에 더하고 t_d를 현재로 둔다.<br>3 worker_alive=0을 원자 저장하고 반환한다. |
###### 4.1.1.3.2.2 pwr_engine_process_cpi()
표: pwr_engine_process_cpi() 함수 내역 {kv w=16,84}
| 기능 | CPI 1회의 모의·신호처리·탐지·추적·전시 갱신을 순서대로 호출하고 단계 시간을 측정한 뒤 프레임을 게시하고 모의 시각과 빔 방위를 전진 |
| 모함수명 | pwr_worker_main(), pwr_engine_step()(C11) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e(proc_lock 보유) |
| 출 력 | 없음(void) — 데이터 큐브·검출·추적·전시 누적기·stats 갱신, 프레임 1개 게시, scenario_time_s·beam_azimuth_deg 전진 |
| 처 리 | 1 시작 시각을 기록하고 α=0.1로 둔다.<br>2 위 처리 단계 표의 1~8단계를 순서대로 호출하고, 1~7단계 각 구간의 경과 시간을 EWMA로 t_*_ms에 누적한다.<br>3 통계를 갱신한다.<br>  3.1 cpi_count 증가, detections_current, detection_total, cells_tested_total(CFAR 시험 셀 수 누적), tracks_created/deleted_total 복사<br>  3.2 measured_pfa = detection_total/cells_tested_total(분모 0이면 0), scenario_time_s, wall_time_s 기록<br>4 pwr_frame_publish()(C14)로 프레임을 게시한다.<br>5 시각을 전진한다.<br>  5.1 dt = T_CPI로 pwr_sim_advance()를 호출하고 scenario_time_s에 dt를 더한다.<br>  5.2 주사율>0이고 주사 주기>0이면 빔 방위에 360·dt/T_scan을 더하고, 0~360° 정규화 값이 이전보다 작아지면 scan_count를 증가시킨다.<br>6 CPI 전체 시간을 EWMA로 t_total_ms에 누적하고 load_factor = t_total_ms·10⁻³/T_CPI를 계산한다.<br>7 직전 CPI 종료 시각이 있으면 1/(종료 간격)을 α=0.05로 평활하여 cpi_rate_hz에 기록하고, 이번 종료 시각을 저장한다. |
###### 4.1.1.3.2.3 pwr_engine_apply_pending_locked()
표: pwr_engine_apply_pending_locked() 함수 내역 {kv w=16,84}
| 기능 | 설정 우편함에 게시된 구역을 CPI 경계에서 적용 중인 설정·모의 환경·파생지표·STC 이득표에 반영 |
| 모함수명 | pwr_worker_main(), pwr_engine_step()(C11), pwr_engine_try_apply_pending(), pwr_engine_reconfigure()(C15) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e(proc_lock 보유) — pending_* 필드, pending_flags |
| 출 력 | 없음(void) — cfg.cfar/cluster/tracker/time_scale/scan_rate_rpm/enable_stc/stc_range_m, sim.env, dm, stc_gain 갱신, pending_flags=0 |
| 처 리 | 1 pending_lock을 잡고 플래그를 읽는다. 0이면 잠금을 놓고 반환한다.<br>2 7개 구역과 스칼라를 지역 변수로 복사하고 pending_flags=0으로 지운 뒤 pending_lock을 놓는다.<br>3 CFAR 플래그: 지역 사본의 train_range·guard_range를 현재 값으로 덮어쓴 뒤 cfg.cfar에 반영한다.<br>4 CLUSTER·TRACKER 플래그: 해당 구역을 교체한다.<br>5 ENV 플래그: sim.env를 교체하고 pwr_sim_update_clutter_rho()로 클러터 상관계수를 갱신한다.<br>6 TIME_SCALE 플래그: cfg.time_scale을 교체한다.<br>7 SCAN_RATE 플래그: cfg.scan_rate_rpm을 바꾸고 pwr_config_derive()로 dm을 다시 계산한 뒤 dm.range_bins=n_range로 되돌리고, 클러터 상관계수 갱신과 pwr_engine_check_dwell()을 수행한다.<br>8 STC 플래그: enable_stc, stc_range_m을 바꾸고 pwr_engine_update_stc_gain()을 수행한다. |
###### 4.1.1.3.2.4 pwr_engine_lock_proc_fair()
표: pwr_engine_lock_proc_fair() 함수 내역 {kv w=16,84}
| 기능 | 대기 의사를 공정성 게이트에 표시한 뒤 proc_lock을 획득하여 차단형 변경자의 대기를 CPI 1회로 제한 |
| 모함수명 | pwr_engine_set_log(), pwr_engine_reset(), pwr_engine_step()(C11), pwr_engine_reconfigure(), pwr_engine_target_add/update/remove/clear()(C15) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* e |
| 출 력 | 없음(void) — 반환 시 호출 스레드가 proc_lock 보유 |
| 처 리 | 1 mutator_waiting을 원자적으로 1 증가시킨다.<br>2 pwr_mutex_lock()으로 proc_lock을 획득한다(작업자는 CPI 종료 후 양보 루프에서 대기).<br>3 mutator_waiting을 원자적으로 1 감소시킨다. |
핫 세터용 `pwr_engine_try_apply_pending()`은 이 게이트를 쓰지 않고 `pwr_mutex_trylock()`이 성공할 때만(정지·일시정지·수동 단계 중) 우편함을 즉시 반영한다. 실패하면 아무것도 하지 않으므로 세터는 결코 대기하지 않는다.
#### 4.1.1.4 C14 프레임 게시 CSU(D-PWR-IDR-001)
##### 4.1.1.4.1 설계 제한사항
C14 CSU는 삼중 버퍼 프레임 저장소(D-PWR-IEIR-008)의 할당·해제, 작업자 스레드의 CPI 산출물 게시, 소비자 스레드의 최신 프레임 획득·반환, 게시 순번과 통계 조회를 구현한다.
○ 삼중 버퍼 근거: 생산자는 항상 "최신 게시 슬롯도, 소비자 보유 슬롯도 아닌" 슬롯에 쓴다. 슬롯이 3개이면 그런 슬롯이 언제나 존재하므로 생산자는 소비자 때문에 멈추지 않고, 소비자는 자신이 보유한 슬롯에 생산자가 쓰지 않으므로 찢어진 프레임을 보지 않는다. 잠금은 슬롯 선택과 게시 인덱스 교체(정수 몇 개)에만 쓰이고, 수 MB의 복사는 잠금 밖에서 일어난다.
○ 최신값 의미: 프레임은 대기열이 아니다. 소비자가 느리면 중간 프레임은 덮어써지고 소비자는 항상 가장 최근에 완성된 프레임을 얻는다. 건너뛴 프레임 수는 헤더의 `sequence` 차이로 알 수 있다. UI는 `pwr_engine_frame_sequence()`(잠금 없는 원자 적재)로 변화 여부를 먼저 확인해 다시 그리기를 생략할 수 있다.
○ 자기완결 프레임: 헤더 `PWR_Frame`은 배열 포인터와 함께 거리·속도축 정의, PPI·RTI 차원, 잡음 바닥, 실행 통계, 파생지표를 담아, UI가 레이다 지식 없이 축과 단위를 그릴 수 있게 한다. 헤더는 소비자에게 값으로 복사된다.
○ 게시 시 변환: 1차원 프로파일은 선형 전력을 dB로(0 이하는 −200 dB) 변환하고, 도플러 스펙트럼은 커서 거리 빈의 `rd_db` 열을 추출하며, PPI 영상은 Q8 누적기를 8비트로 축소(>>8)한다. 트랙은 내부 상태 [x, y, vx, vy]에서 거리·방위(나침 방위)·속력·침로를 계산하고, 속력이 `min_speed_for_course` 미만이면 침로를 0으로 둔다. 트랙 품질은 hits/max(update_attempts, 1)을 [0, 1]로 제한한 값이다. 종료된 트랙은 슬롯 해제 전에 TERMINATED 상태로 한 번 게시되어 소비자에게 명시적 종료를 알리며 활성 수에는 포함되지 않는다. 모의 진값은 현재 전파 위치·속도와 활성 여부를 반영한다.
프레임 슬롯 하나의 크기는 아래 표와 같다(바이트 수는 기본 설정 N_r 1000, N_d 64, PPI 1024셀, RTI 256행 기준 산출값).
표: C14 CSU 프레임 슬롯 구성 {w=24,34,18,24}
| 배열 | 형식·크기 | 기본 설정 산출값 | 내용 |
|---|---|---|---|
| range_profile_db, range_profile_raw_db, cfar_threshold_db | pwr_real[N_r] ×3 | 12,000 B | A-스코프, MTI 전 원시 프로파일, 임계값 추적선 |
| doppler_spectrum_db | pwr_real[N_d] | 256 B | 커서 거리 빈 도플러 스펙트럼 |
| rd_map_db | pwr_real[N_d×N_r] | 256,000 B | 거리-도플러 맵(dB = SNR) |
| ppi_video | uint8_t[N_az×N_r] | 1,024,000 B | PPI 8비트 영상 |
| rti_db | pwr_real[N_rti×N_r] | 1,024,000 B | RTI 링(헤더의 rti_head가 최신 행) |
| detections, tracks, truth | PWR_Detection[512], PWR_Track[128], PWR_SimTarget[64] | 상한 고정 | 플롯·트랙·모의 진값 보고 |
입력 데이터는 엔진의 프로파일·맵·전시 누적기·검출·추적기·모의기 상태와 통계이고, 출력 데이터는 게시 슬롯 내용과 헤더, 소비자에게 복사되는 `PWR_Frame`, 게시 순번이다. 지역 데이터는 선택된 슬롯 번호와 트랙 계수(게시 수·확정 수·활성 수)이다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ 단일 소비자: 보유 슬롯 표시(`held_index`)가 하나뿐이므로 반환 없이 다시 획득하면 PWR_ERR_INVALID_STATE이다. 여러 스레드가 소비하려면 호출자가 직렬화해야 한다(pwr_api.h 스레딩 규약과 일치).
○ 재할당 시 보유 프레임 무효화: 처리 격자가 바뀌는 재구성은 C12 전체 할당 경로에서 슬롯 배열을 해제·재할당하고, `pwr_frames_release()`가 `held_index`·`publish_index`를 `frame_lock` 없이 초기화한다(pwr_engine.c:94-102, 162, 314). 소비자가 보유 중인 프레임의 포인터는 이때 무효가 되므로, `PWR_Frame` 수명 계약(획득~반환 동안 유효)의 예외이다. 현 콘솔은 재구성을 `app_step()` 끝에서 호출하고 다음 획득 전까지 프레임 포인터를 참조하지 않으므로 영향이 없다. 권고 조치: 재구성 전 프레임 반환을 API 주석에 명시하거나, 재할당 경로에서 보유 슬롯 해제를 반환 시점까지 미룬다.
○ 헤더에 복사되는 `stats.frames_published`는 게시 순번 증가 직전 값이다(한 프레임 지연). `refcount`·`write_index`는 기록만 되고 판단에 쓰이지 않는 진단용 필드이다.
○ `pwr_engine_get_stats()`는 CPI 하나를 통째로 기다리지 않도록 잠금 없이 구조체를 복사하므로, 작업자가 갱신 중이면 필드 간 일관성이 보장되지 않는다(상태 표시용).
표: C14 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 게시는 작업자(또는 단계 실행 호출자)가 proc_lock 보유 중 CPI 마지막에 1회 호출<br>○ 획득·반환은 한 소비자 스레드에서 쌍으로 호출<br>○ 슬롯 할당은 C12 전체 할당 경로에서만 수행 |
| 오류, 예외처리 | ○ 반환 없이 재획득: PWR_ERR_INVALID_STATE<br>○ 아직 게시 없음: PWR_STATUS_NO_DATA(오류 아님)<br>○ 보유 없이 반환: 무시하고 PWR_STATUS_OK<br>○ 슬롯 할당 실패: 이미 할당한 슬롯까지 모두 해제하고 PWR_ERR_OUT_OF_MEMORY<br>○ NULL 인자: PWR_ERR_NULL_POINTER(순번 조회는 0) |
| 입력에 대한 응답 및 응답시간 | ○ 획득·반환·순번 조회: frame_lock 보유 시간(정수 교환) 또는 원자 적재 — 작업자 CPI와 무관하게 즉시 반환<br>○ 게시: 슬롯당 약 2.3 MB(기본 설정) 복사·변환 + 트랙 128·진값 64 변환, CPI 처리 시간에 포함 |
| 메모리 사용 | ○ PWR_FRAME_SLOTS(3)개 슬롯 × 배열 10종을 PWR_ALLOC_ARRAY로 할당 — 기본 설정에서 영상·맵 배열만 슬롯당 약 2.3 MB, 3슬롯 약 6.9 MB + 보고 배열<br>○ 실행 중 할당 없음, 해제 시 헤더도 0으로 지움 |
| 데이터 전송방법 | ○ 프레임 삼중 버퍼(D-PWR-IEIR-008): 슬롯 공유 메모리 + frame_lock 인덱스 교환<br>○ 소비자에게는 헤더 값 복사(배열은 포인터로 공유, 읽기 전용)<br>○ 게시 순번: 64비트 원자 저장·적재 |
| 인터럽트 처리조건 | 해당 없음 — 하드웨어 인터럽트나 통지 콜백을 쓰지 않는다. 소비자는 자신의 주기(UI 프레임)마다 순번 조회 또는 획득을 폴링한다. |
##### 4.1.1.4.2 함수설명
표: C14 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_FrameStore[3] | e->frames | 게시 슬롯(배열 10종 + 헤더 + refcount) |
| ^^ | 매크로 | PWR_FRAME_SLOTS(3u) | 슬롯 수 |
| ^^ | volatile int32_t | e->publish_index | 최신 완성 슬롯(−1: 없음) |
| ^^ | volatile int32_t | e->write_index | 쓰기 중 슬롯(진단용) |
| ^^ | int32_t | e->held_index | 소비자 보유 슬롯(−1: 없음) |
| ^^ | PWR_Mutex | e->frame_lock | 슬롯 인덱스 교환 보호 |
| ^^ | volatile int32_t | frames[i].refcount | 보유 표시 1/0(진단용) |
| ^^ | PWR_Frame | frames[i].header | 소비자에게 값 복사되는 헤더(식별·축·배열 포인터·보고·통계·파생지표) |
| ^^ | uint64_t | e->stats.frames_published | 게시 순번(원자 저장·적재) |
| 함수 | static void | pwr_frames_free_one() | 슬롯 하나의 배열 10종 해제·헤더 초기화 |
| ^^ | void | pwr_frames_release() | 3슬롯 해제, publish=−1·write=0·held=−1 |
| ^^ | PWR_Status | pwr_frames_alloc() | 현재 차원으로 3슬롯 할당 |
| ^^ | static int32_t | pwr_frame_begin() | frame_lock 아래 쓰기 슬롯 선택 |
| ^^ | void | pwr_frame_publish() | CPI 산출물을 슬롯으로 복사·변환하고 게시 |
| ^^ | PWR_Status | pwr_engine_frame_acquire() | 최신 프레임 헤더 획득·보유 표시 |
| ^^ | PWR_Status | pwr_engine_frame_release() | 보유 프레임 반환 |
| ^^ | uint64_t | pwr_engine_frame_sequence() | 게시 순번 원자 적재 |
| ^^ | PWR_Status | pwr_engine_get_stats() | 실행 통계 스냅숏 복사(run_state는 원자 적재) |
###### 4.1.1.4.2.1 pwr_frame_publish()
표: pwr_frame_publish() 함수 내역 {kv w=16,84}
| 기능 | CPI 산출물(프로파일·맵·영상·검출·트랙·진값·통계)을 빈 슬롯으로 복사·변환하고 그 슬롯을 최신 프레임으로 게시 |
| 모함수명 | pwr_engine_process_cpi()(C13) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | struct PWR_Engine* e(proc_lock 보유) — profile_pow, profile_raw, thresh_prof, rd_db, ppi_accum, rti, rti_head, detections, tracker.tracks, sim.targets/state, stats, dm, 축 정의 |
| 출 력 | 없음(void) — 선택 슬롯 내용·헤더 갱신, publish_index 교체, stats.frames_published 증가, stats.tracks_active/confirmed 갱신 |
| 처 리 | 1 pwr_frame_begin()으로 슬롯을 고른다.<br>  1.1 frame_lock 아래 publish_index·held_index가 아닌 첫 슬롯을 write_index로 정한다(없으면 0).<br>2 거리 프로파일·원시 프로파일을 dB로 변환하고 임계값을 복사한다.<br>3 커서 거리 빈(N_r−1로 제한)의 rd_db 열을 도플러 스펙트럼으로 추출한다.<br>4 거리-도플러 맵과 RTI를 복사하고 PPI Q8 누적기를 8비트로 축소한다.<br>5 검출을 최대 512개 복사한다.<br>6 FREE가 아닌 트랙을 PWR_Track으로 변환한다.<br>  6.1 거리 = √(x²+y²), 방위 = atan2(x, y)의 0~360° 값, 속력 = √(vx²+vy²), 침로는 속력 ≥ min_speed_for_course일 때만 계산<br>  6.2 위치 공분산 2×2, 품질 = clamp(hits/max(attempts,1), 0, 1), 항적 꼬리 복사<br>  6.3 CONFIRMED 수와 TERMINATED가 아닌 활성 수를 세어 stats에 기록<br>7 모의 표적을 최대 64개 복사하되 위치·속도는 현재 전파 상태, enabled는 정의와 활성 여부의 논리곱으로 둔다.<br>8 헤더(순번=cpi_count, 시각, 빔 방위와 ±빔폭/2, 차원, 축, 잡음 바닥, 배열 포인터, stats, dm)를 채운다.<br>9 frame_lock 아래 publish_index를 이 슬롯으로 바꾸고 frames_published를 1 증가시켜 원자 저장한다. |
###### 4.1.1.4.2.2 pwr_engine_frame_acquire()
표: pwr_engine_frame_acquire() 함수 내역 {kv w=16,84}
| 기능 | 가장 최근에 완성된 프레임을 보유 슬롯으로 표시하고 헤더를 호출자에게 복사 |
| 모함수명 | 응용 호출자 — app_step()(U12), score_scenario()(U11), C82 자체시험 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, PWR_Frame* out |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_STATUS_NO_DATA / PWR_ERR_INVALID_STATE / PWR_ERR_NULL_POINTER. 성공 시 *out에 헤더 |
| 처 리 | 1 인자가 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 frame_lock을 획득한다.<br>3 held_index ≥ 0이면 PWR_ERR_INVALID_STATE(반환 없는 재획득)로 정한다.<br>4 publish_index < 0이면 PWR_STATUS_NO_DATA로 정한다.<br>5 그 외에는 held_index = publish_index, refcount = 1로 두고 헤더를 *out에 복사한 뒤 PWR_STATUS_OK로 정한다.<br>6 frame_lock을 해제하고 결과를 반환한다. |
###### 4.1.1.4.2.3 pwr_engine_frame_release()
표: pwr_engine_frame_release() 함수 내역 {kv w=16,84}
| 기능 | 소비자가 보유한 프레임 슬롯을 반환하여 생산자가 다시 쓸 수 있게 함 |
| 모함수명 | 응용 호출자 — app_step()·app_destroy()(U12), score_scenario()(U11), C82 자체시험 |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER |
| 처 리 | 1 eng이 NULL이면 PWR_ERR_NULL_POINTER를 반환한다.<br>2 frame_lock을 획득한다.<br>3 held_index ≥ 0이면 해당 슬롯 refcount=0, held_index=−1로 둔다.<br>4 frame_lock을 해제하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.1.4.2.4 pwr_frames_alloc()
표: pwr_frames_alloc() 함수 내역 {kv w=16,84}
| 기능 | 현재 처리 격자 차원으로 프레임 슬롯 3개의 배열을 할당 |
| 모함수명 | pwr_engine_alloc_buffers()(C12) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | struct PWR_Engine* e(n_range, n_doppler, ppi_cells, rti_rows) |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_OUT_OF_MEMORY |
| 처 리 | 1 pwr_frames_release()로 기존 슬롯을 해제하고 인덱스를 초기화한다.<br>2 슬롯마다 배열 10종(프로파일 3, 스펙트럼, 맵, PPI, RTI, 검출 512, 트랙 128, 진값 64)을 할당하고 refcount=0으로 둔다.<br>3 하나라도 실패하면 pwr_frames_release()로 전부 해제하고 PWR_ERR_OUT_OF_MEMORY를 반환한다.<br>4 PWR_STATUS_OK를 반환한다. |
#### 4.1.1.5 C15 런타임 설정·표적 관리 CSU(D-PWR-SFR-003)
##### 4.1.1.5.1 설계 제한사항
C15 CSU는 운용 중 설정 조회와 전체 재구성, 구역별 핫 세터, 모의 환경 설정·조회, 모의 표적 목록 관리를 구현한다. 주요 설계 결정과 근거는 다음과 같다.
○ 경량 재구성: 전체 재구성은 새 설정과 현재 설정이 같은 처리 격자를 함축하는지 `pwr_dims_equal()`로 판정하여, 같으면 버퍼를 유지한 채 정합필터(필요 시)와 보정만 갱신한다. 이 경우 PPI 잔상·RTI 이력·추적 파일이 모두 보존되어, 운용자가 손잡이를 돌릴 때 기대하는 동작이 된다. 판정은 버퍼 크기뿐 아니라 경량 경로가 다시 계산하지 않는 고속시간 대응(오프셋·데시메이션)까지 포함하며, 표본화율은 파생값이 아니라 원값으로 비교한다. 표본화율과 PRF를 함께 비례 변경하면 PRI당 표본 수·빈 간격·FFT 크기가 비트 단위로 같아도 오프셋과 데시메이션은 바뀌기 때문이다. 실수 비교는 양쪽이 같은 순수 함수(`pwr_config_derive()`)로 계산되므로 정확 비교로 충분하다.
○ 정합필터 재생성 판정: 거리 창, 펄스 압축 사용 여부, 대역폭, 펄스폭, 표본화율 중 하나라도 바뀌면 경량 경로에서도 파형을 다시 만든다. 대역폭·펄스폭 변경은 2의 거듭제곱 FFT 크기를 포함한 모든 차원을 그대로 두는 경우가 많아, 재생성하지 않으면 이전 파형으로 계속 압축하게 된다.
○ 우편함 선비움: 재구성은 `proc_lock` 획득 직후 우편함을 먼저 비워, 그보다 오래된 핫 세터 게시가 새 전체 설정을 덮어쓰지 못하게 하고, 끝에서 한 번 더 비워 재구성 도중 들어온 게시가 다음 CPI(일시정지 중이면 무기한)까지 머물지 않게 한다.
○ 추적 파일 보존: 추적기 상태는 격자 색인 없이 미터 단위 ENU 좌표이므로 격자 변경으로 무효가 되지 않는다. 새 범위 밖에 남은 트랙은 플롯을 받지 못해 주사 경과 규칙으로 종료되고, 범위 안의 트랙은 재확정에 3주사를 쓰지 않고 식별번호를 유지한다.
○ 핫 세터 분류: 버퍼 크기를 바꾸지 않는 구역은 우편함으로, CFAR 작업영역 크기를 정하는 거리축 가드·기준 셀 수와 MTI·창 함수는 전체 재구성으로 보낸다. 각 세터의 경로와 보정은 아래 표와 같다.
표: C15 CSU 설정 변경 경로 {w=27,22,31,20}
| API | 전달 경로 | 입력 보정·검증 | 호출자 대기 |
|---|---|---|---|
| pwr_engine_reconfigure() | 직접(proc_lock) | clamp + validate, 실패 시 무변경 | CPI 1회 + 재할당 |
| pwr_engine_set_cfar() | 우편함(CFAR) / 거리축 가드·기준 변경 시 재구성 | 설정 사본 clamp + validate, 실패 시 PWR_ERR_CONFIG_INVALID | 없음 / CPI 1회 |
| pwr_engine_set_cluster() | 우편함(CLUSTER) | 설정 사본 clamp | 없음 |
| pwr_engine_set_tracker() | 우편함(TRACKER) | 설정 사본 clamp | 없음 |
| pwr_engine_set_mti() | 재구성(격자 변경) | clamp + validate | CPI 1회 + 재할당 |
| pwr_engine_set_windows() | 재구성(경량) | clamp + validate | CPI 1회 |
| pwr_engine_set_scan_rate() | 우편함(SCAN_RATE) | [0, 120] rpm | 없음 |
| pwr_engine_set_time_scale() | 우편함(TIME_SCALE) | [0.01, 100] | 없음 |
| pwr_engine_set_stc() | 우편함(STC) | enable 0/1 정규화, 거리 [100 m, 10⁶ m] | 없음 |
| pwr_engine_set_environment() | 우편함(ENV) | 해상상태 [0, 9], 굴절계수 > 0.1이면 [0.5, 6], 그 외 4/3 | 없음 |
| pwr_engine_set_cursor_range_bin() | 32비트 단일 저장 | N_r−1 이하로 제한 | 없음 |
| pwr_engine_target_add/update/remove/clear() | 직접(proc_lock 공정 획득) | 표지 NUL 종결, 용량 64 | CPI 1회 |
○ 표적 관리: 표적은 정의(`PWR_SimTarget`, 발진 조건)와 전파 상태(`PWR_SimTargetState`)로 나뉜다. 추가 시 식별번호 0이면 `next_auto_id`로 자동 부여하여 호출자 구조체에 되쓰고, 지정 번호가 다음 자동 번호 이상이면 자동 번호를 그 다음으로 올린다. 수정은 위치가 바뀐 경우에만 전파 위치를 덮어쓰고, 속도는 항상 덮어쓴다(기동 중인 표적이 편집을 무시하지 않도록). 삭제는 마지막 원소를 빈자리로 옮기는 O(1) 방식이므로 색인 순서는 유지되지 않는다.
입력 데이터는 `PWR_RadarConfig`·구역 구조체·`PWR_SimEnvironment`·`PWR_SimTarget`이고, 출력 데이터는 갱신된 엔진 설정·파생지표·모의기 표적 배열과 상태 코드이다. 지역 데이터로 재구성은 설정 사본, 환경 사본, 표적 정의 64개 백업 배열(격자 변경 경로)을, 세터는 설정 사본과 256 B 오류 버퍼를 스택에 둔다.
알려진 제한사항(기준선 v1.0.0)은 다음과 같다.
○ 재구성의 환경 캡처 순서(분석 단계 확인, 본 작성 시 소스로 재확인): `pwr_engine_reconfigure()`는 `proc_lock` 획득 직후 모의 환경을 지역 변수 env에 캡처하고(pwr_engine.c:1220), 그 다음 줄에서 우편함을 비운다(pwr_engine.c:1223). 우편함에 환경 게시(PWR_PENDING_ENV)가 대기 중이었다면 1223에서 `sim.env`에 반영되지만, 처리 격자가 바뀌는 경로는 1239에서 캡처해 둔 이전 env로 `sim.env`를 되돌린다. 플래그는 이미 지워졌으므로 그 환경 변경은 다시 반영되지 않고 소실된다. 경량 경로(pwr_engine.c:1251-1270)에는 복원 문이 없어 영향이 없다. 영향: 엔진 작동 중 `pwr_engine_set_environment()` 직후(다음 CPI 경계 전) MTI·거리 범위 등 격자 변경 재구성이 이어지면, 호출자는 두 호출 모두 성공을 받지만 환경은 적용되지 않으며 UI가 보유한 환경 사본과 엔진 환경이 어긋난다. 권고 조치: 환경 캡처를 첫 우편함 반영(1223) 뒤로 옮긴다. 전체 할당 경로의 모의기 해제·초기화는 `sim.env`와 표적 배열을 변경하지 않으므로(pwr_sim.c:147-181) 복원 문(1239) 자체를 삭제하는 것도 동등한 조치이다.
○ 재구성 시 표적 발진 상태 복귀(본 작성 시 확인): 두 재구성 경로 모두 `pwr_sim_reset()`을 호출하는데(pwr_engine.c:1242, 1268; 격자 변경 경로는 `pwr_sim_init()` 안에서도 한 번 더), 이 함수는 난수 재시드와 함께 모든 표적의 전파 상태를 정의된 발진 위치·속도로 되돌린다(pwr_sim.c:256-267). 반면 모의 시각과 추적 파일은 유지된다. 따라서 창 함수·대역폭·MTI 등을 바꿀 때마다 모의 표적이 경과 시간에 비례하는 거리만큼 시작 위치로 되돌아가고, 보존된 트랙은 연관 플롯을 잃어 COASTING을 거쳐 종료되며 시작 위치에는 새 잠정 트랙이 생긴다. 이는 경량 경로의 설계 의도(PPI·RTI·추적 파일 보존) 및 격자 변경 경로 주석(범위 안의 트랙은 식별번호 유지)과 상충한다. 권고 조치: 재구성에서는 클러터 상태와 상관계수만 갱신하고 표적 전파 상태(`sim.state`)는 보존하거나, 재구성 전후로 상태 배열을 백업·복원한다.
○ 조회 함수 비동기: `pwr_engine_get_config()`·`pwr_engine_get_metrics()`·`pwr_engine_get_environment()`·`pwr_engine_target_count()`·`pwr_engine_target_at()`은 잠금 없이 복사하므로 동시 변경 중에는 필드 간 일관성이 보장되지 않고, 우편함에 대기 중인 게시는 반영되지 않는다. `pwr_engine_target_at()`은 현재 전파 위치와 정의상(발진) 속도를 함께 반환한다.
○ CFAR 도플러축 창 변경: `pwr_engine_set_cfar()`는 거리축 가드·기준 셀 수만 전체 재구성으로 보내고, `pwr_dims_equal()`도 도플러축 값(guard_doppler, train_doppler)을 비교하지 않는다(pwr_engine.c:1187-1188, 1322-1323). 도플러축 변경은 우편함으로 반영되어 CFAR 작업영역이 재할당되지 않으며, 이 경로가 C41 CSU 알려진 제한사항(GO/SO 작업영역 힙 오버플로)의 진입점이다.
○ 군집화·추적 세터는 보정만 하고 검증하지 않으므로 항상 PWR_STATUS_OK를 반환한다. 표적 추가는 식별번호 중복을 검사하지 않으며, 호출자 구조체의 식별번호와 표지 끝 문자를 수정한다.
표: C15 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 재구성·CFAR 세터 입력은 보정 후 검증을 통과해야 적용(실패 시 엔진 무변경)<br>○ 구역 세터 입력은 보정 범위로 제한되어 항상 수용<br>○ 표적 수 ≤ PWR_MAX_SIM_TARGETS(64), 표지 ≤ 31자 + NUL<br>○ 표적 수정·삭제는 식별번호로 대상 지정 |
| 오류, 예외처리 | ○ 검증 실패: PWR_ERR_CONFIG_INVALID(재구성은 err 버퍼에 사유)<br>○ 재구성 자원 할당·파형 생성 실패: 엔진 오류 문자열을 err에 복사, 상태 FAULTED 전이, 실패 코드 반환<br>○ 표적 용량 초과: PWR_ERR_CAPACITY_EXCEEDED, 식별번호 없음: PWR_ERR_NOT_FOUND, 색인 초과: PWR_ERR_OUT_OF_RANGE<br>○ 커서 설정 시 거리 빈 0개: PWR_ERR_INVALID_STATE<br>○ 환경 굴절계수 0.1 이하(0 포함): 표준대기 4/3로 해석 |
| 입력에 대한 응답 및 응답시간 | ○ 우편함 세터: 즉시 반환, 작업 중이면 다음 CPI 경계(유휴 시 즉시)에 반영<br>○ 재구성: 보정·검증·격자 판정(잠금 밖) + 최대 CPI 1회 대기 + 경량 경로는 정합필터·보정 갱신, 격자 변경 경로는 전체 재할당<br>○ 표적 변경: 최대 CPI 1회 대기 후 O(1)(삭제·수정은 O(N_tgt) 탐색) |
| 메모리 사용 | ○ 이 CSU 자체의 동적 할당 없음(격자 변경 시 C12에 위임)<br>○ 표적 배열은 엔진에 내장된 고정 크기(정의 64, 상태 64)<br>○ 스택: 설정 사본, 환경 사본, 표적 정의 백업 64개 |
| 데이터 전송방법 | ○ 공개 C ABI(D-PWR-IEIR-001) 구조체 포인터 전달<br>○ 설정 우편함(D-PWR-IEIR-007) 경유 비차단 전달<br>○ 조회는 구조체 값 복사 |
| 인터럽트 처리조건 | 해당 없음 — 하드웨어 인터럽트를 쓰지 않는다. 변경 반영 시점은 작업자의 CPI 경계(우편함)와 proc_lock 획득(차단형)으로 결정되며, 비동기 통지는 하지 않는다. |
##### 4.1.1.5.2 함수설명
표: C15 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_SimTarget[64] | e->sim.targets | 표적 정의(발진 조건, 표지, 식별번호, 스월링 모델, 부류) |
| ^^ | PWR_SimTargetState[64] | e->sim.state | 표적 전파 상태(위치·속도·변동 진폭·활성) |
| ^^ | uint32_t, int32_t | e->sim.target_count, e->sim.next_auto_id | 표적 수, 다음 자동 식별번호 |
| ^^ | PWR_SimEnvironment | e->sim.env | 적용 중인 모의 환경 |
| ^^ | uint32_t | e->cursor_range_bin | 도플러 스펙트럼 커서 거리 빈 |
| ^^ | 매크로 | PWR_MAX_SIM_TARGETS(64), PWR_LABEL_LEN(32) | 표적 수 상한, 표지 길이 |
| 함수 | PWR_Status | pwr_engine_get_config() | 적용 중인 설정 복사 |
| ^^ | PWR_Status | pwr_engine_get_metrics() | 파생지표 복사 |
| ^^ | static int | pwr_dims_equal() | 두 설정의 처리 격자 동일 여부 판정 |
| ^^ | PWR_Status | pwr_engine_reconfigure() | 전체 설정 적용(경량/격자 변경 경로) |
| ^^ | PWR_Status | pwr_engine_set_cfar() | CFAR 구역 게시 또는 재구성 |
| ^^ | PWR_Status | pwr_engine_set_cluster() | 군집화 구역 게시 |
| ^^ | PWR_Status | pwr_engine_set_tracker() | 추적 구역 게시 |
| ^^ | PWR_Status | pwr_engine_set_mti() | MTI 모드 변경(재구성) |
| ^^ | PWR_Status | pwr_engine_set_windows() | 거리·도플러 창 함수 변경(재구성) |
| ^^ | PWR_Status | pwr_engine_set_scan_rate() | 주사율 게시 |
| ^^ | PWR_Status | pwr_engine_set_time_scale() | 시간배율 게시 |
| ^^ | PWR_Status | pwr_engine_set_stc() | STC 사용 여부·기준거리 게시 |
| ^^ | PWR_Status | pwr_engine_set_cursor_range_bin() | 커서 거리 빈 설정 |
| ^^ | PWR_Status | pwr_engine_set_environment() | 모의 환경 게시 |
| ^^ | PWR_Status | pwr_engine_get_environment() | 적용 중인 모의 환경 복사 |
| ^^ | PWR_Status | pwr_engine_target_add() | 표적 추가(식별번호 자동 부여) |
| ^^ | PWR_Status | pwr_engine_target_update() | 식별번호로 표적 정의 수정 |
| ^^ | PWR_Status | pwr_engine_target_remove() | 식별번호로 표적 삭제 |
| ^^ | PWR_Status | pwr_engine_target_clear() | 표적 전체 삭제 |
| ^^ | uint32_t | pwr_engine_target_count() | 표적 수 반환 |
| ^^ | PWR_Status | pwr_engine_target_at() | 색인으로 표적 조회(현재 위치 포함) |
###### 4.1.1.5.2.1 pwr_engine_reconfigure()
표: pwr_engine_reconfigure() 함수 내역 {kv w=16,84}
| 기능 | 새 전체 설정을 보정·검증하여 적용하되, 처리 격자가 같으면 버퍼·이력·추적 파일을 유지하는 경량 경로로, 다르면 전체 재할당 경로로 처리 |
| 모함수명 | app_step()(U12, 지연 재구성), pwr_engine_set_cfar()·pwr_engine_set_mti()·pwr_engine_set_windows(), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, const PWR_RadarConfig* cfg, char* err, size_t err_cap |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CONFIG_INVALID / 할당·파형 실패 코드. 실패 사유는 err에 기록 |
| 처 리 | 1 인자를 검사하고 cfg를 지역 사본에 복사하여 pwr_config_clamp(), pwr_config_validate()를 수행한다. 실패하면 엔진을 바꾸지 않고 반환한다.<br>2 pwr_dims_equal()로 needs_realloc을, 거리 창·펄스 압축 사용·대역폭·펄스폭·표본화율 비교로 waveform_dirty를 정한다.<br>3 pwr_engine_lock_proc_fair()로 proc_lock을 획득한다.<br>4 모의 환경을 지역 변수에 캡처하고, pwr_engine_apply_pending_locked()로 우편함을 비운다.<br>5 cfg를 교체하고 pwr_config_derive()로 dm을 다시 계산하며 ppi_decay_pending=0으로 둔다.<br>6 needs_realloc이면 격자 변경 경로를 수행한다.<br>  6.1 표적 정의 64개와 표적 수를 지역 배열에 백업한다.<br>  6.2 pwr_engine_alloc_buffers()(C12)를 수행한다.<br>  6.3 성공 시 캡처한 환경·표적 정의·표적 수를 복원하고 pwr_sim_reset()을 수행한다(추적 파일 보존).<br>7 그렇지 않으면 경량 경로를 수행한다.<br>  7.1 waveform_dirty이면 pwr_waveform_build()로 정합필터를 다시 만들고 pwr_engine_update_fast_copy()를 수행한다.<br>  7.2 성공 시 pwr_engine_refresh_calibration(), pwr_sim_reset()을 수행한다.<br>8 pwr_engine_apply_pending_locked()로 재구성 중 들어온 게시를 반영하고 proc_lock을 해제한다.<br>9 실패했으면 엔진 오류 문자열을 err에 복사하고 FAULTED로 전이한 뒤 실패 코드를 반환한다.<br>10 성공했으면 경로·차원·PSL·주엽폭·부정합 손실·σ_pc를 INFO로 기록하고 pwr_engine_check_dwell() 후 PWR_STATUS_OK를 반환한다. |
###### 4.1.1.5.2.2 pwr_dims_equal()
표: pwr_dims_equal() 함수 내역 {kv w=16,84}
| 기능 | 두 설정이 동일한 처리 격자(버퍼 크기와 고속시간 대응)를 함축하는지 판정하여 경량 재구성 가능 여부를 반환 |
| 모함수명 | pwr_engine_reconfigure() |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | const PWR_RadarConfig* a(현재), const PWR_RadarConfig* b(새 설정) |
| 출 력 | int — 1: 동일 격자(경량 경로), 0: 격자 변경(전체 재할당) |
| 처 리 | 1 pwr_config_derive()로 a, b의 파생지표 da, db를 계산한다.<br>2 다음 13개 항목이 모두 같으면 1, 하나라도 다르면 0을 반환한다.<br>  2.1 설정 원값: pulses_per_cpi, doppler_bins, ppi_azimuth_cells, rti_rows, mti_mode, range_start_m, sample_rate_hz, cfar.train_range, cfar.guard_range<br>  2.2 파생값: range_bins, range_bin_spacing_m, samples_per_pri, fast_time_fft_size |
###### 4.1.1.5.2.3 pwr_engine_set_cfar()
표: pwr_engine_set_cfar() 함수 내역 {kv w=16,84}
| 기능 | CFAR 구역을 검증하여 우편함에 게시하거나, CFAR 작업영역 크기가 바뀌는 경우 전체 재구성으로 전달 |
| 모함수명 | app_panel_detect()(U13) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, const PWR_CfarConfig* cfar |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CONFIG_INVALID / 재구성 결과 |
| 처 리 | 1 인자를 검사한다.<br>2 현재 설정 사본(probe)에 cfar를 넣고 pwr_config_clamp(), pwr_config_validate()를 수행한다. 실패하면 PWR_ERR_CONFIG_INVALID를 반환한다.<br>3 보정된 train_range 또는 guard_range가 현재 값과 다르면 pwr_engine_reconfigure(probe)의 결과를 반환한다.<br>4 그 외에는 pending_lock 아래 pending_cfar에 보정된 구역을 넣고 PWR_PENDING_CFAR 비트를 세운다.<br>5 pwr_engine_try_apply_pending()으로 유휴 시 즉시 반영하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.1.5.2.4 pwr_engine_set_environment()
표: pwr_engine_set_environment() 함수 내역 {kv w=16,84}
| 기능 | 모의 환경을 범위 보정하여 우편함에 게시하고 유휴 시 즉시 반영 |
| 모함수명 | app_panel_scenario()(U13), pwr_env()·pwr_sc_ecm()(C62), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, const PWR_SimEnvironment* env |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER |
| 처 리 | 1 인자를 검사한다.<br>2 pending_lock을 획득하고 env를 pending_env에 복사한다.<br>3 해상상태를 [0, 9]로 제한한다.<br>4 굴절계수가 0.1보다 크면 [0.5, 6]으로 제한하고, 그 외(0 포함)이면 표준대기 4/3으로 둔다(0으로 채운 구조체를 평평한 지구가 아닌 표준대기로 해석하여 모의기와 같은 규칙을 적용).<br>5 PWR_PENDING_ENV 비트를 세우고 pending_lock을 해제한다.<br>6 pwr_engine_try_apply_pending()을 수행하고 PWR_STATUS_OK를 반환한다. |
###### 4.1.1.5.2.5 pwr_engine_target_add()
표: pwr_engine_target_add() 함수 내역 {kv w=16,84}
| 기능 | 모의 표적 하나를 표적 배열 끝에 추가하고 전파 상태를 발진 조건으로 초기화 |
| 모함수명 | app_panel_scenario()(U13), pwr_add()(C62), pwr_engine_scenario_load()(C63) |
| 소스파일명 | PWRadarCore/src/pwr_engine.c |
| 입 력 | PWR_Engine* eng, PWR_SimTarget* tgt(id 0이면 자동 부여 후 되씀) |
| 출 력 | PWR_Status — PWR_STATUS_OK / PWR_ERR_NULL_POINTER / PWR_ERR_CAPACITY_EXCEEDED. tgt->id, tgt->label 끝 문자 갱신 |
| 처 리 | 1 인자를 검사하고 pwr_engine_lock_proc_fair()로 proc_lock을 획득한다.<br>2 표적 수가 64 이상이면 PWR_ERR_CAPACITY_EXCEEDED로 정한다.<br>3 그 외에는 다음을 수행한다.<br>  3.1 id가 0이면 next_auto_id를 부여하고 증가시키며, id ≥ next_auto_id이면 next_auto_id = id + 1로 올린다.<br>  3.2 표지 마지막 바이트를 NUL로 두고 정의를 배열 끝에 복사한다.<br>  3.3 전파 상태의 위치·속도를 정의값으로, 변동 진폭 1, 주사 변동 갱신 시각 0, 활성 0으로 초기화한다.<br>  3.4 표적 수를 1 증가시킨다.<br>4 proc_lock을 해제하고 결과를 반환한다. |
