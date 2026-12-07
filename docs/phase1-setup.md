# Phase 1 — 실행과 씬 구성

## 1. 가장 빠른 확인

1. Unity 6 (6000.x)에서 `Universal 3D` 템플릿 프로젝트를 만들고 이 저장소의 `Assets/_Project`를 넣는다.
2. 아무 씬에서 **Play**.
3. `[PrototypeBootstrap]` 오브젝트가 생기고 골목·플레이어·카메라·HUD가 자동 생성되면 정상이다.

자동 생성은 `PrototypeBootstrap`의 `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`가 담당한다.
씬에 이미 `DrunkPlayerController`가 있으면 **아무것도 만들지 않으므로**, 직접 만든 씬을 테스트할 때 방해되지 않는다.

## 2. 자동 생성 말고 직접 씬을 구성하려면

1. `Assets/_Project/Scenes/Phase1_BoxAlley.unity` 새 씬 생성.
2. 바닥: `3D Object > Cube`, Scale `(18, 0.4, 110)`, Position `(0, -0.2, 30)`. 재질은 아무 URP Lit.
3. 플레이어:
   - 빈 GameObject `Player`, Tag `Player`, Position `(0, 0.15, 0)`
   - `CharacterController` 추가: Height `1.7`, Radius `0.34`, Center `(0, 0.9, 0)`, Step Offset `0.45`
   - `DrunkMeter`, `DrunkPlayerController` 추가
   - 비주얼: `CharacterVisual.Build`는 런타임 전용이므로, 씬에서는 간단히 Capsule 자식을 넣고 `DrunkPlayerController.visual`에 연결하거나 그대로 비워 둔다(연출 없이 동작).
4. 카메라: `Main Camera`에 `ThirdPersonCamera` 추가, `target`에 플레이어, `drunkMeter`에 플레이어의 `DrunkMeter` 연결.
5. 타이머: 빈 GameObject `GameManager`에 `GameTimer`(기본 10분, `autoStart` 켬).
6. HUD: 빈 GameObject에 `PrototypeHUD` 추가, `player` / `timer` / `homeMarker`(현관문 Transform) 연결.
7. 전봇대: Cylinder에 `PrototypePole`을 붙이면 E로 잡을 수 있다.
8. 더미: Capsule + `CapsuleCollider` + `Rigidbody`(Freeze Rotation X/Z) + `PrototypeDummy`.

## 3. 검증 체크리스트

- [ ] 콘솔 에러·경고 0
- [ ] W로 걷고, A/D로 중심을 잡아 직진할 수 있다
- [ ] 가만히 서 있으면 1.5초 안에 넘어지고, 잠시 뒤 스스로 일어난다
- [ ] 전봇대 앞에서 E를 누르고 있으면 서 있어도 넘어지지 않는다
- [ ] 좌클릭으로 더미를 때리면 더미가 날아가고, 가끔 내 캐릭터가 360도 돌며 넘어진다
- [ ] `1`로 취기가 오르면 흔들림이 커지고 `2`로 10초간 직선 질주가 된다
- [ ] HUD 타이머가 10:00에서 줄고, 0이 되면 `TIME'S UP`이 뜬다
- [ ] 마우스로 시점이 돌아가고 `Esc`로 커서가 풀린다

## 4. 자주 나는 문제

| 증상 | 원인 / 해결 |
|---|---|
| 캐릭터·맵이 분홍색 | URP 패키지는 있는데 URP Asset이 미지정. `Project Settings > Graphics > Default Render Pipeline`에 URP Asset 지정. (런타임 머티리얼은 URP/Built-in을 자동 선택하지만, 직접 만든 머티리얼은 셰이더를 다시 골라야 한다) |
| 아무것도 안 생김 | 씬에 이미 `DrunkPlayerController`가 있으면 자동 생성이 꺼진다. 또는 콘솔의 예외 로그 확인 |
| `Input` 관련 컴파일 에러 | `Project Settings > Player > Active Input Handling`을 `Both`로. (`StumbleInput`이 양쪽을 지원하지만, 한쪽만 켜진 상태에서 다른 API를 직접 쓴 코드가 있으면 에러가 난다) |
| 한글이 네모(두부)로 보임 | IMGUI 기본 폰트에 한글 글리프가 없다. HUD는 영문으로 두고, 한글 UI는 uGUI + 폰트 에셋으로 별도 구성한다 |
| 카메라가 플레이어 몸속에 들어감 | `ThirdPersonCamera`의 벽 회피 SphereCast가 플레이어 자신을 제외하도록 되어 있다. 직접 만든 카메라를 쓸 때는 플레이어 콜라이더를 별도 레이어로 빼고 `LayerMask`를 조정 |
| 넘어져도 안 일어남 | `fallDuration`이 매우 큰 값인지 확인. 팀원 부축은 `ReviveByTeammate()` |

## 5. Phase 2에서 정리할 것

- `PrototypeBootstrap`, `PrototypeHUD`, `PrototypeMaterials`는 임시 장치다.
- 실제 맵/프리팹이 나오면 부트스트랩을 삭제하고, 씬과 프리팹을 에셋으로 커밋한다.
- 이때 `GameTimer`, `DrunkMeter`, `DrunkPlayerController`는 그대로 씬에 배치해 재사용한다.
