### 4.1.9 U1 응용 제어 CSC(APP)
U1 CSC는 PWRU CSCI의 실행 진입점과 검증 콘솔의 응용 논리를 담당하며 `PWRadarUI/src/main.c`, `ui_app.c`, `ui_app.h`로 구성된다. `main.c`는 명령행 해석과 헤드리스 시험·채점(U11 CSU)을, `ui_app.c`는 콘솔 객체의 수명주기와 프레임 주기(U12 CSU), 좌측 제어패널(U13 CSU), 우측 보고 패널(U14 CSU), 중앙 신호 영상 전시(U15 CSU)를 구현한다. 콘솔의 모든 상태는 단일 구조체 `App`(`ui_app.h`)에 모여 있으며, 각 CSU는 이 구조체의 서로 다른 필드 묶음을 소유한다.
U1 CSC는 외부 인터페이스 D-PWR-IEIR-001(PWRC 공개 API 소비), D-PWR-IEIR-002(설정·시나리오 파일), D-PWR-IEIR-003(화면 캡처 PPM), D-PWR-IEIR-004(명령행·시험 자동화)를 구현하고, 사용자 인터페이스 D-PWR-IEIR-013(U-0001~U-0008), D-PWR-IEIR-014(U-0010~U-0012), D-PWR-IEIR-015(U-0013~U-0015)를 제공한다. PPI(U-0009)는 U2 CSC의 U21 CSU가 그리며 U1 CSC는 그 배치와 자료 공급만 맡는다.
표: U1 CSC 구성 {w=14,13,14,25,34}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| U11 명령행 처리 | D-PWR-SFR-019 | main.c | g_interrupted, PWR_Scorer, PWR_SimTarget[64] | 옵션 해석·모드 분기, 헤드리스 자체시험·채점, 시나리오 파일 입출력, 콘솔 인터럽트 처리, 종료코드 |
| U12 콘솔 주 루프·화면 배치 | D-PWR-SFR-020 | ui_app.c, ui_app.h | App, 로그 링버퍼, 분할 비율, 이력 공급 상태 | 생성·소멸, app_step 1프레임 처리, 화면 배치·툴바·상태표시줄·도움말·단축키, PPM 캡처 |
| U13 운용 제어 패널 | D-PWR-SFR-021 | ui_app.c | App::cfg, App::env, cfg_dirty, 표적 주입 정적 변수 | 6개 제어 탭(RF·DSP·CFAR·Track·Scene·View)과 엔진 반영 |
| U14 표적정보 보고 패널 | D-PWR-SFR-022 | ui_app.c | UI_TableState×4, ver_rows, PWR_Scorer | 보고 탭 5종(Tracks·Plots·Verify·Targets·Log), 판독창 |
| U15 신호 영상 전시 화면 | D-PWR-SFR-023 | ui_app.c | UI_Axes×4, rti_view, 색범위 | R-D 맵, A-scope, RTI 폭포, 도플러 스펙트럼 |
#### 4.1.9.1 U11 명령행 처리 CSU(D-PWR-SFR-019)
##### 4.1.9.1.1 설계 제한사항
U11 CSU는 명령행 해석과 분기를 분리하는 2단계 구조를 따른다. 해석 루프는 각 옵션이 요청한 내용만 지역 변수(`do_selftest`, `score_secs`, `scenario`, `save_path`, `load_path`, `capture_frames`, `capture_path`)에 기록하고, 분기는 루프가 끝난 뒤 고정 우선순위로 수행한다. 근거는 `--score`가 `--scenario`를 참조하는 경우처럼 한 옵션의 의미가 다른 옵션에 의존할 때 입력 순서와 무관하게 같은 결과를 얻기 위함이다. 정보 출력성 옵션(`--help`, `-h`, `--version`, `--list-scenarios`)만 해석 도중 즉시 처리한다.
헤드리스 모드(`--selftest`, `--score`, `--save-scenario`)는 창과 렌더러를 만들지 않고, 엔진을 작업자 스레드 없이(`worker_thread = 0`) 생성하여 호출 스레드에서 `pwr_engine_step()`으로 진행시킨다. 채점 엔진은 `deterministic = 1`로 생성한다. 채점은 콘솔 Verify 탭과 동일한 라이브러리 채점기(`PWR_Scorer`, C81 CSU)를 사용하므로 화면, 배치 실행, 자체시험이 같은 수치를 산출한다. 이로써 시나리오 수락 기준을 화면이 아닌 기계 판정으로 확인할 수 있다.
채점 합격 기준은 회귀를 검출할 수 있는 가장 약한 기준, 즉 "확정될 만큼 오래 활동한 모든 표적은 적어도 한 번 트랙에 잡혀야 한다"로 의도적으로 한정한다. 활동시간이 확정 유예시간 `SCORE_CONFIRM_GRACE_S`(12.0 s, 약 3스캔과 여유)를 넘었는데 한 번도 추적되지 않은 표적만 실패로 센다. 완전도 하한, RMS 상한, 허위 트랙 허용치 같은 엄격한 기준은 이름 붙은 기준선과 함께 관리할 대상이므로 코드에 고정하지 않는다. 단 트랙 개시 억제 반경(`cfg.tracker.init_inhibit_m`) 안에 있는 두 표적은 설계상 트랙 수준에서 분리할 수 없으므로, 추적된 이웃이 있으면 "merged into a neighbour inside the inhibit radius"로 보고하고 실패에서 제외한다(시나리오 4의 거리 근접 쌍이 이에 해당).
시나리오 파일 입출력(D-PWR-IEIR-002)은 콘솔이 담당한다. 라이브러리는 텍스트와 구조체 사이의 변환(`pwr_engine_scenario_save()`, `pwr_engine_scenario_load()`)만 제공하고 파일을 열지 않으므로, `read_text_file()`이 파일 전체를 이진 모드로 읽어 NUL 종료 버퍼로 넘기고 `write_text_file()`이 이진 모드로 기록한다. 직렬화 길이는 버퍼 없이 한 번 호출하여 필요 길이를 얻은 뒤 할당한다. 파일 내용은 신뢰하지 않는 입력으로 취급되어 엔진이 한계 처리·검증 후 적용하며, 실패 시 엔진은 변경되지 않는다.
콘솔 인터럽트 처리기는 라이브러리가 아닌 콘솔에 둔다. 라이브러리가 시그널 처리기를 설치하면 이를 링크하는 응용의 처리기를 빼앗기 때문이다. 처리기는 시그널 문맥에서 안전한 유일한 동작인 플래그 설정만 수행하고, 주 루프가 정상 종료 경로로 빠져나가 작업자 스레드를 합류시키고 버퍼를 해제한다. 이는 `--capture` 도중 중단되었을 때 반쯤 쓰인 영상이 남는 것을 막기 위함이다. POSIX에서는 `SA_RESTART`를 지정하지 않아 플랫폼 계층의 차단 읽기가 `EINTR`로 복귀하여 같은 반복에서 플래그를 확인하게 한다.
기동 불가 사유는 모두 `fatal()`로 표준오류에 쓰며 Windows에서는 메시지 상자로도 표시한다. 탐색기나 빌드 스크립트의 `start`로 실행되면 콘솔 서브시스템 창이 프로세스 종료와 동시에 닫혀 오류 줄을 읽을 수 없고, 사용자는 "화면이 뜨지 않음"을 정지와 구별할 수 없기 때문이다.
표: U11 CSU 명령행 옵션 {w=24,48,28}
| 옵션 | 동작 | 비고 |
|---|---|---|
| --selftest [quick] | 엔진 내장 자체시험 전체(pwr_self_test()) 또는 빠른 시험(pwr_self_test_quick()) 실행, 보고서와 "result: PASS/FAIL" 출력 | 다른 모든 옵션보다 우선 |
| --score [SECS] | 창 없이 시나리오를 SECS 초(기본 30 s, 양수일 때만 인자 소비) 진행하며 채점. --scenario가 있으면 그 시나리오만, 없으면 전체 | --load-scenario가 있으면 파일 내용을 채점 |
| --scenario N | 기동 시 내장 시나리오 N 적재 | 대화형에서 무효 번호는 무시 |
| --save-scenario F | 적재된 시나리오(기본 설정, --scenario, --load-scenario 반영)를 텍스트 파일 F로 저장하고 종료 | 창 생성 안 함 |
| --load-scenario F | 시나리오 파일 F를 읽어 기동 시 적용 | 읽기 실패 시 종료코드 7 |
| --capture N FILE | N프레임(N<1이면 1)을 그린 뒤 프레임버퍼를 이진 PPM으로 FILE에 기록하고 종료 | 창을 생성함 |
| --list-scenarios | 시나리오 번호·이름 표 출력 | 즉시 종료 |
| --version | 엔진 판 문자열과 ABI 판 출력 | 즉시 종료 |
| --help, -h | 사용법 출력 | 즉시 종료 |
표: U11 CSU 종료코드 {w=12,88}
| 코드 | 의미 |
|---|---|
| 0 | 정상 종료(대화형 종료·중단 포함), 자체시험·채점 합격, 저장·캡처 성공, 정보 출력 옵션 |
| 1 | 자체시험 또는 채점 불합격, 저장용 엔진 생성 실패 |
| 2 | 미인식 옵션·인자 부족, 존재하지 않는 시나리오 번호의 채점 |
| 3 | PWRadarCore ABI 판 불일치(빌드 시 PWR_ABI_VERSION 7과 적재된 DLL의 pwr_abi_version() 값이 다름) |
| 4 | 콘솔 초기화 실패(창 또는 엔진 생성 실패) |
| 5 | --capture의 PPM 기록 실패 |
| 6 | --capture가 요청 프레임 수를 채우기 전에 중단됨(파일 미기록) |
| 7 | 시나리오 파일 읽기 실패 또는 시나리오 적용(검증) 실패 |
| 8 | --save-scenario의 파일 쓰기 실패 |
CTest 연동: 최상위 `CMakeLists.txt`는 `core_selftest`(`PWRadarUI --selftest`, 제한시간 180 s)와 `scenario_score`(`PWRadarUI --score 30`, 제한시간 600 s) 두 시험을 등록하고 둘 다 `PASS_REGULAR_EXPRESSION "result: PASS"`로 판정한다. 따라서 표준출력의 마지막 판정 줄이 시험자동화 인터페이스(D-PWR-IEIR-004)의 핵심 출력이며, 종료코드는 스크립트용으로 같은 판정을 중복 제공한다. 기준선 v1.0.0 실측(MSVC 19.44 x64 Release)에서 전체 자체시험은 21/21 합격(약 45 s), `--score 30`은 9개 시나리오·26개 표적 실패 0건으로 합격(약 141 s)하였다.
○ 입력 데이터: `argc`/`argv`, 시나리오 파일 텍스트, 엔진이 제공하는 시나리오 이름 표·채점 결과·통계.
○ 출력 데이터: 표준출력(자체시험 보고서, 채점 표, 판정 줄), 표준오류(오류문), 시나리오 파일, 종료코드.
○ 지역 데이터: `g_interrupted`(정적), 해석 결과 지역 변수, 채점 함수의 진실 위치 사본(`truth[PWR_MAX_SIM_TARGETS]`, 64개).
알려진 제한사항(기준선 v1.0.0)
○ 빠른 자체시험 안내문 불일치: 사용법 문구(main.c:128-130)와 공개 헤더 주석(pwr_api.h:295)은 "four cases"를 건너뛴다고 적고 있으나 실제로는 T11, T12, T13, T18, T20 다섯 건을 제외한다. 영향은 문서상의 혼동이며, 권고 조치는 문구를 "five cases"로 정정하는 것이다.
○ 캡처 중 창 닫힘 처리: `--capture` 반복(main.c:565-566)은 창이 닫혀 `app_step()`이 0을 반환해도 중단(`g_interrupted`)이 아니면 요청 프레임 수 미달 상태로 PPM을 기록하고 종료코드 0을 반환한다(main.c:570-581). 회귀 비교가 의도와 다른 영상을 수용할 수 있으므로, `n < capture_frames`이면 사유와 무관하게 기록하지 않고 6을 반환하도록 권고한다.
○ 부분 시나리오 파일의 기반 상태 불일치: 엔진은 파일에 없는 키를 현재 값으로 유지한다(pwr_api.h:222-225). 그런데 `--score`는 파일을 항상 시나리오 0 위에 적용하고 `--scenario`를 무시하며(main.c:279-283, 383), 대화형·캡처 모드는 `--scenario N` 또는 기본 시나리오 3 위에 적용하고(ui_app.c:210-211, main.c:538-546), `--save-scenario`는 기본 설정 또는 `--scenario N` 위에 적용한다(main.c:232-242). 같은 부분 파일이 모드에 따라 다른 상황으로 해석되므로, 기반 시나리오를 명시적으로 통일(예: 파일 적용 전 항상 같은 기반 적재)할 것을 권고한다.
○ Win32 콘솔 제어 사건: 처리기(main.c:55-69)는 `CTRL_CLOSE_EVENT`·`CTRL_LOGOFF_EVENT`·`CTRL_SHUTDOWN_EVENT`에서도 플래그만 세우고 즉시 `TRUE`를 반환한다. Win32 규약상 이 사건들은 처리기가 복귀하면 운영체제가 프로세스를 종료하므로 주 루프의 정상 종료 경로가 완료된다는 보장이 없고, user32·gdi32를 링크한 콘솔 프로그램(CMakeLists.txt:150)에는 로그오프·시스템 종료 사건이 전달되지 않는다. Ctrl+C·Ctrl+Break는 의도대로 동작한다. 권고 조치는 닫기 사건에서 처리기가 주 루프의 종료 완료를 제한시간 동안 기다리도록 하는 것이다.
○ 헤드리스 모드의 ABI 검사 생략: ABI 판 검사(main.c:519-528)는 창을 만드는 경로에서만 수행되므로 `--selftest`·`--score`·`--save-scenario`는 판이 다른 DLL로도 실행된다. 시험 게이트는 같은 빌드의 산출물로 실행되므로 실사용 영향은 작으나, 검사를 분기 이전으로 옮길 것을 권고한다.
표: U11 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 옵션 문자열은 대소문자를 구분하며, 수치 인자는 atoi()/atof()로 해석한다(--scenario N, --score SECS는 양수일 때만 소비, --capture N은 1 미만이면 1).<br>○ 시나리오 파일은 크기 제한 없는 텍스트이며 엔진이 한계 처리·검증한다.<br>○ 대화형·캡처 모드는 창 시스템(D-PWR-IEIR-005)이 사용 가능해야 하고, 적재된 PWRadarCore의 ABI 판이 7이어야 한다. |
| 오류, 예외처리 | ○ 앞의 종료코드 표에 따라 0~8을 반환한다.<br>○ 기동 불가 사유는 fatal()로 표준오류와 Windows 메시지 상자에 동시 통보한다.<br>○ 대화형 모드의 무효 시나리오 번호는 무시하고 기본 시나리오로 기동한다.<br>○ 캡처가 중단되면 불완전한 영상을 남기지 않기 위해 파일을 기록하지 않는다. |
| 입력에 대한 응답 및 응답시간 | ○ 정보 출력 옵션은 즉시 응답한다.<br>○ 전체 자체시험 약 45 s(실측, 21/21), 빠른 자체시험은 헤더 주석 기준 약 1 s, --score 30은 9개 시나리오 약 141 s(실측)이다.<br>○ 중단 요청은 주 루프의 다음 반복 경계(최대 1 UI 프레임)에서 인지된다. |
| 메모리 사용 | ○ 스택: 자체시험 보고서 4096 B, 오류문 512 B, fatal 문구 1024 B, 채점용 진실 사본 64개와 PWR_Scorer.<br>○ 힙: 시나리오 파일 텍스트(파일 크기+1 B), 직렬화 버퍼(필요 길이+1 B) — 사용 직후 해제.<br>○ 채점은 시나리오마다 엔진을 생성·소멸하므로 동시에 1개 엔진만 존재한다. |
| 데이터 전송방법 | ○ PWRC 공개 API 직접 호출(D-PWR-IEIR-001).<br>○ 파일: fopen("rb"/"wb") 전체 읽기·쓰기(D-PWR-IEIR-002).<br>○ 표준출력·표준오류 텍스트와 프로세스 종료코드(D-PWR-IEIR-004). |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트는 없다.<br>○ 비동기 사건: Windows 콘솔 제어 사건(Ctrl+C, Ctrl+Break, 창 닫기, 로그오프, 시스템 종료), POSIX 시그널(SIGINT, SIGTERM, SIGHUP). 처리기는 g_interrupted = 1만 수행한다.<br>○ 처리기는 대화형·캡처 모드에서만 설치되며, 헤드리스 모드에서는 운영체제 기본 동작(즉시 종료)을 따른다. |
##### 4.1.9.1.2 함수설명
표: U11 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | static volatile sig_atomic_t | g_interrupted | 중단 요청 플래그(처리기가 1로 설정) |
| ^^ | #define (double) | SCORE_CONFIRM_GRACE_S | 채점 확정 유예시간 12.0 s |
| ^^ | App | app (main 지역) | 콘솔 객체(U12 CSU가 관리) |
| ^^ | int, double, const char* | do_selftest, score_secs, scenario, capture_frames, save_path, load_path, capture_path | 해석된 명령행 요청 |
| ^^ | char* | scenario_text | --load-scenario 파일 내용(힙) |
| 함수 | static BOOL WINAPI | on_console_ctrl() | Win32 콘솔 제어 사건 처리(플래그 설정) |
| ^^ | static void | on_signal() | POSIX 시그널 처리(플래그 설정) |
| ^^ | static void | install_interrupt_handlers() | 플랫폼별 중단 처리기 설치 |
| ^^ | static void | fatal() | 기동 실패 사유를 표준오류·메시지 상자로 통보 |
| ^^ | static void | print_usage() | 사용법 출력 |
| ^^ | static int | run_selftest() | 자체시험 실행·보고서 출력·판정 |
| ^^ | static char* | read_text_file() | 파일 전체를 NUL 종료 버퍼로 읽기 |
| ^^ | static int | write_text_file() | 텍스트를 파일로 쓰기(쓰기·닫기 검사) |
| ^^ | static int | run_save() | 시나리오를 텍스트 파일로 저장 |
| ^^ | static int | score_scenario() | 시나리오 1개 헤드리스 채점, 실패 표적 수 반환 |
| ^^ | static int | run_score() | 채점 대상 선택·합산·판정 출력 |
| ^^ | int | main() | 진입점, 명령행 해석·모드 분기 |
###### 4.1.9.1.2.1 main()
표: main() 함수 내역 {kv w=16,84}
| 기능 | 명령행을 해석하여 실행 모드를 선택하고 해당 경로를 수행한 뒤 종료코드를 반환 |
| 모함수명 | 없음(C 실행환경이 호출) |
| 소스파일명 | PWRadarUI/src/main.c |
| 입 력 | int argc, char** argv |
| 출 력 | int 종료코드(0~8, 앞의 종료코드 표) |
| 처 리 | 1 argv[1]부터 순회하며 옵션을 해석한다.<br>  1.1 --help/-h는 사용법, --version은 판 정보, --list-scenarios는 시나리오 표를 출력하고 0을 반환한다.<br>  1.2 --selftest(다음 인자가 quick이면 빠른 시험), --score, --save-scenario, --load-scenario, --scenario, --capture는 요청만 기록한다.<br>  1.3 그 밖의 인자 또는 인자가 부족한 옵션은 오류문과 사용법을 출력하고 2를 반환한다.<br>2 자체시험 요청이 있으면 run_selftest()의 결과를 반환한다.<br>3 --load-scenario가 있으면 read_text_file()로 읽고, 실패 시 fatal() 후 7을 반환한다.<br>4 --save-scenario가 있으면 run_save(), --score가 있으면 run_score()를 수행하고 텍스트를 해제한 뒤 그 결과를 반환한다.<br>5 pwr_abi_version()이 PWR_ABI_VERSION과 다르면 fatal() 후 3을 반환한다.<br>6 install_interrupt_handlers()를 호출하고, app_create()가 실패하면 fatal() 후 4를 반환한다.<br>7 유효한 --scenario N이면 적재하고 app.scenario = N으로 둔다. 시나리오 텍스트가 있으면 pwr_engine_scenario_load()로 적용하고, 실패 시 app_destroy() 후 7을 반환하며, 성공 시 app.scenario = −1로 두고 cfg·dm·env를 엔진에서 다시 읽는다.<br>8 캡처 요청이면 중단되지 않고 app_step()이 1인 동안 최대 N회 반복한다.<br>  8.1 중단되어 N회에 못 미치면 파일을 쓰지 않고 app_destroy() 후 6을 반환한다.<br>  8.2 그 외에는 app_write_ppm()으로 기록하고 결과를 출력한 뒤 0(성공) 또는 5(실패)를 반환한다.<br>9 대화형이면 g_interrupted == 0이고 app_step()이 1인 동안 반복하고, 중단이었으면 안내문을 출력한 뒤 app_destroy() 후 0을 반환한다. |
###### 4.1.9.1.2.2 score_scenario()
표: score_scenario() 함수 내역 {kv w=16,84}
| 기능 | 시나리오 1개를 창 없이 지정 모의시간만큼 진행하며 진실 대비 트랙을 채점하고 실패 표적 수를 반환 |
| 모함수명 | run_score() |
| 소스파일명 | PWRadarUI/src/main.c |
| 입 력 | uint32_t index(시나리오 번호), const char* text(시나리오 파일 텍스트, NULL 가능), double seconds(모의시간 s), int* out_checked(채점 표적 수 누적) |
| 출 력 | int 실패 표적 수(엔진 생성·파일 적용 실패 시 1), *out_checked 증가 |
| 처 리 | 1 pwr_config_default() 후 worker_thread = 0, deterministic = 1로 엔진을 생성한다(실패 시 1 반환).<br>2 index 시나리오를 적재하고, text가 있으면 pwr_engine_scenario_load()로 적용한다(실패 시 오류 출력·엔진 소멸 후 1 반환).<br>3 설정·파생값을 읽고 pwr_scorer_init(&sc, 0.0)으로 기본 짝짓기 게이트의 채점기를 초기화한다.<br>4 n_cpi = seconds ÷ cpi_duration_s 회 반복한다.<br>  4.1 pwr_engine_step(eng, 1) 후 프레임을 획득하여 pwr_scorer_update()에 넣는다(획득 실패 시 건너뜀).<br>  4.2 최신 진실 위치(최대 64개)를 사본으로 보관하고 프레임을 해제한다.<br>5 통계(경과시간, CPI 수, 플롯 수, 트랙 생성·삭제, 누락 플롯, 허위·중복 트랙)를 출력한다.<br>6 truth_id ≠ 0이고 활동시간 > 0인 각 채점 슬롯을 검사한다.<br>  6.1 first_track_s ≥ 0이면 활동시간, 완전도, TTT(first_track_s − first_seen_s), RMS 오차를 출력한다.<br>  6.2 아니면 마지막 위치 기준 init_inhibit_m 이내의 활성 이웃 중 추적된 표적이 있는지 검사하여 병합 또는 "NEVER TRACKED"로 출력한다.<br>  6.3 병합이 아니고 활동시간 > SCORE_CONFIRM_GRACE_S이면 실패 수를 1 증가시킨다.<br>7 엔진을 소멸하고 실패 수를 반환한다. |
병합 판정은 다음 조건을 만족하는 이웃 진실 표적 b가 존재하는지로 결정한다.
$$ √((x_b − x_a)² + (y_b − y_a)²) ≤ init_inhibit_m  ∧  enabled_b ≠ 0  ∧  first_track_s(b) ≥ 0
###### 4.1.9.1.2.3 run_score()
표: run_score() 함수 내역 {kv w=16,84}
| 기능 | 채점 대상 시나리오를 선택하여 score_scenario()를 수행하고 실패 합계로 합격 여부를 판정·출력 |
| 모함수명 | main() |
| 소스파일명 | PWRadarUI/src/main.c |
| 입 력 | int scenario(−1이면 전체), double seconds, const char* text(NULL 가능) |
| 출 력 | int 0(PASS), 1(FAIL), 2(존재하지 않는 시나리오) |
| 처 리 | 1 엔진 판 문자열과 ABI 판을 출력한다.<br>2 text가 있으면 score_scenario(0, text, …)만 수행한다.<br>3 scenario ≥ 0이면 pwr_scenario_name()으로 존재를 확인하여 없으면 오류 출력 후 2를 반환하고, 있으면 그 시나리오만 채점한다.<br>4 그 밖에는 pwr_scenario_name(k)가 NULL이 될 때까지 모든 시나리오를 채점하여 실패 수를 합산한다.<br>5 "N target(s) scored, M failure(s)"와 "result: PASS" 또는 "result: FAIL"을 출력하고 실패가 0이면 0, 아니면 1을 반환한다. |
###### 4.1.9.1.2.4 run_save()
표: run_save() 함수 내역 {kv w=16,84}
| 기능 | 내장 시나리오 또는 읽어 들인 시나리오 파일을 적용한 엔진 상태를 편집 가능한 텍스트 파일로 저장 |
| 모함수명 | main() |
| 소스파일명 | PWRadarUI/src/main.c |
| 입 력 | int scenario(−1이면 미지정), const char* text(NULL 가능), const char* path(출력 파일) |
| 출 력 | int 0(성공), 1(엔진 생성 실패), 7(텍스트 적용 실패), 8(파일 쓰기 실패) |
| 처 리 | 1 기본 설정에 worker_thread = 0을 지정하여 엔진을 생성한다(실패 시 1).<br>2 scenario가 유효하면 pwr_engine_load_scenario()로 적재한다.<br>3 text가 있으면 pwr_engine_scenario_load()로 적용하고, 실패 시 오류문 출력·엔진 소멸 후 7을 반환한다.<br>4 pwr_engine_scenario_save(eng, NULL, 0, &need)로 필요 길이를 얻고 need+1 바이트를 할당하여 직렬화한다.<br>5 write_text_file()로 기록하고 버퍼 해제·엔진 소멸 후, 실패면 8, 성공이면 "wrote F (need bytes)"를 출력하고 0을 반환한다. |
###### 4.1.9.1.2.5 install_interrupt_handlers()
표: install_interrupt_handlers() 함수 내역 {kv w=16,84}
| 기능 | 플랫폼별 비동기 중단 처리기를 설치하여 중단 요청을 g_interrupted 플래그로 변환 |
| 모함수명 | main() |
| 소스파일명 | PWRadarUI/src/main.c |
| 입 력 | 없음 |
| 출 력 | 없음(void) — 운영체제에 처리기 등록 |
| 처 리 | 1 Windows이면 SetConsoleCtrlHandler(on_console_ctrl, TRUE)를 호출한다.<br>  1.1 on_console_ctrl()은 CTRL_C, CTRL_BREAK, CTRL_CLOSE, CTRL_LOGOFF, CTRL_SHUTDOWN 사건에 g_interrupted = 1로 두고 TRUE를, 그 밖의 사건에 FALSE를 반환한다.<br>2 POSIX이면 sa_handler = on_signal, 빈 마스크, sa_flags = 0(SA_RESTART 미지정)으로 SIGINT, SIGTERM, SIGHUP에 sigaction()을 설치한다.<br>  2.1 on_signal()은 g_interrupted = 1만 수행한다.<br>3 등록 실패는 무시한다(반환값 void 형변환). |
#### 4.1.9.2 U12 콘솔 주 루프·화면 배치 CSU(D-PWR-SFR-020)
##### 4.1.9.2.1 설계 제한사항
U12 CSU는 즉시모드 GUI 구조를 채택한다. 위젯 트리나 보존 상태 없이 매 프레임 `app_step()`이 화면 전체를 처음부터 다시 그리고, 위젯 함수의 반환값으로 조작을 감지한다. 근거는 엔진이 매 CPI 새 프레임을 게시하므로 대부분의 화면이 어차피 매 프레임 바뀌고, 화면 상태와 엔진 상태의 불일치가 구조적으로 생길 수 없기 때문이다. 이에 따라 `App::need_redraw` 필드는 설정만 되고 판독되지 않는다(ui_app.h:51).
설정 변경은 두 단계로 반영한다. 위젯은 지역 사본 `App::cfg`만 고치고 `cfg_dirty`를 세우며, 프레임 표시 후 눌린 위젯과 편집 중인 입력란이 모두 없을 때 `pwr_engine_reconfigure()`를 한 번 호출한다. 근거는 슬라이더를 끄는 동안 화소마다 재구성(버퍼 재할당 포함)이 일어나는 것을 막고, 거부된 설정을 엔진을 반쯤 바꾼 상태로 남기지 않고 보고할 수 있게 하기 위함이다. 재구성이 거부되면 엔진 값으로 사본을 원복한다.
빠른 자체시험은 `app_create()`가 아닌 두 번째 `app_step()`에서 실행한다. 창이 생성되었으나 한 번도 칠해지지 않은 상태로 시험 시간(최적화 빌드 약 1 s, 비최적화 빌드는 수 분, 소스 주석 기준)을 보내면 검은 사각형이 남아 정지와 구별되지 않기 때문이다. 통계적 시험 다섯 건은 게이트(`--selftest`, CTest)에 속하므로 기동 경로에서는 빠른 시험만 수행한다.
단일 단계 진행은 대기열 방식이다. STEP·"+1 SCAN"·단축키 S·A는 `step_pending`에 CPI 수를 더하기만 하고, `app_step()`이 측정된 CPI 처리시간(`stats.t_total_ms`, 하한 0.1 ms)으로 약 20 ms에 해당하는 CPI 수를 1~32로 제한하여 처리한다. 한 스캔(수백 CPI)을 한 번에 처리하면 콘솔이 수 초 동안 멈추기 때문이다. 엔진이 RUNNING으로 바뀌면 대기분은 폐기한다. 1스캔 분량은 `scan_period_s ÷ cpi_duration_s`이며 안테나가 정지(주사율 0)한 경우 32 CPI로 한다.
화면 배치 규칙은 아래 표와 같다. 경계는 모두 분할바(폭 6 화소)이며 비율은 `App`에 보존된다. 화면 크기 상수는 `ui_theme.h`(툴바 38, 상태표시줄 24, 여백 8, 간격 6, 분할바 6 화소)를 따른다.
표: U12 CSU 화면 배치 규칙 {w=18,46,36}
| 영역 | 크기·위치 규칙 | 분할바·한계 |
|---|---|---|
| 툴바(U-0001) | 상단, 높이 38 px, 창 폭 전체 | 없음 |
| 상태표시줄(U-0015) | 하단, 높이 24 px, 창 폭 전체 | 없음 |
| 좌측 제어패널(U-0002~0007) | 폭 = W × f_left(기본 0.185), 최소 220 px. 상단 24 px 탭 띠(RF·DSP·CFAR·Track·Scene·View), 본문은 여백 8 px 들여 클리핑 | sp.left, 0.12~0.35 |
| 우측 보고 패널(U-0013, U-0014) | 폭 = W × f_right(기본 0.235), 최소 260 px. 좌·우 패널 합 + 320 px가 W를 넘으면 W − 좌측 − 320(최소 200 px) | sp.right, 0.15~0.40(알려진 제한사항 1) |
| 중앙 2×2 플롯 | 좌·우 패널과 분할바 2개를 뺀 나머지. 열 경계 = 폭 × f_centre_v(기본 0.50, 양쪽 최소 200 px), 행 경계 = 높이 × f_centre_h(기본 0.56, 상하 최소 140 px). 좌상 PPI, 우상 R-D 맵, 좌하 A-scope, 우하 RTI/스펙트럼(22 px 탭 띠) | sp.cv·sp.ch, 0.20~0.80 |
| 우측 상하 분할 | 보고 탭 높이 = 높이 × f_right_h(기본 0.62), 상하 최소 150 px, 아래는 판독창 | sp.rh, 0.25~0.85 |
| 도움말 덮개(U-0008) | 전 화면 반투명 흑색(α 120) 위 가운데 폭 520 px 상자, 31줄 | F1·?·Esc로 개폐 |
툴바는 왼쪽부터 RUN/PAUSE(74 px, 상태에 따라 전환), STEP(58 px), +1 SCAN(66 px), RESET(60 px), 시나리오 콤보(250 px), 재생 속도 슬라이더(250 px, 0.05~8.0배, 로그 눈금, `pwr_engine_set_time_scale()` 즉시 호출), 운용 상태 표시등(RUNNING 녹색, PAUSED·STOPPED 주황, FAULT 빨강)과 처리량 문자열("CPI n scan n x CPI/s load x UI x fps", 부하율 1.05 초과 시 경고색), 오른쪽 끝 도움말 토글(?)로 구성된다. 시나리오 콤보 변경과 RESET은 표시 이력·채점을 함께 초기화한다.
상태표시줄 왼쪽은 PPI 위에 커서가 있으면 커서 거리·방위, 스펙트럼 게이트 번호, 거리빈 간격, 측정 잡음바닥을, 아니면 거리빈·도플러빈 수와 간격, CPI·스캔 주기, 현재 플롯 수, 확정/활성 트랙 수를 고정폭 글꼴로 표시한다. 오른쪽에는 "F1 help"와 함께 설정 거부 오류문(경보색) 또는 "ready"를 표시한다.
표: U12 CSU 단축키(U-0008) {w=18,82}
| 키 | 동작 |
|---|---|
| Space | RUNNING이면 pwr_engine_pause(), 아니면 pwr_engine_start() |
| S | 일시정지 후 단계 대기열 1 CPI 추가 |
| A | 일시정지 후 단계 대기열에 1스캔 분량 추가 |
| R | pwr_engine_reset() 후 표시 이력·채점 초기화 |
| T | 진실 표적 중첩 표시 토글 |
| G | 공분산 타원 표시 토글 |
| H | 트랙 경로와 플롯 이력 표시를 함께 토글 |
| 1~6 | 제어패널 탭 RF, DSP, CFAR, Track, Scene, View 선택 |
| F1, / | 도움말 덮개 토글 |
| Esc | 도움말 덮개 닫기 |
※ 입력란이 편집 중(ui.edit_id ≠ 0)이면 문자 입력이 단축키로 해석되지 않도록 단축키 전체를 무시한다.
진단 로그는 `APP_LOG_LINES`(64)줄 × `APP_LOG_CAP`(140)자의 고정 링버퍼이며, 가득 차면 가장 오래된 줄을 덮어쓴다. 엔진 로그는 INFO 이상만 받으며(`pwr_engine_set_log()`), 수준에 따라 "[TRACE]"~"[ERROR]" 태그를 붙이고 범위 밖 수준은 INFO로 취급한다. 표시 이력은 프레임 순번(`frame.sequence`)이 바뀐 경우에만 공급하여 같은 프레임의 중복 누적을 막고, 시나리오 시간이 역행하면(엔진이 리셋된 경우) 콘솔이 소유한 이력을 비운다. 경로 점은 25 m 미만 이동 시 병합하고, 플롯 위치는 거리·방위로부터 동-북 좌표(x = R·sin θ, y = R·cos θ)로 변환하여 보존한다.
화면 캡처(D-PWR-IEIR-003)는 이진 PPM(P6) 형식이며 화상 라이브러리 없이 회귀 영상을 만들기 위해 선택하였다. 파일은 대상 경로에 ".tmp"를 붙인 형제 임시파일에 먼저 기록하고 모든 `fwrite()`와 `fclose()` 결과를 검사한 뒤, 기존 파일을 지우고 `rename()`한다. 부분 기록 파일은 유효해 보이는 머리부를 가지므로 회귀 검사에 없는 파일보다 해롭기 때문이다. 기존 파일 삭제와 이름 변경 사이의 짧은 공백은 ISO C 범위에 머물기 위한 대가로 수용한다.
```
P6
<폭> <높이>
255
<R G B 각 1바이트 × 폭 × 높이, 맨 위 행부터, 패딩 없음>
```
알려진 제한사항(기준선 v1.0.0)
○ (CSU_MAP 결함 4) 오른쪽 분할바 고정: 오른쪽 패널은 분할바를 왼쪽으로 끌 때 넓어지므로 `app_step()`은 전체 폭에 음수 `-W`를 넘겨 끌기 방향을 뒤집으려 한다(ui_app.c:2236-2240). 그러나 `ui_splitter_v()`는 `total_px > 1`일 때만 비율을 갱신하므로(ui_widget.c:961) 음수 범위에서는 끌기가 항상 무시된다. 영향은 우측 보고 패널 폭이 기본 23.5%(최소 260 px)로 고정되어 넓은 표를 펼칠 수 없는 것이다. 권고 조치는 분할바 함수가 부호 있는 범위를 허용하도록 조건을 `total_px != 0`과 절대값 검사로 바꾸거나, 응용에서 양수 W를 넘기고 결과 비율을 반전하여 쓰는 것이다.
○ 로그 링버퍼 비동기화: `app_core_log()`/`app_logf()`(ui_app.c:37-54)는 잠금 없이 `log[]`, `log_head`, `log_count`를 갱신한다. RF 탭의 주사율 변경이 작업자 스레드의 CPI 경계에서 반영되면 `pwr_engine_apply_pending_locked()`가 `pwr_engine_check_dwell()`을 거쳐 경고 로그를 내므로(pwr_engine.c:819-828, 410), 로그 콜백(D-PWR-IEIR-010)이 작업자 스레드에서 호출되어 UI 스레드의 기록·Log 탭 판독과 경쟁할 수 있다. 영향은 로그 줄 손상 또는 계수 불일치이며, 권고 조치는 링버퍼를 뮤텍스로 보호하거나 콜백에서 잠금 있는 대기열에 넣고 UI 스레드에서 옮겨 쓰는 것이다.
○ 도움말 문구 오류: 도움말은 "Ctrl + wheel zoom the x axis only", "Shift + wheel zoom the y axis only"로 안내하나(ui_app.c:1879-1880), 구현은 Ctrl이면 y축만, Shift이면 x축만 확대한다(ui_plot.c:351-353). 문구를 구현에 맞게 정정할 것을 권고한다.
○ '/' 단축키 미동작: `app_hotkeys()`는 '/'로도 도움말을 토글하지만(ui_app.c:2026), Win32·X11 키 변환표(ui_platform_win32.c:120-152, ui_platform_x11.c:116-151)가 '/'를 변환하지 않아 이 키는 전달되지 않는다. 도움말은 F1과 툴바 ?로 사용할 수 있다.
표: U12 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ app_create() 성공 후의 App, 플랫폼 이벤트(마우스·휠·키·문자·종료).<br>○ 엔진 최신 프레임(획득 성공 시)과 통계·파생값.<br>○ 창 크기 8×8 화소 이상일 때만 그리기를 수행한다. |
| 오류, 예외처리 | ○ 창 닫기 이벤트: running = 0, 즉시 0 반환.<br>○ 최소화(8 화소 미만): 20 ms 대기 후 1 반환.<br>○ 프레임 없음: pwr_engine_get_stats()로 통계만 갱신하고 각 전시는 축·배경만 그린다.<br>○ 재구성 거부: cfg_err 보관·표시, [WARN ] 로그, get_config로 사본 원복.<br>○ PPM 기록 실패: 임시파일 삭제 후 0 반환. |
| 입력에 대한 응답 및 응답시간 | ○ 조작은 다음 UI 프레임에 반영되며 목표 주기는 1/60 s(약 16.7 ms)이다.<br>○ 단계 진행은 프레임당 약 20 ms 예산(최대 32 CPI)으로 분할된다.<br>○ 지연 재구성은 마우스를 놓은 프레임의 표시 직후 수행된다.<br>○ 빠른 자체시험은 두 번째 프레임에서 동기 수행되며 그동안 화면 갱신이 멈춘다. |
| 메모리 사용 | ○ App 내장: 로그 64×140 B(8,960 B), 자체시험 보고서 2,048 B, 설정 오류문 256 B, 엔진 설정·통계·프레임 머리부 사본.<br>○ 프레임 자료는 엔진 버퍼를 참조하며 사본을 만들지 않는다.<br>○ PPM 캡처: 임시 경로(경로 길이+5 B), 행 버퍼(폭×3 B) 일시 할당. |
| 데이터 전송방법 | ○ 엔진 API 호출(D-PWR-IEIR-001), 프레임 획득·해제(D-PWR-IEIR-008), 로그 콜백(D-PWR-IEIR-010).<br>○ 플랫폼 계층 이벤트 폴링·화면 표시(D-PWR-IEIR-005, D-PWR-IEIR-011), 즉시모드 GUI 문맥(D-PWR-IEIR-012).<br>○ PPM 파일 기록(D-PWR-IEIR-003). |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트는 없다.<br>○ U11 CSU의 중단 플래그는 app_step() 반복 경계에서 main()이 확인한다.<br>○ 엔진 로그 콜백은 작업자 스레드에서 비동기로 호출될 수 있다(알려진 제한사항 2). |
##### 4.1.9.2.2 함수설명
표: U12 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | UI_Platform*, UI_Context | a->plat, a->ui | 창 핸들, 즉시모드 GUI 문맥 |
| ^^ | int | a->running, a->need_redraw | 실행 여부, 재그리기 요청(미판독) |
| ^^ | PWR_Engine* | a->eng | 엔진 핸들 |
| ^^ | PWR_Frame, int | a->frame, a->have_frame | 보유 프레임과 보유 여부 |
| ^^ | PWR_Stats, PWR_DerivedMetrics | a->stats, a->dm | 최신 통계·파생값 |
| ^^ | char[256] | a->cfg_err | 재구성 거부 오류문 |
| ^^ | double | a->f_left, f_right, f_centre_v, f_centre_h, f_right_h | 분할 비율(0.185/0.235/0.50/0.56/0.62) |
| ^^ | UI_PathSet, UI_PlotHistory | a->track_paths, truth_paths, plot_hist | 표시 이력(U23 CSU 자료) |
| ^^ | double, uint64_t | a->hist_retain_s, hist_last_seq, hist_last_time_s | 보존시간(300 s), 최종 공급 순번·시각 |
| ^^ | int32_t | a->step_pending, a->show_help | 단계 대기 CPI 수, 도움말 표시 |
| ^^ | char[64][140], int32_t | a->log, log_head, log_count | 진단 로그 링버퍼 |
| ^^ | double | a->fps, a->last_frame_s | 표시 프레임률(EWMA), 직전 프레임 시각 |
| ^^ | char[2048], PWR_Status, int32_t | a->selftest, selftest_status, selftest_pending | 자체시험 보고서·결과·지연 실행 플래그 |
| ^^ | int32_t | a->frames_drawn | 표시 프레임 수(1,000,000에서 포화) |
| ^^ | #define | APP_LOG_LINES, APP_LOG_CAP | 로그 줄 수 64, 줄 길이 140 |
| ^^ | enum | App_CtrlTab, App_RightTab, App_LowerRight | 탭 식별자 |
| ^^ | static const char* const | tag[5], lines[31], tabs[6], t2[2] | 로그 태그, 도움말 문구, 탭 이름 |
| 함수 | static double | app_max() | 실수 최대값 |
| ^^ | static int32_t | app_maxi() | 정수 최대값 |
| ^^ | static void | app_logf() | 형식 문자열을 로그 링버퍼에 추가 |
| ^^ | static void | app_core_log() | 엔진 로그 콜백(수준 태그 부착) |
| ^^ | static uint32_t | app_scenario_count() | 내장 시나리오 수 계산 |
| ^^ | static void | app_history_clear() | 표시 이력·채점기 초기화 |
| ^^ | static void | app_history_feed() | 새 프레임을 이력·채점기에 공급 |
| ^^ | int | app_create() | 창·엔진·전시 객체 생성 |
| ^^ | void | app_destroy() | 모든 자원 해제 |
| ^^ | static void | app_draw_toolbar() | 툴바 그리기·조작 처리 |
| ^^ | static void | app_draw_help() | 도움말 덮개 그리기 |
| ^^ | static void | app_draw_status() | 상태표시줄 그리기 |
| ^^ | static void | app_hotkeys() | 단축키 처리 |
| ^^ | int | app_write_ppm() | 프레임버퍼를 PPM으로 원자적 기록 |
| ^^ | int | app_step() | UI 1프레임 처리 |
###### 4.1.9.2.2.1 app_create()
표: app_create() 함수 내역 {kv w=16,84}
| 기능 | 창, 엔진, 전시 객체를 생성하고 초기 배치·전시 매개변수를 설정 |
| 모함수명 | main() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, char* err(실패 사유 버퍼), size_t err_cap |
| 출 력 | int 1(성공), 0(실패, err에 사유 기록) |
| 처 리 | 1 App을 0으로 채우고 ui_colormap_init()으로 컬러맵 표를 구축한다.<br>2 ABI 판이 다르면 사유를 기록하고 0을 반환한다.<br>3 ui_plat_create()로 1680×980 창을 만들고(실패 시 0) ui_ctx_init()으로 GUI 문맥을 초기화한다.<br>4 기본 설정으로 엔진을 생성하고(실패 시 창 해제 후 0), app_core_log를 INFO 수준으로 등록한 뒤 설정·파생값·환경을 읽는다.<br>5 판 정보를 로그에 남기고 selftest_pending = 1, selftest_status = PWR_STATUS_NO_DATA로 자체시험을 지연시킨다.<br>6 시나리오 3을 적재하고 환경을 다시 읽은 뒤 pwr_engine_start()로 작업자를 기동한다.<br>7 분할 비율을 기본값으로 설정한다.<br>8 PPI를 초기화하고 최대거리 = 거리빈 간격 × 거리빈 수, 비디오 이득 5 dB로 둔다.<br>9 경로 집합 2개와 플롯 이력을 초기화하여 PPI에 포인터로 빌려주고 보존시간 300 s로 둔 뒤 이력을 비운다.<br>10 A-scope(0~최대거리 km × −10~90 dB, 보조격자), R-D(0~최대거리 km × ±비모호 속도), RTI, 스펙트럼(±비모호 속도 × −10~90 dB) 축을 초기화한다.<br>11 R-D parula·RTI turbo 컬러맵, 색범위 초기값(−6/54, 6/50 dB), 자동 색범위·원시 비디오·임계값 표시, RTI 선택, 표 행높이 20 px·무선택, 스펙트럼 게이트 = 거리빈 수/2로 설정하고 1을 반환한다. |
###### 4.1.9.2.2.2 app_step()
표: app_step() 함수 내역 {kv w=16,84}
| 기능 | 입력을 처리하고 최신 프레임으로 화면 전체를 다시 그려 표시하는 UI 1프레임 주기 |
| 모함수명 | main() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a |
| 출 력 | int 1(계속), 0(운용자가 창을 닫음) |
| 처 리 | 1 ui_plat_poll()로 이벤트를 모두 꺼내 GUI 문맥에 넣고, 종료 이벤트이면 running = 0으로 두고 0을 반환한다.<br>2 자체시험 대기 중이고 1프레임 이상 표시되었으면 pwr_self_test_quick()을 실행하고 결과를 로그에 남긴다.<br>3 엔진이 RUNNING이면 step_pending = 0, 아니고 대기분이 있으면 chunk = ⌊20 ÷ max(t_total_ms, 0.1)⌋를 1~32와 잔량으로 제한하여 pwr_engine_step()을 호출한다.<br>4 보유 프레임을 해제하고 최신 프레임을 획득한다.<br>  4.1 성공하면 통계·파생값을 프레임 값으로 갱신하고, 순번이 바뀌었으면 app_history_feed()를 호출한다.<br>  4.2 실패하면 pwr_engine_get_stats()로 통계만 갱신한다.<br>5 창 크기가 8 화소 미만이면 20 ms 대기 후 1을 반환한다.<br>6 ui_frame_begin(), app_hotkeys(), 배경 지우기를 수행한다.<br>7 배치 규칙에 따라 툴바, 좌측 탭과 패널, 좌·우 분할바, PPI(전범위 변경 시 척도 보정 후 ui_ppi_layout/input/draw), R-D, A-scope, RTI 또는 스펙트럼, 중앙 분할바, 보고 탭·판독창·우측 분할바, 상태표시줄을 그린다.<br>8 도움말 덮개, ui_frame_end(), 커서 모양 설정, ui_plat_present()를 수행하고 frames_drawn을 증가시킨다.<br>9 cfg_dirty이고 조작이 끝났으면 pwr_engine_reconfigure()를 호출한다.<br>  9.1 실패: 오류문 보관, 경고 로그, 설정 원복.<br>  9.2 성공: 설정·파생값 재조회, R-D·스펙트럼·A-scope 축 전체범위 갱신, 스펙트럼 게이트가 범위를 벗어나면 중앙으로 재설정.<br>10 프레임률을 갱신하고 경과시간이 1/60 s 미만이면 남은 시간만큼 대기한 뒤 running을 반환한다. |
###### 4.1.9.2.2.3 app_history_feed()
표: app_history_feed() 함수 내역 {kv w=16,84}
| 기능 | 새로 게시된 프레임 1개를 표시 이력(경로·플롯)과 진실-트랙 채점기에 공급 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a(a->frame: 보유 프레임, a->hist_retain_s) |
| 출 력 | 없음(void) — track_paths, truth_paths, plot_hist, verify 갱신 |
| 처 리 | 1 프레임 시각이 직전 공급 시각보다 1e-6 s 이상 이르면(엔진 리셋) app_history_clear()로 이력을 비운다.<br>2 두 경로 집합에 ui_pathset_begin_frame()을 호출한다.<br>3 모든 트랙을 id·분류·상태와 함께 25 m 최소 간격으로 트랙 경로에 추가한다.<br>4 활성 진실 표적을 같은 방식으로 진실 경로에 추가한다.<br>5 두 경로 집합을 보존시간으로 정리한다.<br>6 모든 플롯을 (R·sin θ, R·cos θ), 시각, SNR, 연관 트랙 id로 플롯 이력에 추가하고 정리한다.<br>7 pwr_scorer_update()로 채점기를 갱신하고 공급 시각을 기록한다. |
###### 4.1.9.2.2.4 app_write_ppm()
표: app_write_ppm() 함수 내역 {kv w=16,84}
| 기능 | 현재 프레임버퍼를 이진 PPM(P6) 파일로 원자적으로 기록 |
| 모함수명 | main()(--capture 모드) |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | const App* a(플랫폼 프레임버퍼), const char* path |
| 출 력 | int 1(성공), 0(실패) |
| 처 리 | 1 화소 버퍼·크기·경로가 유효하지 않으면 0을 반환한다.<br>2 path + ".tmp" 임시 경로를 만들고 이진 쓰기로 연다(실패 시 0).<br>3 행 버퍼(폭×3 B)를 할당한다(실패 시 임시파일 삭제 후 0).<br>4 "P6\n폭 높이\n255\n" 머리부를 쓰고, 각 행에 대해 0xRRGGBB 화소를 R·G·B 바이트로 풀어 기록하며 모든 fwrite() 결과를 검사한다.<br>5 fclose() 결과까지 검사하여 성공하면 기존 대상 파일을 지우고 rename()한다.<br>6 실패하면 임시파일을 삭제하고, 버퍼를 해제한 뒤 결과를 반환한다. |
###### 4.1.9.2.2.5 app_hotkeys()
표: app_hotkeys() 함수 내역 {kv w=16,84}
| 기능 | 이번 프레임에 입력된 키를 단축키 표에 따라 실행 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a(a->ui.keys[], n_keys, edit_id) |
| 출 력 | 없음(void) — 엔진 실행 상태, step_pending, PPI 표시 플래그, tab_ctrl, show_help 변경 |
| 처 리 | 1 입력란 편집 중이면 아무것도 하지 않고 복귀한다.<br>2 키 대기열을 순서대로 처리한다.<br>  2.1 Space: 실행 상태에 따라 일시정지 또는 시작.<br>  2.2 S, A: 일시정지 후 1 CPI 또는 1스캔 분량을 대기열에 추가.<br>  2.3 R: 엔진 리셋과 이력 초기화.<br>  2.4 T, G, H: 진실 중첩, 공분산 타원, 경로·플롯 이력 표시 토글.<br>  2.5 1~6: 제어패널 탭 선택.<br>  2.6 F1, '/': 도움말 토글, Esc: 도움말 닫기. |
#### 4.1.9.3 U13 운용 제어 패널 CSU(D-PWR-SFR-021)
##### 4.1.9.3.1 설계 제한사항
U13 CSU의 각 탭은 엔진 설정의 한 영역에 대응하며, 조작이 엔진에 반영되는 경로를 버퍼 영향 여부로 구분한다. 거리빈 수, CPI 펄스 수, 도플러 FFT 크기, 파형(반송파·대역폭·펄스폭·표본화율), CFAR 거리축 가드/기준 셀 수, PPI 잔광, RTI 행 수처럼 버퍼 크기나 파형 재생성이 필요한 항목은 지역 사본만 고치고 `cfg_dirty`로 지연 재구성한다. 그 밖의 항목은 엔진의 hot setter로 즉시 게시하는데, hot setter는 버퍼를 재할당하지 않고 엔진이 유휴이면 즉시, 처리 중이면 다음 CPI 경계에 적용하므로 슬라이더를 끄는 동안에도 처리 사슬을 멈추지 않는다.
CFAR 탭의 거리축 가드(guard R)·기준(train R) 셀 수가 지연 경로를 쓰는 근거는 이 값들이 CFAR 작업영역 크기를 정하므로 화소마다 엔진을 재구성하는 것을 피하기 위함이다(ui_app.c:731-734). 도플러 FFT 크기는 CPI 펄스 수 이상으로 유지하며, 두 값 모두 2의 거듭제곱만 허용하기 위해 슬라이더를 지수(2^1~2^8, 2^1~2^9)로 조작한다.
판독값은 설계 한계 이탈을 색으로 경고한다. 비모호 거리가 PPI 최대거리보다 짧거나, CPI 펄스 수가 빔 통과 펄스 수(`pulses_per_beamwidth`)보다 많거나, 듀티 사이클이 한계의 98%를 넘거나, 달성 Pfa가 설계 Pfa의 8배를 넘거나, 처리 부하율이 1을 넘으면 경고색으로 표시한다. CFAR 탭의 "design plots / scan"은 운용자가 실제로 보게 되는 스캔당 오경보 플롯 수로, 0 도플러 검열이 켜져 있으면 검열되는 2·guard+1개 도플러 행을 시험 셀에서 제외하여 계산한다.
$$ 설계 플롯/스캔 = Pfa × N_range × (N_doppler − (2·g_zd + 1)) × (T_scan ÷ T_CPI)
표: U13 CSU 탭별 제어항목과 엔진 반영 경로 {w=9,31,32,28}
| 탭 | 항목(화면 표시명) | 범위·형식 | 반영 경로 |
|---|---|---|---|
| RF | carrier [GHz], bandwidth [MHz], sample [MHz] | 입력란 0.1~100, 0.05~500, 0.05~500 | cfg_dirty → 지연 재구성 |
| ^^ | pulse [µs], PRF [Hz], peak power [kW] | 0.5~200, 100~20000, 0.1~500(로그 슬라이더) | ^^ |
| ^^ | az BW [°], gain [dBi](송·수신 동일), losses [dB], noise fig [dB] | 0.3~20, 10~55, 0~25, 0.5~12 | ^^ |
| ^^ | scan [rpm] | 0~60 | pwr_engine_set_scan_rate() 즉시 |
| ^^ | DERIVED, DETECTION RANGE (13 dB SNR) | 판독 전용 | pwr_max_range_for_snr()(0.1·1·100 m²) |
| DSP | pulses / CPI, Doppler FFT | 2^1~2^8, 2^1~2^9 | cfg_dirty → 지연 재구성 |
| ^^ | range taper, Doppler taper, MTI | 콤보(창 함수, MTI 방식) | ^^ |
| ^^ | pulse compression, Doppler processing | 체크 | ^^ |
| ^^ | span [km], range bins | 2~200(로그), 64~2048 | ^^ |
| ^^ | sensitivity time control, STC range [km] | 체크, 0.5~40 | pwr_engine_set_stc() 즉시 |
| ^^ | STAGE TIMING (ms, EWMA) | 7단계 막대, 총/예산 | 판독 전용 |
| CFAR | estimator, Pfa, bias [dB] | 콤보, 1e-10~1e-2(로그), −10~+20 | pwr_engine_set_cfar() 즉시 |
| ^^ | guard R, train R | 0~16, 2~48 | cfg_dirty → 지연 재구성 |
| ^^ | guard D, train D, OS rank (0=auto) | 0~8, 0~12, 0~48 | pwr_engine_set_cfar() 즉시 |
| ^^ | censor zero Doppler, peak selection | 체크 | pwr_engine_set_cfar() 즉시 |
| ^^ | cluster contiguous cells, tol R, tol D, min SNR [dB] | 체크, 0~8, 0~8, 0~30 | pwr_engine_set_cluster() 즉시 |
| ^^ | MEASURED | 잡음바닥, 달성 Pfa, 설계 플롯/스캔, 현재 플롯 수, 누적 시험 셀 | 판독 전용 |
| Track | tracking enabled, association | 체크, 콤보(Nearest neighbour, Global (JV) nearest) | pwr_engine_set_tracker() 즉시 |
| ^^ | σ accel [m/s²], σ range [m], σ az [°] | 0.1~60, 1~300, 0.02~5(로그) | ^^ |
| ^^ | gate [σ], gate cap [m] | 1~10, 100~8000(로그) | ^^ |
| ^^ | confirm M, of N, coast after, delete after | 1~12, 1~16, 1~20, 1~40 | ^^ |
| ^^ | init inhibit [m], use Doppler in the gate | 0~3000, 체크 | ^^ |
| ^^ | TRACK FILE | 활성·확정·생성·삭제 수 | 판독 전용 |
| Scene | thermal noise, sea clutter, sea state, CNR @1km [dB], clutter BW [Hz] | 체크, 체크, 0~7, −10~60, 0.1~200(로그) | pwr_engine_set_environment() 즉시 |
| ^^ | rain, rain [mm/h], noise jammer, jammer az [°], JNR [dB] | 체크, 0~50, 체크, 0~359, 0~50 | ^^ |
| ^^ | surface multipath, transmit eclipsing, range ambiguity fold | 체크 | ^^ |
| ^^ | INJECT A TARGET: range, bearing, altitude, course, speed, RCS, fluctuation | 0.5~100 km, 0~359°, 0~15000 m, 0~359°, 0~600 m/s, 0.01~5000 m²(로그), Swerling 콤보 | ADD TARGET → pwr_engine_target_add(), CLEAR ALL → pwr_engine_target_clear() |
| View | PPI colormap, video gain, scale [km], leader [s] | 10종, −20~+20 dB, 0.5~전범위, 15~240(로그) | 콘솔 내부(UI_Ppi) |
| ^^ | persistence [s], RTI history | 0~20, 32~512행 | cfg_dirty → 지연 재구성 |
| ^^ | 표시 계층 9종(radar video, rings and spokes, beam sweep, plots, tracks, history trails, covariance ellipses, ground truth overlay, labels) | 체크 | 콘솔 내부(UI_Ppi) |
| ^^ | 이력 5종(full track paths, truth paths, plot history, plot-track association, dwell hit/miss rings), history [s], CLEAR HISTORY | 체크, 10~3600(로그), 버튼 | 콘솔 내부(App, UI_Ppi) |
| ^^ | R-D colormap, auto colour limits, clim low/high [dB], bilinear interpolation | 10종, 체크, −20~60 / 0~110, 체크 | 콘솔 내부(App) |
| ^^ | raw (pre-MTI) video, CFAR threshold trace, RTI colormap | 체크, 체크, 10종 | 콘솔 내부(App) |
| ^^ | spectrum gate | 0~거리빈 수−1 | pwr_engine_set_cursor_range_bin() 즉시 |
수동 표적 주입은 운용자가 지정한 거리 R·방위 β·고도 h·침로 c·속력 v로 `PWR_SimTarget`을 구성한다. 좌표계는 동-북-상(ENU)이며 방위·침로는 북 기준 시계방향이다. 이름은 "MAN-nn"(현재 표적 수+1)으로 붙인다.
$$ x = R·sin β,  y = R·cos β,  z = h,  v_x = v·sin c,  v_y = v·cos c
○ 입력 데이터: 위젯 조작(마우스·키), 최신 `stats`·`metrics`, 엔진 표적 수.
○ 출력 데이터: `App::cfg`·`App::env` 사본과 `cfg_dirty`, hot setter 호출, 표적 추가·삭제, 전시 설정 필드, 로그.
○ 지역 데이터: 표적 주입 매개변수(함수 정적, 기본 15 km, 45°, 3000 m, 225°, 150 m/s, 5 m², Swerling 1), 탐지거리 기준 RCS 표(0.1, 1, 100 m²), 처리단계 이름 표(7개).
알려진 제한사항(기준선 v1.0.0)
○ C41 CSU 결함 1의 UI 측 발현 경로: CFAR 도플러축 가드·기준 셀 수(guard D, train D)는 hot 경로로 `pwr_engine_set_cfar()`에 즉시 게시된다(ui_app.c:745-753, 767). 엔진은 거리축 값만 재구성 경로로 돌리므로(pwr_engine.c:1322-1326), GO/SO-CFAR 사용 중 이 슬라이더를 움직이면 C41 CSU에 기술된 작업영역 미재할당 결함이 유발될 수 있다. 엔진 수정 전까지는 guard D·train D도 `cfg_dirty` 경로로 보내 재구성시키는 것을 권고한다.
○ hot setter 반환값 무시: `pwr_engine_set_cfar()` 등 호출 결과는 버려진다(ui_app.c:472, 644, 651, 767, 788, 916, 993, 1171). `pwr_engine_set_cfar()`는 검증 실패 시 값을 거부하므로(pwr_engine.c:1316-1319) 화면 사본과 엔진 값이 달라질 수 있고, 이후 다른 항목의 지연 재구성 시 사본 전체가 거부·원복된다. 거부 시 사본을 `pwr_engine_get_config()`로 되돌리고 `cfg_err`에 표시할 것을 권고한다.
○ RTI 색범위 수동 조정 수단 없음: View 탭의 clim 슬라이더는 R-D 맵 전용이다(ui_app.c:1142-1145). 자동 색범위를 끄면 RTI는 마지막 자동값에 고정된다.
※ 시나리오 파일 저장·불러오기는 명령행(U11 CSU)에서만 제공하며 Scene 탭에는 없다.
표: U13 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 위젯 값은 앞 표의 범위로 위젯이 제한하며, 최종 한계 처리·검증은 엔진(pwr_config_clamp/validate)이 수행한다.<br>○ 도플러 FFT 크기 ≥ CPI 펄스 수가 되도록 패널이 보정한다.<br>○ 입력란(반송파·대역폭·표본화율)은 Enter 또는 초점 이탈 시 확정되고 Esc로 취소된다. |
| 오류, 예외처리 | ○ 지연 재구성 거부는 U12 CSU가 오류문 표시·원복한다.<br>○ 표적 목록이 가득 차면 "[WARN ] target list is full"을 기록한다.<br>○ hot setter 반환값은 사용하지 않는다(알려진 제한사항). |
| 입력에 대한 응답 및 응답시간 | ○ hot setter 항목: 엔진이 유휴(정지·일시정지)이면 호출 즉시, 처리 중이면 다음 CPI 경계에 적용된다.<br>○ cfg_dirty 항목: 마우스를 놓은 UI 프레임의 표시 직후 적용된다.<br>○ 전시 전용 항목: 다음 UI 프레임에 반영된다. |
| 메모리 사용 | ○ 동적 할당 없음. 표적 주입 매개변수 6개(double)와 Swerling 선택(int32_t)은 함수 정적 변수이다.<br>○ 판독 문자열은 스택 버퍼(96 B)를 사용한다. |
| 데이터 전송방법 | ○ App 필드 직접 갱신(사본), 엔진 hot setter·표적 관리 API 호출(D-PWR-IEIR-001, D-PWR-IEIR-007).<br>○ 위젯 함수 반환값으로 조작을 감지한다(D-PWR-IEIR-012). |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. 모든 조작은 UI 프레임 안에서 동기 처리된다. |
##### 4.1.9.3.2 함수설명
표: U13 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | PWR_RadarConfig | a->cfg | 운용자 편집용 레이다 설정 사본 |
| ^^ | PWR_SimEnvironment | a->env | 모의 환경 사본 |
| ^^ | int | a->cfg_dirty | 지연 재구성 요청 |
| ^^ | int32_t | a->tab_ctrl | 현재 제어 탭(App_CtrlTab) |
| ^^ | static double | t_range_km, t_bearing, t_alt_m, t_course, t_speed, t_rcs | 표적 주입 매개변수 |
| ^^ | static int32_t | t_swer | 주입 표적 Swerling 모델 |
| ^^ | static const double | rcs[3] | 탐지거리 판독 기준 RCS(0.1, 1, 100 m²) |
| ^^ | static const char* const | nm[3], nm[7], n[PWR_ASSOC_COUNT] | 판독·단계·연관 방식 이름 |
| 함수 | static const char* | app_item_window() | 창 함수 이름(콤보 항목) |
| ^^ | static const char* | app_item_mti() | MTI 방식 이름 |
| ^^ | static const char* | app_item_cfar() | CFAR 방식 이름 |
| ^^ | static const char* | app_item_assoc() | 연관 방식 이름 |
| ^^ | static const char* | app_item_scenario() | 시나리오 이름(툴바 콤보) |
| ^^ | static const char* | app_item_cmap() | 컬러맵 이름 |
| ^^ | static const char* | app_item_swerling() | Swerling 모델 이름 |
| ^^ | static void | app_panel_waveform() | RF 탭(송신기·파형·안테나·파생값) |
| ^^ | static void | app_panel_process() | DSP 탭(코히어런트 처리·거리창·단계시간) |
| ^^ | static void | app_panel_detect() | CFAR 탭(CFAR·플롯 추출·측정값) |
| ^^ | static void | app_panel_track() | Track 탭(추적기·트랙 파일) |
| ^^ | static void | app_panel_scenario() | Scene 탭(환경·표적 주입) |
| ^^ | static void | app_panel_display() | View 탭(PPI·이력·R-D·A-scope 전시 설정) |
###### 4.1.9.3.2.1 app_panel_waveform()
표: app_panel_waveform() 함수 내역 {kv w=16,84}
| 기능 | 송신기·파형·안테나 설정 위젯과 파생 성능값·탐지거리 판독을 그리고 변경을 반영 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r(패널 본문) |
| 출 력 | 없음(void) — a->cfg, cfg_dirty, 주사율 게시 |
| 처 리 | 1 TRANSMITTER / WAVEFORM: 반송파·대역폭·표본화율 입력란과 펄스폭·PRF·첨두전력 슬라이더를 단위 변환(GHz, MHz, µs, kW)하여 표시하고, 변경 시 SI 단위로 되돌려 저장하며 cfg_dirty를 세운다.<br>2 ANTENNA / SCAN: 빔폭·이득(송수신 동시)·손실·잡음지수는 cfg_dirty, 주사율은 pwr_engine_set_scan_rate() 후 파생값을 다시 읽는다.<br>3 DERIVED: 파장, 거리 분해능, 압축 이득(TB곱), 비모호 거리(PPI 최대거리보다 짧으면 경고색), 비모호·분해 속도, 맹목 거리, 빔당 펄스 수(CPI 펄스 수 초과 시 경고색, 비회전 시 "staring"), 듀티 사이클(한계의 98% 초과 시 경고색), 잡음전력을 판독으로 표시한다.<br>4 DETECTION RANGE (13 dB SNR): 0.1 m²(UAV), 1 m²(항공기), 100 m²(함정)에 대해 pwr_max_range_for_snr()로 단일 펄스 13 dB 탐지거리를 표시한다. |
###### 4.1.9.3.2.2 app_panel_process()
표: app_panel_process() 함수 내역 {kv w=16,84}
| 기능 | 코히어런트 처리·거리창 설정 위젯과 처리단계별 시간 막대를 그리고 변경을 반영 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — a->cfg, cfg_dirty, STC 게시 |
| 처 리 | 1 CPI 펄스 수의 지수 e(1~8)를 구해 슬라이더로 조작하고, 변경 시 2^e로 두며 도플러 빈 수가 이보다 작으면 같게 맞춘 뒤 cfg_dirty를 세운다.<br>2 도플러 FFT 지수(1~9)를 같은 방식으로 조작하고 펄스 수 이상으로 보정한다.<br>3 거리·도플러 창 함수, MTI 방식 콤보와 펄스 압축·도플러 처리 체크는 cfg_dirty를 세운다.<br>4 STC 체크와 STC 거리 슬라이더는 pwr_engine_set_stc()를 즉시 호출한다.<br>5 거리 범위(span)와 거리빈 수는 cfg_dirty를 세운다.<br>6 7개 처리단계(simulate, compress, MTI, Doppler, CFAR, cluster, track)의 EWMA 시간을 총시간 대비 막대(turbo 컬러맵 표본색)와 수치로 그리고, 총시간/CPI 예산을 부하율 1 초과 시 경고색으로 표시한다. |
###### 4.1.9.3.2.3 app_panel_detect()
표: app_panel_detect() 함수 내역 {kv w=16,84}
| 기능 | CFAR 검출기와 플롯 추출 설정 위젯, 측정 성능 판독을 그리고 변경을 반영 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — a->cfg.cfar·cluster, cfg_dirty, CFAR·군집화 게시 |
| 처 리 | 1 CFAR 방식, Pfa, 추가 임계 편차를 조작하고 변경 시 cfar_dirty를 세운다.<br>2 거리축 가드·기준 셀 수는 cfg_dirty(지연 재구성)로 보낸다.<br>3 도플러축 가드·기준 셀 수, OS 순위, 0 도플러 검열, 피크 선택은 cfar_dirty를 세운다.<br>4 cfar_dirty이면 pwr_engine_set_cfar()를 1회 호출한다.<br>5 군집화 사용, 거리·도플러 허용치, 최소 SNR을 조작하고 변경 시 pwr_engine_set_cluster()를 1회 호출한다.<br>6 측정 잡음바닥, 달성 Pfa(설계값 8배 초과 시 경고색), 스캔당 설계 플롯 수, 현재 CPI 플롯 수, 누적 시험 셀 수를 판독으로 표시한다. |
###### 4.1.9.3.2.4 app_panel_scenario()
표: app_panel_scenario() 함수 내역 {kv w=16,84}
| 기능 | 모의 환경 설정과 수동 표적 주입 위젯을 그리고 변경을 엔진에 반영 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — a->env, 환경 게시, 표적 추가·삭제, 로그 |
| 처 리 | 1 열잡음·해면 클러터·해상상태·CNR·클러터 대역폭·강우·강우율·잡음 재머·재머 방위·JNR·다중경로·송신 차폐·거리 모호 접힘 위젯을 그리고, 하나라도 바뀌면 pwr_engine_set_environment()를 1회 호출한다.<br>2 표적 주입 매개변수 슬라이더 6개와 Swerling 콤보를 그린다(값은 정적 변수에 유지).<br>3 ADD TARGET을 누르면 PWR_SimTarget을 0으로 채우고 ENU 위치·속도, RCS, Swerling, enabled = 1, 이름 "MAN-nn"을 설정하여 pwr_engine_target_add()를 호출한다.<br>  3.1 성공 시 "[INFO ] injected …", 실패 시 "[WARN ] target list is full"을 기록한다.<br>4 CLEAR ALL을 누르면 pwr_engine_target_clear() 후 로그를 남긴다.<br>5 현재 표적 수를 표시한다. |
###### 4.1.9.3.2.5 app_panel_display()
표: app_panel_display() 함수 내역 {kv w=16,84}
| 기능 | PPI·표시 이력·R-D 맵·A-scope/RTI의 전시 설정 위젯을 그리고 반영 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — a->ppi 표시 설정, 색범위·컬러맵, hist_retain_s, cfg_dirty, 커서 거리빈 |
| 처 리 | 1 PPI SCOPE: 컬러맵, 비디오 이득, 척도(0.5 km~엔진 전범위), 속도 리더 시간과 표시 계층 체크 9종을 UI_Ppi에 직접 반영하고, 잔광시간은 cfg_dirty로 보낸다.<br>2 HISTORY / VERIFICATION: 이력 체크 5종과 보존시간을 반영하고, CLEAR HISTORY는 app_history_clear()를 호출한다.<br>3 RANGE-DOPPLER MAP: 컬러맵, 자동 색범위, 하한·상한, 이중선형 보간을 App에 반영한다.<br>4 A-SCOPE / WATERFALL: 원시 비디오·임계값 표시, RTI 컬러맵을 반영하고 RTI 행 수는 cfg_dirty로 보낸다.<br>5 spectrum gate 변경 시 pwr_engine_set_cursor_range_bin()을 호출한다. |
#### 4.1.9.4 U14 표적정보 보고 패널 CSU(D-PWR-SFR-022)
##### 4.1.9.4.1 설계 제한사항
U14 CSU의 표는 가상 표 방식으로 설계한다. `ui_table()`은 표시되는 행·열에 대해서만 셀 콜백을 부르고, 콜백은 보유 프레임의 트랙·플롯 배열, 채점기의 표적 점수, 엔진 표적 목록에서 그 셀의 문자열과 색을 즉석으로 만든다. 표 자료의 사본을 두지 않으므로 메모리 사용이 행 수와 무관하고 표시 내용이 항상 현재 프레임과 일치한다. 대신 콜백의 행 번호는 원 자료의 배열 색인이며, 이것이 아래 정렬 결함의 원인이다.
색은 의미를 전달하는 주 수단이다. 트랙 행의 글자색은 PPI 심볼과 같은 `ui_track_colour()`를 써서 두 화면이 상태 색을 달리 보이지 않게 하고, STATE 열은 열 폭을 넘지 않도록 CONF/COAST/TENT로 줄여 색의 확인 수단으로만 쓴다. HIT 열과 판독창의 dwell window는 트랙의 `history_bits`(최신 시도가 비트 0)를 왼쪽이 과거가 되도록 각각 최근 8회·16회 펼쳐 '#'(탐지)·'.'(미탐지)로 보여주며, 이는 M-of-N 확정 논리의 원 증거이다.
표: U14 CSU 보고 표 열 구성(U-0013) {w=11,45,44}
| 탭 | 열(폭 px, 0은 나머지) | 내용·색 규칙 |
|---|---|---|
| Tracks | ID(44), STATE(54), R km(48), AZ(46), V m/s(44), CRS(38), SNR(40), HIT(64), CLASS(0) | "T%03u", CONF/COAST/TENT, 거리 %.2f km, 방위 %05.1f°, 속력 %.0f, 침로 %03.0f, SNR %.1f dB, 최근 8회 드웰, 분류명. 글자색 = 트랙 상태색 |
| Plots | #(32), R km(62), AZ(52), Vr m/s(56), SNR dB(54), THR dB(54), CELLS(44), TRK(0) | 일련번호, 거리 %.3f, 방위, 시선속도 %+.1f, SNR, 임계값, 군집 셀 수, 연관 트랙 "T%03d" 또는 "-"(흐린색). 거리 모호 플롯은 경고색, 그 외 탐지색 |
| Verify | TARGET(78), TRK(42), ST(52), ERR(46), RMSE(48), CMP%(46), TTT(0) | 진실 이름(진실색), 짝 트랙, 상태 OUT(흐림)·TRACK(확정색)·LOST(경보색)·SEARCH(경고색), 현재 오차 m, RMS 오차 m, 완전도 %, 최초 추적 소요시간 s. 하단 요약: truth under track, spurious confirmed, redundant tracks, track completeness |
| Targets | LABEL(86), R km(58), AZ(54), ALT m(56), V m/s(52), RCS(58), FLUCT(0) | 엔진 표적 목록(이름, 거리, 방위, 고도, 속력, RCS, Swerling). 비활성 표적은 흐린색 |
| Log | (표 아님) | 64줄 링버퍼, 최신 줄이 맨 아래, [ERROR] 경보색·[WARN ] 경고색, 영역을 넘는 줄은 생략 |
판독창(U-0014, "SELECTED TRACK / SYSTEM")은 선택 트랙이 있으면 식별자·상태·분류, 거리, 방위, 속력, 침로, 시선속도, SNR, 탐지/시도 수, 최근 16회 드웰 패턴과 M-of-N 설정, 이번 드웰의 HIT/MISS/not in beam, 동·북 위치 표준편차(공분산 대각의 제곱근), 정규화 혁신(게이트의 75% 초과 시 경고색), 트랙 나이를 표시한다. 선택이 없으면 안내문을 표시한다. 그 아래 시나리오 시간, 게시·누락 프레임 수(누락이 있으면 경고색), 빠른 자체시험 결과(PASS/FAIL), 설정 거부 오류문을 표시한다.
Verify 탭의 추적 완전도 요약은 표에 오른 표적들의 추적 시간 합을 활동 시간 합으로 나눈 시간 가중 값이다.
$$ 완전도 = Σ time_tracked_s ÷ Σ time_active_s × 100 %
알려진 제한사항(기준선 v1.0.0)
○ (CSU_MAP 결함 4) 표 정렬이 표시만 바뀜: `ui_table()`은 머리글 클릭 시 `sort_col`·`sort_dir`만 바꾸고 정렬 화살표를 그리며(ui_widget.c:1067-1072, 1081-1090), 셀 콜백에는 화면 행 번호를 그대로 넘긴다(ui_widget.c:1132). 응용은 정렬 상태를 읽지 않고 행 번호를 원 배열 색인으로 바로 사용한다(ui_app.c:1183-1187, 1229-1233, 1268-1269, 1332). 영향은 머리글을 누르면 정렬된 것처럼 화살표가 표시되지만 행 순서가 바뀌지 않아 운용자가 오인할 수 있다는 것이다. 권고 조치는 응용이 `sort_col`·`sort_dir`로 행 색인 순열을 만들어 셀 콜백과 Tracks 표의 선택 대응(ui_app.c:1385-1388, 1395-1401)에 함께 적용하거나, 구현 전까지 정렬 표시를 끄는 것이다.
○ 자체시험 미실행 상태의 FAIL 표시: 판독창은 `selftest_status == PWR_STATUS_OK`가 아니면 "FAIL"을 경보색으로 표시한다(ui_app.c:1638-1641). 초기값이 `PWR_STATUS_NO_DATA`이므로(ui_app.c:207) 첫 프레임과 `--capture 1` 영상에는 시험 전인데도 FAIL이 나타난다. NO_DATA를 "not run"으로 구분 표시할 것을 권고한다.
표: U14 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 보유 프레임(have_frame), 채점기(a->verify), 엔진 표적 목록, 로그 링버퍼, ppi.selected_track.<br>○ 행 색인은 0 이상 각 자료 개수 미만이어야 한다. |
| 오류, 예외처리 | ○ 프레임이 없거나 행이 범위를 벗어나면 셀을 비운다.<br>○ 표적 조회(pwr_engine_target_at) 실패 시 셀을 비운다.<br>○ Verify 표 영역은 요약 높이(4×17+8 px)를 빼고 최소 60 px를 보장한다. |
| 입력에 대한 응답 및 응답시간 | ○ 표 선택은 같은 프레임에 PPI 선택으로 전달되고, PPI 선택은 같은 프레임에 표 선택으로 반영된다.<br>○ 표 내용은 매 UI 프레임 현재 프레임으로 갱신된다. |
| 메모리 사용 | ○ 동적 할당 없음. 표 상태 4개(UI_TableState), Verify 행 색인 ver_rows[64], 정적 열 정의 표를 사용한다.<br>○ 셀 문자열은 위젯의 128 B 스택 버퍼에 생성된다. |
| 데이터 전송방법 | ○ 셀 콜백(UI_TableCellFn)과 사용자 포인터(App*)로 자료를 당겨 온다(D-PWR-IEIR-012).<br>○ 프레임 자료는 포인터 참조(D-PWR-IEIR-008), 표적 목록은 엔진 API 조회(D-PWR-IEIR-001). |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. |
##### 4.1.9.4.2 함수설명
표: U14 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | int32_t | a->tab_right | 현재 보고 탭(App_RightTab) |
| ^^ | UI_TableState | a->tbl_tracks, tbl_plots, tbl_verify, tbl_targets | 표별 스크롤·선택·정렬 상태(행높이 20 px) |
| ^^ | PWR_Scorer | a->verify | 진실-트랙 채점기 |
| ^^ | int32_t[64], int32_t | a->ver_rows, a->ver_row_count | Verify 행 → 채점 슬롯 색인 |
| ^^ | int32_t | a->ppi.selected_track | 선택 트랙 id(0은 없음, PPI와 공유) |
| ^^ | static const char* const | tabs[APP_RT_COUNT] | 보고 탭 이름 5개 |
| ^^ | static const UI_TableColumn | cols[9], cols[8], cols[7], cols[7] | Tracks·Plots·Verify·Targets 열 정의 |
| 함수 | static void | app_cell_track() | Tracks 표 셀 문자열·색 생성 |
| ^^ | static void | app_cell_plot() | Plots 표 셀 생성 |
| ^^ | static void | app_cell_verify() | Verify 표 셀 생성(상태 판정 포함) |
| ^^ | static void | app_cell_target() | Targets 표 셀 생성 |
| ^^ | static void | app_draw_right() | 보고 탭 띠와 선택된 탭 본문 그리기 |
| ^^ | static void | app_draw_readouts() | 선택 트랙·시스템 판독창 그리기 |
###### 4.1.9.4.2.1 app_draw_right()
표: app_draw_right() 함수 내역 {kv w=16,84}
| 기능 | 우측 보고 탭 띠를 그리고 선택된 탭(Tracks, Plots, Verify, Targets, Log)의 표·로그를 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r(보고 탭 영역) |
| 출 력 | 없음(void) — tab_right, 표 상태, ppi.selected_track, ver_rows 갱신 |
| 처 리 | 1 배경을 채우고 높이 24 px 탭 띠를 그린다.<br>2 Tracks: 9열 표를 트랙 수만큼 그리고, 선택이 바뀌면 그 행 트랙의 id를 PPI 선택으로 보낸다. 이어서 PPI 선택 트랙을 찾아 표 선택 행을 맞춘다.<br>3 Plots: 8열 표를 플롯 수만큼 그린다.<br>4 Verify: 채점기 64개 슬롯 중 truth_id ≠ 0이고 first_seen_s ≥ 0인 슬롯을 ver_rows에 모아 7열 표를 그리고, 아래에 추적 중 진실 수(전부 추적 시 정상색), 허위 확정 트랙(있으면 경보색), 중복 트랙(있으면 경고색), 추적 완전도를 그린다.<br>5 Targets: 엔진 표적 수만큼 7열 표를 그린다(선택만 유지).<br>6 Log: 본문을 지우고 최신 줄부터 아래에서 위로 그리며, 영역 위를 넘으면 중단한다. |
###### 4.1.9.4.2.2 app_cell_track()
표: app_cell_track() 함수 내역 {kv w=16,84}
| 기능 | Tracks 표의 한 셀에 해당하는 문자열과 글자색을 생성 |
| 모함수명 | ui_table()(app_draw_right()가 콜백으로 등록) |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | void* user(App*), int32_t row, int32_t col, char* out, size_t cap, UI_Color* fg |
| 출 력 | 없음(void) — out에 문자열, *fg에 색 |
| 처 리 | 1 프레임이 없거나 row가 트랙 수 범위를 벗어나면 복귀한다.<br>2 글자색을 ui_track_colour(state)로 둔다.<br>3 열 번호에 따라 ID, 상태 약어, 거리(km), 방위, 속력, 침로, SNR, 분류명을 형식화한다.<br>4 HIT 열(7)은 cap ≥ 9일 때 history_bits의 비트 7~0을 왼쪽부터 '#'/'.'로 펼친다. |
###### 4.1.9.4.2.3 app_cell_verify()
표: app_cell_verify() 함수 내역 {kv w=16,84}
| 기능 | Verify 표의 한 셀에 대해 진실 표적의 추적 상태를 판정하고 문자열·색을 생성 |
| 모함수명 | ui_table()(app_draw_right()가 콜백으로 등록) |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | void* user(App*), int32_t row, int32_t col, char* out, size_t cap, UI_Color* fg |
| 출 력 | 없음(void) — out, *fg |
| 처 리 | 1 row가 ver_row_count 범위를 벗어나면 복귀하고, ver_rows[row]로 채점 슬롯을 찾는다.<br>2 상태를 판정한다: 비활성이면 OUT, 짝 트랙이 있으면 TRACK, 과거에 추적된 적이 있으면 LOST, 그 외 SEARCH.<br>3 열 0은 표적 이름(진실색), 열 1은 짝 트랙 또는 "-", 열 2는 상태를 쓴다.<br>4 열 3~6은 값이 정의된 경우(현재 오차 ≥ 0, 오차 표본 > 0, 활동시간 > 0, 최초 추적·최초 관측 시각 ≥ 0)에만 현재 오차, RMS 오차, 완전도 %, TTT를 쓰고 아니면 "-"를 쓴다. |
###### 4.1.9.4.2.4 app_draw_readouts()
표: app_draw_readouts() 함수 내역 {kv w=16,84}
| 기능 | 선택 트랙의 상세 상태와 시스템 상태를 판독창에 표시 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r(판독창 영역) |
| 출 력 | 없음(void) |
| 처 리 | 1 "SELECTED TRACK / SYSTEM" 그룹 상자를 그린다.<br>2 프레임에서 ppi.selected_track과 id가 같은 트랙을 찾는다.<br>3 찾으면 머리줄(식별자·상태·분류, 상태색)과 거리·방위·속력·침로·시선속도·SNR·탐지/시도·16회 드웰 패턴(M of N)·이번 드웰·σ동·σ북·정규화 혁신·트랙 나이를 표시한다.<br>4 없으면 "click a track on the PPI or in the table"을 표시한다.<br>5 구분선 아래에 시나리오 시간, 게시/누락 프레임, 자체시험 결과, 설정 오류문(있을 때)을 표시한다. |
#### 4.1.9.5 U15 신호 영상 전시 화면 CSU(D-PWR-SFR-023)
##### 4.1.9.5.1 설계 제한사항
U15 CSU의 4개 전시(R-D 맵, A-scope, RTI, 도플러 스펙트럼)는 각자 독립된 `UI_Axes`를 가지며 확대·이동·데이터 커서가 서로 독립이다. R-D 맵을 확대한 채 A-scope는 전 범위로 볼 수 있게 하기 위함이다. 모든 레벨은 신호대잡음비 dB로 교정되어 잡음바닥이 0 dB에 놓이므로(도움말 문구), 축과 색범위의 단위는 dB이다. 좌상 PPI는 U21 CSU가, 축·계열·영상 그리기는 U22 CSU가 수행하며 U15 CSU는 자료 선택, 축 범위 설정, 해석용 표식 배치를 담당한다.
표: U15 CSU 전시 구성 {w=16,30,54}
| 전시 | 축(x / y) | 자료·표식 |
|---|---|---|
| R-D 맵(U-0010) | range [km] / range rate [m/s], 전범위 0~최대거리 × ±비모호 속도, 격자 없음 | rd_map_db(도플러빈 × 거리빈) imagesc, 컬러바(폭 52 px), 0 도플러 점선, 플롯 원(11 px 백색), 제목에 빔 방위와 크기 |
| A-scope(U-0011) | range [km] / SNR [dB], −10~90 dB, 주·보조 격자 | 원시(MTI 전) 비디오(선택), 도플러 최대값 거리 단면, CFAR 임계값(선택), 플롯 ▼ 표식(진폭 위 9 px), 스펙트럼 게이트 점선, 범례(우상) |
| RTI 폭포(U-0012) | range [km] / age [s], 0~−(행 수 × CPI 주기) | rti_db 링을 펼친 영상(최근이 위), 컬러바 |
| 도플러 스펙트럼(U-0012) | range rate [m/s] / SNR [dB], −10~90 dB, 주·보조 격자 | 게이트 거리빈의 도플러 단면 면적·선, 잡음바닥 점선, 제목에 게이트 번호·거리 |
자동 색범위는 장면에 맞는 대비를 유지하기 위한 것이다. R-D 맵은 측정 잡음바닥 N₀를 기준으로 [N₀ − 1, N₀ + 52] dB로 둔다. RTI는 도플러 최대값을 표시하므로 그 잡음바닥이 셀별 잡음바닥보다 도플러빈 수에 따라 높아지고, 이를 보정하지 않으면 배경 전체가 중간색이 되어 실제 반사신호의 대비가 사라진다. 따라서 하한을 아래 상승분만큼 올리고 44 dB 폭을 쓴다.
$$ lift = 0.55 × 10·log10(max(N_doppler, 2)),  clim_lo = N₀ + lift,  clim_hi = clim_lo + 44
RTI 펼침: 엔진의 RTI는 최신 행 색인(`rti_head`)을 갖는 링버퍼이고 렌더러는 원본 0행을 축의 아래에 둔다. 따라서 `(rti_head + 1 + k) mod rows`행을 k행에 복사하여 가장 오래된 행이 0행(아래), 현재가 맨 위가 되게 펼친 사본(`rti_view`)을 만든다. 사본은 행·열 수가 바뀔 때만 재할당한다.
알려진 제한사항(기준선 v1.0.0)
○ RTI 확대·이동이 매 프레임 초기화됨: `app_draw_rti()`는 프레임이 있을 때마다 `ui_axes_set_full()`을 호출하는데(ui_app.c:1805-1808), 이 함수는 전체범위뿐 아니라 현재 보기 범위까지 덮어쓴다(ui_plot.c:128-133). 엔진은 일시정지 중에도 마지막 프레임을 계속 제공하므로 운용자가 RTI를 휠·고무줄로 확대하거나 이동해도 다음 프레임에 원상 복귀하여 사실상 확대할 수 없다. 도움말이 안내하는 "전시별 독립 확대"가 RTI에서는 성립하지 않는다. 권고 조치는 범위가 실제로 바뀐 경우에만 `ui_axes_set_full()`을 호출하거나 전체범위 필드만 갱신하는 것이다.
○ R-D 맵 거리축 상한 불일치: 재구성 성공 시 R-D 축 전체범위를 [range_first, 거리빈 간격 × 거리빈 수]로 두는데(ui_app.c:2359-2362), RTI는 [range_first, range_first + 열 수 × 간격]을 쓴다(ui_app.c:1805-1807). 시작 거리(`range_start_m`, 기본 0)가 0이 아닌 시나리오 파일을 적용하면 R-D 영상이 range_first만큼 좁은 범위에 늘려 그려져 플롯 표식과 어긋난다. 상한에 range_first를 더할 것을 권고한다.
※ 지연 재구성이 성공할 때마다 R-D·스펙트럼·A-scope 축의 전체범위와 보기 범위가 다시 설정되므로(ui_app.c:2359-2369), 버퍼와 무관한 항목(예: PPI 잔광시간)을 바꿔도 이 세 전시의 확대 상태가 초기화된다.
표: U15 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 보유 프레임의 1·2차원 산출물(range_profile_db, range_profile_raw_db, cfar_threshold_db, doppler_spectrum_db, rd_map_db, rti_db)과 축 메타자료(range_first_m, range_step_m, velocity_first_mps, velocity_step_mps, noise_floor_db, rti_head, cursor_range_bin).<br>○ 각 배열 크기는 프레임의 range_bins, doppler_bins, rti_rows와 일치해야 한다. |
| 오류, 예외처리 | ○ 프레임이 없거나 해당 산출물 포인터가 NULL이면 축·배경만 그린다.<br>○ RTI 사본 할당 실패 시 영상을 생략한다.<br>○ 표식은 축 상자로 클리핑한다. |
| 입력에 대한 응답 및 응답시간 | ○ 매 UI 프레임 갱신(목표 1/60 s). 확대·이동·커서 조작은 같은 프레임에 반영된다(RTI 제외, 알려진 제한사항). |
| 메모리 사용 | ○ RTI 펼침 사본: 행 × 열 × 4 B(기본 256행 × 1000빈이면 1,024,000 B), 차원 변경 시에만 재할당, app_destroy()에서 해제.<br>○ 범례 항목 3개(스택). |
| 데이터 전송방법 | ○ 프레임 배열 포인터 참조(D-PWR-IEIR-008), U22 CSU 축·계열 함수 호출. |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 및 비동기 사건 처리는 없다. |
##### 4.1.9.5.2 함수설명
표: U15 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | UI_Axes | a->ax_scope, ax_rd, ax_rti, ax_spec | 4개 전시의 축 객체 |
| ^^ | int32_t | a->lower_right | 우하 전시 선택(RTI/스펙트럼) |
| ^^ | int32_t | a->cmap_rd, a->cmap_rti | 컬러맵(기본 parula, turbo) |
| ^^ | double | a->clim_rd_lo, clim_rd_hi, clim_rti_lo, clim_rti_hi | 색범위(초기 −6/54, 6/50 dB) |
| ^^ | int32_t | a->auto_clim, smooth_rd, show_raw_video, show_threshold | 자동 색범위, 이중선형, 원시 비디오, 임계값 표시 |
| ^^ | float*, uint32_t | a->rti_view, rti_rows, rti_cols | RTI 펼침 사본과 차원 |
| ^^ | const int32_t | cb_w | 컬러바 폭 52 px |
| 함수 | static void | app_draw_scope() | A-scope 그리기 |
| ^^ | static void | app_draw_rd() | 거리-도플러 맵 그리기 |
| ^^ | static void | app_draw_rti() | RTI 폭포 그리기 |
| ^^ | static void | app_draw_spectrum() | 도플러 스펙트럼 그리기 |
###### 4.1.9.5.2.1 app_draw_scope()
표: app_draw_scope() 함수 내역 {kv w=16,84}
| 기능 | 거리 단면(A-scope)과 CFAR 임계값, 플롯 표식, 스펙트럼 게이트를 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) |
| 처 리 | 1 축을 배치하고 입력을 처리한 뒤 배경을 그린다.<br>2 프레임과 거리 단면이 있으면 x0 = range_first(km), dx = range_step(km)로 계열을 그린다.<br>  2.1 원시 비디오 표시가 켜져 있으면 반투명 선(α 150, 1.0 px)으로 그린다.<br>  2.2 도플러 최대값 단면을 1.4 px 선으로 그린다.<br>  2.3 임계값 표시가 켜져 있으면 CFAR 임계값을 1.2 px 선으로 그린다.<br>  2.4 각 플롯 위치(거리, 진폭)에 아래 삼각형 표식을 9 px 위에 그린다.<br>  2.5 스펙트럼 게이트 거리에 점선 수직선을 그린다.<br>3 테두리·눈금, 범례(우상), 오버레이를 그린다. |
###### 4.1.9.5.2.2 app_draw_rd()
표: app_draw_rd() 함수 내역 {kv w=16,84}
| 기능 | 거리-도플러 맵 영상과 컬러바, 0 도플러선, 플롯 표식을 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — 자동 색범위 시 clim_rd_lo/hi, 축 제목 갱신 |
| 처 리 | 1 오른쪽 52 px를 컬러바로 남기고 축을 배치·입력 처리·배경을 그린다.<br>2 프레임과 rd_map_db가 있으면<br>  2.1 자동 색범위이면 하한 = 잡음바닥 − 1, 상한 = 잡음바닥 + 52 dB로 둔다.<br>  2.2 rd_map_db를 도플러빈(행) × 거리빈(열)으로 ui_imagesc()에 넘겨 컬러맵·이중선형 설정으로 그린다.<br>  2.3 0 m/s에 반투명 점선을, 각 플롯의 (거리, 시선속도)에 백색 원을 그린다.<br>  2.4 제목을 "Range-Doppler map AZ 방위° 거리빈 x 도플러빈"으로 갱신한다.<br>3 테두리·오버레이와 컬러바를 그린다. |
###### 4.1.9.5.2.3 app_draw_rti()
표: app_draw_rti() 함수 내역 {kv w=16,84}
| 기능 | RTI 링버퍼를 시간순으로 펼쳐 거리-시간 폭포 영상으로 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — rti_view, 자동 색범위 시 clim_rti_lo/hi, 축 범위 갱신 |
| 처 리 | 1 프레임과 rti_db가 있으면<br>  1.1 rti_view가 없거나 행·열 수가 바뀌었으면 재할당한다.<br>  1.2 k = 0…rows−1에 대해 (rti_head + 1 + k) mod rows 행을 k행으로 복사한다.<br>  1.3 축 전체범위를 x = [range_first, range_first + cols × step] km, y = [−rows × CPI 주기, 0] s로 설정한다.<br>2 축을 배치하고 입력 처리·배경을 그린다.<br>3 사본이 있으면 자동 색범위(잡음 상승분 보정, 44 dB 폭)를 적용하고 ui_imagesc()로 그린다.<br>4 테두리·오버레이와 컬러바를 그린다. |
###### 4.1.9.5.2.4 app_draw_spectrum()
표: app_draw_spectrum() 함수 내역 {kv w=16,84}
| 기능 | 스펙트럼 게이트 거리빈의 도플러 단면을 그림 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_app.c |
| 입 력 | App* a, UI_Rect r |
| 출 력 | 없음(void) — 축 제목 갱신 |
| 처 리 | 1 축을 배치하고 입력 처리·배경을 그린다.<br>2 프레임과 doppler_spectrum_db가 있으면 x0 = velocity_first, dx = velocity_step으로<br>  2.1 축 하한까지 반투명 면적(α 55)을 채운다.<br>  2.2 1.5 px 선으로 단면을 그린다.<br>  2.3 잡음바닥에 점선 수평선을 그린다.<br>  2.4 제목에 게이트 번호와 거리(km)를 쓴다.<br>3 테두리·오버레이를 그린다. |
