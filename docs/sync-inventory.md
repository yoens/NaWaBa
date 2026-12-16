# 스테이지 동기화 조사 (NAWABA_SPEC_GameMultiplayer_v2 §5.0)

작성 2026-12-01, 코드 기준 커밋 `644c847` + 작업 트리. §5 Q1~Q3은 2026-12-01 사용자 결정 반영.
분류: **T** 시간 함수(위치 = f(판 시각)) · **S** 시드 일정 · **E** 이벤트(호스트 확정, `eventId`) · **C** 장식(동기화 안 함).
"지금"은 현재 코드가 무엇으로 움직이는지, "할 일"은 순서 5에서 바꿀 내용.

## 0. 요약

- 위험 요소 대부분이 **이미 스크립트로 위치를 계산**한다(물리 엔진의 충돌·힘으로 움직이는 함정은 없음). 눈덩이도
  Rigidbody지만 `MovePosition`으로 놓는 운동학 물체라 T/S로 바꿀 수 있다.
- 이미 공용 시계가 있는 곳: 성 내부 함정(`TrapClock`), 무덤 유령(`GraveClock`). → `RunClock`을 읽게만 바꾸면 된다.
- 자기 시계를 따로 누적하는 곳: 성 앞 이동 발판(`ClimbMover.time`), 급류 장애물(`RiverObstacle.clock`), 덩굴 흔들림(`Time.time`).
- 무작위가 `Environment.TickCount`·`UnityEngine.Random`인 곳: 성문 기억 순서, 지하 갈림길 순서, 눈덩이 생성. → 판 시드로.
- **결정이 필요한 곳 1개**: 눈덩이 "조준" 생성(러너 위치를 노림) — §5 Q1.
- 공통 캐릭터(`ClimbActorController`)는 코요테·점프 버퍼 같은 이동 타이머가 없다. 러너 상태 core는 위치·회전·속도·접지·
  발판 속도(`carryVelocity`)·리스폰 지점이면 충분하다. 특수 이동은 스테이지가 `actor.Frozen` + `ScriptedVelocity`로 직접 움직인다
  (급류 보트, 지하 갈림길 자동 달리기, 덩굴).

## 1. 공통 (모든 스테이지)

| 요소 | 지금 | 분류 | 할 일 |
|---|---|---|---|
| 러너 캐릭터 `ClimbActorController` | 로컬 입력 + Rigidbody | 러너 상태 | core: pos, rotY, vel, grounded, carryVelocity / progress: respawn 지점 / fx: jump·land·step 카운터 |
| 교대 정지 `StageHandoff` | 컨트롤러가 Tick | E | 순서 3 권한 이전 절차가 대신함(clock_pause/resume) |
| 인트로 `StageIntroCamera` | 각 PC 로컬 | C | 각자 재생, 판 시계는 인트로 중 멈춤 |
| 챕터 카드·암전 `StageChapter` | 로컬 연출 | C | `load_stage` 시점에 각자 재생 |
| 기록 `RunRecord` | 호스트 로컬 | E | 호스트만 기록(참가자 PC에서는 끔) |
| 소리 `NaWaBaAudio` | 로컬 | C(+fx) | 러너 행동 소리는 fx 카운터로, 퍼즐 소리는 이벤트 적용 시 |
| 지도·해금 `WorldProgress` | PlayerPrefs | — | 호스트만 저장. 참가자 PC는 읽기·쓰기 안 함 |
| 결과 화면 | 로컬 IMGUI | E | 호스트가 `run_result` 이벤트로 알림, 참가자는 보기만(버튼 없음) |

## 2. 스테이지별

### 지역 0 구름성

