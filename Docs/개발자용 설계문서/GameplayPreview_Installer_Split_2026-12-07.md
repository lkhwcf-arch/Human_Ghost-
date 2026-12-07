# GameplayPreview 기능 분할·재연결 검증 보고

2026-12-07 · 기준 `NYM/Work` / `9c5d736` · Unity `6000.3.30f1`

**입력·전투 연출·적 표시·개발 시험 도구를 4개 설치자로 분리하고 재연결했다. 자동 검사와 대표 Play 회귀 검증을 통과했다. 커밋·푸시는 실행하지 않았다.**

## 목차

1. 적용 범위
2. 변경 구조와 연결 방법
3. 실제 개선점
4. 기존 계약 보존
5. 검증 결과
6. 변경 파일·재검증 방법
7. 검증 범위와 후속 사항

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

**현재 커밋·푸시 전 상태다. 검토 후 설치자 코드·검사·신규 meta·옛 partial 삭제·관련 문서를 한 변경으로 반영하면 된다.**
