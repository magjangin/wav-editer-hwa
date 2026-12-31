[한국어](../docs/architecture-and-rationale.md) · [English](../docs-en/architecture-and-rationale.md) · [日本語](../docs-ja/architecture-and-rationale.md) · [简体中文](../docs-zh-CN/architecture-and-rationale.md)

# 아키텍처 및 핵심 설계 원칙

## 1. 컴포넌트 맵
- **Framework:** `.NET 10.0` (SDK `10.0.401` 빌드 확인) + `Avalonia UI 12.2.2` (Fluent Dark) + `CommunityToolkit.Mvvm 8.4.2`

| 경로 | 역할 |
|---|---|
| `Models/RenameOptions.cs`, `Enums.cs` | 치환 설정 레코드(`RenameOptions`)와 성공한 이동 한 건(`RenamedPath`). GUI·MCP 공용 입력 형식. |
| `Services/RenameEngine.cs` | `Create(options)`로 규칙 1회 컴파일 후 `Transform(name, isDirectory, out error)` 반복 호출. 정규식/문자열 치환, 대소문자 변환, 범위(`Scope`), 파일명 유효성 검사. |
| `Services/FileScanner.cs` | GUI·MCP 공용 폴더 탐색 옵션(접근 불가 폴더 건너뜀). |
| `Services/FileRenamer.cs` | 2-Pass Move 및 연쇄/교환·깊이 웨이브 지원 일괄 이동(`Move`, `MoveBatch`, `BatchMoveResult`) — GUI 적용·실행 취소·MCP 공용. |
| `Services/BmsSyncService.cs` | 디렉토리 중복 없는 BMS 자동 감지(`DetectBmsFile`), `#WAV` 정의 읽기(`ReadWavDefinitions`), 동기화(`SyncBmsFile`), 인코딩 판별. |
| `ViewModels/MainViewModel.cs` | 목록 상태, 포함 옵션 실시간 동기화, 필터링, 실시간 미리보기, 무할당 충돌 감지, `SelectedScopeIndex`/서식 활성 프로퍼티, `MoveBatch` 기반 비동기 적용/Undo 스택. |
| `ViewModels/RenameItemViewModel.cs` | 개별 파일 상태, 상태 표시 색상, `HasError`, `NewNameTooltip`, `TargetPath`, `MarkMovedTo`. |
| `Views/MainWindow.axaml` | 다크 Fluent 테마 2열 분할 레이아웃(긴 한국어 파일명 겹침 방지 그리드 격리), 드래그 앤 드롭, 충돌·오류 배지 및 상태 툴팁. |
| `Mcp/McpServer.cs`, `McpTools.cs` | stdio JSON-RPC 2.0 서버와 4개 도구 (상세: `docs/mcp-server.md`). |
| `Tests/SelfTests.cs`, `Tests/Benchmark.cs` | 배포본에서도 실행 가능한 자체 테스트(170개)와 성능 측정. |

## 2. 리네임 엔진·탐색·충돌 규칙
- **2-Phase 스테이징 이동 (`FileRenamer.Move` / `MoveBatch`):** Windows NTFS 대소문자 미구분 충돌(`file.wav` → `FILE.wav`), 연쇄(`a → b, b → c`), 맞교환(`a ↔ b`)을 안전하게 처리하며 2단계 실패 시 원래 이름으로 원복.
- **깊이 웨이브 전제:** `MoveBatch`의 깊이 웨이브는 호출자(GUI·Undo)가 전달 순서를 경로 깊이 내림차순으로 보장한다는 전제에 의존.
- **정규식 컴파일 & 로캘:** 미리보기 1회당 `RenameEngine.Create`로 1회만 컴파일하고 매치 타임아웃 1초 적용(파국적 백트래킹으로 UI 멈춤 방지). 서식 변환(`aa`/`AA`/`Aa`)과 정규식은 항상 `InvariantCulture`(터키어 등 사용자 로캘에 따른 파일명 왜곡 방지).
- **새 이름 유효성 검증(미리보기 단계 차단):** OS 금지 파일명 문자, 공백만 있는 이름, `.`/`..`, 끝이 `.`/공백인 이름(Windows가 조용히 잘라냄), 예약 장치 이름(`CON`, `NUL`, `COM1`…, 확장명이 붙어도 차단). 원래 이름과 동일하면 검사하지 않음.
- **폴더 탐색 (`FileScanner.Options`):** 예전 `SearchOption.AllDirectories`는 접근 불가 하위 폴더 하나에서 탐색 전체가 중단됐다. `IgnoreInaccessible=true`로 건너뛰되, 기존 동작(숨김·시스템 파일 포함, `AttributesToSkip=0`)을 유지한다. 기본값으로 바꾸면 숨김 파일이 누락된다.
- **충돌 규칙 (GUI·MCP 공통):** `CheckConflicts()`는 무할당 `(Dir, Name)` 비교자로 선택·수정 항목 상호 충돌뿐 아니라 미선택·미수정 기존 파일(`stationarySet`)과의 충돌도 탐지한다. 단, 이동 예정 원본(`movingSources`)이 비켜주는 자리(연쇄·맞교환·대소문자 전용 변경)는 충돌에서 제외한다.

