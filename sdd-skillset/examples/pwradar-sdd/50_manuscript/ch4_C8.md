### 4.1.8 C8 성능 검증 CSC(VER)

C8 성능 검증 CSC는 PWRC CSCI의 성능 입증 기능을 담당하며, `PWRadarCore/src/pwr_score.c`의 C81 추적 성능 채점 CSU와 `PWRadarCore/src/pwr_selftest.c`의 C82 내장 자체시험 CSU로 구현된다. 두 CSU의 진입점 `pwr_scorer_init()`, `pwr_scorer_update()`, `pwr_self_test()`, `pwr_self_test_quick()`은 `PWR_EXPORT`로 공개되는 공개 API(D-PWR-IEIR-001) 함수이며, 나머지 38개(채점 2개, 자체시험 36개)는 파일 범위 정적 함수이다. 채점 자료구조 `PWR_Scorer`, `PWR_TargetScore`, `PWR_ScoreSummary`는 공개 헤더 `pwr_types.h`에 정의되어 호출자가 결과를 직접 읽는다.

C8의 설계는 다음 결정에 기초한다. 첫째, 시나리오 합격기준이 채점 수치 자체이므로 채점기를 라이브러리에 두어, 무화면 실행(`--score`), 콘솔 검증 탭, 회귀 시험이 모두 같은 방식으로 채점하게 한다. 둘째, 채점기는 게시 프레임만으로 동작하고 엔진을 참조하지 않으므로 기록된 프레임도 같은 방식으로 채점할 수 있다. 셋째, 자체시험의 각 사례는 사슬에 결함이 생기면 깨지는 성질 하나를 수치 합격기준으로 단언한다. 넷째, 자체시험은 비용에 따라 빠른 모음과 전체 모음으로 나누되, 어느 모음에도 속하지 않는 사례나 제3의 동작은 두지 않는다.