| 스테이지 | 요소 | 지금 | 분류 | 할 일 / 비고 |
|---|---|---|---|---|
| 1 설산 `SnowClimbStageController` | 눈덩이 `SnowSlope` | `FixedUpdate` 누적 타이머 + `UnityEngine.Random` 생성, 위치는 `travelled`로 스크립트 배치 | **S** | 생성 일정(간격·줄·크기·x)을 판 시드로, 위치 = f(시각 − 생성 시각). **조준 공은 Q1** |
| | 눈덩이 파편 | Rigidbody 물리 | C | 각자 |
| | 맞음·정상 도착 | 트리거 → 컨트롤러 | E | 러너 PC 판정 → `hit`·`goal` |
| | 장애물·벽 | 고정 | — | — |
| 2 성 앞 `ClimbStageController` | 이동 발판 `ClimbMover` | 자기 `time` 누적(일시정지 static) | **T** | `time = RunClock × SpeedScale`. 발판에 `NetId`(attach 기준) |
| | 체크포인트 `ClimbCheckpoint`·골 | 트리거 | E | NetId |
| 3 성문 `GateStageController` | 기억 순서 | `System.Random(TickCount)` | **S** | 판 시드 파생 |
| | 색 버튼 `MemoryPlate`(PressButton) | 밟기 트리거 | E | 눌림 = 이벤트(NetId), 버튼 눌림 연출은 이벤트 적용 시 |
| | 등불 `MemoryLamp`·문 `GateDoor` | 상태 연출 | E | 스테이지 상태 part(라운드·입력 진행·문 열림) |
| 4 성 내부 `KeepStageController` | 진자·슬라이더·가시·화살 `Trap*` | `TrapClock.Time` (컨트롤러가 누적) | **T** | `TrapClock.Time = RunClock − 시작 시각`. 화살은 발사 횟수도 시각 함수라 그대로 맞음 |
| | 함정 맞음 `TrapHazard` | 트리거 | E | 러너 판정 → `hit` |
| | 시간 제한 `keepTimeLimit` | 컨트롤러 누적 | T | 남은 시간 = 제한 − (RunClock − 시작) |
| | 체크포인트·골·보물 연출 | 트리거·`TreasureChestFx` | E | 보물 연출은 이벤트 적용 시 |
| | 보물 귀환 연출 `TreasureReturnShot` | 호스트 진행 시간 | S | `KeepVisualSync` 'K': 상자 열림 + 연출 프레임(20/초), 참가자 PC가 같은 프레임으로 배·상자·카메라·표시 캐릭터 배치 |
| | `KeepStuckProbe` | 로컬 진단 | C | 러너 PC만 |

### 지역 1 무덤

| 스테이지 | 요소 | 지금 | 분류 | 할 일 / 비고 |
|---|---|---|---|---|
| 1 유령 순찰 `GraveStageController` | 유령 `GraveGhost` | `GraveClock.Time`의 함수 | **T** | `GraveClock.Time = (RunClock − 시작) × ghostSpeed`. 유령은 인트로 중에도 움직임 — 인트로도 판 시계로 셀지 결정 필요(§5 Q3) |
| | 유령 닿음 | 트리거 | E | 러너 판정 → `fell`류(체크포인트 복귀) |
| | 체크포인트·골 | 트리거 | E | NetId |
| 2 지하 갈림길 `CryptRunStageController` | 화살표 순서 | `System.Random(TickCount)` | **S** | 판 시드(재도전 = 같은 순서, 씬 들어올 때마다 새로 = stageEpoch 파생) |
| | 자동 달리기 | 컨트롤러가 경로 위치 계산 | 러너 상태 | moveMode `crypt_run`: leg, 경로 거리, 현재 갈림길, 고른 방향 |
| | 철창·실패·하강 | 상태 연출 | E | `fork_choice`, `failed` |
| | 장식 유령 `CryptFloat`, 흔들림 | `Time.time` | C | |
| 3 거울 동굴 `MirrorStageController` | 거울 밀기·돌리기 `MirrorPiece` | 러너 입력 → 칸 이동 | E | `mirror_push {NetId, 방향}` / `mirror_turn`, 스테이지 상태 part = 모든 거울 칸·방향, 열린 문 |
| | 빛·수정 `MirrorSource/Target` | 거울 배치의 함수 | 파생 | 각 PC가 배치로 다시 계산 |
| | 리셋 판·보물 | 트리거 | E | |
| | 보물상자 열림·하늘배 귀환 | 호스트 | S | `MirrorVisualSync`('M')가 열림 상태와 귀환 프레임을 전달 |

