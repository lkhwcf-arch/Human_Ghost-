# GameplayPreview 기능 분할·재연결 검증 보고

2026-12-07 · 최초 분할 기준 `NYM/Work` / `9c5d736` → 분할 반영 `Develop` / `7478b4b` · Unity `6000.3.30f1`

**입력·전투 연출·적 표시·개발 시험 도구의 4설치자 분할은 `7478b4b`에 반영됐다. 후속 명시 호출·수명 점검에서 발견한 종료 후 데이터 준비 콜백 오류를 보완하고 재검증했다. 1~7절은 최초 분할 결과, 8절은 이번 후속 결과다.**

## 목차

1. 적용 범위
2. 변경 구조와 연결 방법
3. 실제 개선점
4. 기존 계약 보존
5. 검증 결과
6. 변경 파일·재검증 방법
7. 검증 범위와 후속 사항
8. 어댑터별 명시 호출·수명 점검 및 복원 수명 오류 보완

## 1. 적용 범위

첨부 R3 제안서의 명시적 주입·구독 수명·실패 전달 원칙과 사용자가 지정한 조립자 분할 그림을 적용했다. 설치자는 일반 C# 객체다. 기존 `GameplayPreview` MonoBehaviour와 Inspector 참조는 유지한다.

이번 변경은 네 기능의 **연결·표시·시험 도구 소유권 분리**다. 기존 저장·씬 이동·진행·보상·전투 판정 모듈은 기존 책임을 유지한다. R3의 전체 스킬·아이템·타락 데이터 구조 이행과 미확정 기획값 변경은 이번 완료 범위에 포함하지 않는다.

## 2. 변경 구조와 연결 방법

```mermaid
flowchart TD
    G[GameplayPreview: 생성 순서·명시적 주입·실패 전달·전체 정리]
    G --> P[PlayerInputInstaller]
    G --> C[CombatFeedbackInstaller]
    G --> E[EnemyViewInstaller]
    G --> T[EditorTestInstaller]
    P --> I[점프·상호작용·사다리 입력·잠금 적용]
    C --> F[타격·피격·패링·처형 연출과 소리]
    E --> V[적 체력·체세 막대와 보스 표시]
    T --> Q[시험 창·어그로 검사·더미·시험 이동]
```

| 분리 대상 | 설치자가 맡는 책임 | 상위·기존 모듈에 남는 책임 |
| --- | --- | --- |
| `PlayerInputInstaller` | 점프·상호작용·수직 입력 연결, 구르기·스킬 이동 연결, 버퍼 폐기·잠금 적용 | 이동 객체 생성, 저장·로딩·모달 등 잠금 조건 계산 |
| `CombatFeedbackInstaller` | 패링·타격·피격·처형·구르기 먼지, 히트스톱·카메라 피드백, 발소리·공격/투척·보스 패턴 소리 연결 | 피해 판정·적 드라이버 생성·처형 진행·게임 상태 변경 |
| `EnemyViewInstaller` | 체력·체세 막대 생성/정리·정렬, 보스 표시·사슬·2페이즈 표시 연결 | 적 생성·전투 상태·보스 페이즈 대사와 진행 |
| `EditorTestInstaller` | F8 창·QA 진단·어그로 검사·H키, 편집기 더미·테스트 이동 | 기존 공개 메뉴 API, 시험 허용 조건·씬 이동 실행 |

설치자끼리 직접 참조하지 않는다. 상위 조립자가 필요한 객체와 명령 함수를 전달한다. 더미의 명중 결과도 상위에서 전투 연출 요청으로 연결한다.

실제 설치 순서는 **입력→전투 연출→시험 도구→적 표시**다. 구르기 이동을 먼지 표시보다 먼저 연결하고, 적 막대 정렬은 필드·월드 안내 생성 후 계산한다. 전투 연출·소리는 체력 복원 뒤 설치한다. 초기화 중 복원 단계의 피격 흔들림은 표시하지 않는다.

기존 씬·프리팹을 다시 배치하거나 새 컴포넌트를 붙일 필요가 없다. 기존 참조를 통해 런타임에서 설치자를 생성한다.

## 3. 실제 개선점