표: C8 CSC 구성 {w=14,13,16,23,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| C81 추적 성능 채점 CSU | D-PWR-SQR-001 | PWRadarCore/src/pwr_score.c | `PWR_Scorer`, `PWR_TargetScore`, `PWR_ScoreSummary` | 진실 표적과 확정·coasting 트랙의 1500 m 게이트 탐욕 페어링, 완전성·RMS 오차·최초 추적 시각, 중복·허위 트랙 집계, 프레임 시각 기반 적분 |
| C82 내장 자체시험 CSU | D-PWR-SQR-002 | PWRadarCore/src/pwr_selftest.c | `PWR_TestCtx` | T1~T21 수치 합격시험(빠른 16건/전체 21건), 시험 엔진 하네스, 판정·보고서 생성 |

#### 4.1.8.1 C81 추적 성능 채점 CSU(D-PWR-SQR-001)

##### 4.1.8.1.1 설계 제한사항

○ 채점 척도

표적 i마다 다음 값을 누적한다. 최초 추적 소요시간(TTT)은 채점기가 기록한 두 시각으로부터 소비자가 계산한다(`--score` 출력).

$$ C_i = T_tracked,i / T_active,i   (0~1로 제한)

$$ RMSE_i = √(Σ_k e_ik² / n_i),   e_ik = √((x_trk − x_true)² + (y_trk − y_true)²)

$$ TTT_i = t_first_track,i − t_first_seen,i

프레임마다 전체 요약으로 활성 표적 수, 추적 중인 표적 수, 중복 트랙 수(이미 추적된 표적에 붙은 추가 확정 트랙), 허위 트랙 수(어느 표적도 차지하지 않은 확정 트랙)를 새로 계산한다. 중복 트랙은 C53의 생성 억제 반경이 막으려는 분할 트랙 실패를 나타낸다.

○ 페어링 규칙

- 페어링 게이트는 기본 1500 m(`PWR_SCORE_DEFAULT_GATE_M`)이며, `pwr_scorer_init()`에 0 이하를 주면 기본값을 쓴다. 추적기의 방위 정확도 설정(0.5°)에 비해 넉넉한 값으로, 20 km에서 빔폭이 560 m에 달하므로 이보다 작은 반경은 정상 추적 중인 표적이 게이트를 지날 때 상실로 채점하게 된다는 것이 근거이다(소스 설계 주석).

- 확정(CONFIRMED)과 coasting(COASTING) 트랙만 표적을 추적한 것으로 인정한다. 잠정(TENTATIVE) 트랙은 M-of-N 시험을 통과하지 않은 내부 상태로 화면 기호도 없고 대략 한 재방문 안에 소멸하므로, 이를 인정하면 첫 플롯부터 추적된 것으로 보고되어 완전성과 최초 추적 시각이 합격 척도로서 의미를 잃는다. coasting 트랙은 선언된 트랙이 놓친 드웰을 예측으로 넘기는 상태이므로 인정한다.

- 페어링은 최적 할당이 아니라 진실 목록 순서의 탐욕 방식이다. 진실 표적마다 아직 사용되지 않은 인정 트랙 중 거리가 게이트 미만인 최근접 트랙을 짝짓는다. 최적 할당은 두 트랙이 표적을 맞바꾼 경우를 숨겨 추적기가 가장 약한 지점을 후하게 채점하므로, 맞바꿈을 그대로 반영하는 탐욕 방식을 택하였다(소스 설계 주석).

- 짝지어진 표적의 게이트 안에 남은 미사용 확정 트랙은 중복으로 집계하고 사용 표시한다(coasting 트랙은 중복으로 세지 않는다). 모든 표적을 처리한 뒤 사용되지 않은 확정 트랙은 허위로 집계한다.

○ 시간 적분과 불연속 처리

- 경과 시간은 프레임의 시나리오 시각 차 Δt = t_frame − t_last이며, 호출 간격이나 호출자가 준 시간 간격을 쓰지 않는다. 따라서 같은 프레임을 다시 넣으면 순번 검사로 `PWR_STATUS_NO_DATA`를 반환하여 이중 적분을 막고, 엔진이 정지한 동안에는 시간이 누적되지 않는다.

- Δt < 0이거나 Δt > 2 s(`PWR_SCORE_MAX_STEP_S`)이면 엔진 초기화, 시나리오 재적재, 장시간 정지로 인한 불연속으로 보고 게이트 값을 유지한 채 채점기를 재초기화하며, 이음매를 넘어 누적하지 않는다.

- 활성 시간과 추적 시간은 현재 프레임의 페어링 상태에 Δt를 곱해 누적한다. 첫 프레임의 Δt는 0이다. 비활성 진실 표적은 시간을 누적하지 않고 미페어링으로 둔다.

- 게시 진실 목록은 활성 여부와 무관하게 현존하는 모든 표적을 담으므로, 목록에서 사라진 표적의 슬롯은 표적 목록이 지워졌거나 새 시나리오가 적재된 것으로 보고 회수한다.

○ 사용처: `--score` 명령행은 시나리오마다 무화면 엔진을 구동하며 매 프레임 채점한 뒤, 활성 시간이 있는 표적마다 한 번이라도 추적되었는지(최초 추적 시각 ≥ 0)를 본다. 추적된 적이 없고, 생성 억제 반경 안의 이웃 표적이 대신 추적된 병합 경우도 아니며, 활성 시간이 12 s(약 3스캔과 여유)를 넘으면 실패로 판정한다. 기준선 v1.0.0에서 `--score 30`은 9개 시나리오 26개 표적에서 실패 0으로 통과하였다. 자체시험 T20도 이 채점기로 선회 표적의 RMS 오차와 완전성을 측정한다.

○ 제한·한계

- 오차는 트랙 ENU 위치와 진실 표적 x·y 사이의 수평 2차원 거리이므로, 경사거리를 쓰는 2차원 추적기의 지상면 투영 편의(T20 형상에서 약 150 m)가 그대로 포함된다.

- 탐욕 페어링이므로 근접 교차 상황에서는 진실 목록 순서에 따라 결과가 달라진다.

- 적분은 소비자가 획득한 프레임 사이의 시각 차로 수행된다. 콘솔처럼 최신 프레임만 획득하는 소비자는 프레임 사이에 여러 CPI가 지나가면 그 구간 전체에 현재 프레임의 페어링 상태를 적용한다.

- 트랙 사용 표시 배열은 `PWR_MAX_TRACKS`(128) 크기의 지역 배열이며, 프레임의 트랙 수를 이 상한과 비교하지 않는다(pwr_score.c:79, 153-156, 184-188, 203-205). 엔진이 게시한 프레임은 트랙 수가 128 이하이므로 문제가 없으나, 공개 API에 외부에서 구성한 프레임(예: 기록 재생)을 128개 초과 트랙으로 넣으면 지역 배열 범위를 넘어 기록한다. 공개 API 입력 검증으로 `track_count` ≤ `PWR_MAX_TRACKS` 검사 추가를 권고한다.

표: C81 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ `PWR_Scorer`: `pwr_scorer_init()`으로 초기화된 호출자 소유 집합체<br>○ `PWR_Frame`: `pwr_engine_frame_acquire()`로 획득한 프레임(진실·트랙 포인터 유효, 트랙 수 ≤ 128, 진실 수 ≤ 64)<br>○ 프레임 순번·시나리오 시각이 단조 증가하는 정상 흐름(불연속은 자동 재시작) |
| 오류, 예외처리 | ○ 채점기 또는 프레임 NULL: `PWR_ERR_NULL_POINTER`<br>○ 프레임의 진실 또는 트랙 목록 NULL: `PWR_ERR_INVALID_STATE`<br>○ 같은 순번 재입력: `PWR_STATUS_NO_DATA`(무처리)<br>○ Δt < 0 또는 > 2 s: 재초기화 후 Δt = 0으로 계속<br>○ 표적 슬롯 부족: 해당 표적 건너뜀(슬롯 수 = 진실 상한 64이므로 정상 흐름에서는 미발생) |
| 입력에 대한 응답 및 응답시간 | ○ 프레임당 1회 동기 처리, 반환 즉시 `targets[]`·`summary`를 읽을 수 있음<br>○ 연산량 O(64×64 + 진실 수×트랙 수×2 + 트랙 수)<br>○ 엔진의 CPI 처리와 독립된 소비자 스레드에서 실행되어 엔진 부하에 영향 없음 |
| 메모리 사용 | ○ `PWR_Scorer`: `PWR_TargetScore` 64개와 요약·상태값, 호출자 소유(해제 불필요)<br>○ 트랙 사용 표시 128바이트 지역 배열<br>○ 힙 할당 없음 |
| 데이터 전송방법 | ○ 공개 API 인수로 채점기와 프레임 포인터를 전달(D-PWR-IEIR-001)<br>○ 프레임은 획득~해제 사이에만 유효(D-PWR-IEIR-008)하므로 호출자는 해제 전에 채점을 마쳐야 함<br>○ 결과는 채점기 구조체 필드로 직접 읽음 |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ 콘솔 UI 주 스레드 또는 `--score` 주 스레드에서 실행, 채점기는 스레드 간 공유하지 않으므로 잠금 불필요 |

##### 4.1.8.1.2 함수설명

표: C81 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_Scorer | `s` | 채점기 상태(호출자 소유) |
| ^^ | PWR_TargetScore[64] | `s->targets` | 표적별 누적 점수 |
| ^^ | double | `time_active_s`, `time_tracked_s`, `completeness` | 활성·추적 시간, 완전성 |
| ^^ | double | `first_seen_s`, `first_track_s` | 최초 활성·최초 추적 시각(미발생 −1) |
| ^^ | double, uint32_t | `err_now_m`, `err_rms_m`, `err_sum2`, `err_n` | 현재 오차(미페어링 −1), RMS 오차와 누적값 |
| ^^ | int32_t, char[] | `truth_id`, `paired_track_id`, `active`, `label` | 진실 번호(0: 빈 슬롯), 짝 트랙 번호, 활성, 이름 |
| ^^ | PWR_ScoreSummary | `s->summary` | `truth_active`, `truth_tracked`, `redundant`, `spurious` |
| ^^ | double, uint64_t, int32_t | `gate_m`, `last_time_s`, `last_sequence`, `started` | 게이트, 마지막 채점 시각·순번, 시작 여부 |
| ^^ | uint8_t[128] | `used`(지역) | 트랙 사용 표시 |
| ^^ | 매크로 | `PWR_SCORE_DEFAULT_GATE_M`(1500.0) | 기본 페어링 게이트(m) |
| ^^ | 매크로 | `PWR_SCORE_MAX_STEP_S`(2.0) | 연속 적분 최대 간격(s) |
| 함수 | static void | `pwr_score_clear_slot()` | 표적 슬롯 초기화(시각·오차 −1) |
| ^^ | PWR_Status | `pwr_scorer_init()` | 채점기 초기화와 게이트 설정 |
| ^^ | static PWR_TargetScore* | `pwr_score_slot()` | 진실 번호의 슬롯 검색 또는 신규 배정 |
| ^^ | PWR_Status | `pwr_scorer_update()` | 프레임 1개 채점 |

###### 4.1.8.1.2.1 pwr_scorer_update()

표: pwr_scorer_update() 함수 내역 {kv w=16,84}
| 기능 | 게시 프레임 1개에 대해 진실-트랙 페어링을 수행하고 표적별 점수와 전체 요약을 갱신 |
| 모함수명 | app_history_feed()(콘솔, ui_app.c:155), score_scenario()(main.c:300), pwr_test_turn_rmse()(C82 T20) |
| 소스파일명 | PWRadarCore/src/pwr_score.c |
| 입 력 | PWR_Scorer* s, const PWR_Frame* f(`truth[]`, `truth_count`, `tracks[]`, `track_count`, `time_s`, `sequence`) |
| 출 력 | PWR_Status — `PWR_STATUS_OK`, `PWR_STATUS_NO_DATA`, `PWR_ERR_NULL_POINTER`, `PWR_ERR_INVALID_STATE`; `s->targets[]`·`s->summary` 갱신 |
| 처 리 | 1 인수와 프레임 목록의 NULL 여부를 검사한다.<br>2 시작 후 같은 순번이면 `PWR_STATUS_NO_DATA`를 돌려준다.<br>3 Δt를 구하고, 음수이거나 2 s를 넘으면 게이트를 유지한 채 재초기화하고 Δt = 0으로 한다.<br>4 시작 표시, 마지막 시각·순번을 기록하고 사용 표시와 요약을 지운다.<br>5 프레임 진실 목록에 없는 표적 슬롯을 회수한다.<br>6 진실 표적마다 다음을 수행한다.<br>  6.1 슬롯을 얻고 이름·활성 여부를 복사하며, 비활성이면 미페어링으로 두고 다음 표적으로 간다.<br>  6.2 활성 수를 늘리고 최초 활성 시각을 기록하며 활성 시간에 Δt를 더한다.<br>  6.3 미사용 CONFIRMED·COASTING 트랙 중 게이트 미만 최근접 트랙을 찾는다.<br>  6.4 찾으면 사용 표시, 짝 번호, 오차, 오차 제곱합, RMS 오차, 추적 시간, 최초 추적 시각, 추적 수를 갱신하고, 게이트 안의 다른 미사용 CONFIRMED 트랙을 중복으로 집계한다.<br>  6.5 완전성 = 추적 시간/활성 시간(0~1)을 갱신한다.<br>7 사용되지 않은 CONFIRMED 트랙을 허위로 집계한다. |

진실 목록 순서로 탐욕 페어링하므로, 한 프레임 안에서 앞선 표적이 가까운 트랙을 먼저 차지한다. 요약은 프레임마다 새로 계산되는 순간값이고, 표적별 점수는 채점 시작 이후의 누적값이다.

###### 4.1.8.1.2.2 pwr_scorer_init()

표: pwr_scorer_init() 함수 내역 {kv w=16,84}
| 기능 | 채점기를 0으로 초기화하고 페어링 게이트를 설정 |
| 모함수명 | app_history_clear()(콘솔, ui_app.c:108), score_scenario()(main.c:292), pwr_test_turn_rmse()(C82 T20), pwr_scorer_update()(불연속 재시작) |
| 소스파일명 | PWRadarCore/src/pwr_score.c |
| 입 력 | PWR_Scorer* s, double gate_m(0 이하면 기본 1500 m) |
| 출 력 | PWR_Status — `PWR_STATUS_OK`, `PWR_ERR_NULL_POINTER` |
| 처 리 | 1 s가 NULL이면 `PWR_ERR_NULL_POINTER`를 돌려준다.<br>2 구조체 전체를 0으로 지운다.<br>3 gate_m > 0이면 그 값을, 아니면 `PWR_SCORE_DEFAULT_GATE_M`을 게이트로 둔다.<br>4 64개 슬롯을 `pwr_score_clear_slot(…, 0)`으로 초기화한다(최초 시각 −1, 현재 오차 −1). |

자원을 할당하지 않으므로 대응하는 해제 함수가 없으며, 같은 구조체에 반복 호출하여 채점을 다시 시작할 수 있다.

###### 4.1.8.1.2.3 pwr_score_slot()

표: pwr_score_slot() 함수 내역 {kv w=16,84}
| 기능 | 진실 표적 번호에 해당하는 점수 슬롯을 찾거나 빈 슬롯을 새로 배정 |
| 모함수명 | pwr_scorer_update() |
| 소스파일명 | PWRadarCore/src/pwr_score.c |
| 입 력 | PWR_Scorer* s, int32_t id |
| 출 력 | PWR_TargetScore* — 슬롯 포인터(가득 차면 NULL) |
| 처 리 | 1 64개 슬롯에서 `truth_id` = id인 슬롯을 찾으면 돌려준다.<br>2 없으면 `truth_id` = 0인 첫 빈 슬롯을 id로 초기화하여 돌려준다.<br>3 빈 슬롯도 없으면 NULL을 돌려준다. |

슬롯 수가 진실 목록 상한(`PWR_MAX_SIM_TARGETS` = 64)과 같고 사라진 표적의 슬롯은 매 프레임 회수되므로, NULL 반환은 정상 흐름에서 발생하지 않는다.

#### 4.1.8.2 C82 내장 자체시험 CSU(D-PWR-SQR-002)

##### 4.1.8.2.1 설계 제한사항

○ 구성 원칙

- 각 사례는 사슬에 결함이 생기면 깨지는 성질 하나를 수치로 단언한다. 단위 성질(T1~T5)은 수치 라이브러리와 할당·필터 기초를, 종단 사례(T6~T13, T20, T21)는 신호 모의부터 추적까지의 공개 API 경로를, 모델 사례(T14~T19)는 직렬화와 전파·안테나·클러터 모의의 물리적 타당성을 다룬다.

- 사례는 비용으로 나뉜다. 빠른 모음(`pwr_self_test_quick()`)은 적분이 필요 없는 16건으로 빌드 스크립트와 콘솔 기동 점검에 쓰이고, 전체 모음(`pwr_self_test()`)은 수천 CPI를 적분하는 회전·통계 사례 5건(T11, T12, T13, T18, T20)을 더한 21건으로 CTest `core_selftest`(제한 180 s, "result: PASS" 정규식)와 CI의 합격 관문이다. 소스 주석은 빌드 스크립트가 몇 분씩 무응답이면 멈춘 것과 구별할 수 없다는 점을 분리의 근거로 든다.

- 회전 사례 T11·T12는 별도로 둔다. 정지 지향 하네스에서는 스캔 주기가 정확히 0이어서 `pwr_plots_dwell_merge()`가 첫 문장에서 반환하고 `pwr_tracker_update()`가 정지 분기를 타므로, 기본 운용 구성(24 rpm)의 드웰 병합과 스캔당 M-of-N 경로를 다른 사례가 검증하지 못하기 때문이다.

○ 시험 하네스

- `pwr_test_engine()`: 기본 구성에 `worker_thread`=0, `deterministic`=1, 회전 0(방위 0° 정지 지향), 거리 빈 512, PPI 256, RTI 32를 두고, 열잡음·해면 클러터를 인수로 켜며 비·재밍은 끄고 송신 차폐는 켠다.

- `pwr_test_engine_rotating()`: 기본 24 rpm·빔폭 1.6°, 24 km, 거리 빈 256(거리 분해능과 무관한 성질을 보므로 의도적으로 성기게 함), PPI 128, RTI 16으로 두고, 열잡음과 송신 차폐를 켜며 해면 클러터·비·재밍은 끈다.

- `pwr_test_add_target()`은 방위 0°(+y 방향, vy가 거리변화율)에, `pwr_test_add_polar()`는 지정 방위에 반경 방향으로 움직이는 Swerling 0 표적을 추가한다. 그 밖에 사례 전용 하네스(`pwr_test_pd_engine()`, `pwr_test_clutter_power()`, `pwr_test_clutter_alarms()`, `pwr_test_echo_extent()`, `pwr_test_turn_rmse()`, `pwr_test_birth_speed()`)가 있다.

- 모든 시험 엔진은 고정 난수열(`deterministic`=1)을 사용하므로 같은 빌드에서는 결과가 재현된다. 엔진은 사례 안에서 생성·구동·파기되어 사례 간 상태가 공유되지 않는다.

○ 판정과 보고

- `pwr_check()`는 사례 수를 늘리고 실패면 실패 수를 늘린 뒤 "  [PASS] 이름 상세" 또는 "  [FAIL] 이름 상세" 한 줄을 기록한다. `pwr_tprintf()`는 `vsnprintf()`로 남은 용량만큼만 쓰고 길이를 용량으로 제한하므로 버퍼가 모자라도 넘치지 않는다.

- 보고서는 머리글 "PWRadarCore (판본 문자열) self test"(빠른 모음은 " (quick)" 추가), 사례 줄, 빠른 모음의 생략 안내, 꼬리말 "n/m cases passed"로 구성된다. 반환값은 실패 0이면 `PWR_STATUS_OK`, 아니면 `PWR_ERR_NUMERIC`이며, `--selftest`는 이를 "result: PASS/FAIL"과 종료 코드로 변환한다.

○ 시험 사례 정의와 기준선 결과

실행 순서는 T1~T10, T14, T15, T16, T17, T19, T21(빠른 모음 16건)이고, 전체 모음은 이어서 T11, T12, T13, T18, T20을 실행한다. 기준선 v1.0.0(MSVC 19.44 x64 Release)에서 전체 21/21 통과, 소요 약 45 s였다.

표: C82 CSU 시험 사례 정의 {w=6,13,33,22,18,8}
| 사례 | 목적 | 방법(구성) | 합격기준 | 기준선 실측 | 모음 |
|---|---|---|---|---|---|
| T1 | FFT 정확도 | 크기 2~1024(8종) 균일 난수 복소열을 FFT하여 직접 DFT와 비교하고 역변환 왕복 오차 측정 | 순방향 상대오차 < 1e−5, 왕복 RMS < 1e−5 | 상대오차 1.10e−07 | 빠른 |
| T2 | 창 함수 | 전 창 종류(`PWR_WIN_COUNT`)를 64점으로 생성 | 계수 0~1.0001, 피크 > 0.5, 0.15 < CG ≤ 1.0001, 0.999 ≤ ENBW < 3 | 9종 통과 | 빠른 |
| T3 | 순서통계 | 균일 난수 97개를 `pwr_sort_f32()`로 정렬하고 `pwr_select_kth_f32()`의 k = 0, 7, …, 91 결과를 정렬 결과와 비교 | 정렬 단조, 선택값 전부 일치 | 97 표본 통과 | 빠른 |
| T4 | 선형 할당 | 탐욕해 8, 최적해 6(0→1, 1→0, 2→3)인 3×4 비용행렬에 `pwr_assign_jv()` 적용 | 총비용 = 6 | 최적 6 | 빠른 |
| T5 | 추적 선형대수 | A = [4 1; 1 3]의 역행렬, 마할라노비스 거리(20/11), 2×2 대칭화 | 오차 ≤ 1e−12(대칭화 1e−15) | 통과 | 빠른 |
| T6 | 거리 정확도 | 정지 지향, 20 km/512빈, 12 km 지표 점표적(RCS 100 m²), 2 CPI 후 A-scope 피크 | 오차 절대값 ≤ 1.5 거리빈 | 진실 12000 m, 피크 11992 m | 빠른 |
| T7 | 도플러 축 교정 | 12 km·고도 2 km, 거리변화율 −35 m/s, 2 CPI 후 거리-도플러 맵 피크 행 | 오차 절대값 ≤ 1.5 속도빈 | 진실 −35.0, 피크 −34.6 m/s | 빠른 |
| T8 | 오경보율 | 잡음만, 설계 Pfa 1e−4, 12 km/400빈, 영도플러 검열·군집화·추적 끔, 24 CPI | 달성 Pfa가 설계값의 0.05~20배 | 8.63e−05(614,400셀) | 빠른 |
| T9 | 종단 추적 | 정지 지향, 15 km·고도 3 km·−120 m/s·RCS 20 m², 3-of-5 확정, 40 CPI | 확정 트랙 ≥ 1, 전 트랙 중 최소 y 오차 < 400 m | 확정 1 | 빠른 |
| T10 | CFAR 5종 임계계수 | 임계 표본화(fs = 대역폭, 도플러 과표본 없음, 직사각 창), 거리축 24셀 기준창, 피크 선택·군집화 끔, 설계 Pfa 1e−3, 계열별 40 CPI | 달성/설계 비 0.5~2.0, 플롯 포화 0 | CA 1.00, GO 1.03, SO 0.97, OS 0.98, TM 1.04 | 빠른 |
| T11 | 회전 드웰 플롯 | 24 rpm, 방위 137°·12 km·+20 m/s·RCS 0.05 m²(SNR 약 30 dB 목표), 4스캔 | 플롯 수 3~5, 최대 방위오차 < 0.55° | 4 플롯/4 스캔, 평균 0.15°, 최대 0.30° | 전체 |
| T12 | 회전 트랙 수명주기 | 방위 42°·14 km·−60 m/s·RCS 30 m², 5스캔 유지 후 표적 제거, 7스캔 관찰 | 확정, 시도 수 4~6, 종료 보고 정확히 1회 | 확정 1, 5스캔 5회 시도(234 CPI/스캔), 종료 보고 1 | 전체 |
| T13 | Pd 이론 일치 | 무표적 700 CPI로 유효 임계 T = −ln Pfa 측정 후, 적분 후 SNR 6/8/10/12 dB 표적을 각 700 CPI 관측 | Pd 측정·이론 차 ≤ 0.09 | 0.12/0.09, 0.29/0.27, 0.63/0.62, 0.93/0.93 | 전체 |
| T14 | 시나리오 직렬화 | 기본값을 바꾼 설정에 시나리오 3을 적재·저장, 다른 엔진에 적재·재저장 비교, 무효 파일(prf 0) 적재 | 두 텍스트 바이트 동일·표적 수 동일(> 0), 무효 파일 거부·설정 불변 | 4163바이트 일치, 무효 파일 거부 | 빠른 |
| T15 | 레이다 수평선 | 안테나 25 m, 고도 5 m 해면 표적 3개(20/25/33 km), 4 CPI 후 프로파일 준위 | 20→25 km 감쇠 3.88±2 dB, 25→33 km 감쇠 15~45 dB | 통과(수평선 29.8 km) | 빠른 |
| T16 | csc² 고도 피복 | 고도 3 km 표적 4개(4/8/12/16 km), csc² 40° 유무 비교 | csc² 준위 편차 < 1 dB, 가우시안 > 20 dB | csc² 0.27 dB, 가우시안 43.4 dB | 빠른 |
| T17 | 주사 변조와 MTI | 클러터 대 잡음비 60 dB, 확산 12 Hz 해면, 2펄스 MTI 유무, 24·6 rpm | 24 rpm 감쇠 12~40 dB, 6 rpm이 3 dB 초과 우수 | 24 rpm 29.2 dB, 6 rpm 35.1 dB | 빠른 |
| T18 | K-분포 해면 | 클러터 대 잡음비 65 dB, 설계 Pfa 1e−6, 형상계수 ν = 0(Rayleigh)/2/0.6/0.2, 705 CPI(3스캔) | 허위 플롯 단조 증가, ν=0.2 > 3×Rayleigh | 3022/3548/6843/9125 | 전체 |
| T19 | 확장 표적 | 12 km, 점표적과 150 m 선체(산란점 12개), 프로파일 −10 dB 폭 | 선체 > 2.5×점표적, 선체 < 400 m | 점 48 m, 선체 240 m | 빠른 |
| T20 | 선회 추적 | 기본 24 rpm, (9, 9) km·고도 2 km·110 m/s, 선회율 0/6°/s, 24 s 동안 C81로 채점 | 직선 RMS < 260 m, 선회 RMS < 300 m, 두 경우 완전성 > 0.6 | 직선 167 m·78 %, 선회 157 m·78 % | 전체 |
| T21 | 속도 초기화 규칙 | 15 km 표적, (가) −120 m/s·`max_speed_mps` 600, (나) −40 m/s·`max_speed_mps` 60, 생성 프레임의 속력 | (가) < 5 m/s, (나) 40 m/s와의 차 < 8 m/s | (가) 0.0 m/s, (나) 39.3 m/s | 빠른 |

○ T13의 이론값 산출

비요동 표적이 복소 가우시안 잡음 속에 있을 때 코히어런트 적분 후 셀 전력은 자유도 2의 비중심 카이제곱 분포를 따르므로, 탐지확률은 Marcum Q 함수로 주어진다. 구현은 베셀 함수가 필요 없는 포아송 혼합 형태를 점화식으로 계산하며(최대 8192항, k > S이고 외항 < 1e−15이면 종료), S = 0에서 e^(−T), 즉 오경보확률을 돌려주는 것이 식의 검증 조건이다.

$$ Pd = Q₁(√(2S), √(2T)) = Σ_{k≥0} e^(−S)·S^k/k! · Σ_{j=0}^{k} e^(−T)·T^j/j!

S는 레이다 방정식(`pwr_snr_single_pulse_db()`)과 코히어런트 이득 10·log10(펄스 수)로부터 목표 SNR이 되도록 RCS를 역산하여 정하고, T는 무표적 실행의 측정 Pfa로부터 T = −ln Pfa로 읽어 CFAR 손실을 흡수한다. 추정에 의존하는 손실을 없애기 위해 표적은 조준선 위 안테나와 같은 고도(25 m, 지구 곡률에 의한 고각 편차 0.024°로 양방향 패턴 손실 무시 가능), 정확한 거리 빈(지연 표본 300개, 거리 빈 = 지연 표본), 거리변화율 0과 직사각 도플러 창(코히어런트 이득 정확, 다른 빈 누설 0)에 두고, 기준창을 크게(거리 기준 32, 도플러 기준 8) 하여 CFAR 손실 잔차를 허용 오차 안에 둔다.

○ 제한·관찰 사항

- 빠른 모음이 생략하는 사례는 실제로 5건(T11, T12, T13, T18, T20, pwr_selftest.c:1805-1815)이지만, 생략 안내 문자열(pwr_selftest.c:1818-1821)은 4건만 나열하여 T20(선회 추적)이 빠져 있고, 공개 헤더 주석(pwr_api.h:295)과 소스 설계 주석(pwr_selftest.c:1773-1775), 콘솔 주석(ui_app.c:2116-2117)도 "four"로 적고 있다. 판정에는 영향이 없으나 보고서 해석 시 유의해야 한다.

- T18의 마지막 판정(ν=0.2 > 3×Rayleigh)은 기준선에서 9125 대 9066으로 여유가 약 0.65 %에 불과하다. 클러터 모의(C23)나 난수 소비 순서가 바뀌면 이 판정이 가장 먼저 경계에 이르므로, 해당 구성요소 변경 시 우선 확인 대상이다.

- T15 상세의 "horizon 29.8 km"는 4.12·(√25 + √5) km로 계산된 고정 문자열이며, 측정값은 두 구간 감쇠량이다.

- 통계 사례의 허용폭은 표본 수에 맞추어 정해졌다. T8은 상관된 과표본 셀과 군집 병합 때문에 한 decade(0.05~20배)를, T10은 임계 표본화 형상에서 0.5~2.0배를, T13은 Pd 0.09를 허용한다.

- T9의 위치 오차는 상태와 무관하게 전 트랙 중 최소값으로 평가하며, 확정 조건은 별도로 판정한다.

표: C82 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 보고서 버퍼 포인터와 용량(NULL 허용, 이 경우 판정만 수행)<br>○ 시험 엔진 생성에 필요한 메모리·스레드 자원(사례마다 독립 엔진)<br>○ 콘솔은 첫 화면을 그린 뒤에만 빠른 모음을 호출 |
| 오류, 예외처리 | ○ 시험 엔진 생성 실패: 해당 사례를 "engine creation failed"로 실패 기록 후 다음 사례 진행<br>○ 프레임 미게시·무오경보 등 측정 불가: 해당 사례 실패로 기록<br>○ 보고서 용량 부족: 잘린 상태로 종료 문자 유지(넘침 없음)<br>○ 하나라도 실패하면 `PWR_ERR_NUMERIC` 반환 |
| 입력에 대한 응답 및 응답시간 | ○ 호출자 스레드에서 동기 실행 후 반환<br>○ 전체 모음 약 45 s(기준선 실측), CTest 제한 180 s<br>○ 빠른 모음은 수천 CPI 적분 사례를 제외하여 짧게 끝남(공개 헤더 주석상 약 1초) |
| 메모리 사용 | ○ 사례마다 시험 엔진 생성·파기(엔진 버퍼 전체 포함)<br>○ T1 FFT 배열(최대 1024 복소수×2), T14 텍스트 버퍼 64 KiB×2를 할당·해제<br>○ `PWR_TestCtx`와 상세 문자열은 지역 변수 |
| 데이터 전송방법 | ○ 공개 API(D-PWR-IEIR-001)로 보고서 버퍼를 받아 텍스트로 반환<br>○ 시험 엔진과는 공개 API(`pwr_engine_create()`, `pwr_engine_step()`, `pwr_engine_frame_acquire()` 등)로 상호작용하며, T3~T5는 CSCI 내부 수치 함수와 `pwr_assign_jv()`를 직접 호출<br>○ 명령행·CTest와는 표준출력 "result: PASS/FAIL"과 종료 코드로 연동(D-PWR-IEIR-004) |
| 인터럽트 처리조건 | ○ 해당 없음: 하드웨어 인터럽트를 사용하지 않음<br>○ 시험 엔진은 `worker_thread`=0으로 생성되어 작업자 스레드 없이 호출자 스레드에서 `pwr_engine_step()`으로 구동되므로 사례 내 동시성이 없음 |

##### 4.1.8.2.2 함수설명

표: C82 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_TestCtx | `ctx` | 보고 문맥(`buf`, `cap`, `len`, `failures`, `cases`) |
| ^^ | char* | `report` | 호출자 보고서 버퍼 |
| 함수 | static void | `pwr_tprintf()` | 용량 제한 서식 출력 |
| ^^ | static void | `pwr_check()` | 사례 판정 집계와 결과 줄 기록 |
| ^^ | static void | `pwr_test_fft()` | T1 FFT 대 직접 DFT |
| ^^ | static void | `pwr_test_windows()` | T2 창 함수 |
| ^^ | static void | `pwr_test_order_stats()` | T3 정렬·빠른 선택 |
| ^^ | static void | `pwr_test_assignment()` | T4 JV 최적 할당 |
| ^^ | static void | `pwr_test_linalg()` | T5 2×2 선형대수 |
| ^^ | static PWR_Engine* | `pwr_test_engine()` | 정지 지향 시험 엔진 생성 |
| ^^ | static void | `pwr_test_add_target()` | 방위 0° 시험 표적 추가 |
| ^^ | static PWR_Engine* | `pwr_test_engine_rotating()` | 회전(24 rpm) 시험 엔진 생성 |
| ^^ | static int32_t | `pwr_test_add_polar()` | 지정 방위 시험 표적 추가(번호 반환) |
| ^^ | static void | `pwr_test_range_accuracy()` | T6 거리 정확도 |
| ^^ | static void | `pwr_test_doppler_accuracy()` | T7 도플러 축 교정 |
| ^^ | static void | `pwr_test_pfa()` | T8 오경보율 |
| ^^ | static void | `pwr_test_tracking()` | T9 종단 추적 |
| ^^ | static void | `pwr_test_cfar_families()` | T10 CFAR 5종 임계계수 |
| ^^ | static void | `pwr_test_rotating_dwell()` | T11 회전 드웰 플롯 |
| ^^ | static void | `pwr_test_rotating_track()` | T12 회전 트랙 수명주기 |
| ^^ | static double | `pwr_pd_nonfluctuating()` | Marcum Q₁ 포아송 혼합 계산 |
| ^^ | static PWR_Engine* | `pwr_test_pd_engine()` | T13 통제 형상 엔진 생성 |
| ^^ | static void | `pwr_test_pd()` | T13 Pd 이론 일치 |
| ^^ | static void | `pwr_test_serialise()` | T14 시나리오 직렬화 왕복 |
| ^^ | static double | `pwr_test_profile_peak()` | 경사거리 주변 프로파일 최대 준위 판독 |
| ^^ | static void | `pwr_test_horizon()` | T15 레이다 수평선 |
| ^^ | static void | `pwr_test_csc2()` | T16 csc² 고도 피복 |
| ^^ | static double | `pwr_test_clutter_power()` | T17 클러터 잔류 전력 측정 |
| ^^ | static void | `pwr_test_scan_modulation()` | T17 주사 변조와 MTI |
| ^^ | static uint64_t | `pwr_test_clutter_alarms()` | T18 허위 플롯 수 측정 |
| ^^ | static void | `pwr_test_k_clutter()` | T18 K-분포 해면 |
| ^^ | static double | `pwr_test_echo_extent()` | T19 −10 dB 반사 폭 측정 |
| ^^ | static void | `pwr_test_extent()` | T19 확장 표적 |
| ^^ | static double | `pwr_test_turn_rmse()` | T20 RMS 오차·완전성 측정 |
| ^^ | static void | `pwr_test_manoeuvre()` | T20 선회 추적 |
| ^^ | static double | `pwr_test_birth_speed()` | T21 생성 시 속력 측정 |
| ^^ | static void | `pwr_test_birth_seed()` | T21 속도 초기화 규칙 |
| ^^ | static PWR_Status | `pwr_self_test_run()` | 모음 실행 공통 본체 |
| ^^ | PWR_Status | `pwr_self_test()` | 전체 모음(21건) 공개 진입점 |
| ^^ | PWR_Status | `pwr_self_test_quick()` | 빠른 모음(16건) 공개 진입점 |

###### 4.1.8.2.2.1 pwr_self_test_run()

표: pwr_self_test_run() 함수 내역 {kv w=16,84}
| 기능 | 빠른 또는 전체 모음의 시험 사례를 차례로 실행하고 보고서와 종합 결과를 생성 |
| 모함수명 | pwr_self_test(), pwr_self_test_quick() |
| 소스파일명 | PWRadarCore/src/pwr_selftest.c |
| 입 력 | char* report, size_t report_cap, int full(1: 전체, 0: 빠른) |
| 출 력 | PWR_Status — 실패 0이면 `PWR_STATUS_OK`, 아니면 `PWR_ERR_NUMERIC`; report에 보고서 |
| 처 리 | 1 보고 문맥을 0으로 초기화하고 버퍼·용량을 연결하며, 버퍼가 있으면 첫 문자를 종료 문자로 둔다.<br>2 판본 머리글을 기록한다(빠른 모음은 "(quick)" 표시).<br>3 T1~T10, T14, T15, T16, T17, T19, T21을 순서대로 실행한다.<br>4 full이면 T11, T12, T13, T18, T20을 실행하고, 아니면 생략 안내를 기록한다.<br>5 "통과 수/사례 수 cases passed"를 기록한다.<br>6 실패 수에 따라 상태를 돌려준다. |

공개 진입점 `pwr_self_test()`와 `pwr_self_test_quick()`은 이 함수를 full = 1, 0으로 호출하는 얇은 래퍼이다. 사례 실행 순서는 고정되어 있으며, 한 사례의 실패가 다음 사례의 실행을 막지 않는다.

###### 4.1.8.2.2.2 pwr_check()

표: pwr_check() 함수 내역 {kv w=16,84}
| 기능 | 사례 1건의 판정 결과를 집계하고 보고서에 결과 줄을 기록 |
| 모함수명 | 각 시험 함수(pwr_test_fft() 등 21개 사례 함수) |
| 소스파일명 | PWRadarCore/src/pwr_selftest.c |
| 입 력 | PWR_TestCtx* c, const char* name, int ok, const char* detail |
| 출 력 | 없음(void) — `c->cases`, `c->failures`, 보고서 버퍼 |
| 처 리 | 1 사례 수를 1 늘린다.<br>2 ok = 0이면 실패 수를 1 늘린다.<br>3 `pwr_tprintf()`로 "  [PASS] 또는 [FAIL] 이름(34자 정렬) 상세"를 기록한다. |

상세 문자열은 각 사례가 측정값과 기준을 사람이 읽을 수 있게 서식화한 것으로, 기준선 실측 결과는 이 상세에서 인용하였다.

###### 4.1.8.2.2.3 pwr_test_pd()

표: pwr_test_pd() 함수 내역 {kv w=16,84}
| 기능 | 측정 탐지확률을 비중심 카이제곱(Marcum Q₁) 이론값과 4개 SNR에서 비교(T13) |
| 모함수명 | pwr_self_test_run() |
| 소스파일명 | PWRadarCore/src/pwr_selftest.c |
| 입 력 | PWR_TestCtx* c |
| 출 력 | 없음(void) — `pwr_check()`로 판정·기록 |
| 처 리 | 1 지연 표본 300개에 해당하는 거리(300·c/(2·6.25 MHz))를 표적 거리로 둔다.<br>2 무표적 통제 형상 엔진을 700 CPI 구동하여 측정 Pfa를 구하고 T = −ln Pfa로 둔다(오경보 0이면 실패).<br>3 적분 후 SNR 6, 8, 10, 12 dB마다 다음을 수행한다.<br>  3.1 단일 펄스 SNR과 10·log10(펄스 수)로 목표 SNR을 주는 RCS를 역산한다.<br>  3.2 표적을 넣은 통제 형상 엔진을 700 CPI 구동하며 CPI마다 거리 빈 300±1, 영도플러 행±1 안에 플롯이 있으면 탐지로 센다.<br>  3.3 Pd 측정 = 탐지 CPI 수/700, Pd 이론 = `pwr_pd_nonfluctuating(S, T)`를 구하고 차가 0.09를 넘으면 실패로 한다.<br>4 SNR별 "측정/이론"을 상세로 `pwr_check()`를 호출한다. |

곡선의 무릎(dB당 Pd 약 0.18 변화)에 걸친 SNR을 골라, 링크 예산·압축 교정·코히어런트 이득 어디에서든 0.5 dB 오차가 생기면 허용 오차를 넘도록 설계되었다(소스 설계 주석). 통제 형상은 CA-CFAR, 기준창 거리 32·도플러 8, 영도플러 검열·피크 선택·군집화·추적 끔, 도플러 과표본 없음, 직사각 도플러 창, MTI·STC 끔이다.

###### 4.1.8.2.2.4 pwr_test_rotating_track()

표: pwr_test_rotating_track() 함수 내역 {kv w=16,84}
| 기능 | 회전 안테나에서 트랙의 스캔당 M-of-N 시도 기록, 확정, 표적 소멸 후 종료 보고 1회를 검증(T12) |
| 모함수명 | pwr_self_test_run() |
| 소스파일명 | PWRadarCore/src/pwr_selftest.c |
| 입 력 | PWR_TestCtx* c |
| 출 력 | 없음(void) — `pwr_check()`로 판정·기록 |
| 처 리 | 1 회전 시험 엔진을 만들고 방위 42°, 14 km, −60 m/s, RCS 30 m² 표적을 추가한다.<br>2 스캔당 CPI 수 = round(스캔 주기/CPI 길이)를 구한다.<br>3 5스캔 동안 CPI마다 진행하며, 거리 14 km±2 km의 CONFIRMED·COASTING 트랙을 찾아 확정 여부, 번호, 시도 수를 기록한다.<br>4 표적을 제거하고 7스캔 동안 그 번호의 TERMINATED 보고 횟수를 센다.<br>5 확정되었고 시도 수가 4~6이며 종료 보고가 정확히 1회이면 통과로 판정한다. |

시도 수가 핵심 단언이다. 정지 분기처럼 CPI마다 시도를 기록하면 시도 수가 스캔 수의 약 230배가 되므로, 시도 수가 경과 스캔 수 ±1 안에 있다는 것은 스캔당 기록 경로가 실제로 동작함을 뜻한다. 종료 보고 1회 조건은 C53의 2단계 퇴역(1프레임 게시 후 슬롯 해제)을 검증한다.

###### 4.1.8.2.2.5 pwr_test_cfar_families()

표: pwr_test_cfar_families() 함수 내역 {kv w=16,84}
| 기능 | CFAR 5개 계열이 각자의 엄밀 임계계수로 설계 Pfa를 달성하는지 검증(T10) |
| 모함수명 | pwr_self_test_run() |
| 소스파일명 | PWRadarCore/src/pwr_selftest.c |
| 입 력 | PWR_TestCtx* c |
| 출 력 | 없음(void) — `pwr_check()`로 판정·기록 |
| 처 리 | 1 CA, GOCA, SOCA, OS, TM 계열마다 다음을 수행한다.<br>  1.1 임계 표본화 형상(fs = 대역폭, 도플러 빈 = 펄스 수, 거리·도플러 직사각 창, MTI 끔)과 설계 Pfa 1e−3, 도플러 가드·기준 0(거리축 24셀 기준창), 영도플러 검열·피크 선택·군집화·추적 끔으로 엔진을 만든다.<br>  1.2 잡음만 켜고 40 CPI 구동한다.<br>  1.3 비 = (플롯 수/시험 셀 수)/설계 Pfa를 구하고, 플롯 포화가 있으면 실패로 한다.<br>  1.4 비가 0.5~2.0 밖이면 실패로 한다.<br>2 계열별 비를 상세로 `pwr_check()`를 호출한다. |

임계 표본화로 인접 셀을 거의 독립으로 만들어 임계계수의 전제와 맞추고, 거리축 전용 24셀 창으로 다섯 계열을 같은 기준 셀에서 비교하며 GO/SO의 두 반창을 정확히 12셀씩 같게 한다. 창이 작으므로 다른 계열의 계수를 빌려 쓰는 결함은 수 % 차이가 아니라 수 배의 차이로 드러난다.