### 지역 2 숲

| 스테이지 | 요소 | 지금 | 분류 | 할 일 / 비고 |
|---|---|---|---|---|
| 1 급류 `RiverStageController` | 보트 | 컨트롤러가 물길 그래프 위에서 계산 | 러너 상태 | moveMode `boat`: 현재 물길·진행 거리·옆 위치·조향 속도·속도, 내구도, 남은 시간, 무적 시간, 고른 갈림길 |
| | 바위·흔들리는 통나무 `RiverObstacle` | 자기 `clock` 누적 | **T** | `clock = RunClock − 시작` |
| | 부딪힘·시간 초과·도착 | 컨트롤러 판정 | E | |
| | 물결·잎 `RiverWaterFlow/Floater`, 물자국 | `Time` | C | |
| 2 덩굴 `VineStageController` | 덩굴 흔들림(안 잡힌 덩굴) `VineRope` | `Time.time` sin | **T** | 잡기 판정에 쓰이므로 판 시계로 |
| | 매달림·비행 | 컨트롤러가 직접 계산 | 러너 상태 | moveMode `vine_hang`: 덩굴 NetId, holdLength, angle, omega / `vine_fly`: flyVelocity, 놓은 덩굴(released) |
| | 밧줄 모양 시뮬레이션 | 점 사슬 | C | 각자(판정은 직선) |
| | 체크포인트·도착 | 트리거 | E | |
| 3 수로 `AqueductStageController` | 수로 조각 회전 `AqueductPipe` | 러너 점프 → 90° | E | `pipe_turn {NetId}`, 상태 part = 모든 조각 방향·구역 진행 |
| | 물 흐름·물레 | 배치의 함수 + 연출 | 파생/C | |
| | 리셋 판·석문·출구 | 트리거 | E | |
| 4 보물방 `VaultStageController` | 버튼·석판·조각상·손잡이 `Vault*` | 러너 트리거 | E | 상태 part = 문제별 선택 상태·입력 순서·풀린 문제·문 |
| | 오답 복귀 | 컨트롤러 | E | `vault_fail` (입구로 이동 = 러너 리스폰) |
| | 보물상자 열림·하늘배 귀환 | 호스트 | 상태 | `VaultVisualSync`('V')가 상자 열림과 귀환 프레임을 전달 |
| | 빛·자라기 연출 | 로컬 | C | 이벤트 적용 시 재생 |

### 지역 3 도시 (2026-12-03 구현, Unity 실행 미검증)

| 스테이지 | 요소 | 지금 | 분류 | 할 일 / 비고 |
|---|---|---|---|---|
| 1 반복되는 거리 `CityStreetsStageController` | 맞는 골목·안내판 문양 | `System.Random(TickCount)` | 상태 | `CityStreetsVisualSync`('S'): 교차로 번호·문양·켜진 가로등·탑 거리 |
| | 골목 끝 순간이동 | 컨트롤러 | E | 게임 참가자가 러너면 `SetRespawnPoint`+`Respawn`(Teleported → 러너 PC) |
| | 안개 `CityFog` | 보이는 캐릭터 위치 | C | 각 PC가 `ShownCharacter` 기준으로 계산 |
| 2 끝없는 엘리베이터 `CityElevatorStageController` | 서류장 `CityMover` | `TrapClock.Time` | **T** | 함정 맞음 = `TrapHazard` → `ITrapStage` |
| | 코어 줍기·받침대 착지·전원함 위치 | 컨트롤러 | E | `CityElevatorVisualSync`('E'): 엘리베이터별 문·층 표시·버튼·탑승(덜컹임), 층별 전원(켜지는 연출은 각 PC가 재생)·전원함·코어 충전기 위치·코어 상태·배터리 |
| | 층 어두움·랜턴 | 각 PC | — | `CityElevatorAmbience`: 보이는 캐릭터(`ShownCharacter`)가 있는 층의 전원으로 각 PC가 계산, 삐- 소리·경고음도 각 PC |
| | 엘리베이터 이동 | 컨트롤러 | E | 타는 동안 캐릭터 멈춤(`HoldActor`, 러너 PC는 호스트 모습) → 문 닫힌 사이 다음 엘리베이터로 옮기고, 풀릴 때 러너 PC로 위치 전달 |
| 3 거짓 거울 `FalseMirrorStageController` | 진짜 벽·가짜 셋의 이상 종류 | `System.Random(TickCount)` | 상태 | `FalseMirrorVisualSync`('F'): 진짜 벽, 벽마다 종류, 지연 시간, 바닥 판, 거울 빛 |
| | 거울 속 인형 | 보이는 캐릭터의 애니메이터 | C | 각 PC가 `ShownCharacter`로 그림(호스트 = 플레이어, 참가자 PC = 러너 표시) |
| 4 움직이는 보물고 `CityVaultStageController` | 컨테이너·셔터 `CityMover`, 곤돌라 `CityBlinkFloor` | `TrapClock.Time` | **T** | |
| | 무너진 옥상 `CityCollapse` | 가장 멀리 간 지점 − 5 m | 상태 | `CityVaultVisualSync`('C'): 무너진 지점(0.5 m 단위) |
| | 보물상자 열림·하늘배 귀환 | 호스트 | S | `CityVaultVisualSync`('C')가 열림 상태와 귀환 프레임을 전달 |
| | 추락·보물 연출 | 컨트롤러 | E | 추락 = 처음부터(바닥 복구) |