| 개선 | 적용 내용 |
| --- | --- |
| 수정 위치 명확화 | 입력·연출·적 표시·개발 도구의 연결 본문을 각 설치자로 이동 |
| 수명 명시 | 설치자가 자기 구독·임시 표시를 해제. 플레이어 소유 소리 수신 컴포넌트는 상위에서 명시적으로 주입 |
| 부분 설치 실패 복구 | `SubscriptionScope.Open`이 이미 연결한 항목을 역순 해제하고 원래 실패 전달 |
| 정리 실패 전파 | 한 해제 작업이 실패해도 나머지 정리 수행. 원래 실패와 정리 실패를 함께 전달 |
| 중복 연결 검증 | 중복 `Install`은 거부, `Dispose` 2회는 안전, 해제 후 재설치 가능 |
| 적 표시 정리 | 설치자가 만든 막대와 임시 정렬 변경을 해제. 기존 외부 소유 표시의 수명은 유지 |
| 개발 도구 분리 | 운영 조립 코드에서 시험 본문 분리. 기존 메뉴 진입점과 빌드 제한 유지 |

FPS·메모리 절감 수치는 측정하지 않았다. 개선 결과는 책임 분리·수명 정리·검증 가능성에 해당한다.

## 4. 기존 계약 보존

- Unity Editor 기준 직렬화 필드 **63개**, 공개 메서드 **26개**의 이름·형식·시그니처가 변경 전 스냅샷과 일치한다.
- `GameplayPreview.cs.meta`와 기존 씬·프리팹·맵·스프라이트·데이터 파일은 변경하지 않았다.
- 기존 사용자 저장·설정 JSON **102개**의 파일 수·SHA256이 동일하다. Play 검사는 별도 저장소를 사용했다.
- 공격·이동·패링·보상 수치, 사운드 키와 데이터 공급 구조는 유지한다.
- `SpawnEditorExecutionDummy`의 잘못된 ID 거부도 준비 전·해제 후에 동일하게 유지한다.
- 본문 이동을 마친 옛 partial 5개와 해당 meta만 삭제했다. 삭제 대상 GUID의 외부 참조가 없음을 확인했다.

## 5. 검증 결과

| 검사 | 결과 |
| --- | --- |
| 공식 데이터 검사 | **14,644건 통과** |
| 공식 코어 검사 | **2,482건 통과** — 수명 검사 7건 추가 |
| 출시·개발·에디터 조건 컴파일 | 모두 통과, 경고 0·오류 0 |
| 시험 코드 포함 조건 | 개발/에디터용 타입 6개·메서드 6개, 에디터 전용 검사 타입 2개 포함/제외 정상 |
| Unity 실물 수명 검사 | **38건 통과** — 필수 참조, 중복 설치·해제, 재설치, 부분 실패 복구, 정리 실패 계속 수행, 공개 API 검증 |
| 입력 연결 | 입력 큐의 점프·공격 및 모달 잠금 차단 확인. `G` Hold도 게임 입력 갱신에서 상호작용→처형→사망 확인 |
| 명중 연출 | 실제 공격→더미 명중→`EnemyHitImpact` 생성·회수 확인 |
| 패링 연결 | 정식 몬스터 공격 데이터를 제어된 시간으로 진행. 패링 완료 이벤트 1회→적 `Stun`→`ParryImpact` 재생 확인 |
| 처형 연결 | 허수귀·지게귀 더미 생성, 처형 중 무적·이동 제한, 처형 후 사망·입력 복귀 확인 |
| 보스 표시 | 2페이즈 카메라·걷기음·경고 범위 연결, Phase 0→1 전환·대사 종료·입력 복귀 확인 |
| 개발 도구 | 실제 생성/이동 메뉴, QA 진단, 개발 시험 창 표시와 씬 이동 시 닫힘 확인 |
| 반복 재연결 | 갈림길 적 12마리 상태에서 3회 반복. 구독 수와 다음 프레임 막대 12개 유지 |
| 전체 해제 | 입력·전투 구독 0, 막대 0, 시험 더미 0, 입력 잠금 유지 |
| 타이틀 복귀 | 맵 조립자·플레이어·막대 잔류 0, 테스트 입력 장치·관찰 콜백 정리 |
| 최종 에디터 상태 | `Title` / Edit / 씬 미수정, 콘솔 오류 0·경고 0 |

7개 스테이지의 실제 로드 결과:

| Stage ID | 준비·설치 | 일반몹 / 체력·체세 막대 |
| --- | --- | --- |
| 8001 | 정상 | 0 / 0 |
| 8002 | 정상 | 9 / 9 |
| 8003 | 정상 | 15 / 15 |
| 8004 | 정상 — 보스방 | 0 / 0 |
| 8005 | 정상 — 장부방 | 0 / 0 |
| 8006 | 정상 | 9 / 9 |
| 8007 | 정상 — 갈림길 | 12 / 12 |

