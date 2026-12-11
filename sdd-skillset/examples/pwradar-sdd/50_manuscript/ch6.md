# 6 참고사항
## 6.1 용어/약어 설명
본 문서에서 사용한 용어와 약어는 아래 표와 같다.
표: 용어 및 약어 {w=8,24,68}
| 순번 | 용어/약어 | 설 명 |
|---|---|---|
| 1 | ABI | Application Binary Interface. 컴파일된 라이브러리와 호출자 사이의 구조체 배치·호출 규약 약속. PWRC는 `PWR_ABI_VERSION`(7)으로 관리 |
| 2 | A-scope | 가로축 거리, 세로축 신호 세기(dB)의 1차원 전시 |
| 3 | AR(1) | 1차 자기회귀 과정. 클러터의 펄스 간 상관을 모의하는 데 사용 |
| 4 | CA/GO/SO/OS/TM-CFAR | Cell Averaging / Greatest Of / Smallest Of / Ordered Statistic / Trimmed Mean CFAR |
| 5 | CFAR | Constant False Alarm Rate. 배경 추정치에 비례하는 적응 임계값으로 일정 오경보확률을 유지하는 탐지 기법 |
| 6 | CNR | Clutter-to-Noise Ratio, 클러터 대 잡음비 |
| 7 | CPI | Coherent Processing Interval. 도플러 처리 한 번에 쓰는 펄스 묶음(기본 32펄스, 10.67 ms) |
| 8 | CSC | Computer Software Component, 소프트웨어 구성요소 |
| 9 | CSCI | Computer Software Configuration Item, 소프트웨어 형상항목 |
| 10 | CSU | Computer Software Unit, 소프트웨어 단위 |
| 11 | CTest | CMake에 포함된 시험 실행 도구 |
| 12 | dB(SNR) | 열잡음 바닥을 0 dB로 보정한 PWRS의 dB 척도. 표시 값이 곧 적분 후 신호대잡음비 |
| 13 | DFD | Data Flow Diagram, 데이터 흐름도 |
| 14 | 드웰(dwell) | 회전 안테나의 빔이 한 표적을 비추는 동안의 연속 CPI 구간 |
| 15 | ENU | East-North-Up 국지 직교좌표계. 추적 필터의 상태 좌표 |
| 16 | EWMA | Exponentially Weighted Moving Average, 지수가중이동평균 |
| 17 | FFT | Fast Fourier Transform, 고속 푸리에 변환 |
| 18 | GNN | Global Nearest Neighbour. 전역 최적 일대일 자료 연관 |
| 19 | 즉시모드 GUI | 위젯 상태 객체를 유지하지 않고 매 프레임 화면 구성 코드를 다시 실행하여 그리는 GUI 방식 |
| 20 | JV | Jonker-Volgenant 최단 증가 경로 할당 알고리즘 |
| 21 | LFM | Linear Frequency Modulation, 선형 주파수 변조(처프) 펄스 |
| 22 | M-of-N | 최근 N회 판정 중 M회 이상 히트이면 트랙을 확정하는 규칙(기본 3/5) |
| 23 | MTI | Moving Target Indication. 펄스 간 상쇄로 고정 클러터를 억제하는 필터 |
| 24 | Pfa | Probability of False Alarm, 셀당 오경보확률(기본 1×10⁻⁷) |
| 25 | PPI | Plan Position Indicator. 방위·거리 극좌표 평면 전시 |
| 26 | PPM | Portable Pixmap. Netpbm 영상 형식(P6 = 이진 RGB) |
| 27 | PRF / PRI | Pulse Repetition Frequency / Interval, 펄스 반복 주파수·주기 |
| 28 | PSL | Peak Sidelobe Level, 첨두 부엽 수준 |
| 29 | PWRC | PWRadarCore 신호처리 엔진 CSCI |
| 30 | PWRS | PWRadarSystem, 해상·공중 감시용 PW 레이다 탐지 시스템 소프트웨어 |
| 31 | PWRU | PWRadarUI 검증 콘솔 CSCI |
| 32 | RCS | Radar Cross Section, 레이다 반사 면적 |
| 33 | RMSE | Root Mean Square Error, 평균 제곱근 오차 |
| 34 | RTI | Range-Time Intensity. 가로 거리, 세로 시간의 폭포형 전시 |
| 35 | SNR | Signal-to-Noise Ratio, 신호대잡음비 |
| 36 | STC | Sensitivity Time Control. 근거리 수신 이득을 거리에 따라 낮추는 기능 |
| 37 | Swerling 0~4 | 표적 RCS 요동 통계 모델(0: 비요동, 1·2: 지수분포, 3·4: 카이제곱 4자유도, 1·3은 주사 간, 2·4는 펄스 간 요동) |
| 38 | TTT | Time To Track. 표적이 활동을 시작한 뒤 처음 트랙이 연결되기까지의 시간 |
| 39 | 거리-도플러 맵 | 가로 거리 빈, 세로 도플러(시선속도) 빈의 2차원 전력 영상 |
| 40 | 공정성 게이트 | 대기 중인 차단형 변경자가 있으면 작업자 스레드가 CPI 사이에서 잠금을 양보하게 하는 장치(`mutator_waiting`) |
| 41 | 삼중 버퍼 | 슬롯 3개로 생산자 비차단·소비자 무찢김을 보장하는 프레임 게시 구조 |
| 42 | 설정 우편함 | 비차단 세터가 변경 값을 적재하고 작업자가 CPI 경계에서 반영하는 공유 구역 |
| 43 | 작업자 스레드 | PWRC 내부에서 CPI 처리를 전담하는 스레드(이름 pwradar-dsp) |
| 44 | 플롯 / 트랙 | 한 표적에 대한 한 번의 위치 측정 / 연속 플롯을 연관해 추정한 표적의 궤적과 상태 |
## 6.2 기타 참고자료
본 문서 작성에 참고한 자료는 아래 표와 같다.
표: 참고자료 {w=8,46,46}
| 순번 | 자료명 | 비 고 |
|---|---|---|
| 1 | 방위사업청, 별첨 1-5 SW기술문서-03 소프트웨어설계기술서(SDD) 작성 서식 | 본 문서 서식의 기준 |
| 2 | PWRadarSystem 소스 코드 기준선 v1.0.0 (PWRadarCore, PWRadarUI, tools, CMakeLists.txt) | 설계 내용의 근거 |
| 3 | PWRadarSystem README.md (빌드·운용·설계 해설) | 기준선 동봉 문서. 본문 중 참조하는 ARCHITECTURE.md는 기준선에 포함되어 있지 않음 |
| 4 | PWRadarCore 공개 헤더 pwr_api.h, pwr_types.h, pwr_status.h, pwr_version.h | 인터페이스 데이터요소·스레드 규약의 근거 |
| 5 | 기준선 실행 결과: `PWRadarUI --selftest`, `--score 30`, `--capture 600` 출력 | 5장 시험 결과의 근거 |
| 6 | R. Jonker, A. Volgenant, "A shortest augmenting path algorithm for dense and sparse linear assignment problems," Computing, vol. 38, pp. 325–340, 1987 | C52 전역 할당 알고리즘 원전 |
| 7 | P. Swerling, "Probability of detection for fluctuating targets," IRE Trans. Information Theory, vol. IT-6, pp. 269–308, 1960 | C22 표적 요동 모델 원전 |
| 8 | H. Rohling, "Radar CFAR thresholding in clutter and multiple target situations," IEEE Trans. Aerospace and Electronic Systems, vol. AES-19, no. 4, pp. 608–621, 1983 | C41 순서통계량 CFAR 원전 |