### 지역 4 우주 (2026-12-09 구현 기준)

호스트가 퍼즐 진행과 발견·클리어를 확정한다. 설치형 게스트 PC는 아래 상태로 자신의 화면을 갱신하고, 웹 참가자는 호스트 영상을 본다.

| 스테이지 | 동기화 코드 | 설치형 게스트에 반영하는 상태 |
|---|---|---|
| 잔해 지대 돌파 | `SpaceDebrisVisualSync` (D) | 도착 연출 프레임, 도킹 모드·기체 회전과 도킹 완료. 통과한 벽의 표시는 각 PC의 기체·카메라 위치로 결정한다. |
| 중력 전환실 | `SpaceGravityVisualSync` (G) | 방 회전, 코어 위치, 입출구와 해치의 열림 정도. 마지막 격벽이 열릴 때 문 너머의 관측소 내부도 표시한다. |
| 궤도 관측소 | `SpaceObservatoryVisualSync` (O) | 망원경 사용 여부·시선 방향, 별자리별 발견 비트, 1초 조준 게이지, 문 상태. 발견 비트로 별빛·연결선·성도 방위선을 갱신한다. |
| 우주 유영 | `SpacewalkVisualSync` (W) | 출발 해치, 출발·목표 손잡이, 비행 여부, 충전량·속도 한계, 접근 속도·거리·역분사 구간·궤도 전환 목표, 비상 산소 포드 위치, 화물 돔 보물 회수 상태와 하늘배 귀환 프레임. |

설치형 게스트에서의 실제 표시와 교대 중 상태 유지는 실기 확인이 남아 있다.

### 로비 (확정 2026-12-01: 게임 참가자가 각자 캐릭터로 돌아다님 — 순서 1e)

| 요소 | 지금 | 분류 | 할 일 |
|---|---|---|---|
| 각 참가자 캐릭터 | 로컬 1명 | 참가자별 상태 | 각자 자기 캐릭터를 계산해 `lobby_state`(State, 10~15Hz: pos, rotY, 속도, 접지, 캐릭터 id) — 호스트가 모두에게 중계 |
| 발판 `LobbyStation` | 밟으면 캐릭터·난이도·출발 | — | **참가자 PC에서는 캐릭터 발판만** 동작(자기 캐릭터 변경). 난이도·출발·메인 메뉴 발판은 호스트만 |
| 트램펄린 `LobbySpring` | 각자 | 로컬 | 자기 캐릭터에만 |
| 전시물 `LobbyMotion`, 색 버튼 음 | `Time` | C | |

## 3. 러너 이동 방식(moveMode)과 교대 보류

