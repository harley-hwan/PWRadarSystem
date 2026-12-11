### 4.1.12 U4 플랫폼 계층 CSC(PLT)
U4 CSC는 PWRU CSCI의 운영체제 의존 코드를 두 번역 단위에 격리한다. 공통 계약 `PWRadarUI/src/ui_platform.h`가 창·입력·프레임버퍼·시각 인터페이스를 정의하고, Windows에서는 U41(`ui_platform_win32.c`)이 user32·gdi32만으로, Linux에서는 U42(`ui_platform_x11.c`)가 libX11만으로 이를 구현한다. CMake는 `PWRadarUI/src/*.c`를 GLOB으로 모아 두 파일을 항상 컴파일하며, 대상이 아닌 플랫폼에서는 ISO C의 빈 번역 단위 금지를 피하려고 사용되지 않는 `typedef` 하나만 남긴다. Windows 링크 대상은 user32·gdi32, Linux 링크 대상은 libX11·libm이다(`CMakeLists.txt`). 확장 라이브러리(libXext, winmm)나 GUI 툴킷은 사용하지 않는다.
U4가 외부에 제공하는 인터페이스는 윈도우 시스템 인터페이스(D-PWR-IEIR-005)와 UI 이벤트 큐(D-PWR-IEIR-011)이며 공통 자료형은 다음과 같다. 화소는 호스트 바이트 순서의 0xAARRGGBB 32비트 값으로, 리틀엔디언 메모리에서는 B, G, R, A 순서가 된다. 이 형식은 Win32 32비트 BI_RGB DIB와 X11 24/32비트 TrueColor 비주얼의 화소 배치와 같으므로 두 플랫폼 모두 변환하지 않는다(`ui_platform.h` 머리 주석).
표: U4 공통 인터페이스 자료형 {w=18,22,60}
| 구분 | 이 름 | 내 용 |
|---|---|---|
| 불투명형 | UI_Platform | 플랫폼별 창·프레임버퍼·이벤트 큐 상태(정의는 U41·U42 각자) |
| 열거형 | UI_EventType | NONE 0, QUIT, RESIZE, MOUSE_DOWN, MOUSE_UP, MOUSE_MOVE, MOUSE_LEAVE, WHEEL, KEY_DOWN, KEY_UP, TEXT |
| 열거형 | UI_MouseButton, UI_Modifier | 왼쪽 0·가운데 1·오른쪽 2 / SHIFT 1·CTRL 2·ALT 4(비트 마스크) |
| 열거형 | UI_Key | 인쇄 가능 키는 ASCII 값(대문자 A~Z, 0~9), BACKSPACE 8, TAB 9, ENTER 13, ESCAPE 27, SPACE 32, DELETE 127, 방향키·HOME·END·PAGE_UP·PAGE_DOWN·INSERT·F1~F12는 256부터 |
| 구조체 | UI_Event | int32 필드 10개(40바이트): type, x·y(클라이언트 화소), button, wheel(휠 눈금, MOUSE_DOWN에서 2는 더블클릭), key, mods, width·height(RESIZE), codepoint(TEXT) |
| 열거형 | UI_Cursor | ARROW, HAND, CROSS, SIZE_WE, SIZE_NS, TEXT, COUNT |
| 함수 | ui_plat_create(), ui_plat_destroy() | 창·프레임버퍼 생성(실패 시 NULL과 원인 문자열), 해제 |
| 함수 | ui_plat_poll(), ui_plat_wait() | 이벤트 1건 인출(없으면 0), 이벤트 도착 또는 제한 시간까지 대기 |
| 함수 | ui_plat_pixels(), ui_plat_width(), ui_plat_height(), ui_plat_stride() | 프레임버퍼 포인터(다음 RESIZE까지 유효)와 크기, stride(화소 단위, 폭과 동일) |
| 함수 | ui_plat_present(), ui_plat_set_cursor(), ui_plat_set_title() | 프레임버퍼 화면 복사, 커서 모양 지정, 창 제목 지정 |
| 함수 | ui_plat_now_s(), ui_plat_sleep_s() | 단조 시각(초), 수면(코어 라이브러리 시계와 분리하여 UI의 시간 측정이 PWRadarCore에 링크 의존하지 않게 함) |
U4의 함수는 모두 UI 주 스레드에서 U12가 호출한다. 현 기준선에서 `ui_plat_wait()`와 `ui_plat_set_title()`은 호출처가 없다. 헤더 주석은 `ui_plat_wait()`를 레이다 일시정지 중의 저비용 대기 용도로 기술하지만, U12는 일시정지 중에도 `ui_plat_sleep_s()`로 1/60 s 주기를 유지한다.
표: U4 CSC 구성 {w=12,13,21,22,32}
| CSU | 설계 식별자 | 소스 파일 | 주요 자료구조 | 기능 요약 |
|---|---|---|---|---|
| U41 Win32 플랫폼 | D-PWR-ECRR-003 | PWRadarUI/src/ui_platform_win32.c<br>ui_platform.h | UI_Platform(HWND, 메모리 DC, DIB 섹션, 이벤트 큐 256) | 창 클래스 등록·창 생성, 창 프로시저 메시지→이벤트 변환, 32비트 하향식 DIB 프레임버퍼, BitBlt 표시, QPC 시각, Sleep+바쁜 대기 수면 |
| U42 X11 플랫폼 | D-PWR-ECRR-004 | PWRadarUI/src/ui_platform_x11.c<br>ui_platform.h | UI_Platform(Display, Window, GC, XImage, 이벤트 큐 256) | 디스플레이 연결·TrueColor 비주얼 선택, X 이벤트→이벤트 변환·더블클릭 합성, XImage 프레임버퍼, XPutImage 표시, CLOCK_MONOTONIC 시각, nanosleep 수면 |
#### 4.1.12.1 U41 Win32 플랫폼 CSU(D-PWR-ECRR-003)
##### 4.1.12.1.1 설계 제한사항
**창과 클래스.** 창 클래스 "PWRadarUIWindow"를 `CS_HREDRAW | CS_VREDRAW | CS_OWNDC | CS_DBLCLKS` 스타일로 등록한다. 클래스 커서(`hCursor`)와 배경 브러시는 NULL로 두어, 커서는 WM_SETCURSOR에서 직접 지정하고 배경은 WM_ERASEBKGND에서 지우지 않는다(전체를 BitBlt가 덮음). 같은 프로세스에서 다시 생성할 때 생기는 `ERROR_CLASS_ALREADY_EXISTS`는 오류로 보지 않는다. 창은 `WS_OVERLAPPEDWINDOW` 스타일이며 `AdjustWindowRect()`로 테두리를 더해 클라이언트 영역이 요청 크기(U12는 1680×980)가 되도록 하고, 위치는 `CW_USEDEFAULT`로 운영체제에 맡긴다. UI 문자열이 ASCII와 자체 렌더러가 그리는 기호뿐이므로 와이드 문자열 변환을 없애려고 ANSI 응용으로 빌드한다(소스 주석, `UNICODE` 미정의).
**창 프로시저 결합.** `CreateWindowEx()`의 생성 인수로 플랫폼 구조체 포인터를 넘기고, WM_NCCREATE에서 이를 `GWLP_USERDATA`에 저장한다. 그 이전 메시지와 포인터가 없는 메시지는 `DefWindowProc()`로 넘긴다. 이 방식으로 전역 변수 없이 창마다 상태를 찾는다.
**프레임버퍼.** `CreateDIBSection()`으로 32비트 `BI_RGB`, `biHeight` 음수(하향식 행) DIB를 만들어 `CreateCompatibleDC(NULL)` 메모리 DC에 선택한다. DIB 메모리가 곧 프레임버퍼이므로 표시가 `BitBlt(SRCCOPY)` 한 번으로 끝나고, 중간 복사나 형식 변환이 없다(소스 머리 주석). stride는 폭과 같다(32비트 화소는 행 끝 4바이트 정렬을 항상 만족). 크기가 같으면 재할당하지 않으며, 새 DIB는 0(검정)으로 초기화한다.
$$ 프레임버퍼 크기 = 4·W·H 바이트,   화소 (x, y) 주소 = pixels + y·W + x
**메시지 변환 규칙.** 창 프로시저는 메시지마다 `GetKeyState()`로 Shift·Ctrl·Alt 상태를 읽어 이벤트의 mods에 넣는다.
○ 포인터: WM_MOUSEMOVE는 좌표를 부호 있는 16비트로 해석하여(포인터 포착 중 창 밖 음수 좌표 허용) MOUSE_MOVE로 보낸다. 첫 이동 때 `TrackMouseEvent(TME_LEAVE)`를 등록하여 WM_MOUSELEAVE를 MOUSE_LEAVE로 받는다.
○ 버튼: 왼쪽·가운데·오른쪽 DOWN/UP을 MOUSE_DOWN/UP으로 보낸다. 누를 때 `SetCapture()`, 놓을 때 `ReleaseCapture()`를 호출하여, 끌기 중 포인터가 창 밖으로 나가도 놓음 이벤트를 받는다. `CS_DBLCLKS` 때문에 왼쪽 두 번째 누름은 WM_LBUTTONDBLCLK로 오며, 이를 wheel = 2가 붙은 MOUSE_DOWN으로 보낸다. 위젯 계층은 이를 일반 누름과 더블클릭 표시로 함께 해석한다.
○ 휠: WM_MOUSEWHEEL의 화면 좌표를 `ScreenToClient()`로 바꾸고 눈금 수를 정수 나눗셈으로 구한다.
$$ wheel = trunc( GET_WHEEL_DELTA_WPARAM(wp) / WHEEL_DELTA ),   WHEEL_DELTA = 120
○ 키: WM_KEYDOWN/WM_SYSKEYDOWN과 WM_KEYUP/WM_SYSKEYUP을 `ui_translate_key()`로 변환하여 KEY_DOWN/KEY_UP으로 보낸다. 변환되는 키는 A~Z, 0~9, F1~F12, 방향키, Home, End, PgUp, PgDn, Insert, Delete, Backspace, Tab, Enter, Esc, Space, `VK_OEM_PLUS`('+'), `VK_OEM_MINUS`('-'), `VK_OEM_PERIOD`('.'), `VK_OEM_COMMA`(',')이고, 그 밖의 키는 버린다. F10은 WM_SYSKEYDOWN으로 도착하는데, 이를 `DefWindowProc()`로 넘기지 않고 0을 반환하여 기본 동작인 메뉴 모드 진입을 막는다.
○ 문자: `TranslateMessage()`가 만든 WM_CHAR 중 32 이상이고 127이 아닌 값을 TEXT로 보낸다. ANSI 창이므로 값은 시스템 ANSI 코드 페이지의 문자 코드이다. 숫자 편집 필드가 ASCII만 받으므로 기능 영향은 없다.
○ 창: WM_SIZE(폭·높이 > 0)는 DIB를 다시 할당하고 RESIZE를 보낸다. 최소화(크기 0)에서는 아무것도 하지 않는다. WM_PAINT는 마지막 프레임을 다시 복사하고, WM_CLOSE는 창을 파괴하지 않고 QUIT만 보낸다.
**이벤트 큐.** 크기 256의 원형 큐(실제 수용 255개)이며, 생산자(창 프로시저)와 소비자(`ui_plat_poll()`)가 같은 스레드에 있어 잠금이 없다. 가득 차면 새 이벤트를 버린다.
$$ next = (tail + 1) mod 256,   빈 큐: head = tail,   가득 참: next = head
**시각과 수면.** `ui_plat_now_s()`는 QPC 절대값을 주파수로 나눈 초를 반환한다(주파수는 최초 호출 때 정적 변수에 저장). `ui_plat_sleep_s()`는 남은 시간이 2 ms를 넘는 동안 (남은 시간 − 1 ms)만큼 `Sleep()`하고, 그 이하에서는 `YieldProcessor()`로 바쁜 대기한다. `Sleep()`은 스케줄러 양자 단위로만 해상되어 프레임 페이싱이 고르지 않게 되므로, 마지막 1 ms를 바쁜 대기로 채워 winmm의 `timeBeginPeriod()` 없이 표시 주기를 고르게 한다는 것이 설계 근거이다(소스 주석). s ≤ 0이면 `SwitchToThread()`로 양보만 한다.
**알려진 제한사항(기준선 v1.0.0).**
○ 키 변환표에 `VK_OEM_2`('/' 키)와 숫자 키패드가 없다(`ui_platform_win32.c`:120~152). U12 `app_hotkeys()`의 '/' 도움말 단축키는 동작하지 않으며, F1 단축키만 동작한다.
○ 휠 눈금을 120으로 정수 나눗셈하고 나머지를 누적하지 않으므로(`ui_platform_win32.c`:287), 정밀 터치패드처럼 120 미만의 delta를 보내는 장치의 스크롤은 버려진다.
○ `CS_DBLCLKS` 스타일에서 오른쪽·가운데 버튼을 더블클릭 간격 안에 다시 누르면 WM_RBUTTONDBLCLK·WM_MBUTTONDBLCLK가 오는데, 창 프로시저는 이를 처리하지 않는다(`ui_platform_win32.c`:252~254). 그 결과 두 번째 누름이 버려진다. U2는 오른쪽 클릭으로 커서 고정을 전환하고(`ui_plot.c`:342) 가운데 버튼으로 이동 끌기를 시작하므로(`ui_plot.c`:372), 빠르게 반복 입력하면 두 번째 동작이 누락된다.
○ 창 테두리를 끌어 크기를 바꾸는 동안 `DispatchMessage()`는 운영체제의 크기 조절 모달 루프에서 돌아오지 않으므로 `app_step()`이 실행되지 않는다. 이때 WM_SIZE가 새로 만든 DIB는 0으로 채워져 있고 WM_PAINT가 그대로 복사하므로, 조절이 끝날 때까지 새 영역이 검게 표시된다.
○ 소스와 빌드 설정에 DPI 인식 선언(매니페스트, `SetProcessDpiAwareness` 등)이 없다. 화면 배율이 100%를 넘는 환경에서는 운영체제가 창 비트맵을 확대 표시한다.
○ 남은 시간이 2 ms를 넘을 때의 `Sleep()`은 시스템 타이머 해상도만큼 늦게 깨어날 수 있으므로, 실제 프레임 주기가 1/60 s를 넘을 수 있다.
○ 구조체 필드 `quit`은 WM_CLOSE·WM_DESTROY에서 설정만 되고 읽는 곳이 없다. 종료 판단은 QUIT 이벤트로만 이루어진다.
표: U41 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ Windows 대상 빌드(_WIN32), user32·gdi32 링크<br>○ 모든 함수는 창을 생성한 UI 주 스레드에서 호출<br>○ ui_plat_create(): w, h > 0(1 미만은 1로 보정), err가 있으면 err_cap 크기 버퍼<br>○ 프레임버퍼 포인터는 다음 RESIZE 이벤트 전까지만 사용 |
| 오류, 예외처리 | ○ ui_plat_create(): 구조체 할당 실패("out of memory"), RegisterClassEx 실패(오류 번호 포함), CreateWindowEx 실패(오류 번호 포함), 메모리 DC·DIB 생성 실패("DIB creation failed") 시 원인 문자열 기록, 자원 해제 후 NULL 반환<br>○ 클래스 중복 등록(ERROR_CLASS_ALREADY_EXISTS)은 허용<br>○ WM_SIZE의 DIB 재할당 실패 시 RESIZE 미발생, 프레임버퍼 NULL, ui_plat_present() 무동작<br>○ 알 수 없는 키 폐기, 큐 가득 참 시 최신 이벤트 폐기<br>○ NULL 플랫폼 인수는 무동작 또는 0·NULL 반환 |
| 입력에 대한 응답 및 응답시간 | ○ 입력 지연은 최대 1프레임(U12 1/60 s 주기마다 ui_plat_poll()로 비차단 인출)<br>○ ui_plat_present(): BitBlt 1회 동기 복사<br>○ 수면 정밀도: 끝 구간 2 ms 이하는 바쁜 대기, 그 앞 구간은 Sleep() 해상도<br>○ 시각 해상도: QPC 주기 |
| 메모리 사용 | ○ UI_Platform 1개(calloc): 이벤트 큐 256 × 40바이트 = 10,240바이트 포함<br>○ DIB 4·W·H 바이트(1680×980 기준 6,585,600바이트), 크기 변경 시 재할당<br>○ GDI 객체: 창, 메모리 DC, DIB, 시스템 커서 6종(LoadCursor 공유 자원) |
| 데이터 전송방법 | ○ 운영체제 → U41: 스레드 메시지 큐(PeekMessage)와 창 프로시저 콜백<br>○ U41 → U12: 원형 큐의 UI_Event 값 복사(ui_plat_poll())<br>○ U12 → 화면: 공유 DIB 메모리에 직접 그린 뒤 BitBlt(SRCCOPY)로 창 DC에 복사 |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 처리 없음<br>○ 비동기 사건은 윈도우 메시지로만 수신하며 ui_plat_poll() 안의 DispatchMessage()에서 동기 처리<br>○ 콘솔 Ctrl+C·창 닫힘·로그오프는 main.c의 SetConsoleCtrlHandler 처리기가 종료 플래그만 설정하고, 주 루프가 다음 app_step() 경계에서 정상 종료 경로로 빠져나감 |
##### 4.1.12.1.2 함수설명
표: U41 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct UI_Platform | UI_Platform | 창 핸들, 메모리 DC, DIB·이전 비트맵, 화소 포인터·폭·높이, 커서 6종·현재 커서, 이벤트 큐·head·tail, 마우스 좌표, 수정키, 이탈 추적 여부, quit |
| ^^ | #define | UI_EVENT_QUEUE, UI_WNDCLASS_NAME | 이벤트 큐 크기 256, 창 클래스 이름 "PWRadarUIWindow" |
| ^^ | static LARGE_INTEGER | freq(ui_plat_now_s() 지역 정적) | QPC 주파수(최초 호출 시 설정) |
| 함수 | static void | ui_push() | 원형 큐에 이벤트 적재(가득 차면 폐기) |
| ^^ | static void | ui_push_simple() | 현재 좌표·수정키로 단순 이벤트 적재 |
| ^^ | static void | ui_release_dib() | 이전 비트맵 복원 후 DIB 삭제 |
| ^^ | static int | ui_resize_dib() | 32비트 하향식 DIB 섹션 (재)생성·0 초기화 |
| ^^ | static int32_t | ui_translate_key() | 가상 키 코드 → UI_Key 변환 |
| ^^ | static uint32_t | ui_current_mods() | GetKeyState로 Shift·Ctrl·Alt 상태 수집 |
| ^^ | static LRESULT CALLBACK | ui_wndproc() | 창 프로시저: Win32 메시지 → UI_Event 변환 |
| ^^ | UI_Platform* | ui_plat_create() | 창 클래스 등록, 커서 적재, 창·메모리 DC·DIB 생성, 표시 |
| ^^ | void | ui_plat_destroy() | DIB·메모리 DC 해제, 창 파괴, 구조체 해제 |
| ^^ | int | ui_plat_poll() | 큐가 비었으면 메시지 펌프 후 이벤트 1건 인출 |
| ^^ | void | ui_plat_wait() | 큐가 비었으면 MsgWaitForMultipleObjects(QS_ALLINPUT)로 대기(호출처 없음) |
| ^^ | uint32_t* / int32_t | ui_plat_pixels(), ui_plat_width(), ui_plat_height(), ui_plat_stride() | 프레임버퍼 포인터·폭·높이·stride(= 폭) 조회 |
| ^^ | void | ui_plat_present() | GetDC·BitBlt(SRCCOPY)·ReleaseDC로 화면 복사 |
| ^^ | void | ui_plat_set_cursor() | 커서가 바뀐 경우에만 SetCursor |
| ^^ | void | ui_plat_set_title() | SetWindowText로 창 제목 지정(호출처 없음) |
| ^^ | double | ui_plat_now_s() | QPC 값 / 주파수(초) |
| ^^ | void | ui_plat_sleep_s() | Sleep + 끝 구간 YieldProcessor 바쁜 대기 수면 |
###### 4.1.12.1.2.1 ui_wndproc()
표: ui_wndproc() 함수 내역 {kv w=16,84}
| 기능 | 창 메시지를 UI_Event로 변환하여 내부 큐에 적재하고, 그리기·커서·크기 메시지를 처리 |
| 모함수명 | 운영체제(DispatchMessage(), CreateWindowEx(), DestroyWindow() 경유) |
| 소스파일명 | PWRadarUI/src/ui_platform_win32.c |
| 입 력 | HWND hwnd, UINT msg, WPARAM wp, LPARAM lp |
| 출 력 | LRESULT(처리한 메시지는 0 또는 TRUE, 그 밖은 DefWindowProc() 결과), 내부 큐·DIB·좌표 갱신 |
| 처 리 | 1 GWLP_USERDATA에서 플랫폼 포인터를 얻는다.<br>  1.1 없으면 WM_NCCREATE일 때 생성 인수를 저장하고 DefWindowProc()로 넘긴다.<br>2 ui_current_mods()로 수정키 상태를 갱신한다.<br>3 메시지 종류별로 처리한다.<br>  3.1 WM_CLOSE는 QUIT를 적재하고 0을 반환한다(창 유지). WM_DESTROY는 quit을 설정하고, WM_ERASEBKGND는 1을 반환한다.<br>  3.2 WM_SIZE는 폭·높이가 양수이고 ui_resize_dib()가 성공하면 RESIZE를 적재한다.<br>  3.3 WM_PAINT는 BeginPaint 후 메모리 DC를 BitBlt하고 EndPaint한다.<br>  3.4 WM_SETCURSOR는 클라이언트 영역(HTCLIENT)이면 현재 커서를 지정하고 TRUE를 반환한다.<br>  3.5 WM_MOUSEMOVE는 좌표를 갱신하고, 추적 중이 아니면 TrackMouseEvent(TME_LEAVE)를 등록한 뒤 MOUSE_MOVE를 적재한다. WM_MOUSELEAVE는 추적을 해제하고 MOUSE_LEAVE를 적재한다.<br>  3.6 버튼 메시지는 MOUSE_DOWN/UP과 버튼 번호를 만들고, WM_LBUTTONDBLCLK이면 wheel = 2를 붙이며, 누름은 SetCapture(), 놓음은 ReleaseCapture() 후 적재한다.<br>  3.7 WM_MOUSEWHEEL은 화면 좌표를 클라이언트 좌표로 바꾸고 delta/120을 wheel로 적재한다.<br>  3.8 키 메시지는 ui_translate_key()로 변환해 알려진 키만 KEY_DOWN/UP으로 적재하고, WM_SYSKEYDOWN F10이면 0을 반환한다.<br>  3.9 WM_CHAR는 32 이상이고 127이 아니면 TEXT를 적재한다.<br>4 그 밖의 메시지는 DefWindowProc()로 넘긴다. |
창 프로시저는 응용 코드를 직접 호출하지 않고 이벤트만 적재한다. 따라서 메시지 처리와 응용 상태 변경이 분리되고, 응용은 프레임 경계에서만 입력을 소비한다. WM_PAINT 재복사는 크기 조절과 가림에서 화면 잔상이 생기지 않게 하기 위한 것이다(소스 머리 주석).
###### 4.1.12.1.2.2 ui_resize_dib()
표: ui_resize_dib() 함수 내역 {kv w=16,84}
| 기능 | 요청 크기의 32비트 하향식 DIB 섹션 프레임버퍼를 (재)생성 |
| 모함수명 | ui_plat_create(), ui_wndproc()(WM_SIZE) |
| 소스파일명 | PWRadarUI/src/ui_platform_win32.c |
| 입 력 | UI_Platform* p, int32_t w, int32_t h |
| 출 력 | int 성공 1, 실패 0, p->dib·pixels·width·height 갱신 |
| 처 리 | 1 w, h가 1 미만이면 1로 보정한다.<br>2 프레임버퍼가 있고 크기가 같으면 1을 반환한다.<br>3 ui_release_dib()로 이전 비트맵을 메모리 DC에 되돌리고 DIB를 삭제한다.<br>4 BITMAPINFOHEADER를 폭 w, 높이 −h(하향식), 평면 1, 32비트, BI_RGB로 채운다.<br>5 CreateDIBSection()으로 DIB와 화소 메모리를 얻고, 실패하면 0을 반환한다.<br>6 DIB를 메모리 DC에 선택하고 이전 비트맵을 보관한다.<br>7 화소 포인터·크기를 기록하고 4·w·h 바이트를 0으로 지운 뒤 1을 반환한다. |
하향식 DIB를 쓰므로 0행이 화면 맨 위가 되어 U32의 행 주소 계산과 일치한다. 운영체제가 소유한 DIB 메모리에 응용이 직접 그리므로 별도의 사본이 필요 없다.
###### 4.1.12.1.2.3 ui_plat_poll()
표: ui_plat_poll() 함수 내역 {kv w=16,84}
| 기능 | 내부 큐가 비었으면 Win32 메시지를 펌프하고 이벤트 1건을 인출 |
| 모함수명 | app_step() |
| 소스파일명 | PWRadarUI/src/ui_platform_win32.c |
| 입 력 | UI_Platform* p, UI_Event* out |
| 출 력 | int 이벤트를 꺼냈으면 1, 없으면 0, *out에 이벤트 |
| 처 리 | 1 p 또는 out이 NULL이면 0을 반환한다.<br>2 큐가 비어 있는 동안 반복한다.<br>  2.1 PeekMessage(PM_REMOVE)로 메시지를 꺼내고, 없으면 0을 반환한다.<br>  2.2 TranslateMessage()와 DispatchMessage()로 창 프로시저를 실행한다.<br>3 큐 앞 이벤트를 *out에 복사하고 head를 1 증가(mod 256)시킨 뒤 1을 반환한다. |
큐에 이벤트가 하나라도 생기면 펌프를 멈추고 반환하므로 한 번의 호출이 메시지를 과도하게 처리하지 않는다. U12는 0을 받을 때까지 반복 호출하여 그 시점까지 도착한 입력을 모두 소비한다.
###### 4.1.12.1.2.4 ui_plat_sleep_s()
표: ui_plat_sleep_s() 함수 내역 {kv w=16,84}
| 기능 | 요청 시간 동안 수면하되 마지막 구간은 바쁜 대기로 정밀 보정 |
| 모함수명 | app_step()(프레임 페이싱, 창이 8 px 미만일 때 20 ms 대기) |
| 소스파일명 | PWRadarUI/src/ui_platform_win32.c |
| 입 력 | double s(수면 시간, 초) |
| 출 력 | 없음(void) |
| 처 리 | 1 s ≤ 0이면 SwitchToThread()로 양보하고 반환한다.<br>2 deadline = ui_plat_now_s() + s로 둔다.<br>3 남은 시간 left = deadline − 현재가 0 이하가 될 때까지 반복한다.<br>  3.1 left > 2 ms이면 Sleep((left − 1 ms)를 ms 정수로 절사)한다.<br>  3.2 그렇지 않으면 YieldProcessor()를 실행한다. |
수면을 여러 번의 `Sleep()`과 짧은 바쁜 대기로 나누므로 시스템 타이머 해상도를 바꾸지 않고도 마감 시각에 가깝게 깨어난다. 바쁜 대기는 프레임당 최대 약 2 ms이다.
#### 4.1.12.2 U42 X11 플랫폼 CSU(D-PWR-ECRR-004)
##### 4.1.12.2.1 설계 제한사항
**디스플레이와 비주얼.** `XOpenDisplay(NULL)`로 `DISPLAY` 환경변수의 서버에 연결한다. 기본 화면에서 깊이 24의 TrueColor 비주얼을 찾고, 없으면 깊이 32를 찾는다. 둘 다 없으면 "no 24/32-bit TrueColor visual on this display" 오류로 생성을 실패한다. 다른 비주얼에서 잘못 그리는 대신 오류로 보고하는 것이 설계 결정이다(소스 머리 주석). 선택한 비주얼로 `XCreateColormap(AllocNone)` 컬러맵을 만들고 창 속성으로 지정한다.
**창.** `XCreateWindow()`로 (0, 0) 위치에 요청 크기의 InputOutput 창을 만든다(실제 배치는 창 관리자가 정함). 이벤트 마스크는 Exposure, StructureNotify, KeyPress, KeyRelease, ButtonPress, ButtonRelease, PointerMotion, LeaveWindow, FocusChange이다. 창 이름은 `XStoreName()`으로 지정한다. `WM_DELETE_WINDOW` 프로토콜을 등록하여 창 관리자의 닫기 요청을 ClientMessage로 받는다. 최소 크기 힌트 960×640을 지정해 콘솔이 쓸 수 없는 크기로 줄어들지 않게 한다. 글꼴 커서 6종(left_ptr, hand2, crosshair, sb_h_double_arrow, sb_v_double_arrow, xterm)을 만들고 화살표를 기본으로 지정한 뒤 창을 표시한다.
**프레임버퍼.** `calloc()`으로 4·W·H 바이트 버퍼를 할당하고, `XCreateImage()`로 ZPixmap 형식(bitmap_pad 32, 행 길이 4·W 바이트)의 XImage를 만든다. XImage가 버퍼를 소유하므로 `XDestroyImage()`가 버퍼까지 해제한다. 새 버퍼를 먼저 할당한 뒤 이전 이미지를 해제하므로 할당 실패 시 이전 프레임버퍼가 유지된다. 표시는 `XPutImage()`로 전체 영역을 서버에 전송하고 `XFlush()`로 내보낸다. MIT-SHM 공유 메모리 확장은 libXext 의존성을 추가하므로 쓰지 않으며, 콘솔 프레임률에서는 전송이 병목이 아니라는 것이 설계 근거이다(소스 머리 주석).
**이벤트 변환 규칙.** `ui_pump()`는 `XPending()`이 0보다 큰 동안만 `XNextEvent()`를 호출하므로 대기하지 않는다.
○ ClientMessage의 첫 데이터가 WM_DELETE_WINDOW이면 QUIT를 보낸다.
○ ConfigureNotify에서 크기가 바뀌었으면 XImage를 다시 할당하고 RESIZE를 보낸다.
○ Expose(count = 0, 연속 노출의 마지막)에서 마지막 프레임을 다시 전송한다.
○ MotionNotify는 MOUSE_MOVE, LeaveNotify는 MOUSE_LEAVE로 보낸다.
○ Button4·Button5 누름은 WHEEL +1·−1로 보내고 놓음은 무시한다. Button2는 가운데, Button3은 오른쪽, 그 밖은 왼쪽 버튼으로 MOUSE_DOWN/UP을 보낸다.
○ 왼쪽 누름 시간 간격과 위치 차가 다음 조건을 만족하면 wheel = 2를 붙여 더블클릭으로 표시한다.
$$ 0 < t − t_prev < 400 ms,   |x − x_prev| ≤ 4 px,   |y − y_prev| ≤ 4 px
○ KeyPress/KeyRelease는 `XLookupString()`(버퍼 31바이트)으로 KeySym과 문자열을 얻는다. `ui_translate_keysym()`로 변환한 키를 KEY_DOWN/UP으로 보내고, KeyPress의 문자열 중 32 이상이고 127이 아닌 각 바이트를 TEXT로 보낸다. 변환되는 키는 a~z(대문자로 정규화), A~Z, 0~9, F1~F12, 방향키, Home, End, Prior, Next, Insert, Delete, BackSpace, Tab, Return·KP_Enter(ENTER), Escape, space, plus·equal('+'), minus, period, comma이다.
수정키는 이벤트의 state 필드에서 ShiftMask, ControlMask, Mod1Mask(Alt)를 읽는다. 이벤트 큐는 U41과 같은 256개 원형 큐이며 가득 차면 새 이벤트를 버린다.
**시각과 수면.** `ui_plat_now_s()`는 `CLOCK_MONOTONIC` 시각(초)을 반환하고 실패하면 0.0을 반환한다. `ui_plat_sleep_s()`는 `nanosleep()`을 쓰고 시그널로 중단되면(EINTR) 남은 시간으로 다시 수면한다. s ≤ 0이면 즉시 반환한다(Win32는 양보).
**알려진 제한사항(기준선 v1.0.0).**
○ 버튼 번호 분기가 Button2·Button3 외의 모든 버튼을 왼쪽으로 처리하므로(`ui_platform_x11.c`:378~381), 수평 스크롤(Button6·Button7)과 뒤로·앞으로 버튼(Button8·Button9)이 왼쪽 버튼 누름·놓음으로 보고되어 의도하지 않은 클릭이 생긴다.
○ `ui_plat_wait()`의 `tv_usec` 계산은 `(suseconds_t)(소수부) * 1000000`으로, 형변환이 곱셈보다 먼저 적용되어 항상 0이 된다(`ui_platform_x11.c`:466~467). 1초 미만의 제한 시간이 사라지며, 현 기준선에는 호출처가 없어 잠재 결함이다.
○ 키 변환표에 `XK_slash`가 없다(`ui_platform_x11.c`:116~151). Win32와 마찬가지로 '/' 도움말 단축키가 동작하지 않는다.
○ 비주얼 선택 시 채널 마스크(red·green·blue mask)와 서버 이미지 바이트 순서를 검사하지 않는다. 0xAARRGGBB 무변환 전송은 일반적인 리틀엔디언 서버의 0x00FF0000·0x0000FF00·0x000000FF 배치를 전제로 한다.
○ 입력 방법(XIM) 없이 `XLookupString()`을 쓰므로 문자 입력은 Latin-1 범위의 바이트에 한정된다. 숫자 편집 필드가 ASCII만 받으므로 기능 영향은 없다.
○ FocusChange 마스크를 선택했지만 FocusIn/FocusOut을 처리하지 않는다. 컬러맵은 명시적으로 해제하지 않고 연결 종료 시 서버의 자원 회수에 맡긴다.
○ X 오류 처리기(`XSetErrorHandler()`, `XSetIOErrorHandler()`)를 설치하지 않으므로 Xlib 기본 처리기가 적용되며, 서버 연결이 끊기면 정상 종료 경로를 거치지 않고 프로세스가 종료된다.
○ main.c는 플랫폼 계층의 차단 호출이 EINTR로 돌아오기를 기대하여 SA_RESTART 없이 시그널 처리기를 설치하지만, `ui_plat_sleep_s()`는 EINTR 시 다시 수면한다. 따라서 종료 플래그는 수면이 끝난 뒤 다음 루프 판정에서 확인되며 지연은 최대 한 프레임 주기이다.
표: U42 CSU 설계 제한사항 {w=20,80}
| 구 분 | 내 용 |
|---|---|
| 입력조건 | ○ 비Windows 대상 빌드, libX11 링크, DISPLAY 환경변수로 접근 가능한 X 서버<br>○ 기본 화면에 깊이 24 또는 32의 TrueColor 비주얼 존재<br>○ 모든 함수는 UI 주 스레드에서 호출(XInitThreads 미사용)<br>○ 프레임버퍼 포인터는 다음 RESIZE 이벤트 전까지만 사용 |
| 오류, 예외처리 | ○ ui_plat_create(): 구조체 할당 실패, 디스플레이 연결 실패("cannot open the X display (is DISPLAY set?)"), 비주얼 없음, XCreateWindow 실패, GC·XImage 생성 실패 시 원인 문자열 기록, 자원 해제 후 NULL 반환<br>○ XImage 재할당 실패 시 RESIZE 미발생(버퍼 할당 실패면 이전 프레임버퍼 유지)<br>○ 알 수 없는 키 폐기, 큐 가득 참 시 최신 이벤트 폐기<br>○ clock_gettime 실패 시 0.0, nanosleep EINTR 시 재수면<br>○ X 프로토콜·연결 오류는 Xlib 기본 처리기에 위임 |
| 입력에 대한 응답 및 응답시간 | ○ 입력 지연은 최대 1프레임(U12 1/60 s 주기마다 비차단 펌프)<br>○ ui_plat_present(): 전체 프레임 XPutImage 전송 + XFlush, 화면 반영은 X 서버 처리 시점에 따름<br>○ 더블클릭 판정 창 400 ms·4 px<br>○ 시각 해상도: CLOCK_MONOTONIC |
| 메모리 사용 | ○ UI_Platform 1개(calloc): 이벤트 큐 256 × 40바이트 = 10,240바이트 포함<br>○ 화소 버퍼 4·W·H 바이트(calloc, XImage 소유), 크기 변경 시 재할당<br>○ X 서버 자원: 창, GC, 컬러맵, 글꼴 커서 6종<br>○ 지역 버퍼: XLookupString 32바이트 |
| 데이터 전송방법 | ○ X 서버 → U42: Xlib 연결의 이벤트 큐(XPending·XNextEvent)<br>○ U42 → U12: 원형 큐의 UI_Event 값 복사(ui_plat_poll())<br>○ U12 → 화면: 클라이언트 버퍼에 직접 그린 뒤 XPutImage로 X 프로토콜 전송(공유 메모리 미사용) |
| 인터럽트 처리조건 | ○ 하드웨어 인터럽트 처리 없음<br>○ X 서버의 비동기 이벤트는 ui_plat_poll() 안의 ui_pump()에서 동기 처리<br>○ SIGINT·SIGTERM·SIGHUP은 main.c 처리기가 종료 플래그만 설정하고, nanosleep은 EINTR 시 남은 시간으로 재수면하므로 플래그는 다음 app_step() 경계에서 확인 |
##### 4.1.12.2.2 함수설명
표: U42 CSU 변수·함수 목록 {w=10,24,30,36}
| 구분 | 형식(반환 값) | 이 름 | 기 능 |
|---|---|---|---|
| 변수 | struct UI_Platform | UI_Platform | Display·화면 번호·창·GC·비주얼·깊이, XImage·화소 포인터·폭·높이, WM_DELETE_WINDOW 원자, 커서 6종·현재 커서, 이벤트 큐·head·tail, 마우스 좌표·수정키, 직전 왼쪽 누름 시각·좌표 |
| ^^ | #define | UI_EVENT_QUEUE | 이벤트 큐 크기 256 |
| 함수 | static void | ui_push() | 원형 큐에 이벤트 적재(가득 차면 폐기) |
| ^^ | static void | ui_release_image() | XImage(버퍼 포함) 또는 단독 버퍼 해제 |
| ^^ | static int | ui_resize_image() | 화소 버퍼 할당과 ZPixmap XImage (재)생성 |
| ^^ | static int32_t | ui_translate_keysym() | KeySym → UI_Key 변환(소문자는 대문자로) |
| ^^ | static uint32_t | ui_translate_state() | 이벤트 state → Shift·Ctrl·Alt 비트 |
| ^^ | UI_Platform* | ui_plat_create() | 디스플레이 연결, 비주얼 선택, 창·GC·XImage·커서 생성, 표시 |
| ^^ | void | ui_plat_destroy() | 커서·XImage·GC·창 해제 후 디스플레이 연결 종료 |
| ^^ | static void | ui_pump() | 도착한 X 이벤트를 UI_Event로 변환·적재 |
| ^^ | int | ui_plat_poll() | 큐가 비었으면 ui_pump() 후 이벤트 1건 인출 |
| ^^ | void | ui_plat_wait() | 큐·Xlib 큐가 비었으면 연결 소켓에 select() 대기(호출처 없음) |
| ^^ | uint32_t* / int32_t | ui_plat_pixels(), ui_plat_width(), ui_plat_height(), ui_plat_stride() | 프레임버퍼 포인터·폭·높이·stride(= 폭) 조회 |
| ^^ | void | ui_plat_present() | XPutImage 전체 전송 + XFlush |
| ^^ | void | ui_plat_set_cursor() | 커서가 바뀐 경우에만 XDefineCursor |
| ^^ | void | ui_plat_set_title() | XStoreName으로 창 제목 지정(호출처 없음) |
| ^^ | double | ui_plat_now_s() | CLOCK_MONOTONIC 시각(초) |
| ^^ | void | ui_plat_sleep_s() | nanosleep 수면(EINTR 재시도) |
###### 4.1.12.2.2.1 ui_pump()
표: ui_pump() 함수 내역 {kv w=16,84}
| 기능 | Xlib 연결에 도착해 있는 이벤트를 모두 읽어 UI_Event로 변환·적재 |
| 모함수명 | ui_plat_poll() |
| 소스파일명 | PWRadarUI/src/ui_platform_x11.c |
| 입 력 | UI_Platform* p |
| 출 력 | 없음(void), 내부 큐·XImage·좌표·수정키·직전 누름 정보 갱신 |
| 처 리 | 1 XPending()이 0보다 큰 동안 XNextEvent()로 이벤트를 하나 읽는다.<br>2 ClientMessage이고 데이터가 WM_DELETE_WINDOW이면 QUIT를 적재한다.<br>3 ConfigureNotify이고 크기가 달라졌으면 ui_resize_image()가 성공할 때 RESIZE(새 폭·높이)를 적재한다.<br>4 Expose이고 count = 0이며 이미지가 있으면 전체 XPutImage로 다시 전송한다.<br>5 MotionNotify는 좌표·수정키를 갱신하고 MOUSE_MOVE를, LeaveNotify는 MOUSE_LEAVE를 적재한다.<br>6 ButtonPress/Release는 좌표·수정키를 갱신한다.<br>  6.1 Button4·5이면 누름일 때만 WHEEL ±1을 적재하고 다음 이벤트로 간다.<br>  6.2 그 밖은 버튼 번호를 가운데·오른쪽·왼쪽으로 정하고, 왼쪽 누름이면 400 ms·4 px 조건으로 wheel = 2를 붙인 뒤 직전 누름 시각·좌표를 갱신한다.<br>  6.3 MOUSE_DOWN/UP을 적재한다.<br>7 KeyPress/Release는 수정키를 갱신하고 XLookupString()으로 KeySym·문자열을 얻는다.<br>  7.1 변환된 키가 있으면 KEY_DOWN/UP을 적재한다.<br>  7.2 KeyPress이면 문자열의 각 바이트 중 32 이상이고 127이 아닌 값을 TEXT로 적재한다.<br>8 그 밖의 이벤트는 무시한다. |
XPending()으로 도착 여부를 먼저 확인하므로 펌프가 X 서버 이벤트를 기다리며 멈추지 않는다. X11에는 더블클릭 개념이 없어 합성하되, 표시 방식은 Win32 백엔드와 같게 맞추어(wheel = 2) 위젯 계층이 플랫폼을 구분하지 않게 하였다(소스 주석).
###### 4.1.12.2.2.2 ui_plat_create()
표: ui_plat_create() 함수 내역 {kv w=16,84}
| 기능 | X 서버에 연결하여 TrueColor 창과 XImage 프레임버퍼를 생성하고 표시 |
| 모함수명 | app_create() |
| 소스파일명 | PWRadarUI/src/ui_platform_x11.c |
| 입 력 | const char* title(NULL이면 "PWRadarUI"), int32_t w, int32_t h, char* err, size_t err_cap |
| 출 력 | UI_Platform*(실패 시 NULL), err에 실패 원인 |
| 처 리 | 1 구조체를 calloc()으로 할당하고, 실패하면 "out of memory"를 기록하고 NULL을 반환한다.<br>2 XOpenDisplay(NULL)로 연결하고, 실패하면 DISPLAY 설정 확인 문구를 기록하고 반환한다.<br>3 기본 화면에서 TrueColor 깊이 24 비주얼을 찾고, 없으면 깊이 32를 찾는다. 둘 다 없으면 오류를 기록하고 연결을 닫는다.<br>4 비주얼용 컬러맵과 배경·테두리·이벤트 마스크를 설정하여 XCreateWindow()로 창을 만든다.<br>5 XStoreName(), WM_DELETE_WINDOW 프로토콜 등록, 최소 크기 960×640 힌트를 지정한다.<br>6 XCreateGC()와 ui_resize_image(w, h)를 수행하고, 실패하면 ui_plat_destroy() 후 NULL을 반환한다.<br>7 글꼴 커서 6종을 만들고 화살표 커서를 창에 지정한다.<br>8 XMapWindow()와 XFlush()로 창을 표시하고 구조체를 반환한다. |
창은 응용이 요청한 클라이언트 크기로 만들어지며, 첫 ConfigureNotify에서 창 관리자가 정한 실제 크기가 다르면 프레임버퍼가 다시 할당되고 RESIZE가 전달된다.
###### 4.1.12.2.2.3 ui_resize_image()
표: ui_resize_image() 함수 내역 {kv w=16,84}
| 기능 | 요청 크기의 화소 버퍼와 ZPixmap XImage를 (재)생성 |
| 모함수명 | ui_plat_create(), ui_pump()(ConfigureNotify) |
| 소스파일명 | PWRadarUI/src/ui_platform_x11.c |
| 입 력 | UI_Platform* p, int32_t w, int32_t h |
| 출 력 | int 성공 1, 실패 0, p->image·pixels·width·height 갱신 |
| 처 리 | 1 w, h가 1 미만이면 1로 보정한다.<br>2 프레임버퍼가 있고 크기가 같으면 1을 반환한다.<br>3 calloc()으로 4·w·h 바이트 버퍼를 할당하고, 실패하면 0을 반환한다(이전 이미지 유지).<br>4 ui_release_image()로 이전 XImage와 버퍼를 해제한다.<br>5 XCreateImage(비주얼, 깊이, ZPixmap, 오프셋 0, 버퍼, w, h, bitmap_pad 32, 행 길이 4·w)를 호출한다.<br>  5.1 실패하면 버퍼를 해제하고 0을 반환한다.<br>6 화소 포인터·크기를 기록하고 1을 반환한다. |
버퍼를 새로 할당한 뒤에 이전 이미지를 해제하므로, 메모리가 부족할 때 기존 프레임버퍼로 계속 표시할 수 있다. 행 길이를 4·w로 지정하여 U32가 가정하는 stride(= 폭)와 일치시킨다.
###### 4.1.12.2.2.4 ui_plat_wait()
표: ui_plat_wait() 함수 내역 {kv w=16,84}
| 기능 | 이벤트가 도착하거나 제한 시간이 지날 때까지 X 연결 소켓에서 대기 |
| 모함수명 | 없음(현 기준선 호출처 없음) |
| 소스파일명 | PWRadarUI/src/ui_platform_x11.c |
| 입 력 | UI_Platform* p, double timeout_s |
| 출 력 | 없음(void) |
| 처 리 | 1 p가 NULL이면 반환한다.<br>2 내부 큐에 이벤트가 있거나 XPending() > 0이면 즉시 반환한다.<br>3 ConnectionNumber()로 연결 파일 기술자를 얻어 읽기 집합에 넣는다.<br>4 tv_sec = 제한 시간의 정수부로 둔다.<br>5 tv_usec = (suseconds_t)(소수부)·1000000으로 계산한다(형변환이 먼저 적용되어 항상 0).<br>6 select()로 읽기 가능 또는 제한 시간까지 대기한다. |
XPending()을 먼저 확인하는 것은 Xlib가 이미 읽어 둔 이벤트가 있으면 소켓에 데이터가 없어도 처리할 이벤트가 있기 때문이다. 5단계 결함으로 1초 미만의 제한 시간은 0이 되어 즉시 반환하므로, 이 함수를 사용하려면 소수부에 1000000을 곱한 뒤 형변환하도록 고쳐야 한다(알려진 제한사항).