선행 클리어가 필요한 맵은 기존 `ContentAccess`의 잠금 거부를 먼저 확인하고, 격리된 테스트 진행에만 클리어 표식을 부여해 검사했다. Unity의 오브젝트 파괴는 프레임 끝에 완료되므로 재연결 직후와 다음 프레임의 개체 수를 구분했다.

## 6. 변경 파일·재검증 방법

| 구분 | 파일 |
| --- | --- |
| 설치자 신규 | [PlayerInputInstaller](../../Assets/3.Script/Preview/PlayerInputInstaller.cs), [CombatFeedbackInstaller](../../Assets/3.Script/Preview/CombatFeedbackInstaller.cs), [EnemyViewInstaller](../../Assets/3.Script/Preview/EnemyViewInstaller.cs), [EditorTestInstaller](../../Assets/3.Script/Preview/EditorTestInstaller.cs) 및 `.Aggro.cs`·`.Dummies.cs` |
| 기존 조립 연결 | [GameplayPreview.cs](../../Assets/3.Script/Preview/GameplayPreview.cs), `GameplayPreview.BossPhase.cs`, `GameplayPreview.Saves.cs` |
| 공통 수명·표시 정리 | [SubscriptionScope.cs](../../Assets/3.Script/Core/SubscriptionScope.cs), [MonsterPoiseView.cs](../../Assets/3.Script/Preview/MonsterPoiseView.cs) |
| 검사 신규 | `PreviewInstallerVerification.cs`, `PreviewInstallerPlayQa.cs`, `Tools/Locomotion.Checks/InstallerLifetimeChecks.cs` |
| 검사 연결 | `Tools/Locomotion.Checks/Program.cs`, `Tools/Verify-Data.ps1` |
| 이전 파일 정리 | `GameplayPreview.BossTests.cs`, `.AggroTests.cs`, `.EditorHitDummy.cs`, `.EditorExecutionDummy.cs`, `.EditorTravel.cs`와 해당 meta |

위 Preview 파일은 `Assets/3.Script/Preview` 아래에 있다. 신규 Assets 스크립트의 meta도 함께 포함한다.

재검증 전제는 .NET 10 SDK와 위 Unity 버전이다. 이번에는 작업 폴더의 임시 SDK를 사용했으며 프로젝트 의존성은 추가하지 않았다.

```powershell
./Tools/Verify-Project.ps1 -CompileUnity
$env:DefineConstants='DEVELOPMENT_BUILD'
./Tools/Verify-Data.ps1 -CompileUnity
$env:DefineConstants='UNITY_EDITOR'
./Tools/Verify-Data.ps1 -CompileUnity
Remove-Item Env:DefineConstants
```

Unity에서 Play를 끈 뒤 **인귀→검증→조립 설치자 수명 검사** 실행. 최종 로그는 `PREVIEW_INSTALLER_COMPLETE: 38`이다. Play 중 상태 조회는 `PreviewInstallerPlayQa.Capture()`를 사용한다. 재연결은 `Reenable()`, 전체 해제는 `SetEnabled(false)`로 검사할 수 있다.

## 7. 검증 범위와 후속 사항

이번 검증은 연결·수명·대표 Play 동작을 확인했다. 입력 큐와 기존 공개 진입점으로 제어한 검사도 포함한다. 장시간 실기 플레이, 패링 타이밍·전투 밸런스 수용 검사, 음질 청음, 성능 벤치마크, 플레이어 EXE 빌드는 별도다.

기존 저장·씬·데이터 모듈의 제작 기여는 기존 담당 범위를 따른다. 이번 작업 실적은 설치자 분리·연결 보완·검사 추가·실행 검증·문서화로 한정한다.

최초 분할은 사용자 커밋 `7478b4b`로 반영됐다. 이후 사용자의 후속 검증·커밋·푸시 요청에 따른 수정과 검증은 다음 절에 기록한다.

## 8. 어댑터별 명시 호출·수명 점검 및 복원 수명 오류 보완

추가 점검 기준은 `Develop`의 분할 반영 커밋 `7478b4b`다. 아래 결과는 해당 커밋 이후 재검사한 내용이다. 범위는 네 설치자와 직접 연결된 입력·소리·적/보스 표시 어댑터다. 프로젝트의 모든 어댑터를 전수 검사했다는 의미는 아니다.

