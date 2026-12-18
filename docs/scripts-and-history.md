[한국어](../docs/scripts-and-history.md) · [English](../docs-en/scripts-and-history.md) · [日本語](../docs-ja/scripts-and-history.md) · [简体中文](../docs-zh-CN/scripts-and-history.md)

# 부가 스크립트, 히스토리 및 Dead Ends

## 1. 활성 PowerShell 스크립트 (`scripts/`)
- **공통 규칙:** `scripts/`의 모든 `.ps1` 파일(4개)은 Windows PowerShell 5.1 호환을 위해 **UTF-8 BOM**으로 저장. 변수 뒤에 한글을 붙일 때는 `"$($renamed)개"` 형태로 격리(`"$renamed개"`는 한글까지 변수명으로 파싱됨).

| 스크립트 | 용도 및 주요 옵션 |
|---|---|
| `scripts/Rename-DtSuffix.ps1` | **범용 표준 (새 `dt` 변경은 이것을 사용).** 씬 폴더(`-FolderPattern`)의 `_dt<From>.wav` → `_dt<To>.wav` 일괄 리네임 + BMS `#WAV` 동기화. `-NamePattern`으로 UID 한정, `-WhatIf` 사전 점검. 충돌 시 변경 전 중단, BMS는 BOM·줄바꿈 보존(`Buffer.BlockCopy`), `<bms>.<BackupTag>.bak` 백업.<br>예: `.\scripts\Rename-DtSuffix.ps1 -Root "H:\muse dash hwa\hwa\Star Trace" -FolderPattern '스피드3 wav폴더$' -From 1.16 -To 1.18 -WhatIf` |
| `scripts/apply_speed_tags_and_bms.ps1` | `-Root`, `-BmsName`, `-WhatIf` 지원. Muse Dash 커스텀 차트용 씬 폴더(예: `Star Trace`)의 WAV 키음을 속도 1~3 태그로 정리하고 `*.bms` `#WAV` 정의를 스피드 2·3까지 확장(BOM·줄바꿈·구분 공백 유지). |
| `scripts/Remove-SpeedDuplicateWavs.ps1` | `-Root`(곡 폴더 또는 상위 폴더, 하위 `*.bms` 전부), `-WhatIf` 지원. 파일명이 같은 속도 없는 키음(`xx=01`, `0004xx`) `#WAV` 중 처음 등록된 키만 남기고 채보 데이터 줄(02·03·08·09 채널 제외)의 키를 치환. BOM·줄바꿈 보존, `<bms>.speed_dedupe.bak` 백업, WAV 파일 미수정. |
| `scripts/convert_star_trace_speeds.ps1` | `-Root`, `-BmsName`, `-WhatIf` 지원. 씬 폴더를 속도 1~3으로 분할·복제하며 실기 검증 확정 `dt` 규격(`1.48/1.28/1.18`, `1.47/1.26/1.10`, `0.8/0.76/0.6`)과 BMS BOM 보존 적용. |

## 2. 실기 검증 확정 `dt` 규격 및 과거 작업 기록
과거 일회성 `scripts/history/*.ps1` 스크립트 11개는 실행 완료 및 범용화(`Rename-DtSuffix.ps1`) 이후 정리·제거되었으며, 확정 수치 근거는 아래에 보존한다.

### 실기 검증 확정 `dt` 규격 요약
| 노트 유형 | 스피드 1 | 스피드 2 | 스피드 3 | 비고 |
|---|---:|---:|---:|---|
| 일반 노트 | `1.48` | `1.28` | `1.18` | 최종 확정 |
| 홀드 (`xx0202`/`05`, `xx0203`/`06`) | `1.47` | `1.26` | `1.10` | 스피드 2: 38f=`1.2667s`, 스피드 3: Spine 33f=`1.100s` (막대 렌더 꼬리 조기 통과 해결) |
| 보스 발사체 (`1006yy`~`1008yy` 등) | `0.8` | `0.76` | `0.6` | *summertime* 5번 씬 보스 발사체 2·3(`050701`/`04`, `050801`/`04`)은 31f(타 씬 23f +8f) → 속도 1 기준 `0.8 + 8/30 ≈ 1.07` |

### 파일별 실행 기록
- `update_speed_dt.ps1`: 일반(`1.48`/`1.28`/`1.18`), 홀드(`1.47`/`1.26`/`1.10`), 보스 발사체(`0.8`/`0.76`/`0.6`) 규격 동기화.
- `update_speed3_normal_dt118.ps1` (+ `inspect_speed3_dt116.ps1`, `verify_dt118.ps1`): 스피드 3 일반 노트 374개 `dt1.16` → `dt1.18` 변경 및 `hwa2.bms` 동기화(최종 확정).
- `update_speed3_hold_dt.ps1`: 스피드 3 홀드 44개(`xx0203`, `xx0206`) `dt1.07` → `dt1.10` 변경 및 `hwa2.bms` 동기화.
- `update_speed2_hold_dt.ps1`: 스피드 2 홀드 44개(`xx0202`, `xx0205`) `dt1.26` 변경 및 `hwa2.bms` 동기화.
- `update_boss_projectile_dt.ps1`: 보스 발사체 속도별 `dt` 일괄 변경 및 `hwa2.bms` 동기화.
- `update_summertime_boss_dt107.ps1`: *summertime (Arrange ver.)* 5번 씬 보스 발사체 2·3 8개 파일 `dt0.8` → `dt1.07` 리네임 및 `hwa2.bms` 동기화.
- `update_speed3_normal_dt.ps1`, `update_normal_dt.ps1`, `apply_normal_revert_and_boss_08_06_04.ps1`: 확정 이전 단계의 중간 시도 값(`1.13`/`1.16`, `1.27`/`1.11`, `0.6`/`0.4` 등) 기록.

