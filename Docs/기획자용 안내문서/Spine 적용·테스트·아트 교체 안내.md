# Spine 적용·테스트·아트 교체 가이드

기준: 2026-12-14, Human_Ghost-, Unity 6000.3.30f1 / spine-unity 4.3.

현재 PlayerNEW는 **Unity 2D Animation 리그를 생성기로 Spine JSON·아틀라스로 변환하여 검수씬에서 재생**합니다. 아래 절차는 이 실제 구조 기준입니다. 운영 플레이어 전체 모션·전투 연결까지 Spine으로 전환한 상태는 아닙니다.

## 목차

1. [파일과 역할](#1-파일과-역할)
2. [기존 Spine 재생 확인](#2-기존-spine-재생-확인)
3. [기존 파츠 아트 교체](#3-기존-파츠-아트-교체)
4. [리깅·움직임 수정](#4-리깅움직임-수정)
5. [새 캐릭터·외부 Spine 데이터 적용](#5-새-캐릭터외부-spine-데이터-적용)
6. [운영 캐릭터 교체 단계](#6-운영-캐릭터-교체-단계)
7. [검수와 문제 해결](#7-검수와-문제-해결)
8. [저장·Git 전달](#8-저장git-전달)

## 1. 파일과 역할

모든 경로는 프로젝트 루트 기준입니다.

| 구분 | 현재 파일·위치 | 역할 |
| --- | --- | --- |
| 원본 아트 | `Assets/4.Sprite/PlayerNEW/` | 머리·몸통·팔·손·다리·망토·무기 PNG |
| 조립·리그 원본 | `Assets/5.Animation/Characters/Player/RigPreview/PlayerRigPreview.prefab` | SpriteRenderer, SpriteSkin, 본·메시·웨이트 |
| 변환기 | `Assets/5.Animation/Characters/Player/Spine/Editor/PlayerNewSpineBuilder.cs` | 원본 리그 → Spine 본·메시·스킨·아틀라스 |
| 모션 생성 | 같은 Editor 폴더의 `PlayerNewSpineAnims.cs` | idle/run 포즈·IK 타깃·겹침 순서·발소리 이벤트 키 |
| Spine 출력 | `Assets/5.Animation/Characters/Player/Spine/PlayerNew/` | 아래 생성·연결 파일 묶음 |
| 검수씬 | `Assets/5.Animation/Characters/Player/RigPreview/PlayerSpineStudyTest.unity` | 원본 리그와 Spine 재생 비교 |

출력 묶음:

- `PlayerNew.json`: 본·슬롯·메시·웨이트·스킨·애니메이션.
- `PlayerNew.atlas.txt` + `PlayerNew.png`: 아틀라스 영역 정보와 텍스처.
- `PlayerNew_Atlas.asset` + `PlayerNew_Material.mat`: Unity 렌더 연결.
- `PlayerNew_SkeletonData.asset`: JSON·Atlas 참조, 현재 Scale `0.01`.

```mermaid
flowchart LR
    A[PlayerNEW 원본 PNG] --> B[PlayerRigPreview 프리팹: 조립·본·웨이트]
    B --> C[Rebuild PlayerNew]
    D[SpineAnims: idle/run 포즈] --> C
    C --> E[JSON + atlas.txt + PNG]
    E --> F[Atlas/Material/SkeletonData 연결]
    F --> G[검수씬 idle/run/좌우반전]
    G --> H[육안 수용 후 운영 표시 연결 별도 검증]
```

원본 그림 제작·공급은 아트 담당 기여입니다. 리깅·가공·연결·검증과 구분합니다. 작업 분담은 GPT: 아트·리깅·배치·검증, Claude Code: 제품 C# 수정입니다. 데이터시트·타 담당 기능은 임의 변경하지 않습니다.

## 2. 기존 Spine 재생 확인

1. Git 변경 상태 확인. 열려 있는 씬의 미저장 변경을 먼저 식별합니다. 다른 사람 작업을 덮어 저장하지 않습니다.
2. Unity에서 `PlayerSpineStudyTest.unity`를 엽니다. 미저장 변경이 있으면 보존 여부를 결정한 뒤 전환합니다.
3. Hierarchy의 `SpineRuntime_PlayerNew`를 펼칩니다.
4. 아래 세 개체를 확인한 뒤 Play합니다.

| 개체 | SkeletonData | Skin | Animation | Loop | Flip X |
| --- | --- | --- | --- | --- | --- |
| `Spine_Idle` | `PlayerNew_SkeletonData` | `default` | `idle` | On | Off |
| `Spine_Run` | 동일 | `weapon/sword` | `run` | On | Off |
| `Spine_Run_Flip` | 동일 | `weapon/sword` | `run` | On | On |

현행 4.3 개체는 `SkeletonRenderer`와 `SkeletonAnimation`이 함께 있습니다. 렌더 쪽의 SkeletonData·Initial Skin·Flip, 애니메이션 쪽의 Animation·Loop·Time Scale을 확인합니다. YAML 실제 필드명은 각각 `skeletonDataAsset`, `initialSkinName`, `initialFlipX`, `animationName`, `loop`, `timeScale`입니다. Inspector 표시는 버전에 따라 다를 수 있습니다.

재생 속도 비교는 Time Scale `1` 기준. idle 1600ms, run 800ms입니다. Play 중 Inspector를 바꿨다면 종료 후 유지됐다고 가정하지 말고 Edit 상태 값을 다시 확인합니다.

## 3. 기존 파츠 아트 교체

### 3-1. 같은 크기·같은 위치의 그림만 교체

1. 교체 대상 원본 PNG와 `.meta`, 조립 프리팹을 보존합니다.
2. 같은 파일 경로의 PNG 내용만 교체합니다. 기존 `.meta`를 지우거나 새 GUID로 갈아끼우지 않습니다.
3. 해상도·투명 여백·관절 위치·피벗·PPU·Sprite 분할이 기존과 맞는지 확인합니다. 그림이 같은 크기여도 캔버스 안 위치가 달라지면 접합이 어긋납니다.
4. 조립 프리팹에서 해당 SpriteRenderer가 올바른 Sprite를 쓰는지 확인합니다. 여러 Sprite가 있는 텍스처는 내부 Sprite ID 참조도 확인합니다.
5. Bind/정지 자세에서 얼굴–목, 어깨–소매, 팔꿈치, 손목, 허리, 무릎, 발목을 확대 확인합니다.
6. Play를 종료한 상태에서 Unity 메뉴 **Tools → Spine → Rebuild PlayerNew** 실행.
7. 컴파일·임포트 완료 후 JSON·Atlas·텍스처 연결과 검수씬 세 개체를 확인합니다.

**원본 PNG만 바꿔서는 Spine 화면이 갱신되지 않습니다.** Spine은 생성된 아틀라스를 사용하므로 재생성이 필요합니다. 생성된 `PlayerNew.png`만 직접 고치면 다음 Rebuild에서 덮어씌워집니다.

### 3-2. 파츠 크기·실루엣·관절 위치도 변경

1. 원본 리그 프리팹에서 Sprite 교체 후 피벗·조립 위치부터 맞춥니다. 서로 다른 파츠를 임의 비율로 늘려 맞추지 않습니다.
2. Unity Sprite Editor/Skinning Editor에서 메시가 새 실루엣을 충분히 덮는지 확인합니다. 기존 메시 밖으로 나온 그림은 잘릴 수 있습니다.
3. 본 위치·길이, SpriteSkin의 본 연결, 바인드 자세와 웨이트를 함께 보정합니다. 본만 옮기고 바인드/웨이트를 그대로 두지 않습니다.
4. 어깨·팔꿈치·무릎을 움직여 찢김·배경 노출·팔/다리 길이 변화 여부를 확인합니다.
5. Rebuild 후 같은 시각의 전후 포즈를 비교합니다.

현재 변환기는 **정해진 본 이름·렌더러 이름·매핑**을 사용합니다. 예: `Shoulder_ScreenLeft`, `Elbow_ScreenLeft`, `Wrist_ScreenLeft`, `Left_Humerus_RigMesh`. 이름을 바꾸거나 새 파츠를 추가하면 변환기의 `BoneMap`·`SlotMap`과 호출 연결도 함께 수정해야 합니다. 코드 수정은 Claude 담당으로 전달합니다.

현재 원본 파일의 `Left Humerus/Left Wrist/Left hand`는 캐릭터 오른팔, 기본 방향에서 화면 왼쪽에 보이는 칼손입니다. 해부학적 좌우·파일명·화면 좌우를 섞어 반대쪽을 수정하지 않습니다.

## 4. 리깅·움직임 수정

| 바꾸려는 것 | 수정 지점 | 확인할 영향 |
| --- | --- | --- |
| 정지 조립·파츠 접합 | 원본 프리팹·Sprite 메시/웨이트 | 모든 모션의 기본 형태 |
| Spine 쪽 본·웨이트 변환 | `PlayerNewSpineBuilder.cs` | 원본과 변환 결과 차이·겹침·잘림 |
| 달리기 보폭·무릎·팔 | `PlayerNewSpineAnims.cs` | 발 타깃·관절각·반복 경계 |
| 손목·칼 방향 | `Arm`의 손목 키 | 손–팔뚝 연결과 무기 소켓 |
| 앞뒤 겹침 | 슬롯 기본 순서 + run `drawOrder` | 소매·손·칼이 함께 앞뒤 전환하는지 |
| 크기·화질 | 원본 PPU·SkeletonData Scale·Atlas 생성 설정 | 표시 크기와 텍스처 해상도 분리 |

현재 주요 보정:

- 오른팔 어깨는 고정 캡 + 움직이는 소매로 분할. 캡은 가슴에 연결하고 몸통 앞에 유지합니다. 움직이는 팔·손·칼의 후방 순서 오프셋은 현재 슬롯 배열에서 `-3`입니다. 슬롯을 추가/이동하면 이 숫자를 그대로 재사용하지 않습니다.
- 오른팔 팔꿈치는 왼팔과 같은 포즈표를 해당 팔의 반주기에 사용합니다. 팔꿈치를 위팔 각도의 반대값으로 재계산하면 아래팔이 버티는 느낌이 생길 수 있습니다.
- 최신 손목은 원본 중립 자세와 작은 흔들림만 사용합니다. 손·칼이 전완을 따라 회전합니다. 칼을 월드 방향에 고정하려고 손목을 역회전시키면 과하게 꺾일 수 있습니다.
- 하반신 후방 이동은 골반과 양발 IK 타깃을 함께 이동하고 상체를 역보정합니다. 골반만 이동하면 무릎 굽힘·접지가 바뀝니다.
- 발목 IK와 발 회전은 별개입니다. 보폭/발 높이를 바꿀 때 무릎·접지·발끝도 같이 확인합니다.

현행 Atlas는 원본 축소 비율 `0.5`, PackTextures 최대 크기 `2048`입니다. 확대 시 원본보다 부드러워질 수 있습니다. 화면 크기를 키우는 것과 텍스처 해상도를 올리는 것은 다릅니다. 결과를 비교한 뒤 조정합니다.

## 5. 새 캐릭터·외부 Spine 데이터 적용

### 새 캐릭터를 현재 생성기로 변환

현재 생성기는 PlayerNEW 전용입니다. 새 몬스터 PNG를 폴더에 넣는 것만으로 본·메시·모션이 자동 생성되지는 않습니다.

1. 캐릭터 전용 원본·리그·출력 경로를 나눕니다.
2. 조립·본 체인·메시·웨이트를 먼저 완성합니다.
3. 본·슬롯·무기·스킨·모션 이름을 정의하고 변환기 매핑과 출력 경로를 맞춥니다.
4. 기존 PlayerNEW 출력 경로를 덮어쓰지 않는 별도 데이터로 생성합니다.
5. 전용 검수 개체에서 정지/이동/반전부터 검수합니다. 공격·피격·사망은 각 모션이 준비된 뒤 추가합니다.

### Spine Editor에서 만든 데이터를 가져오는 경우

이 저장소의 현재 원본은 Unity 리그이며, 편집용 `.spine` 프로젝트가 제공된 것으로 가정하지 않습니다. 외부 Spine 원본을 받는 경우에는 다음 연결을 별도로 확인합니다.

1. 편집 가능한 원본과 export 데이터를 구분해 전달받습니다.
2. 현재 설치된 Spine 4.3 런타임과 맞는 형식의 skeleton JSON, atlas 정보, 텍스처를 준비합니다. 현행 텍스트 아틀라스 확장자는 `.atlas.txt`입니다.
3. 별도 폴더에 임포트하고 SkeletonDataAsset → JSON·AtlasAsset → Material·Texture 연결을 확인합니다.
4. 새 SkeletonRenderer/SkeletonAnimation 검수 개체에 새 SkeletonData를 지정합니다.
5. 실제 존재하는 Skin·Animation 이름을 선택하고 Scale·반전·반복을 확인합니다.
6. 외부 데이터에 현재 PlayerNEW Rebuild를 실행하지 않습니다. 생성기가 자체 데이터로 덮어씁니다.

## 6. 운영 캐릭터 교체 단계

검수씬에서 보이는 것과 실제 게임의 플레이어·몬스터가 교체되는 것은 별도입니다. 현재 생성되는 모션은 **idle/run**입니다. 공격·점프·패링·피격·처형·사다리 등 전체 모션 완료로 해석하지 않습니다.

1. 검수용 복제 프리팹에서 표시 루트만 준비합니다. 기존 Actor·입력·충돌체·데이터 연결은 별도 책임으로 유지합니다.
2. 화면상 발바닥 기준·크기·무기 위치·Sorting Layer/Order를 기존 표시와 맞춥니다. 반전할 때 충돌체까지 뒤집히지 않는지 확인합니다.
3. 기존 상태/모션 호출을 Spine Animation 이름으로 연결하는 표시 어댑터를 Claude 쪽에서 구현·검토합니다. 기존 시스템에서 무엇을 유지·전환할지 명시합니다.
4. 필요한 모션·완료 이벤트·반복 여부·전환·구독 해제·비활성/재활성 수명을 연결합니다. JSON에 `footstep` 이벤트가 존재하는 것만으로 운영 사운드 소비까지 연결됐다고 판단하지 않습니다.
5. 공격 판정·취소·사망·처형·씬 이동을 회귀검사한 뒤 운영 프리팹을 교체합니다. 승인된 데이터 계약을 임의 변경하지 않습니다.

## 7. 검수와 문제 해결

같은 카메라·배율·조명·재생 속도·애니메이션 시각으로 비교합니다. run은 0/100/…/700ms 8포즈와 반복 재생을 함께 봅니다. 한 정지 화면만으로 자연스러움을 판정하지 않습니다.

- [ ] Bind/대기 자세의 원본 비율·목/얼굴·어깨·허리 연결 확인.
- [ ] 손목 과꺾임·팔꿈치 역방향·파츠 분리·깊이 순서 점프 없음.
- [ ] 무릎 과굴곡·발 미끄러짐·부유·지면 관통·다리 길이 변화 확인.
- [ ] idle/run 및 좌우 반전 반복 재생, 루프 경계 확인.
- [ ] 무기 스킨·손 소켓·앞뒤 순서 확인.
- [ ] Console 오류/경고 확인. 기존 로그를 무단 삭제하지 않음.
- [ ] Play 종료 후 Edit 설정·미저장 씬·Git diff 재확인.

| 증상 | 먼저 확인 |
| --- | --- |
| PNG 교체했는데 화면 그대로 | 원본 Sprite 참조, Rebuild 여부, 생성 아틀라스·SkeletonData 참조 |
| 어깨/소매 잘림 | 메시가 실루엣을 덮는지, 캡 웨이트·slot/drawOrder |
| 팔뚝만 따로 움직임 | 부모 본 체인, 같은 포즈 시각/위상, 소매 웨이트 |
| 손목 꺾임 | 손목의 월드 방향 역보정, 손/무기 소켓의 중복 회전 |
| 무기 안 보임 | `weapon/sword` Skin, `weapon_back` attachment·재질·겹침 순서 |
| 분홍색/투명/테두리 이상 | shader와 렌더 파이프라인, Material 텍스처·알파 설정 |
| 발이 떠 보임 | 원본 발 메시·피벗, SkeletonData Scale, IK 타깃·발 회전 |
| 재생성 후 수정 사라짐 | 생성 결과만 고쳤는지 확인하고 원본/생성기에서 수정 |
| JSON 파싱·참조 오류 | runtime/export 버전, JSON·Atlas·PNG 묶음과 GUID 참조 |

리깅 수치 검사는 접합·연결 오류를 찾는 근거입니다. 오류0·반복경계0이 아트 자연스러움의 최종 수용을 의미하지 않습니다. 이번 변화와 실제 Play 기록은 [PlayerNEW 검수 보고](../개발자용%20설계문서/2026-12-11%20플레이어%20리깅과%20달리기%20검수.md)를 확인합니다.

## 8. 저장·Git 전달

1. 원본/생성기에서 수정하고 생성 결과까지 갱신합니다.
2. 기존 파일 교체는 GUID를 보존하고, 새 Unity 자산은 `.meta`도 함께 전달합니다.
3. 원본·생성기·출력·연결 프리팹·검수 문서 중 실제 변경된 파일만 확인합니다. 데이터·맵·타 담당 변경을 섞지 않습니다.
4. 미저장 씬의 상태와 디스크에 저장된 상태를 구분합니다. 임의 자동 저장으로 작업을 덮어쓰지 않습니다.
5. Git diff와 실제 Play 확인 후 커밋·푸시합니다. 충돌/원격 갱신은 강제 푸시로 덮지 않습니다.

현재 검수 작업은 에디터 재생 기준입니다. 정식 빌드·전체 게임플레이 전환 검증은 별도 수행합니다.
