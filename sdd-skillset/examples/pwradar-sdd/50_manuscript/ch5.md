# 5 요구사항 추적성
본 장은 소프트웨어 설계 식별자와 소프트웨어 요구사항 식별자, 소프트웨어 시험 식별자 사이의 추적성을 기술한다. 1.2.2절에서 밝힌 바와 같이 PWRS에는 정식 SRS와 소프트웨어 시험기술서(STD)가 없으므로, 요구사항 식별자는 구현 기능에서 도출한 잠정 식별자이고, 시험 식별자는 기준선에 이미 구현되어 실행 가능한 자동 시험(내장 자체시험, 시나리오 채점, 빌드 점검, 화면 캡처)에 부여한 식별자이다. 자동 시험으로 검증되지 않는 항목은 "추후결정"으로 표기하였으며, 정식 STD 작성 시 시험 사례를 추가해야 한다.
잠정 요구사항 식별자의 목록은 아래 표와 같다. 2.7절의 설계결정사항 범주(SFR, IEIR, IDR, SSR, ECRR)에 더해 소프트웨어 품질 요구(SQR)를 포함한다.
표: 잠정 소프트웨어 요구사항 식별자 목록 {w=22,30,48}
| 요구사항 식별자 | 요구사항 명 | 요구 내용 요약 |
|---|---|---|
| R-PWR-SFR-001 | 수신신호 모의 | 표적·열잡음·클러터·재밍·다중경로를 포함한 수신 I/Q 합성 |
| R-PWR-SFR-002 | 펄스 압축 | LFM 정합필터 압축과 부엽 제어 |
| R-PWR-SFR-003 | MTI 및 도플러 처리 | 고정 클러터 억제, 시선속도 분리 |
| R-PWR-SFR-004 | 적응 임계 탐지 | 일정 오경보확률 CFAR 탐지 |
| R-PWR-SFR-005 | 플롯 추출 | 군집화·드웰 병합·정밀 위치 추정 |
| R-PWR-SFR-006 | 다표적 추적 | 연관·필터링·트랙 수명 관리 |
| R-PWR-SFR-007 | 레이다 영상 전시 | PPI·거리-도플러 맵·A-scope·RTI·스펙트럼 실시간 전시 |
| R-PWR-SFR-008 | 운용 제어 | 실행 상태·처리 파라미터·표적 구성의 실시간 조작 |
| R-PWR-SFR-009 | 검증 시나리오 및 성능 채점 | 내장 시나리오 재현과 진실값 대비 정량 채점 |
| R-PWR-SFR-010 | 표적정보 보고 | 트랙·플롯·채점·표적·로그 보고와 판독 |
| R-PWR-IEIR-001 | 엔진 프로그래밍 인터페이스 | C ABI 공개 API 제공 |
| R-PWR-IEIR-002 | 설정·시나리오 파일 | 평문 파일 저장·적재 |
| R-PWR-IEIR-003 | 명령행 시험 자동화 | 무인 시험과 결과 반환 |
| R-PWR-IEIR-004 | 화면 캡처 | 콘솔 화면 영상 파일 출력 |
| R-PWR-IEIR-005 | 윈도우 시스템 연동 | Windows·Linux 동일 화면·입력 |
| R-PWR-IDR-001 | dB 보정 일관성 | 잡음 바닥 0 dB, 모든 dB 값의 SNR 기준 |
| R-PWR-IDR-002 | 산출물 일관성 | 찢김 없는 프레임 스냅숏 |
| R-PWR-IDR-003 | 수치 정확도 | FFT·수치 연산 정확도 |
| R-PWR-SSR-001 | 입력 검증 | 범위·일관성 검증 후 적용 |
| R-PWR-SSR-002 | 스레드 안전성 | 교착·경쟁 없는 다중 스레드 호출 |
| R-PWR-SSR-003 | 바이너리 무결성 | ABI 불일치 실행 방지 |
| R-PWR-ECRR-001 | 이식성 및 외부 의존성 배제 | Windows x64·Linux x86-64, 외부 라이브러리 무의존 |
| R-PWR-ECRR-002 | 실시간 처리 성능 | 기본 형상 CPI 주기 내 처리 |
| R-PWR-ECRR-003 | 자원 상한 | 운용 중 메모리 증가 없음, 고정 용량 |
| R-PWR-SQR-001 | 내장 자체시험 | 수치·탐지·추적 정확도 자동 시험 |
| R-PWR-SQR-002 | 정량 성능 채점 | 시나리오별 추적 성능 지표 산출과 판정 |
| R-PWR-SQR-003 | 무경고 빌드 및 이름 충돌 방지 | 경고 없는 빌드, 공개 식별자 충돌 점검 |
시험 식별자는 아래 표와 같이 정의한다. 결과는 기준선 v1.0.0 Release 빌드(MSVC 19.44 x64)를 개발 PC에서 실행한 결과이다.
표: 시험 식별자 정의 및 기준선 결과 {w=17,40,43}
| 시험 식별자 | 시험 내용 | 기준선 v1.0.0 결과 |
|---|---|---|
| T-PWR-ST-01 | 자체시험 T1: FFT 대 DFT 정확도 | 통과(순방향 상대오차 1.10×10⁻⁷, 왕복 1.26×10⁻⁷) |
| T-PWR-ST-02 | 자체시험 T2: 창 함수 9종 | 통과 |
| T-PWR-ST-03 | 자체시험 T3: 정렬·quickselect | 통과(97개 표본) |
| T-PWR-ST-04 | 자체시험 T4: 전역 최적 할당(GNN) | 통과(최적 비용 6) |
| T-PWR-ST-05 | 자체시험 T5: 2×2 선형대수 | 통과(역행렬·게이트·대칭화) |
| T-PWR-ST-06 | 자체시험 T6: 펄스 압축 거리 | 통과(진실 12,000 m, 첨두 11,992 m) |
| T-PWR-ST-07 | 자체시험 T7: 도플러 축 | 통과(진실 −35.0 m/s, 첨두 −34.6 m/s) |
| T-PWR-ST-08 | 자체시험 T8: CFAR Pfa | 통과(설계 1×10⁻⁴, 실측 8.63×10⁻⁵, 614,400셀) |
| T-PWR-ST-09 | 자체시험 T9: 종단간 추적 | 통과(확정 1, 최선 오차 291 m) |
| T-PWR-ST-10 | 자체시험 T10: CFAR 방식별 Pfa | 통과(CA 1.00, GO 1.03, SO 0.97, OS 0.98, TM 1.04) |
| T-PWR-ST-11 | 자체시험 T11: 회전 드웰 병합 | 통과(4주사 4플롯, 방위 오차 평균 0.15°, 최대 0.30°) |
| T-PWR-ST-12 | 자체시험 T12: 트랙 수명주기 | 통과(확정 1, 5주사 5회 판정, 주사당 234 CPI, 소멸 보고 1) |
| T-PWR-ST-13 | 자체시험 T13: 탐지확률 대 이론값 | 통과(6/8/10/12 dB: 0.12/0.29/0.63/0.93, 이론 0.09/0.27/0.62/0.93) |
| T-PWR-ST-14 | 자체시험 T14: 직렬화 | 통과(4,163 B 왕복 일치, 잘못된 입력 거부) |
| T-PWR-ST-15 | 자체시험 T15: 전파 수평선 | 통과(수평선 29.8 km, 20→25 km 4.7 dB, 25→33 km 25.3 dB) |
| T-PWR-ST-16 | 자체시험 T16: csc² 고각 패턴 | 통과(csc² 0.27 dB, 가우시안 43.4 dB) |
| T-PWR-ST-17 | 자체시험 T17: 주사 변조와 MTI | 통과(2펄스 감쇠 24 rpm 29.2 dB, 6 rpm 35.1 dB) |
| T-PWR-ST-18 | 자체시험 T18: 뾰족한 해면(K 분포) | 통과(오경보 Rayleigh 3,022, ν=2 3,548, ν=0.6 6,843, ν=0.2 9,125) |
| T-PWR-ST-19 | 자체시험 T19: 확장 표적 | 통과(점 표적 48 m, 150 m 선체 240 m) |
| T-PWR-ST-20 | 자체시험 T20: 선회 표적 추적 | 통과(직진 167 m/78 %, 6 °/s 선회 157 m/78 %) |
| T-PWR-ST-21 | 자체시험 T21: 속도 초기값 | 통과(모호 0.0, 비모호 39.3 m/s) |
| T-PWR-SC-00 | 시나리오 0 채점: 잡음 전용 | 통과(플롯 49, 허위·중복 트랙 0) |
| T-PWR-SC-01 | 시나리오 1 채점: 단일 접근 항공기 | 통과(완전성 82.2 %, TTT 5.35 s, RMSE 299 m) |
| T-PWR-SC-02 | 시나리오 2 채점: 해면 클러터 속 해상 상황 | 통과(표적 4개 완전성 76.1~82.7 %) |
| T-PWR-SC-03 | 시나리오 3 채점: 공중·수상 혼합 | 통과(표적 6개 완전성 62.0~82.5 %) |
| T-PWR-SC-04 | 시나리오 4 채점: 거리·도플러 분해능 쌍 | 통과(PAIR-B는 개시 억제 반경 내 병합으로 판정 제외) |
| T-PWR-SC-05 | 시나리오 5 채점: 교차 표적(연관) | 통과(표적 3개 완전성 76.0~83.2 %) |
| T-PWR-SC-06 | 시나리오 6 채점: 고속 접근(도플러 접힘) | 통과(중복 트랙 1, MSL-02 완전성 32.3 %) |
| T-PWR-SC-07 | 시나리오 7 채점: 강우·잡음 재밍 | 통과(AIR-01 완전성 46.7 %, TTT 15.98 s) |
| T-PWR-SC-08 | 시나리오 8 채점: 탐지거리 변화 | 통과(WALK-01 RMSE 21 m, WALK-02 34 m) |
| T-PWR-BD-01 | 빌드 점검: `/W4` 컴파일러 경고 | 통과(경고 0건) |
| T-PWR-UI-01 | 화면 캡처 회귀: `--capture 600` | 통과(1540×845 영상 생성, 4.2.3절 그림) |
＊ 시나리오 채점 전체(T-PWR-SC-00~08)는 26개 표적, 실패 0건, "result: PASS", 소요 140.7 s이고, 자체시험 전체(T-PWR-ST-01~21)는 21/21 통과, 소요 45.3 s이다. 채점의 통과 판정은 확정 유예시간(12 s)보다 오래 활동한 표적이 한 번이라도 추적되었는지를 기준으로 하므로, 완전성이 낮은 표적(T-PWR-SC-06의 MSL-02, T-PWR-SC-07의 AIR-01)도 통과로 판정된다. 이 표적들의 성능 여유는 정식 시험 기준 제정 시 별도 검토가 필요하다.
＊ T18의 마지막 비교(ν=0.2 오경보 9,125 대 판정 경계 9,066)는 여유가 약 0.65 %로 작아, 난수열이나 처리 순서가 바뀌면 판정이 바뀔 수 있다.
설계 식별자와 요구사항 식별자, 시험 식별자의 추적성은 아래 표와 같다.
표: 요구사항 추적표 {w=24,38,38}
| SW 설계 식별자 | SW 요구사항 식별자 | SW 시험 식별자 |
|---|---|---|
| D-PWR-SFR-001 (C11) | R-PWR-SFR-008, R-PWR-IEIR-001 | T-PWR-ST-09, T-PWR-SC-00~08 |
| D-PWR-ECRR-001 (C12) | R-PWR-IDR-001, R-PWR-ECRR-002, R-PWR-ECRR-003 | T-PWR-ST-08, T-PWR-ST-13 |
| D-PWR-SFR-002 (C13) | R-PWR-SFR-008, R-PWR-SSR-002, R-PWR-ECRR-002 | T-PWR-ST-09, T-PWR-UI-01 |
| D-PWR-IDR-001 (C14) | R-PWR-IDR-002, R-PWR-SFR-007 | T-PWR-ST-12, T-PWR-UI-01 |
| D-PWR-SFR-003 (C15) | R-PWR-SFR-008, R-PWR-SSR-002 | T-PWR-SC-00~08 |
| D-PWR-SFR-004 (C21) | R-PWR-SFR-002 | T-PWR-ST-06 |
| D-PWR-SFR-005 (C22) | R-PWR-SFR-001 | T-PWR-ST-13, T-PWR-ST-15, T-PWR-ST-16, T-PWR-ST-19, T-PWR-SC-07 |
| D-PWR-SFR-006 (C23) | R-PWR-SFR-001 | T-PWR-ST-17, T-PWR-ST-18, T-PWR-SC-02, T-PWR-SC-07 |
| D-PWR-SFR-007 (C24) | R-PWR-SFR-001 | T-PWR-ST-20, T-PWR-SC-05 |
| D-PWR-SFR-008 (C31) | R-PWR-SFR-002, R-PWR-IDR-001 | T-PWR-ST-06 |
| D-PWR-SFR-009 (C32) | R-PWR-SFR-003 | T-PWR-ST-17, T-PWR-SC-02 |
| D-PWR-SFR-010 (C33) | R-PWR-SFR-003, R-PWR-IDR-001 | T-PWR-ST-07, T-PWR-SC-06 |
| D-PWR-SFR-011 (C34) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-SFR-012 (C41) | R-PWR-SFR-004 | T-PWR-ST-08, T-PWR-ST-10, T-PWR-ST-13, T-PWR-ST-18, T-PWR-SC-00 |
| D-PWR-SFR-013 (C42) | R-PWR-SFR-005 | T-PWR-ST-11, T-PWR-SC-04 |
| D-PWR-SFR-014 (C43) | R-PWR-SFR-005 | T-PWR-ST-11 |
| D-PWR-SFR-015 (C51) | R-PWR-SFR-006 | T-PWR-ST-05, T-PWR-ST-09, T-PWR-ST-20 |
| D-PWR-SFR-016 (C52) | R-PWR-SFR-006 | T-PWR-ST-04, T-PWR-SC-05 |
| D-PWR-SFR-017 (C53) | R-PWR-SFR-006 | T-PWR-ST-09, T-PWR-ST-12, T-PWR-ST-21, T-PWR-SC-04, T-PWR-SC-06 |
| D-PWR-SSR-001 (C61) | R-PWR-SSR-001, R-PWR-ECRR-003 | T-PWR-ST-13, T-PWR-ST-14 |
| D-PWR-SFR-018 (C62) | R-PWR-SFR-009 | T-PWR-SC-00~08 |
| D-PWR-IDR-002 (C63) | R-PWR-IEIR-002, R-PWR-SSR-001 | T-PWR-ST-14 |
| D-PWR-ETR-001 (C64) | R-PWR-SFR-007, R-PWR-SFR-010 | T-PWR-UI-01 |
| D-PWR-IDR-003 (C71) | R-PWR-IDR-003, R-PWR-ECRR-001 | T-PWR-ST-01 |
| D-PWR-IDR-004 (C72) | R-PWR-IDR-003 | T-PWR-ST-02, T-PWR-ST-03, T-PWR-ST-05 |
| D-PWR-ECRR-002 (C73) | R-PWR-ECRR-001, R-PWR-SSR-002 | T-PWR-ST-09, T-PWR-UI-01 (Linux 구현: 추후결정) |
| D-PWR-SSR-002 (C74) | R-PWR-SSR-003, R-PWR-SQR-003 | T-PWR-BD-01 |
| D-PWR-SQR-001 (C81) | R-PWR-SFR-009, R-PWR-SQR-002 | T-PWR-SC-00~08 |
| D-PWR-SQR-002 (C82) | R-PWR-SQR-001 | T-PWR-ST-01~21 |
| D-PWR-SFR-019 (U11) | R-PWR-IEIR-003, R-PWR-SFR-009, R-PWR-SSR-003 | T-PWR-ST-01~21, T-PWR-SC-00~08 (명령행 경유) |
| D-PWR-SFR-020 (U12) | R-PWR-SFR-008, R-PWR-IEIR-004 | T-PWR-UI-01 |
| D-PWR-SFR-021 (U13) | R-PWR-SFR-008 | 추후결정 (운용자 조작 시험) |
| D-PWR-SFR-022 (U14) | R-PWR-SFR-010 | T-PWR-UI-01 |
| D-PWR-SFR-023 (U15) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-SFR-024 (U21) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-SFR-025 (U22) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-IDR-005 (U23) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-ETR-002 (U24) | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-SFR-026 (U31) | R-PWR-SFR-008, R-PWR-ECRR-001 | T-PWR-UI-01 |
| D-PWR-SFR-027 (U32) | R-PWR-SFR-007, R-PWR-ECRR-001 | T-PWR-UI-01 |
| D-PWR-ETR-003 (U33) | R-PWR-ECRR-001 | T-PWR-UI-01 |
| D-PWR-ECRR-003 (U41) | R-PWR-IEIR-005, R-PWR-ECRR-001 | T-PWR-UI-01 |
| D-PWR-ECRR-004 (U42) | R-PWR-IEIR-005, R-PWR-ECRR-001 | 추후결정 (Linux 환경 시험) |
| D-PWR-IEIR-001 | R-PWR-IEIR-001 | T-PWR-ST-01~21, T-PWR-SC-00~08 |
| D-PWR-IEIR-002 | R-PWR-IEIR-002 | T-PWR-ST-14 (파일 경로 시험: 추후결정) |
| D-PWR-IEIR-003 | R-PWR-IEIR-004 | T-PWR-UI-01 |
| D-PWR-IEIR-004 | R-PWR-IEIR-003 | T-PWR-ST-01~21, T-PWR-SC-00~08 |
| D-PWR-IEIR-005 | R-PWR-IEIR-005 | T-PWR-UI-01 |
| D-PWR-IEIR-006 | R-PWR-SSR-002 | 추후결정 (동시성 시험) |
| D-PWR-IEIR-007 | R-PWR-SFR-008, R-PWR-SSR-002 | 추후결정 (동시성 시험) |
| D-PWR-IEIR-008 | R-PWR-IDR-002, R-PWR-SSR-002 | T-PWR-UI-01 |
| D-PWR-IEIR-009 | R-PWR-ECRR-002 | T-PWR-ST-09 |
| D-PWR-IEIR-010 | R-PWR-SFR-010 | T-PWR-UI-01 |
| D-PWR-IEIR-011 | R-PWR-SFR-008 | 추후결정 (운용자 조작 시험) |
| D-PWR-IEIR-012 | R-PWR-SFR-008 | 추후결정 (운용자 조작 시험) |
| D-PWR-IEIR-013 | R-PWR-SFR-008 | 추후결정 (운용자 조작 시험) |
| D-PWR-IEIR-014 | R-PWR-SFR-007 | T-PWR-UI-01 |
| D-PWR-IEIR-015 | R-PWR-SFR-010 | T-PWR-UI-01 |