### 8.1 명시 호출 경로

네 설치자는 `MonoBehaviour`가 아닌 일반 C# 객체다. Unity가 설치자의 `Install`·`Step`·`Dispose`를 자동 호출하지 않는다. [GameplayPreview](../../Assets/3.Script/Preview/GameplayPreview.cs)가 생성·주입·호출·해제를 맡는다.

| 설치자 | 설치·실행 호출자 | 종료 |
| --- | --- | --- |
| `PlayerInputInstaller` | `OnDataReady` → 생성/`Install`, `SetGameInputLocked` → `ApplyLock`, `LateUpdate` → `Step` | `ReleaseLifetime` → `Dispose` |
| `CombatFeedbackInstaller` | `OnDataReady` → 생성/`Install`, 명중·처형·피격 경로 → `ShowHit`/`ShowBossHit`/`ShowExecute`/`ShowPlayerDamaged`, `StepGameLayer` → `Step`, `LateUpdate` 앞부분 → `StepParry`, 저장 표시 연결 → `PlayPlayerSound` | `ReleaseLifetime` → `Dispose` |
| `EnemyViewInstaller` | 필드 준비 후 생성/`Install`, `RefreshLabels` → `Refresh`, 보스 페이즈 경로 → `FlashBossTransition` | `ReleaseLifetime` → `Dispose` |
| `EditorTestInstaller` | `InstallEditorTests` → 생성/`Install`, `OnGUI` → `DrawGui`, `LateUpdate` → `StepBossTests`/`HandleHotkeys`, 기존 공개 시험 API → 설치자 메서드 | `ReleaseLifetime` → `Dispose` |

설치자 간 직접 참조는 없다. 운영 설치자는 주입된 객체와 해당 자식 범위에서 참조를 얻는다. 편집기 전용 QA의 씬 검색·리플렉션은 운영 의존성 획득 경로와 구분한다.

### 8.2 명시 연결과 Unity 콜백의 구분

| 대상 | 명시적 연결 | Unity가 담당하는 실행·수명 |
| --- | --- | --- |
| `PlayerLocomotionInput` | `PlayerRuntime.Initialize`, 입력 설치자의 상위 이벤트 연결·잠금 | `OnEnable`/`OnDisable`에서 원본 InputAction 구독·해제, `Update`에서 입력 처리, `OnDestroy`에서 복제 InputActionAsset 파괴·패링 입력 정리 |
| `PlayerAnimationAudio` / `MonsterAnimationAudio` | 전투 연출 설치자의 `Connect`/`Disconnect` | 활성화·비활성화에 따른 actor 구독, 몬스터 `LateUpdate`의 걷기음 처리 |
| `MonsterPoiseView` | 적 표시 설치자의 `Connect`/`Disconnect` | `LateUpdate` 표시 갱신·비활성화 처리 |
| `BossPhaseTwoView` / `BossChainView` | 적 표시 설치자의 카메라·대상·걷기음·표시 연결 | `LateUpdate` 렌더, 비활성화 시 숨김. 사슬이 만든 mesh/material은 `OnDestroy`에서 정리 |

따라서 **설치자 호출은 명시적이고, 빌려 쓰는 MonoBehaviour의 Unity 콜백은 유지된다.** 플레이어·보스 프리팹의 기존 컴포넌트를 설치자가 임의로 파괴하지 않는다.

실제 수명 경계 검사 결과:

| 경계 | 관찰 결과 |
| --- | --- |
| `GameplayPreview.enabled = false` | 네 설치자 참조 없음. 점프·상호작용·구르기·패링 및 보스 패턴 연출 구독 0. 소리 수신 컴포넌트는 남지만 재생 함수·구독 수명은 해제 |
| 같은 시점의 플레이어 입력 | 플레이어 객체가 살아 있으므로 원본 입력 구독과 복제 입력 자산은 유지. 게임 입력 잠금 `true`. 호스트 해제와 플레이어 파괴는 서로 다른 경계 |
| 플레이어 GameObject 비활성화 | 원본 입력 구독 `false`, 복제 입력 자산은 존재하되 `enabled = false` |
| 맵 → 타이틀 | 이전 플레이어·입력 컴포넌트·복제 입력 자산 모두 파괴. 맵 조립자 잔류 0. 파괴 전 보관한 데이터 준비 콜백 재호출도 예외·재생성 없음 |