## 3. 시도했다가 실패한 것 / 해결한 버그 (Dead Ends)
1. **GUI BMS 동기화가 0행이던 버그 (2026-11 수정):** 예전 `ApplyRenameAsync`는 이동 직후 `item.OriginalName = item.NewName`으로 덮어쓴 뒤 `SyncBmsFile`에 항목을 넘겼고, 서비스는 `!item.IsModified`인 항목을 건너뛰었다 → 성공한 항목은 전부 무시되고 **실패한 항목만** BMS에 반영됨. 지금은 성공한 `RenamedPath` 목록만 넘기며 `--test`의 GUI 흐름 테스트가 회귀를 막는다.
2. **MCP `apply_rename` 실패분 BMS 오염 (수정):** 이동에 실패한 항목까지 BMS에 넣어 존재하지 않는 파일을 가리킬 수 있었음 → 성공분만 반영.
3. **Undo 시 BMS BOM 소실 (수정):** `ReadAllText`/`WriteAllText`로 복구해 BOM이 사라졌음 → 메모리 원본 바이트 보관·복구로 변경.
4. **PowerShell 변수 보간·인코딩 함정:** `"$renamed개"` 파싱 오류 및 UTF-8 무BOM 한글 깨짐 → `"$($renamed)개"` 및 UTF-8 BOM 저장 규칙 정립.
5. **2026-11 심층 감사에서 해결한 버그 5건:**
   - 부분 선택 해제 후 `IsAllSelected`가 `true`로 남아 `SelectAll()`이 무효화되던 문제 → `_suppressAllSelectedChanged` 플래그로 `OnSelectionChanged` 양방향 동기화.
   - `ClearAll()`/`RemoveNonWavFiles()`가 `ObservableCollection.Clear()` 시 `PropertyChanged` 구독 해제를 누락하거나 O(N²) 개별 `Remove`를 돌던 문제 → 명시적 구독 해제 및 단일 재구성(O(N)).
   - `MainWindow.axaml` `ComboBox.SelectedIndex`가 `RenameScope` enum에 직접 바인딩되던 문제 → `SelectedScopeIndex` int 래퍼 도입.
   - 다중 씬 폴더 동명 WAV 중 한 씬만 바꿨을 때 다른 씬 BMS 행까지 파일명 폴백으로 덮어쓰던 문제 → 디스크 실존 여부 검사 및 모호한 파일명 제외로 차단.
   - `apply_speed_tags_and_bms.ps1`의 `-replace '\D'` 씬 정렬 버그와 `ReadAllLines`/`WriteAllLines`의 BOM·LF 손상 → 정규식 수치 정렬 및 바이트 기반 BOM·줄바꿈 보존으로 해결.
6. **감사에서 의도적으로 유지한 전제 (2026-11-23, v1.1.1 반영):**
   - `DetectBmsFile`은 다중 `.bms` 존재 시 v1.1.1부터 대소문자 무시 이름순 첫 파일을 고른다(v1.1.0 이전엔 파일 시스템 순서). 자동 선택이 원치 않는 파일이면 GUI 선택 버튼이나 MCP `bms_path`로 지정.
   - `Directory.Exists` 경로별 호출은 2,000개에서도 27~31ms로 무시 가능해 캐시하지 않음.
   - `MoveBatch` 깊이 웨이브는 호출자의 깊이 내림차순 전달 전제에 의존.
7. **속도 없는 키음이 두 세트로 잡히던 버그 (2026-11-14 수정):** `convert_star_trace_speeds.ps1`이 보스 등장·퇴장·원거리 액션(`xx=01`)과 씬 전환(`0004xx`)까지 스피드 2·3 폴더로 복사하고, `apply_speed_tags_and_bms.ps1`이 폴더가 다르다는 이유로 새 `#WAV` 키로 중복 등록 → BMS 에디터 키음 팔레트에 `#0BA`/`#0SV`처럼 두 세트로 보이고 원거리2 시작/끝 키가 섞임. 복사 단계 제외 + 등록 단계 파일명 비교로 수정하고, 기존 차트(ADDICTED·Looks Can Kill·Star Trace·With 각 132행)는 `Remove-SpeedDuplicateWavs.ps1`로 정리, 미참조 복사본 WAV 528개(곡당 132개)는 휴지통 이동 완료.