| moveMode | 스테이지 | 넘길 필드(§3.7 확장) | 교대 |
|---|---|---|---|
| `ground` / `air` | 공통 | core만 | 언제나 |
| `platform` | 성 앞 | attach: 발판 NetId, localPos, localRotY | 언제나 |
| `respawn` | 공통 | progress: 체크포인트 NetId | 끝날 때까지 보류(짧음) |
| `crypt_run` | 지하 갈림길 | leg, 거리, 갈림길 번호, 고른 방향, 하강 중이면 낙하 진행 | **언제나**(Q2 결정) — 넘길 상태가 정확해야 함 |
| `boat` | 급류 | 위 표 | **언제나**(Q2 결정) — 넘길 상태가 정확해야 함 |
| `vine_hang` / `vine_fly` | 덩굴 | 위 표 | 언제나(제안값) — 비행 중 교대가 어색하면 착지까지 보류 |
| `puzzle` | 거울·수로·보물방 | 없음(퍼즐 상태는 스테이지 part) | 언제나, 보물방 오답 복귀 연출 중만 보류 |
| `reveal` / `treasure` | 덩굴 끝·보물 연출 | — | 보류 |

## 4. `NetId`가 필요한 오브젝트

이동 발판(`ClimbMover`), 모든 체크포인트(`ClimbCheckpoint`·`TrapCheckpoint`·`GraveCheckpoint`·`VineCheckpoint`), 골(`ClimbGoal`·`KeepGoal`·
`GraveGoal`·`AqueductExit`·보물 `MirrorTreasure`·`VaultTreasure`), 색 버튼 `MemoryPlate`, 거울 `MirrorPiece`, 리셋 판(거울·수로),
수로 조각 `AqueductPipe`, 보물방 `VaultSwitch`·`VaultSelector`·`VaultLever`, 덩굴 `VineRope`, 문(`GateDoor`·`RuinDoor`), 함정 맞음 판정
(`TrapHazard` — 어느 함정에 맞았는지 로그용, 필수는 아님). 빌더가 만들 때 자동 부여 + 기존 씬 일괄 부여 메뉴.

## 5. 사용자 결정 (2026-12-01 확정)

- **Q1 → 유지**: 조준 공은 러너 PC가 생성 이벤트(`snow_spawn {t, x, r}`)로 보내고, 나머지 눈덩이는 시드 일정.
- **Q2 → 상시 교대**: 지하 갈림길·급류도 달리는 중에 교대 가능. 웹 교대는 바로 적용(코드 변경), 게임 참가자 교대에서는
  `crypt_run`·`boat` 상태 전체를 넘긴다.
- **Q3 → 인트로 중에도 움직임**: 무덤 유령은 판 시계가 아니라 **스테이지 시계**(씬 시작부터, 교대 중에만 멈춤, 인트로 중에도 흐름)를
  쓴다. 구경 PC는 호스트의 스테이지 시계를 같은 방식(§3.4)으로 맞추므로 PC마다 인트로 길이가 달라도 유령 위치는 같다.

### 결정 전 기록

- **Q1 눈덩이 조준**: 지금은 일부 눈덩이가 생성 순간 **러너의 x 위치**를 노린다. 같은 시드로 각 PC가 계산하면 구경 PC의 러너 위치
  (보간된 근사치)가 달라 공 위치가 어긋난다.
  - (가, 추천) 조준 공만 **러너 PC가 생성 이벤트**(`snow_spawn {t, x, r}`)로 보내고, 나머지는 시드 일정. 조준 느낌 유지.
  - (나) 조준 없앰 → 전부 시드 일정(완전 결정적). 난이도 느낌이 조금 달라짐.
- **Q2 지하 갈림길·급류의 시도 단위 교대**는 지금 규칙(시작 전·실패 직후만)을 그대로 쓴다 — 별도 moveMode 넘김이 거의 필요 없어
  위험이 낮다. 바꿀 생각이 없으면 이대로.
- **Q3 유령의 인트로 중 움직임**: 판 시계는 인트로 중 멈추는 것이 원칙(§2.1). 유령만 인트로에도 움직이게 하려면 "인트로 시계"를
  따로 두어야 한다. (추천) 인트로 중에는 유령도 멈춤 — 각 PC 인트로 길이가 달라도 어긋나지 않음.
