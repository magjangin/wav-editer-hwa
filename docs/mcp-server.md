[한국어](../docs/mcp-server.md) · [English](../docs-en/mcp-server.md) · [日本語](../docs-ja/mcp-server.md) · [简体中文](../docs-zh-CN/mcp-server.md)

# MCP (Model Context Protocol) 서버 가이드

## 1. 실행 및 프로토콜
- **실행 명령:** `PowerRenameAvalonia.exe mcp`
- **프로토콜:** stdio 기반 JSON-RPC 2.0
- **버전 노출:** `serverInfo.version`은 `PowerRenameAvalonia.csproj` `<Version>` 기반 `AppInfo.Version`(`+해시` 제거)을 사용.

## 2. 제공 도구 (4종)
| 도구 | 역할 |
|---|---|
| `scan_wav_assets` | 디렉토리 내 WAV 파일 및 BMS `#WAV` 헤더(상대경로 직접 존재 여부 포함) 연동/누락 상태 진단 |
| `preview_rename` | 정규식/치환/서식 변환 결과 사전 시뮬레이션 (디스크 미변경, 충돌 목록 포함) |
| `apply_rename` | `MoveBatch` 기반 실제 파일 일괄 리네임 + BMS `#WAV` 자동 동기화 (충돌 건너뜀, 성공한 이동만 BMS 반영) |
| `sync_bms_chart` | BMS 차트 파일 `#WAV` 정의 직접 매핑 갱신 (키 = 파일명 또는 BMS 기준 상대경로, 새 이름에 경로 구분자가 있으면 폴더 변경도 지원) |

## 3. 동시성·충돌·파싱 규칙
- **전체 경로만 받음(v1.1.10):** `directory`·`bms_path`가 상대 경로면 거절한다. 상대 경로는 서버가 켜진 폴더(대개 `H:\source\repos`) 기준이라 `apply_rename`에 `.`을 주면 그 아래 모든 레포의 파일 이름이 바뀔 수 있었다. 폴더 탐색 중에도 취소 알림을 확인한다(전에는 큰 폴더를 훑는 동안 뒤 요청이 모두 기다렸다).
- **비동기 읽기 + 직렬 도구 실행:** MCP 요청은 `Task.Run`으로 읽기 루프에서 분리해 긴 `apply_rename` 중에도 `notifications/cancelled`를 읽을 수 있게 하되, 도구 핸들러(동기 디스크 I/O) 실행은 `_toolLock`으로 직렬화해 같은 폴더 동시 변경을 막는다.
- **예외 격리:** 처리되지 않은 예외는 미관찰 Task로 서버를 죽이지 않도록 로그만 남긴다.
- **인자 확인 (`Mcp/McpArguments.cs`, v1.1.7):** 도구를 실행하기 전에 도구 정의(`inputSchema`)와 대조해 빠진 필수 인자, 모르는 인자 이름, 틀린 형식, `enum`에 없는 값을 거절한다. 예전에는 조용히 기본값으로 바꿔서, `replace_text`를 `replaceText`로 잘못 적으면 `apply_rename`이 실제 파일 이름에서 `search_text`를 지웠다. `"true"`/`"false"` 글자, 대소문자가 다른 `enum`, `null`은 그대로 받는다.
- **충돌 규칙 (GUI와 동일):** 같은 대상으로 모이는 변경뿐 아니라 대상 자리에 이름이 안 바뀌는 기존 파일(`stationarySet`)이 있어도 충돌로 보고. 이동 예정 원본(`movingSources`)이 비켜주는 자리(연쇄·맞교환·대소문자 변경)는 충돌 아님.
- **도구 표시(`annotations`, v1.1.13):** `McpTool`의 `readOnly`·`destructive`로 적는다. `scan_wav_assets`·`preview_rename`은 읽기 전용, `apply_rename`·`sync_bms_chart`는 디스크의 파일을 바꾼다. 앱이 조회와 변경을 구분해 묻는다.
- **글자 모양이 다른 이름(v1.1.14):** 맥에서 만든 파일 이름은 한글이 자모로 풀려 있어(NFD) 눈에 같아도 게임은 못 연다. `search_text`는 두 모양을 같은 글자로 보고, `scan_wav_assets`는 이런 경우를 `missing_*`에 넣은 채 `unicode_form_mismatch_count`·`unicode_form_mismatch_samples`로 따로 알려 준다.
- **폴더 탐색:** GUI와 동일하게 `FileScanner.Options`(`IgnoreInaccessible=true`, `AttributesToSkip=0`)를 사용해 접근 불가 하위 폴더 하나로 도구 전체가 실패하지 않도록 방어.
- **입력/출력 관용성:**
  - `method`, `initialize`의 `protocolVersion`, `tools/call`의 `name`이 문자열이 아니어도 `GetValue<string>()` 예외(-32603) 대신 `TryGetValue`로 안전 처리(각각 기본 버전 협상 / `-32602` 응답).
  - 불리언 인자는 `"true"` 문자열도 허용.
  - 출력 JSON은 한글을 이스케이프하지 않는다.

## 4. 클라이언트 등록 및 재배포 주의사항
- **등록 위치 (둘 다 `Publish\PowerRenameAvalonia.exe mcp` 참조):**
  - Antigravity: `~/.gemini/config/mcp_config.json`
  - Claude Code: `~/.claude.json`
- **파일 잠금 우회 재배포:** MCP 클라이언트가 떠 있으면 `Publish\PowerRenameAvalonia.exe`가 실행 중이라 `dotnet publish`가 파일 잠금으로 실패할 수 있다.
  1. Claude Code / Antigravity를 닫고 `dotnet publish -c Release -o Publish` 실행, 또는
  2. NTFS에서 실행 중인 `PowerRenameAvalonia.exe`(필요 시 잠긴 DLL 포함)를 `.old`로 rename-aside한 뒤 `dotnet publish -c Release -o Publish`를 실행하고, 기존 프로세스 종료 후 `.old` 정리.
