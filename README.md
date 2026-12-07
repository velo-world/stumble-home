<p align="center">
  <img src="docs/references/game_logo.png" alt="STUMBLE HOME" width="560" />
</p>

# 취중귀가 (STUMBLE HOME)

> 네 명이 술을 마셨다. 집은 800미터 앞이다. 문제는 다리다.

VELO의 첫 게임. 만취한 직장인이 밤 골목을 비틀거리며, 경찰에게 안 걸리고 차에 안 치이고,
마지막엔 현관 도어락 비밀번호까지 맞춰서 집에 들어가는 **1~4인 물리 코미디**.
Unity 6 (3D URP) · C# · Windows 우선.

**현재 상태: Phase 1 — 플레이어블 조작 프로토타입.** 씬을 만들지 않아도 Play 버튼만 누르면 바로 움직인다.

---

## 빠른 실행 (3분)

### 준비물
- Unity **6 (6000.x LTS)** — Unity Hub로 설치
- (없어도 됨) Git

### 방법 A — 새 Unity 프로젝트에 파일 넣기 (가장 확실, 권장)

1. Unity Hub → **New project** → **Universal 3D** 템플릿 → 프로젝트 이름 `StumbleHome` → **Create**.
2. 이 저장소를 내려받는다.

   ```bash
   git clone https://github.com/velo-world/stumble-home.git
   ```

3. 내려받은 폴더의 `Assets/_Project` 폴더를 **방금 만든 Unity 프로젝트의 `Assets/` 안으로 통째로 복사**한다.
   (`docs/`, `CLAUDE.md`, `.gitignore`도 프로젝트 루트에 같이 두면 Claude Code가 바로 읽는다.)
4. Unity로 돌아와 에셋 임포트가 끝날 때까지 기다린다(콘솔에 에러 없음 확인).
5. 아무 씬(기본 `SampleScene`)에서 **Play** 를 누른다.

### 방법 B — 저장소를 그대로 Unity 프로젝트로 열기

1. `git clone https://github.com/velo-world/stumble-home.git`
2. Unity Hub → **Add project from disk** → 클론한 폴더 선택 → 열기.
   - Hub가 `6000.0.23f1`을 물으면 설치된 Unity 6 버전으로 열면 된다(업그레이드 확인 창은 **Confirm**).
   - 프로젝트에 URP Asset이 지정돼 있지 않으면 한 번만 지정한다: `Edit > Project Settings > Graphics > Default Render Pipeline`에서 URP Asset 생성·지정. (지정 전에도 프로토타입은 Built-in 셰이더로 정상 동작한다.)
3. 빈 씬에서 **Play**.

### Play를 누르면 자동으로 생기는 것
- 골목 바닥 · 차도 · 담장 · 상가 건물 · 가로등 · 전봇대 · 편의점 불빛
- 3인칭 팔로우 카메라(마우스 시점, 취기 카메라 롤)
- 취기 게이지 · 10분 타이머 · 집까지 거리 · 조작 안내 HUD
- 2.5등신 통통 캐릭터(빨간 볼, 비뚤어진 넥타이)와 **때려볼 수 있는 더미 취객 2명**
- 골목 끝 **현관문(집)**

---

## 조작

| 키 | 동작 |
|---|---|
| `W` / `S` | 앞으로 / 뒤로 걷기 — 계속 걸어야 안 넘어진다 |
| `A` / `D` | 카운터 스티어링 (몸이 쏠린 반대쪽으로) |
| 마우스 | 시점 회전 + 미세 중심 보정 |
| `Space` (홀드) | 중심 잡기 — 흔들림 감소, 서 있어도 버티는 시간 증가 |
| `Shift` | 달리기 — 빠르지만 더 휘청인다 |
| `E` (홀드) | 전봇대 잡기 — 붙잡고 있으면 서 있어도 안 넘어짐 |
| `좌클릭` | 때리기/밀치기 — 더미가 날아가고, 반작용으로 내가 360도 돌며 넘어질 수 있다 |
| `Q` | 토하기 — 취기 −25, 2초 무방비 |
| `1` | (테스트) 술 한 잔 — 취기 +20 |
| `2` | (테스트) 숙취해소제 — 10초간 취기 0 + 직선 질주 |
| `Esc` | 커서 잠금 해제 / 클릭하면 다시 잠금 |

**가만히 서 있으면 1.5초 안에 중심을 잃고 넘어지고, 1.6초 뒤 스스로 일어난다.** 넘어져도 기어서 조금은 갈 수 있다.
넘어지거나 넘어갈 뻔한 사유가 화면에 영어로 뜬다(`Swayed right`, `Stood still - lost balance`, `Punch recoil - went spinning` …).

---

## 구조

```
Assets/_Project/
  Scripts/
    Core/        PrototypeBootstrap, StumbleInput, GameTimer, ThirdPersonCamera, PrototypeMaterials, StumbleInterfaces
    Player/      DrunkPlayerController, DrunkMeter, CharacterVisual
    Obstacles/   PrototypeDummy, PrototypePole
    UI/          PrototypeHUD
    Network/ Police/  (Phase 2·3 자리)
  Prefabs/ Scenes/ Materials/ Settings/
docs/
  GDD.md                 기획서 v0.2 (원본)
  phase1-setup.md        프로토타입 실행·씬 수동 구성·트러블슈팅
  references/            캐릭터·플레이 톤 레퍼런스 이미지
CLAUDE.md                Claude Code 작업 규칙 (기획 확정 룰 + 코드 규칙 + 마일스톤)
```

---

## 손맛 튜닝 (Inspector)

| 컴포넌트 | 필드 | 의미 |
|---|---|---|
| `DrunkPlayerController` | `walkSpeed` | 기본 걷기 속도 (2.3 m/s) |
| | `idleFallDelay` | 서 있다 넘어지기까지 (1.5초) |
| | `driftSpeed` / `counterSpeed` | 쏠림 속도 / 되돌리는 힘 |
| | `idleFallDelay`, `fallThreshold` | 넘어짐 문턱 |
| | `punchForce`, `punchSelfFallChance` | 때리기 세기 / 반작용 확률 |
| `DrunkMeter` | `startBac`, `decayPerMinute` | 시작 취기 / 분당 감소 |
| | `soberBuffDuration` | 숙취해소제 지속 |
| `GameTimer` | `durationMinutes` | 라운드 제한시간 (10분) |
| `ThirdPersonCamera` | `mouseSensitivity`, `distance` | 시점 감도 / 카메라 거리 |

---

## 로드맵

- **Phase 1 (현재)** 조작 프로토타입 — 재미 검증이 목적. 재미없으면 여기서 컨셉을 다시 본다.
- **Phase 2** 2인 Steamworks P2P 멀티 + 부축/때리기 동기화
- **Phase 3** 경찰 테이저건, 차도 차량, 숙취해소제, 취객 AI
- **Phase 4** 한국 밤골목 맵, 도어락, 결과 화면

자세한 규칙과 수치는 [CLAUDE.md](CLAUDE.md), 기획서는 [docs/GDD.md](docs/GDD.md).

---

VELO · 문의: 권석기