활성 상태의 `RollRequested = 2`는 입력 이동·구르기 먼지 두 소비자다. 보스 `PatternStarted = 2`는 드라이버 소유 페이즈 선택기·패턴 소리, `AirborneChanged = 2`는 드라이버·소리 소비자다. 서로 다른 정상 소비자를 중복 연결 오류로 세지 않았다. 해제·재연결 전후 소유자와 개수를 함께 확인했다.

### 8.3 재현한 오류와 수정

사용자가 전달한 `RequireSaveRuntime`의 **“게임 상태 복원 대상의 준비 수명이 끝났습니다”** 예외는 이번 수명 경계 검사에서 재현한 오류다. 저장 검증을 완화하지 않고, 종료된 데이터 준비 통지가 조립을 다시 시작하는 경로를 수정했다.

1. `DataReadyNotification.Publish`는 소비자 호출 목록을 미리 복사한다.
2. 앞 소비자가 조립자를 끄면 `OnDisable`이 기존 연결을 해제한다.
3. 복사된 옛 `OnDataReady`는 단순 구독 해제만으로 취소되지 않는다. 기존에는 `_subscribed = false`를 보고 다시 설치를 시작했다.
4. 비활성 조립자의 저장 준비 검사가 이를 거부했다. 이미 비활성 상태이므로 다시 `enabled = false`로 설정해도 `OnDisable`이 재호출되지 않는 부분 정리 위험도 있었다.

수정은 제품 코드 한 파일과 편집기 QA 한 파일로 한정했다.

- `GameplayPreview.cs`: 활성 수명마다 `_dataScope` 생성 → `Guard`로 준비 콜백 감싸기 → 동기 즉시 통지 전에 소유 기록 → 종료 시 해당 수명을 가장 먼저 폐기. 콜백 입구에서 파괴·비활성·준비 완료 상태 검사. 초기화 실패 시 이미 꺼진 호스트도 공통 `ReleaseLifetime`으로 정리.
- [PreviewInstallerPlayQa.cs](../../Assets/3.Script/Preview/PreviewInstallerPlayQa.cs): 격리 저장소에서만 실행하는 `CheckLateDataReady()` 추가. 실제 통지 발행기로 종료 뒤 옛 콜백, 재활성화 뒤 옛 콜백, 현재 처리기 1개를 검사.

기존 `RequireSaveRuntime`·저장 준비 계약·데이터 발행기·수치·공급 파일은 변경하지 않았다. 코드·QA 수정은 Claude Code, 연결 감사·실행 검증·문서·Git 처리는 GPT가 담당했다. 기존 저장·씬·데이터 모듈의 제작 기여는 기존 담당자에게 있다.

### 8.4 수정 후 재검증

| 검사 | 결과 |
| --- | --- |
| 공식 검사 재실행 | 데이터 **14,644**, 코어 **2,482** 통과 |
| 출시·`DEVELOPMENT_BUILD`·`UNITY_EDITOR` 조건 컴파일 | 모두 통과, 경고 0·오류 0. 시험 타입·메서드 포함 조건 통과 |
| Unity 설치자 실물 검사 재실행 | `PREVIEW_INSTALLER_COMPLETE: 38` |
| 늦은 준비 통지 회귀 | 시작맵 8001 1회·보스방 8004 2회 모두 `LATE_DATA_READY_PASS` |
| 옛 입력·패링 콜백 | 폐기된 수명 호출은 무시. 현재 점프·패링 연결 각각 1개 유지 |
| 입력 소유 객체 종료 | 플레이어 비활성화 → 입력 해제. 타이틀 전환 → 복제 자산 파괴·옛 데이터 콜백 무해 확인 |
| 호환성 재비교 | 직렬화 필드 **63개**, 공개 메서드 **26개** 이름·형식·시그니처 동일 |
| 사용자 저장·설정 보존 | 기존 JSON **102개**, 파일 수·SHA256 변경 0 |
| 최종 에디터 | `Title` / Edit / 씬 미수정 / 오류 0·경고 0 |

새 회귀 검사는 데이터 준비된 Title의 Play에서 `UseIsolatedSaves`로 게임 저장 경로 밖 폴더를 연결하고, 맵을 직접 불러온 뒤 `CheckLateDataReady()`로 실행한다. 실제 사용자 저장소에서는 실행을 거부한다. 검사 성공 후 호스트는 다시 활성화된다. 일반 설치자 검사와 마찬가지로 제어된 수명 검사이며 장시간 메모리·성능 측정 결과로 해석하지 않는다.
