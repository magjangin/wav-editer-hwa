# AGENTS.md — PowerRename Avalonia (`wav editer`)

Windows PowerToys `PowerRename`의 Avalonia UI(C# / .NET 10 / MVVM) 클린룸 재구현 + stdio MCP 서버. 주 용도는 Muse Dash 커스텀 차트 WAV/OGG 및 BMS `#WAV` 에셋 일괄 정리.

## 1. 환경·버전 규칙
- **스택:** `.NET 10.0` (`RollForward=LatestMajor`, `global.json` SDK `10.0.100`+ `latestMajor`), `Avalonia 12.2.2` (Fluent Dark), `CommunityToolkit.Mvvm 8.4.2`.
- **버전 고정:** Avalonia/Toolkit 패키지는 UI 회귀 방지를 위해 정확 버전 고정(자동 상향 금지).
- **버전 단일 출처:** `PowerRenameAvalonia.csproj`의 `<Version>`(현재 `1.1.14`) → `AppInfo.Version`(`+해시` 제거)이 `--version`과 MCP `serverInfo.version`에 공통 사용.
- **크래시 로그:** `WinExe`라 콘솔이 없으므로 GUI 시작 실패 예외는 exe 옆 `crash.log`에 기록.

## 2. 상시 불변식 (절대 깨뜨리지 말 것)
- **BMS 동기화 입력 계약:** `BmsSyncService.SyncBmsFile`에는 디스크 이동이 실제로 성공한 `RenamedPath(Old, New)`만 전달(ViewModel `IsModified` 등 상태 직접 참조·실패분 반영 금지).
- **BMS 바이트 보존:** 원본 BOM·줄바꿈(LF/CRLF)·`#WAV` 구분 공백 유지. 비-UTF-8은 CP949 왕복 검증 불일치 시 수정 거부(Shift-JIS 손상 방지).
- **탐색 옵션 통일:** `FileScanner.Options`(`IgnoreInaccessible=true`, `AttributesToSkip=0`) 유지 — 숨김·시스템 파일이 누락되게 기본값으로 바꾸지 말 것.
- **이름 비교는 합친 모양(NFC)으로:** 맥에서 만든 이름은 한글이 자모로 풀려 있어(NFD) 그대로 비교하면 안 맞는다. 검색·필터·`#WAV` 동기화는 `NameText.Compose`를 거치고, 바뀐 것이 없는 이름은 디스크에 있는 그대로 돌려준다.
- **로캘 고정:** 정규식과 서식 변환(`aa`/`AA`/`Aa`)은 항상 `InvariantCulture`.
- **PowerShell 규칙:** `scripts/`의 `.ps1`은 PS 5.1 호환을 위해 **UTF-8 BOM** 저장, 변수 뒤 한글은 `"$($renamed)개"`로 격리.

## 3. 빌드·테스트·배포 명령
- 앱 실행 / 버전: `dotnet run` / `dotnet run -- --version`
- 엄격 빌드: `dotnet build -warnaserror`
- 자체 테스트(164개 E2E·회귀): `dotnet run -- --test`
- 성능 측정(기본 2,000 WAV): `dotnet run -c Release -- --bench [개수]`
- 릴리즈 배포: `dotnet publish -c Release -o Publish` → `Publish/PowerRenameAvalonia.exe`
  - GitHub 릴리스에 붙이는 단일 파일(약 31MB): `dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o <빈 폴더>` → `.exe`만 첨부
  - MCP 실행 중 파일이 잠기면 클라이언트를 닫거나 실행 중 `.exe`/DLL을 `.old`로 rename-aside 후 publish.

## 4. 상세 문서 (`docs/`) — 작업 영역에 맞게 필요한 파일만 읽을 것
| 작업 영역 | 문서 | 포함 내용 |
|---|---|---|
| C# 앱 코드(`Models/`, `Services/`, `ViewModels/`, `Views/`) 수정·리팩토링·성능 튜닝 | `docs/architecture-and-rationale.md` | 컴포넌트 맵, 리네임/충돌/탐색 규칙, BMS 동기화·백업·Undo 상세, GUI/MVVM 성능 최적화 근거 |
| `Mcp/` 수정, MCP 도구 호출·디버깅, `Publish/` 재배포 | `docs/mcp-server.md` | stdio JSON-RPC 2.0 서버, 도구 4종, 동시성(`_toolLock`)·파싱 규칙, Antigravity/Claude Code 등록 및 잠금 우회 |
| `scripts/` 실행·수정, Muse Dash 차트 `dt`/WAV 작업, 과거 회귀 원인 확인 | `docs/scripts-and-history.md` | 활성 스크립트 4종 및 확정 `dt` 수치 근거, 과거 Dead Ends·감사 기록 전체 |
