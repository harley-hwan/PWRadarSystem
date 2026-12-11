#### 3.2.2.12 U4 플랫폼 계층 CSC(PLT)
U4 CSC는 PWRU CSCI가 운영체제와 만나는 유일한 지점으로, 창 하나, 입력 이벤트 큐 하나, 그리고 화면에 복사할 32비트 프레임버퍼 하나만 제공한다(`ui_platform.h` 머리 주석). 공통 인터페이스 `ui_platform.h`(D-PWR-IEIR-005 윈도우 시스템, D-PWR-IEIR-011 UI 이벤트 큐)를 Windows에서는 U41(`ui_platform_win32.c`, user32·gdi32)이, Linux에서는 U42(`ui_platform_x11.c`, libX11)가 구현한다. 두 소스는 CMake GLOB으로 항상 함께 컴파일되며, 대상 플랫폼이 아닌 쪽은 `typedef` 하나만 남는 빈 번역 단위가 된다. 프레임버퍼 위의 모든 화소는 U32 소프트웨어 렌더러가 만들기 때문에 두 플랫폼의 화면은 화소 단위로 같다.
U4의 처리는 모두 UI 주 스레드에서 U12 `app_step()`의 호출로 진행되며 자체 스레드는 없다. 프로그램 시작 시 `app_create()`가 `ui_plat_create()`로 1680×980 클라이언트 영역의 창과 프레임버퍼를 만든다. 매 프레임 U12는 먼저 `ui_plat_poll()`을 반복 호출한다. U4는 내부 큐가 비어 있을 때만 운영체제 메시지(Win32 메시지 또는 X11 이벤트)를 비차단으로 꺼내 `UI_Event`로 변환해 256개 원형 큐에 넣고, 큐 앞에서부터 하나씩 반환한다. U12는 `UI_EV_QUIT`이면 루프를 끝내고, 나머지 이벤트는 U31 `ui_ctx_event()`에 넘긴다. 이어서 U12가 `ui_plat_pixels()`·`ui_plat_width()`·`ui_plat_height()`·`ui_plat_stride()`로 프레임버퍼를 받아 그림을 그리고, 그리기가 끝나면 `ui_plat_set_cursor()`로 위젯이 요청한 커서를 적용한 뒤 `ui_plat_present()`로 프레임버퍼를 창에 복사한다. 마지막으로 `ui_plat_now_s()`로 측정한 프레임 소요 시간이 1/60 s보다 짧으면 `ui_plat_sleep_s()`로 나머지를 기다린다.
화소 형식은 호스트 바이트 순서의 0xAARRGGBB이다. 이는 리틀엔디언 메모리에서 B, G, R, A 순서가 되므로 Win32 32비트 BI_RGB DIB와 X11 24/32비트 TrueColor 비주얼이 변환 없이 그대로 받아들인다. 창 크기가 바뀌면 U4가 새 크기로 프레임버퍼를 다시 할당하고 `UI_EV_RESIZE`를 큐에 넣는다. 이전 프레임버퍼 포인터는 다음 RESIZE까지만 유효하므로 U12는 프레임마다 포인터와 크기를 새로 조회한다. 창이 가려졌다 드러나면 U4가 마지막 프레임을 다시 복사하므로(WM_PAINT, Expose) 응용의 다음 프레임을 기다리지 않고 화면이 복구된다.
```flow
캡션: U4 CSC 실행개념 도식화
방향: 세로
창·프레임버퍼 생성 | ui_plat_create(), 1680×980
운영체제 입력 수신 | Win32 메시지, X11 이벤트
UI_Event 변환·큐 적재 | 원형 큐 256개
이벤트 인출 | ui_plat_poll() 반복, QUIT이면 종료
프레임버퍼 조회·그리기 | U12 화면 구성, U3 렌더링
커서 적용·화면 복사 | BitBlt 또는 XPutImage
프레임 페이싱 | ui_plat_now_s(), ui_plat_sleep_s()
```
##### 3.2.2.12.1 U41 Win32 플랫폼 CSU
U41 CSU는 Windows에서 창 생성, 메시지 처리, DIB 섹션 프레임버퍼 관리, 화면 복사, 커서·제목 설정, 고해상도 시각과 정밀 수면을 수행한다.
○ 실행 계기: `ui_plat_poll()`이 호출될 때 내부 큐가 비어 있으면 `PeekMessage(PM_REMOVE)`로 스레드 메시지 큐를 비차단으로 읽고 `TranslateMessage()`·`DispatchMessage()`로 창 프로시저 `ui_wndproc()`를 실행한다. 창 프로시저는 마우스·휠·키·문자·크기·닫기 메시지를 `UI_Event`로 바꾸어 내부 큐에 넣는다. 이 과정은 큐에 이벤트가 생기거나 메시지가 없어질 때까지 반복된다.
○ 제어 흐름: 프레임버퍼는 메모리 DC에 선택된 32비트 하향식 DIB 섹션이므로 화면 표시는 `BitBlt()` 한 번으로 끝나고 형식 변환이나 중간 복사가 없다. WM_PAINT는 마지막 프레임을 다시 복사하고, WM_ERASEBKGND는 배경 지우기를 생략해 깜빡임을 막는다. 창 닫기(WM_CLOSE)는 창을 파괴하지 않고 `UI_EV_QUIT`만 보내어, 종료 절차를 응용의 정상 경로(`app_destroy()`)가 진행하게 한다.
○ 동시성: 창과 메시지 큐는 생성한 스레드에 귀속되므로 모든 함수는 UI 주 스레드에서만 호출한다. 내부 큐는 창 프로시저(생산)와 `ui_plat_poll()`(소비)이 같은 스레드에서 다루므로 잠금이 없다.
○ 예외처리·동적 할당: 생성 시 플랫폼 구조체 1개를 `calloc()`으로 할당하고, 창 크기가 바뀔 때마다 DIB를 다시 만든다. 큐가 가득 차면 가장 최근 이벤트를 버린다.
###### 3.2.2.12.1.1 Win32 메시지 처리·표시 다이어그램
아래 그림은 한 프레임 동안 U41이 Win32 메시지를 이벤트로 바꾸어 전달하고 프레임버퍼를 표시하는 순서를 나타낸다.
```flow
캡션: U41 Win32 메시지 처리·표시 흐름
방향: 세로
ui_plat_poll() 호출 | U12 app_step() 입력 단계
? 내부 큐가 비었는가 | 아니오: 큐 앞 이벤트 반환
PeekMessage(PM_REMOVE) | 메시지 없으면 0 반환
메시지 번역·디스패치 | TranslateMessage, DispatchMessage
ui_wndproc() 메시지 변환 | 마우스, 휠, 키, 문자, 크기, 닫기
WM_SIZE이면 DIB 재할당 | ui_resize_dib(), RESIZE 적재
UI_Event 큐 적재 | 가득 차면 최신 폐기
ui_plat_present() | GetDC, BitBlt SRCCOPY, ReleaseDC
```
##### 3.2.2.12.2 U42 X11 플랫폼 CSU
U42 CSU는 Linux X Window System에서 디스플레이 연결, TrueColor 비주얼 선택, 창 생성, 이벤트 처리, XImage 프레임버퍼 관리, 화면 복사, 커서·제목 설정, 단조 시각과 수면을 수행한다.
○ 실행 계기: `ui_plat_poll()`이 호출될 때 내부 큐가 비어 있으면 `ui_pump()`가 `XPending()`이 0보다 큰 동안 `XNextEvent()`로 이미 도착한 이벤트만 읽는다. 따라서 차단 없이 X 서버 이벤트를 `UI_Event`로 바꾸어 큐에 넣는다.
○ 제어 흐름: 프레임버퍼는 클라이언트 메모리 버퍼를 감싼 ZPixmap XImage이며 `XPutImage()`와 `XFlush()`로 표시한다. MIT-SHM 확장은 libXext 의존성을 추가하므로 쓰지 않는다(소스 주석: 콘솔 프레임률에서는 전송이 병목이 아니다). X11에는 더블클릭 개념이 없으므로 400 ms·4 px 안의 왼쪽 버튼 재누름을 더블클릭으로 합성해 Win32와 같은 표시(wheel = 2)를 붙인다. 창 관리자의 닫기 요청은 WM_DELETE_WINDOW 프로토콜로 받아 `UI_EV_QUIT`으로 전달한다.
○ 동시성: Xlib 연결은 UI 주 스레드에서만 사용하며 `XInitThreads()`를 호출하지 않는다. 내부 큐는 같은 스레드의 펌프와 인출이 다루므로 잠금이 없다.
○ 예외처리·동적 할당: 디스플레이를 열 수 없거나 24/32비트 TrueColor 비주얼이 없으면 원인 문자열을 남기고 생성을 실패한다. 다른 형식으로 잘못 그리는 대신 오류로 보고하는 것이 설계 결정이다(소스 머리 주석). 창 크기가 바뀔 때마다 `calloc()`으로 화소 버퍼를 새로 할당한다.
###### 3.2.2.12.2.1 X11 이벤트 처리·표시 다이어그램
아래 그림은 한 프레임 동안 U42가 X 서버 이벤트를 이벤트로 바꾸어 전달하고 프레임버퍼를 표시하는 순서를 나타낸다.
```flow
캡션: U42 X11 이벤트 처리·표시 흐름
방향: 세로
ui_plat_poll() 호출 | U12 app_step() 입력 단계
? 내부 큐가 비었는가 | 아니오: 큐 앞 이벤트 반환
XPending() 확인 | 0이면 펌프 종료
XNextEvent() 수신 | 도착한 이벤트만 처리
이벤트 종류별 변환 | 닫기 요청, 크기, 노출, 포인터, 버튼, 키
ConfigureNotify이면 XImage 재할당 | ui_resize_image(), RESIZE 적재
UI_Event 큐 적재 | 가득 차면 최신 폐기
ui_plat_present() | XPutImage, XFlush
```