## 3. BMS 동기화 (`BmsSyncService`)
- **입력 계약:** `SyncBmsFile(bms, IReadOnlyCollection<RenamedPath>, out error)`는 디스크에서 실제로 성공한 이동 목록만 받는다. ViewModel 상태(`IsModified` 등)를 서비스가 읽게 하면 적용 직후 상태 변경으로 동기화가 어긋난다.
- **바이트 단위 보존:** 원본 BOM 유무·줄바꿈(LF/CRLF)·`#WAV` 뒤 구분 공백(탭 포함)을 유지하고 경로 부분만 치환. UTF-8이 아니면 시스템 ANSI 코드 페이지(한국어 Windows=CP949)로 읽되, 재인코딩 결과가 원본 바이트와 다르면 수정하지 않고 오류 반환(Shift-JIS 차트 손상 방지).
- **동명 파일 오매칭 방지 & 폴더 세그먼트 동기화:** 상대경로 매칭을 우선하고 폴더 리네임 시 구분자를 유지하며 경로 세그먼트를 갱신한다. 서로 다른 폴더의 동명 파일이 각기 다른 이름으로 바뀌면 `nameMap`에서 제외하고, 파일명 폴백 시에도 해당 상대경로 파일이 디스크에 그대로 남아 있으면 건너뛴다.
- **자동 감지 (`DetectBmsFile`):** v1.1.1부터 폴더 안에서 **이름순(대소문자 무시)** 첫 `.bms`를 고른다(v1.1.0 이전엔 파일 시스템 순서). 접근 불가 상위 폴더는 "BMS 없음"으로 처리. 폴더에 `.bms`가 여러 개(`hwa.bms`/`hwa2.bms`) 있으면 GUI 선택 버튼 또는 MCP `bms_path`로 명시 지정한다.
- **같은 폴더 채보를 함께 갱신 (`FilesBeside`·`SyncBmsFiles`, v1.1.12):** 난이도별 채보(`hwa.bms`·`hwa2.bms`)는 효과음을 함께 쓴다. 전에는 감지한 하나만 고쳐 나머지 채보가 사라진 파일 이름을 가리켰다. 이제 GUI와, `bms_path`를 생략한 MCP는 같은 폴더의 `.bms`를 모두 맞추고 실행 취소도 모두 되돌린다. `bms_path`를 적으면 그 파일만 고친다.
- **백업·원자 저장·실행 취소:**
  - `.bak` 백업은 **실제로 바뀐 행이 있을 때만** 생성(변경 없는 호출이 직전 백업을 덮어쓰지 않도록).
  - 같은 BMS를 연속 동기화하면 `.bak`은 **직전 동기화 이전** 상태로 덮어써진다(최초 원본 보존 아님 — 필요 시 첫 동기화 직후 별도 복사).
  - 저장은 `.bak` 작성 후 `.tmp`에 쓰고 `File.Move(overwrite)`로 원자 교체(쓰기 중단 시 BMS 손상 방지, 실패 시 남은 `.tmp` 정리).
  - GUI 실행 취소(Undo)는 `.bak`이 아니라 메모리에 보관한 원본 바이트로 복구(BOM 보존).

## 4. GUI / MVVM 성능 및 바인딩
- **`DisplayItems` 컬렉션 교체:** 필터 변경 시 항목별 Clear/Add 대신 컬렉션째 교체(2,000개 기준 개별 추가 시 ListBox 알림 ~200만 건 O(n²)). 단건 삭제만 스크롤 위치 유지를 위해 `Remove` 사용.
- **필터 미리보기 갱신:** `RefreshPreview`는 필터가 켜져 있으면 `FilterList`도 재호출(필터가 `NewName`까지 검사하므로 치환 규칙 변경 시 표시 목록 낡음 방지).
- **O(1) 카운트 & 배치 선택:** `UpdateCounts()` 단일 루프로 `OriginalCount`/`RenamedCount`/`WavFileCount` 계산 후 변경 시에만 통지. 대량 선택 변경은 `RunBatch`로 묶어 끝에서 1회만 재계산. 부분 선택 해제 시 `_suppressAllSelectedChanged` 플래그로 `IsAllSelected` 양방향 동기화.
- **포함 옵션 실시간 반영:** `IncludeFiles`/`IncludeFolders`/`IncludeSubfolders`/`OnlyWavFiles` 토글은 `_sourceDirectories` 기준으로 목록 실시간 재스캔·선택 반영.
- **미룬 미리보기와 실행 (v1.1.15):** 입력은 100ms 뒤에 미리보기로 이어지므로 `ApplyRenameAsync`는 `FlushPendingPreview`로 지금 입력부터 맞춘다(전에는 입력 직후 실행하면 앞 글자 기준 이름으로 바뀌었다). 포함 옵션을 끄면 다시 찾기를 기다리지 않고 선택부터 풀고, 찾는 사이 이름을 바꿨으면(`_diskWorkVersion`) 결과를 버리고 다시 찾는다.
- **구독 해제 & 스레드 분리:** `ClearAll()`/`RemoveNonWavFiles()`는 `ObservableCollection.Clear()`(`Reset`은 `OldItems == null`) 전 명시적으로 `PropertyChanged` 구독 해제 후 단일 재구성(O(N)). 적용/Undo 디스크 I/O는 `Task.Run`에서 `MoveBatch` 수행 후 UI 스레드로 돌아와 상태 갱신.
- **XAML 바인딩:** `MainWindow.axaml`의 `ComboBox.SelectedIndex`는 `RenameScope` enum 직접 바인딩 대신 `SelectedScopeIndex`(int 래퍼) 사용.
- **성능 벤치마크 기록 (2026-11-14, 2,000 WAV):** 목록 추가 27ms·알림 3건 / 정규식 키 입력 6회 38ms / 전체 선택 토글 2회 4ms·알림 4건 (리팩토링 전: 433ms·알림 200만 건 / 66ms / 520ms). `Directory.Exists` 경로별 호출은 2,000개에서도 27~31ms로 무시 가능해 캐시하지 않음.
