using System.Drawing;

namespace SddGen;

static partial class Figures
{
    public static string ScreenPng;   // set by Program for ui_annot

    public static void Render(string id, string png)
    {
        switch (id)
        {
            case "hwsw": HwSw(png); break;
            case "csci_core": CsciCore(png); break;
            case "csci_ui": CsciUi(png); break;
            case "component": Component(png); break;
            case "exec_dfd": ExecDfd(png); break;
            case "seq": Seq(png); break;
            case "runstate": RunState(png); break;
            case "ext_if": ExtIf(png); break;
            case "int_if": IntIf(png); break;
            case "triple": Triple(png); break;
            case "ui_annot": UiAnnot(png); break;
            default: throw new Exception("unknown figure " + id);
        }
    }

    const StringAlignment L = StringAlignment.Near, C = StringAlignment.Center, R = StringAlignment.Far;

    // ------------------------------------------------------------------ 1
    static void HwSw(string png)
    {
        using var c = new Canvas(155, 106);
        c.Ellipse(60, 2, 56, 11, "운용자 / 시험 자동화(CTest)", Canvas.Amber, Canvas.AmberD, 9);
        c.Group(3, 21, 40, 82, "하드웨어 (범용 x86-64 PC)", Canvas.GrayD);
        string[] hw = { "CPU (멀티코어)", "주기억장치 (RAM)", "그래픽 어댑터·모니터", "키보드·마우스", "보조기억장치 (파일)" };
        for (int k = 0; k < hw.Length; k++) c.Box(7, 27 + k * 12.3f, 32, 9.5f, hw[k], Canvas.Gray, Canvas.GrayD, 8.5f, false, 1.6f, k == 5);
        c.Group(50, 21, 102, 82, "소프트웨어", Canvas.BlueD);
        c.TitledBox(55, 27, 92, 16, "PWRU CSCI — PWRadarUI 검증 콘솔", "PWRadarUI.exe / PWRadarUI : 실시간 전시·운용 제어·명령행 무인 시험", Canvas.Green, Canvas.GreenD, 8.5f);
        c.TitledBox(55, 51, 92, 16, "PWRC CSCI — PWRadarCore 신호처리 엔진", "PWRadarCore.dll / libPWRadarCore.so : 수신신호 모의·신호처리·탐지·추적", Canvas.Blue, Canvas.BlueD, 8.5f);
        c.Box(55, 75, 92, 10, "OS 제공 라이브러리 — Windows: kernel32·user32·gdi32  /  Linux: libX11·pthread·libm", Canvas.Gray, Canvas.GrayD, 8f);
        c.Box(55, 89, 92, 10, "운영체제 — Windows 10/11 x64  |  Linux x86-64 (X Window System)", Canvas.Gray, Canvas.GrayD, 8.5f);
        c.Arrow(88, 13.2f, 88, 26.8f, null, false, true);
        c.Label(90, 17.5f, "화면·입력 / 명령행·종료코드", 7f, null, L);
        c.Arrow(80, 43, 80, 51, null, false, true);
        c.Label(78.5f, 45.3f, "C ABI 호출 (D-PWR-IEIR-001)", 7f, null, R);
        c.Arrow(new float[] { 147, 35, 150, 35, 150, 80, 147, 80 });
        c.Label(146, 45.3f, "윈도우·그리기 (D-PWR-IEIR-005)", 7f, null, R);
        c.Arrow(100, 67, 100, 75, null, false, true);
        c.Label(101.5f, 69.3f, "스레드·동기화·고해상도 시각", 7f, null, L);
        c.Arrow(100, 85, 100, 89, null, false, true);
        c.Arrow(43.3f, 94, 54.7f, 94, null, false, true);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 2,3
    static readonly (string title, string body)[] CoreCsc =
    {
        ("C1 엔진 제어 (ENG)", "C11 엔진 수명주기 관리\nC12 처리자원·보정 관리\nC13 실시간 CPI 처리 제어\nC14 프레임 게시\nC15 런타임 설정·표적 관리"),
        ("C2 신호 모의 (SIM)", "C21 파형·정합필터 생성\nC22 표적 반사신호 모의\nC23 클러터 모의\nC24 표적 운동·모의기 상태 관리"),
        ("C3 신호처리 (SPC)", "C31 펄스 압축\nC32 MTI 처리\nC33 도플러 처리·산출물 생성\nC34 전시영상 생성"),
        ("C4 표적 탐지 (DET)", "C41 CFAR 검출\nC42 피크선택·군집화\nC43 드웰 병합"),
        ("C5 표적 추적 (TRK)", "C51 칼만 필터\nC52 자료 연관\nC53 트랙 관리"),
        ("C6 설정·시나리오 (CFG)", "C61 레이다 설정 관리\nC62 검증 시나리오 관리\nC63 설정·시나리오 직렬화\nC64 명칭 변환"),
        ("C7 공통 기반 (LIB)", "C71 고속 푸리에 변환\nC72 수치 연산\nC73 플랫폼 추상화\nC74 ABI 무결성 검사"),
        ("C8 성능 검증 (VER)", "C81 추적 성능 채점\nC82 내장 자체시험"),
    };

    static void CsciCore(string png)
    {
        using var c = new Canvas(155, 92);
        c.Box(32.5f, 2, 90, 9, "PWRC CSCI — PWRadarCore 신호처리 엔진", Canvas.Blue, Canvas.BlueD, 9.5f, true);
        float w = 36.4f, gap = (155f - 4f - 4 * w) / 3f;
        c.VLine(77.5f, 11, 17, Canvas.Line, 0.3f);
        c.HLine(2 + w / 2, 2 + 3 * (w + gap) + w / 2, 17, Canvas.Line, 0.3f);
        c.VLine(77.5f, 17, 55, Canvas.Line, 0.3f);
        c.HLine(2 + w / 2, 2 + 3 * (w + gap) + w / 2, 55, Canvas.Line, 0.3f);
        for (int k = 0; k < 8; k++)
        {
            int col = k % 4, row = k / 4;
            float x = 2 + col * (w + gap), y = row == 0 ? 21 : 59;
            c.Arrow(x + w / 2, row == 0 ? 17 : 55, x + w / 2, y - 0.2f);
            c.TitledBox(x, y, w, 31, CoreCsc[k].title, CoreCsc[k].body, k == 0 ? Canvas.Blue : Canvas.Gray, k == 0 ? Canvas.BlueD : Canvas.GrayD, 7.6f);
        }
        c.Save(png);
    }

    static void CsciUi(string png)
    {
        (string, string)[] ui =
        {
            ("U1 응용 제어 (APP)", "U11 명령행 처리\nU12 콘솔 주 루프·화면 배치\nU13 운용 제어 패널\nU14 표적정보 보고 패널\nU15 신호 영상 전시 화면"),
            ("U2 전시 (DSP)", "U21 PPI 전시\nU22 과학 플롯\nU23 전시 이력 관리\nU24 컬러맵"),
            ("U3 GUI 프레임워크 (GUI)", "U31 즉시모드 위젯\nU32 소프트웨어 렌더러\nU33 글꼴 데이터"),
            ("U4 플랫폼 계층 (PLT)", "U41 Win32 플랫폼\nU42 X11 플랫폼"),
        };
        using var c = new Canvas(155, 58);
        c.Box(42.5f, 2, 70, 10, "PWRU CSCI — PWRadarUI 검증 콘솔", Canvas.Green, Canvas.GreenD, 9.5f, true);
        float w = 36.4f, gap = (155f - 4f - 4 * w) / 3f;
        c.VLine(77.5f, 12, 17, Canvas.Line, 0.3f);
        c.HLine(2 + w / 2, 2 + 3 * (w + gap) + w / 2, 17, Canvas.Line, 0.3f);
        for (int k = 0; k < 4; k++)
        {
            float x = 2 + k * (w + gap);
            c.Arrow(x + w / 2, 17, x + w / 2, 20.8f);
            c.TitledBox(x, 21, w, 34, ui[k].Item1, ui[k].Item2, k == 0 ? Canvas.Green : Canvas.Gray, k == 0 ? Canvas.GreenD : Canvas.GrayD, 7.6f);
        }
        c.Save(png);
    }

    // ------------------------------------------------------------------ 4
    static void Component(string png)
    {
        using var c = new Canvas(155, 92);
        c.Group(2, 5, 55, 84, "PWRU CSCI (PWRadarUI)", Canvas.GreenD);
        c.Box(8, 12, 43, 14, "U1 응용 제어 (APP)\nmain.c · ui_app.c", Canvas.Green, Canvas.GreenD, 8.5f, false);
        c.Box(8, 33, 43, 14, "U2 전시 (DSP)\nui_ppi · ui_plot · ui_history · ui_colormap", Canvas.Gray, Canvas.GrayD, 8f);
        c.Box(8, 54, 43, 13, "U3 GUI 프레임워크 (GUI)\nui_widget · ui_gfx · ui_font_data", Canvas.Gray, Canvas.GrayD, 8f);
        c.Box(8, 72, 43, 13, "U4 플랫폼 계층 (PLT)\nui_platform_win32 / _x11", Canvas.Gray, Canvas.GrayD, 8f);
        c.Arrow(29.5f, 26, 29.5f, 32.8f); c.Arrow(29.5f, 47, 29.5f, 53.8f); c.Arrow(29.5f, 67, 29.5f, 71.8f);
        c.Arrow(new float[] { 8, 19, 4.5f, 19, 4.5f, 78.5f, 7.8f, 78.5f }, null, true);
        // provided interface (lollipop)
        c.Group(70, 5, 83, 84, "PWRC CSCI (PWRadarCore)", Canvas.BlueD);
        c.HLine(65.6f, 70, 17, Canvas.Line, 0.35f);
        c.Ellipse(61, 14.5f, 5, 5, "", Color.White, Canvas.BlueD);
        c.Label(63.5f, 8.6f, "pwr_api.h", 7f, Canvas.BlueD, C, false);
        c.Label(63.5f, 11.6f, "(C ABI v7)", 7f, Canvas.BlueD, C, false);
        c.Arrow(new float[] { 51, 17, 60.8f, 17 }, null, true);
        c.Arrow(new float[] { 51, 40, 58, 40, 62, 19.8f }, null, true);
        c.Box(72.5f, 11, 24, 12, "C6 설정·시나리오\n(CFG)", Canvas.Gray, Canvas.GrayD, 7.8f);
        c.Box(99.5f, 11, 27, 12, "C1 엔진 제어\n(ENG)", Canvas.Blue, Canvas.BlueD, 8.5f, true);
        c.Box(129.5f, 11, 21.5f, 12, "C8 성능 검증\n(VER)", Canvas.Gray, Canvas.GrayD, 7.8f);
        c.Arrow(99.5f, 17, 96.7f, 17); c.Arrow(129.5f, 17, 126.7f, 17);
        float[] xs = { 72.5f, 92.8f, 113.1f, 133.4f }; float bw = 17.6f;
        string[] mid = { "C2 신호\n모의", "C3 신호\n처리", "C4 표적\n탐지", "C5 표적\n추적" };
        c.VLine(113, 23, 29, Canvas.Line, 0.3f);
        c.HLine(xs[0] + bw / 2, xs[3] + bw / 2, 29, Canvas.Line, 0.3f);
        c.Label(114.5f, 24.2f, "CPI 처리 순차 호출(작업자 스레드)", 6.5f, null, L, false);
        for (int k = 0; k < 4; k++)
        {
            c.Arrow(xs[k] + bw / 2, 29, xs[k] + bw / 2, 34.8f);
            c.Box(xs[k], 35, bw, 14, mid[k], Canvas.Blue, Canvas.BlueD, 8f);
            if (k < 3) c.Arrow(xs[k] + bw, 42, xs[k + 1] - 0.2f, 42, Canvas.BlueD, false, false, 0.45f);
            c.Arrow(xs[k] + bw / 2, 49, xs[k] + bw / 2, 65.8f, Canvas.GrayD, true);
        }
        c.Label(111.8f, 53, "데이터 큐브 → 플롯 → 트랙", 6.5f, Canvas.BlueD, C);
        c.Box(72.5f, 66, 78.5f, 15, "C7 공통 기반 (LIB)\nFFT · 수치 연산 · 플랫폼 추상화 · ABI 검사  (모든 CSC가 사용)", Canvas.Gray, Canvas.GrayD, 8f);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 5
    static void ExecDfd(string png)
    {
        string[] steps =
        {
            "수신신호 합성\nC22 · 출력 rx", "펄스 압축\nC31 · 출력 pc", "클러터 부가\nC23 · pc 갱신", "원시 프로파일\nC31 · profile_raw", "MTI 필터\nC32 · pc(유효 펄스)",
            "도플러 FFT·보정\nC33 · 출력 slow", "산출물 생성\nC33 · rd_pow/rd_db", "CFAR 검출\nC41 · 탐지 셀", "군집화·플롯\nC42 · detections", "드웰 병합\nC43 · 드웰 플롯",
            "추적 갱신\nC51~C53 · tracks", "PPI·RTI 영상\nC34 · ppi/rti", "통계·프레임 게시\nC14 · PWR_Frame", "표적 이동·빔 회전\nC24 · C13", "처리시간·부하율\nC13 · EWMA",
        };
        using var c = new Canvas(155, 116);
        c.Group(0.8f, 4, 153.4f, 92, "PWRC 작업자 스레드 — 1 CPI 처리 (proc_lock 보유, 기본 CPI 10.67 ms)", Canvas.BlueD);
        float w = 26.5f, gap = 4.6f, h = 17f;
        float[] ys = { 11, 44, 77 };
        for (int k = 0; k < 15; k++)
        {
            int row = k / 5, col = k % 5;
            if (row == 1) col = 4 - col;
            float x = 2 + col * (w + gap), y = ys[row];
            bool key = k == 0 || k == 7 || k == 10 || k == 12;
            c.Box(x, y, w, h, $"{k + 1}. " + steps[k], key ? Canvas.Blue : Canvas.Gray, key ? Canvas.BlueD : Canvas.GrayD, 7.6f);
            if (k % 5 != 4)
            {
                if (row == 1) c.Arrow(x, y + h / 2, x - gap + 0.2f, y + h / 2);
                else c.Arrow(x + w, y + h / 2, x + w + gap - 0.2f, y + h / 2);
            }
        }
        float xr = 2 + 4 * (w + gap) + w / 2, xl = 2 + w / 2;
        c.Arrow(xr, ys[0] + h, xr, ys[1] - 0.2f);
        c.Arrow(xl, ys[1] + h, xl, ys[2] - 0.2f);
        float x13 = 2 + 2 * (w + gap) + w / 2;
        c.Box(42, 103, 71, 9, "PWRU UI 스레드 — frame_acquire()/release()로 최신 프레임 소비", Canvas.Green, Canvas.GreenD, 8f);
        c.Arrow(x13, ys[2] + h, x13, 102.8f, Canvas.GreenD, true);
        c.Label(x13 + 1.5f, 97.3f, "삼중 버퍼 (D-PWR-IEIR-008)", 6.8f, Canvas.GreenD, L);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 6
    static void Seq(string png)
    {
        using var c = new Canvas(155, 134);
        float[] lx = { 12, 44, 78, 112, 142 };
        c.Ellipse(1, 3, 22, 10, "운용자", Canvas.Amber, Canvas.AmberD, 8.5f);
        c.Box(31, 3, 26, 10, "PWRU\nUI 스레드", Canvas.Green, Canvas.GreenD, 8f, true);
        c.Box(65, 3, 26, 10, "PWRC\n공개 API", Canvas.Blue, Canvas.BlueD, 8f, true);
        c.Box(98, 3, 28, 10, "작업자 스레드\npwr_worker_main", Canvas.Blue, Canvas.BlueD, 7.6f, true);
        c.Box(129, 3, 25, 10, "프레임 저장소\n(삼중 버퍼)", Canvas.Gray, Canvas.GrayD, 7.6f, true);
        foreach (var x in lx) c.VLine(x, 13, 131, Canvas.GrayD, 0.25f, true);
        void Msg(int a, int b, float y, string t, bool ret = false)
        {
            c.Arrow(lx[a], y, lx[b] + (b > a ? -0.3f : 0.3f), y, ret ? Canvas.GrayD : Canvas.Line, ret);
            float mx = (lx[a] + lx[b]) / 2f;
            c.Label(mx, y - 3.5f, t, 6.8f, Canvas.Ink, C, true);
        }
        void Self(int a, float y, string t)
        {
            float x = lx[a];
            c.Arrow(new float[] { x, y - 1.5f, x + 5, y - 1.5f, x + 5, y + 1.5f, x + 0.3f, y + 1.5f });
            c.Label(x + 6.2f, y - 1.6f, t, 6.8f, Canvas.Ink, L, true);
        }
        Msg(0, 1, 20, "콘솔 실행 / 시나리오 선택");
        Msg(1, 2, 27, "pwr_engine_create(cfg) → STOPPED");
        Msg(1, 2, 34, "pwr_engine_start()");
        Msg(2, 3, 41, "작업자 생성·RUNNING 통지(ctrl_cond)");
        c.Group(97, 46, 56, 28, "loop [CPI마다, 실시간 페이싱]", Canvas.BlueD);
        Self(3, 52, "설정 우편함 반영");
        Self(3, 59, "process_cpi() 1 CPI");
        Msg(3, 4, 69, "pwr_frame_publish()");
        c.Group(31, 79, 122, 30, "loop [UI 프레임마다]", Canvas.GreenD);
        Msg(1, 2, 86, "frame_release() (직전 프레임)");
        Msg(1, 2, 92, "pwr_engine_frame_acquire()");
        Msg(2, 4, 98, "최신 게시 슬롯 점유 (held)");
        Self(1, 104, "PPI·R-D·A-scope·RTI 그리기");
        Msg(0, 1, 115, "파라미터 조작 (슬라이더 등)");
        Msg(1, 2, 122, "pwr_engine_set_cfar() 등 → 우편함 저장 후 즉시 반환");
        Msg(1, 3, 129, "pwr_engine_destroy() → 작업자 종료·join");
        c.Save(png);
    }

    // ------------------------------------------------------------------ 7
    static void RunState(string png)
    {
        using var c = new Canvas(155, 92);
        c.Ellipse(10, 30, 36, 14, "STOPPED\n(정지)", Canvas.Gray, Canvas.GrayD, 8.5f);
        c.Ellipse(76, 6, 36, 14, "RUNNING\n(실행)", Canvas.Green, Canvas.GreenD, 8.5f);
        c.Ellipse(76, 56, 36, 14, "PAUSED\n(일시정지)", Canvas.Amber, Canvas.AmberD, 8.5f);
        c.Ellipse(122, 31, 31, 14, "FAULTED\n(고장)", Canvas.Rose, Canvas.RoseD, 8.5f);
        using (var br = new SolidBrush(Canvas.Ink)) c.G.FillEllipse(br, 1.5f * Canvas.PX, 35.5f * Canvas.PX, 3f * Canvas.PX, 3f * Canvas.PX);
        c.Arrow(4.5f, 37, 9.8f, 37);
        c.Label(3, 40.5f, "create()", 6.8f, null, L, false);
        c.Arrow(new float[] { 22, 30.4f, 22, 10, 76.4f, 10 });
        c.Label(48, 6.6f, "start()", 7f, null, C, false);
        c.Arrow(new float[] { 77, 16, 36, 16, 36, 30.2f });
        c.Label(56, 16.8f, "stop()", 7f, null, C, false);
        c.Arrow(88, 20, 88, 56);
        c.Label(86.5f, 36, "pause()", 7f, null, R, false);
        c.Arrow(100, 56, 100, 20);
        c.Label(101.5f, 36, "resume()", 7f, null, L, false);
        c.Arrow(new float[] { 76.5f, 66, 28, 66, 28, 44.2f });
        c.Label(52, 66.8f, "stop()", 7f, null, C, false);
        c.Arrow(new float[] { 111.5f, 11, 146, 11, 146, 31.6f }, Canvas.RoseD);
        c.Label(144.5f, 16.5f, "reconfigure() 실패", 6.8f, Canvas.RoseD, R, false);
        c.Label(144.5f, 20, "(모든 상태에서)", 6.8f, Canvas.RoseD, R, false);
        c.Arrow(new float[] { 123.5f, 35, 108.5f, 19 }, Canvas.RoseD, true);
        c.Label(137.5f, 47, "재구성 성공 후", 6.8f, Canvas.RoseD, C, false); c.Label(137.5f, 50.5f, "start()로 복귀", 6.8f, Canvas.RoseD, C, false);
        c.Box(2, 74, 74, 15, "step(n): STOPPED·PAUSED에서 호출 스레드가 n CPI를 직접 처리 (RUNNING이면 PWR_ERR_INVALID_STATE)", Canvas.Gray, Canvas.GrayD, 7.2f, false, 1.2f, false, 0.25f, true);
        c.Box(80, 74, 73, 15, "reset(): 상태 불변 — 시나리오 시각·빔·트랙·PPI/RTI 이력·통계 초기화 (설정·표적 목록 유지)", Canvas.Gray, Canvas.GrayD, 7.2f, false, 1.2f, false, 0.25f, true);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 8
    static void ExtIf(string png)
    {
        using var c = new Canvas(155, 100);
        c.Ellipse(2, 5, 30, 13, "운용자", Canvas.Amber, Canvas.AmberD, 9);
        c.Box(40, 4, 44, 15, "OS 윈도우 시스템\nWin32 USER/GDI · X11(Xlib)", Canvas.Gray, Canvas.GrayD, 8f);
        c.Box(104, 4, 46, 15, "외부 호스트 응용 (선택)\nC/C++ 등에서 DLL/so 직접 사용", Canvas.Gray, Canvas.GrayD, 8f, false, 1.6f, true);
        c.Box(2, 40, 30, 18, "CTest · 스크립트\n(무인 시험 자동화)", Canvas.Gray, Canvas.GrayD, 8f);
        c.Box(40, 38, 44, 22, "PWRU CSCI\nPWRadarUI 검증 콘솔", Canvas.Green, Canvas.GreenD, 9f, true);
        c.Box(104, 38, 46, 22, "PWRC CSCI\nPWRadarCore 신호처리 엔진", Canvas.Blue, Canvas.BlueD, 9f, true);
        c.Box(40, 80, 44, 16, "파일 시스템\n시나리오(*.txt) · 화면 캡처(*.ppm)", Canvas.Gray, Canvas.GrayD, 8f);
        c.Arrow(32.2f, 11.5f, 39.8f, 11.5f, null, false, true);
        c.Arrow(62, 19, 62, 38, null, false, true);
        c.Label(63.5f, 26.5f, "D-PWR-IEIR-005", 7f, Canvas.BlueD, L);
        c.Arrow(32, 49, 40, 49, null, false, true);
        c.Label(36, 61, "D-PWR-IEIR-004", 7f, Canvas.BlueD, C);
        c.Arrow(62, 60, 62, 80, null, false, true);
        c.Label(63.5f, 67, "D-PWR-IEIR-002 (시나리오)", 7f, Canvas.BlueD, L);
        c.Label(63.5f, 71, "D-PWR-IEIR-003 (캡처)", 7f, Canvas.BlueD, L);
        c.Arrow(84, 49, 104, 49, null, false, true);
        c.Label(94, 44, "D-PWR-IEIR-001", 7f, Canvas.BlueD, C);
        c.Label(94, 51.2f, "C ABI 함수 호출", 6.5f, null, C, false);
        c.Arrow(127, 19, 127, 38, null, true, true);
        c.Label(128.5f, 26.5f, "D-PWR-IEIR-001", 7f, Canvas.BlueD, L);
        c.Label(104, 86, "실선: 기준선 구성 연동", 7f, null, L, false);
        c.Label(104, 90, "점선: 재사용 시 선택적 연동", 7f, null, L, false);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 9
    static void IntIf(string png)
    {
        using var c = new Canvas(155, 112);
        c.TitledBox(2, 4, 30, 104, "PWRU UI 스레드", "", Color.FromArgb(246, 250, 243), Canvas.GreenD);
        c.TitledBox(123, 4, 30, 104, "PWRC 작업자", "", Color.FromArgb(244, 248, 253), Canvas.BlueD);
        c.Box(4, 14, 26, 12, "U1 app_step()\n(주 루프)", Canvas.Green, Canvas.GreenD, 7.6f);
        c.Box(4, 74, 26, 12, "U3 UI_Context\n(D-PWR-IEIR-012)", Canvas.Gray, Canvas.GrayD, 7f);
        c.Box(4, 92, 26, 12, "U4 이벤트 큐\n(D-PWR-IEIR-011)", Canvas.Gray, Canvas.GrayD, 7f);
        c.Arrow(17, 92, 17, 86.2f);
        c.Arrow(17, 74, 17, 26.2f, null, false, true);
        c.Box(125, 14, 26, 12, "pwr_worker_main()\n(페이싱 루프)", Canvas.Blue, Canvas.BlueD, 7f);
        c.Box(125, 50, 26, 40, "D-PWR-IEIR-009\nCPI 데이터 큐브\nrx → pc → slow\n→ rd_pow/rd_db\n→ 탐지 → 플롯\n→ 트랙", Color.FromArgb(222, 235, 247), Canvas.BlueD, 7f);
        c.Arrow(138, 26, 138, 49.8f);
        (float y, string t, Color f, Color e)[] mid =
        {
            (10, "D-PWR-IEIR-006 실행 제어\nctrl_lock + ctrl_cond · run_state / quit_flag", Canvas.Amber, Canvas.AmberD),
            (28, "D-PWR-IEIR-007 설정 우편함\npending_lock · pending_* · pending_flags", Canvas.Amber, Canvas.AmberD),
            (46, "proc_lock — 1 CPI 처리 / 전체 재구성 구간\nmutator_waiting 공정성 게이트", Canvas.Rose, Canvas.RoseD),
            (64, "D-PWR-IEIR-008 프레임 삼중 버퍼\nframe_lock · frames[3] · write/publish/held", Canvas.Amber, Canvas.AmberD),
            (84, "D-PWR-IEIR-010 진단 로그 콜백\nlog_fn(user, level, message)", Canvas.Gray, Canvas.GrayD),
        };
        foreach (var m in mid) c.Box(50, m.y, 55, 13, m.t, m.f, m.e, 7.3f);
        void LR(float y, string a, string b, bool rev1 = false, bool rev2 = false, bool both2 = false)
        {
            if (rev1) c.Arrow(50, y, 32.2f, y); else c.Arrow(32, y, 49.8f, y);
            if (rev2) c.Arrow(123, y, 105.2f, y, null, false, both2); else c.Arrow(105, y, 122.8f, y, null, false, both2);
            c.Label(41, y - 3.4f, a, 6.3f, null, C, false);
            c.Label(114, y - 3.4f, b, 6.3f, null, C, false);
        }
        LR(16.5f, "start/stop/pause", "대기·깨움");
        LR(34.5f, "set_*() 게시", "CPI 경계 반영");
        LR(52.5f, "reconfigure 등", "1 CPI 보유", false, true, true);
        LR(70.5f, "acquire/release", "게시", true, true);
        LR(90.5f, "로그 링버퍼", "pwr_log()", true, true);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 10
    static void Triple(string png)
    {
        using var c = new Canvas(155, 62);
        string[] t = { "슬롯 W (write_index)\n작업자가 기록 중\npublish·held가 아닌 슬롯", "슬롯 P (publish_index)\n가장 최근 완성 프레임", "슬롯 H (held_index)\n소비자 점유 중\nrefcount = 1" };
        Color[] f = { Canvas.Blue, Canvas.Green, Canvas.Amber };
        Color[] e = { Canvas.BlueD, Canvas.GreenD, Canvas.AmberD };
        for (int k = 0; k < 3; k++) c.Box(6 + k * 51, 14, 40, 22, t[k], f[k], e[k], 7.8f);
        c.Text(77.5f, 3, "PWR_FrameStore frames[PWR_FRAME_SLOTS = 3]  —  frame_lock 보호", 8.5f, true, Canvas.Ink, C);
        c.Arrow(46, 25, 56.8f, 25);
        c.Label(51.4f, 19.5f, "① 게시", 7f, Canvas.BlueD, C, false);
        c.Arrow(97, 25, 107.8f, 25);
        c.Label(102.4f, 19.5f, "② 획득", 7f, Canvas.GreenD, C, false);
        c.Arrow(new float[] { 128, 36, 128, 44, 26, 44, 26, 36.2f }, Canvas.GrayD, true);
        c.Label(77, 45.3f, "③ release 후 다음 CPI의 쓰기 대상으로 재사용 (작업자는 P·H를 피해 W 선택)", 7f, Canvas.GrayD, C, false);
        c.Text(77.5f, 53, "생산자(작업자)는 소비자를 기다리지 않고, 소비자는 찢김 없는 완결 스냅숏만 본다.", 7.6f, false, Canvas.Ink, C);
        c.Save(png);
    }

    // ------------------------------------------------------------------ 11
    static void UiAnnot(string png)
    {
        using var shot = Image.FromFile(ScreenPng);
        float W = 160f, s = W / shot.Width;           // mm per screen px
        float H = shot.Height * s;
        using var c = new Canvas(W, H + 2);
        c.G.DrawImage(shot, 0, 0, W * Canvas.PX, H * Canvas.PX);
        (int x, int y, int w, int h, string id)[] regions =
        {
            (2, 2, 1488, 34, "U-0001"), (2, 40, 283, 780, "U-0002~0007"), (1490, 3, 46, 32, "U-0008"),
            (291, 40, 440, 436, "U-0009"), (738, 40, 433, 436, "U-0010"), (291, 483, 440, 337, "U-0011"),
            (738, 483, 433, 337, "U-0012"), (1179, 40, 358, 482, "U-0013"), (1179, 530, 358, 290, "U-0014"), (2, 824, 1536, 19, "U-0015"),
        };
        var red = Color.FromArgb(230, 40, 40);
        foreach (var r in regions)
        {
            c.Rect(r.x * s, r.y * s, r.w * s, r.h * s, red, 0.45f);
            using var f = Canvas.F(7.5f, true);
            var sz = c.G.MeasureString(r.id, f, 100000, StringFormat.GenericTypographic);
            float bx = r.x * s + 0.8f, by = r.y * s + 0.8f;
            if (r.id == "U-0008") { bx = r.x * s - sz.Width / Canvas.PX - 2.5f; by = r.y * s + 0.6f; }
            if (r.id == "U-0015") { bx = 120f; by = r.y * s - 4.6f; }
            if (r.id == "U-0001") { bx = 72f; by = r.y * s + 0.6f; }
            using (var br = new SolidBrush(red)) c.G.FillRectangle(br, bx * Canvas.PX, by * Canvas.PX, sz.Width + 1.6f * Canvas.PX, sz.Height + 0.6f * Canvas.PX);
            using (var wb = new SolidBrush(Color.White)) c.G.DrawString(r.id, f, wb, (bx + 0.8f) * Canvas.PX, (by + 0.3f) * Canvas.PX, StringFormat.GenericTypographic);
        }
        c.Save(png);
    }
}
