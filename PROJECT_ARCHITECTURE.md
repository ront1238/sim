# PROJECT_ARCHITECTURE — Obstacle Race

> Дата аудита: 17.12.2026.
> Ветка: `fix/tournament-logic` (HEAD `cc3279f`), рабочее дерево содержит незакоммиченные изменения.
> Метод: чтение исходного кода, разбор YAML сцен и префабов, git-истории, запуск `dotnet run --project Tools/ObstacleRace.Checks`.
> Unity Editor в рамках аудита не запускался, Play Mode не проверялся. Всё, что не подтверждено кодом/ассетами/запуском консольных проверок, помечено как предположение.

## 1. Паспорт проекта

| Параметр | Значение | Источник |
|---|---|---|
| Unity | `6000.3.29f1` (revision `96d2fe17529c`) | `ProjectSettings/ProjectVersion.txt` |
| Render pipeline | URP `17.3.0`; в GraphicsSettings назначен `PC_RPAsset`, QualitySettings содержит профили Mobile и PC | `Packages/manifest.json`, `ProjectSettings/GraphicsSettings.asset`, `Assets/Settings/` |
| Ввод | `com.unity.inputsystem 1.20.1`; `activeInputHandler: 1` (только новый Input System) | `ProjectSettings/ProjectSettings.asset`, `Assets/InputSystem_Actions.inputactions` |
| Цвет | Linear (`m_ActiveColorSpace: 1`), разрешение по умолчанию 1920×1080 | `ProjectSettings/ProjectSettings.asset` |
| Физика | 3D Physics, гравитация `(0, -9.81, 0)`, solver iterations 6 | `ProjectSettings/DynamicsManager.asset` |
| Тесты/утилиты | `com.unity.test-framework 1.6.0` установлен, но тестов Unity в `Assets` нет; есть консольный проект `Tools/ObstacleRace.Checks` (.NET 8) и Blender-скрипт `Tools/check_runner_skin.py` | `Packages/manifest.json`, `Tools/` |
| Прочие пакеты | `com.unity.ai.navigation 2.0.16`, `com.unity.timeline 1.8.13`, `com.unity.ugui 2.0.0`, `com.unity.visualscripting 1.9.13`, `com.unity.multiplayer.center 1.0.1`, `com.unity.collab-proxy 2.14.0`, IDE-пакеты, git-пакет `com.coplaydev.unity-mcp` | `Packages/manifest.json` |
| Сборка сцен | Build Settings: `Assets/project/Scenes/ObstacleRace.unity` (индекс 0), `Assets/Scenes/SampleScene.unity` (индекс 1) | `ProjectSettings/EditorBuildSettings.asset` |
| asmdef | Нет; весь runtime-код в `Assembly-CSharp`, editor-код в `Assembly-CSharp-Editor` | поиск `*.asmdef` в `Assets` |

Пакеты `ai.navigation`, `timeline`, `visualscripting`, `multiplayer.center`, `test-framework` в игровом коде не используются (подтверждено поиском по `Assets/project/Scripts`).

## 2. Структура репозитория

```text
Assets/
  project/
    Scripts/
      AutoRunner.cs, RaceFinish.cs, RotatingObstacle.cs   — legacy-прототип (не используется в основной сцене)
      Race/
        RaceManager.cs            — оркестратор гонки и раундов
        Tournament.cs             — статическое состояние эпизода (теперь без UnityEngine)
        RaceFlowRules.cs          — чистые правила потока (untracked)
        TournamentReset.cs        — сброс статики при старте Play (untracked)
        Racer.cs                  — физика/AI/состояния гонщика (partial)
        Racer.Navigation.cs       — навигация, обход краёв, паромы (partial)
        Racer.Water.cs            — выбывание в воду, всплеск, погружение (partial)
        RacerStyle.cs             — процедурный внешний вид и вторичная анимация X Bot
        RaceCameraDirector.cs     — авто/ручная камера
        RaceHUD.cs                — UI, собираемый в runtime (uGUI)
        RaceInput.cs              — обёртка над новым Input System
        Blocker.cs, Hazard.cs, Checkpoint.cs, FinishLine.cs, KillZone.cs, StartGate.cs
        KinematicMover.cs, Oscillator.cs, Pendulum.cs, Rotator.cs
        FerryPlatform.cs, FerryDockTiming.cs, SurfaceFlow.cs
        BreakableDoor.cs, DoorWall.cs
        README.md                 — описание V3 и клавиш
        Editor/
          ObstacleRaceBuilder.cs           — сборка сцены, трека, камеры, систем
          ObstacleRaceBuilder.Obstacles.cs — препятствия и окружение
          ObstacleRaceBuilder.Assets.cs    — текстуры, материалы, Animator, prefab, физматериал
          RaceCharacterImport.cs           — Character Manager / Import Character / Validate Roster
      Scenes/
        ObstacleRace.unity        — основная сцена (генерируется билдером)
        MainScene.unity           — старый прототип, не в Build Settings
    Prefabs/
      Racer.prefab                — базовый префаб (X Bot + RacerStyle)
      Managed/C_42a004.../Racer_BLAZE.prefab — персональный prefab BLAZE (Character.fbx, без RacerStyle)
      Runner*.prefab              — untracked, в канонической сцене не используются
    Characters/                   — X Bot, анимации Running/Fall/GetUp, контроллеры RaceRacer и RacerAnimator, Custom/Runner/Character.fbx + текстуры
    Materials/Race/               — генерируемые материалы, текстуры, физматериал, VolumeProfile
  Scenes/SampleScene.unity        — шаблон URP, в Build Settings
  Settings/                       — URP-ассеты
  TutorialInfo/                   — шаблонный мусор URP
Packages/, ProjectSettings/, Tools/, Library/ (ignored), Logs/ (ignored)
ObstacleRace.unity                — untracked копия сцены в корне (отличается от канонической)
character-import-0971c7b.patch    — untracked патч ранней версии импортера
Character.blend.meta              — untracked посторонний .meta в корне
```

## 3. Общая архитектура

### 3.1 Два контура

**Подтверждено.** Проект состоит из двух контуров:

1. **Editor-time генерация контента.** `ObstacleRace.EditorTools.ObstacleRaceBuilder` (partial-классы) по коду создаёт текстуры, материалы, `Racer.prefab`, правит `RaceRacer.controller` и полностью генерирует сцену `Assets/project/Scenes/ObstacleRace.unity`: трек, препятствия, окружение, расстановку гонщиков, камеру, `RaceManager`, `RaceHUD`, чекпоинты, финиш. `RaceCharacterImport` (меню `Obstacle Race → Characters → Character Manager`) заменяет/добавляет персонажей в этой сцене и сохраняет персональные prefab'ы в `Assets/project/Prefabs/Managed`, а билдер при следующей генерации переносит их в новую сцену.
2. **Runtime-симуляция без внешнего «движка».** В сцене уже расставлены объекты и компоненты; после Play всё исполняется MonoBehaviours: `RaceManager` ведёт конечный автомат гонки, `Racer` управляет телом через `Rigidbody` и raycast-эвристики, `RaceHUD` и `RaceCameraDirector` подписаны на события `RaceManager`, препятствия двигаются через `KinematicMover` в `FixedUpdate`.

Отдельный «слой данных» (ScriptableObject-конфиг трассы) отсутствует: конфигурация живёт частью в константах билдера, частью в сериализованных полях сцены/префабов. Чистые правила (`FerryDockTiming`, `RaceFlowRules`, `Tournament`) не зависят от `UnityEngine` и линкуются в консольный проект проверок.

### 3.2 Схема связей (подтверждено)

```text
[ObstacleRaceBuilder (Editor)]
   ├─ создаёт/перезаписывает → ObstacleRace.unity, Racer.prefab, материалы, текстуры,
   │                           RaceRacer.controller, RacerNoFriction, RaceVolumeProfile
   └─ читает Managed-roster из текущей ObstacleRace.unity (ReadManagedRoster)
                    │
                    ▼
[ObstacleRace.unity]
   ├─ RaceManager (singleton Instance, [DefaultExecutionOrder(-100)])
   │     ├─ StateChanged / CountdownTick / RaceStarted / RacerFinished / RacerKnocked /
   │     │  RacerEliminated / ResultsShown (C# events)
   │     ├─ racers: List<Racer>, startGate, finishEffects
   │     └─ использует Tournament + RaceFlowRules; перезагружает сцену
   ├─ RaceHUD ── подписан на события RaceManager; строит Canvas в runtime; читает state/standings
   ├─ RaceCameraDirector ── подписан на события RaceManager; читает manager.racers/GetLeader
   ├─ Racers (8 шт.) ── Racer (+ RacerStyle у базовых) ── Rigidbody, CapsuleCollider, Animator
   │     ├─ взаимодействуют с Hazard (через OnCollisionEnter/Stay → TryHit → Knock)
   │     ├─ KillZone → EnterWater → Eliminated
   │     ├─ Checkpoint → ReachCheckpoint; FinishLine или z>=finishZ → NotifyFinish
   │     ├─ FerryPlatform (через коллизии/пробы) → TryCrossFerry
   │     └─ SurfaceFlow / KinematicMover → GetSurfaceVelocity
   ├─ Obstacles: Rotator/Oscillator/Pendulum (KinematicMover) + Hazard/Blocker,
   │             FerryPlatform, SurfaceFlow, DoorWall/BreakableDoor, StartGate
   └─ Track/Environment: статичные коллайдеры пола, воды (KillZone), стен
```

## 4. Назначение основных систем

### 4.1 `RaceManager` (`Assets/project/Scripts/Race/RaceManager.cs`)

- Singleton `RaceManager.Instance`; при дубликате уничтожает свой GameObject.
- Состояния: `Intro → Countdown → Racing → Finishing → Results` (enum `RaceState`).
- В `Awake`: сбрасывает `Time.timeScale`, запоминает `Time.fixedDeltaTime`; если `racers` пуст — находит всех `Racer` и сортирует по имени; в tournament-режиме отключает и удаляет из списка тех, кого нет в `Tournament.Alive`, вычисляет `QualifyTarget`, вызывает `Tournament.MarkEpisodeStart(Time.realtimeSinceStartup)`.
- `Flow()` (корутина): интро (`introDuration` для первого раунда, `nextRoundIntroDuration` для следующих; пропуск Space/Enter), обратный отсчёт (`countdownFrom`), открытие `StartGate`, запуск `StartRunning()` у всех, событие `RaceStarted`. Если после запуска список `racers` пуст (пустая сцена или все отфильтрованы турниром), вызывается `BeginFinishing(false)` — раунд завершается через обычный экран результатов, а не зависает в `Racing`.
- `NotifyFinish(racer)`: принимает финишёров в состояниях `Racing`/`Finishing`, добавляет в `finishOrder`, вызывает `racer.Finish(place, time)`; на первом месте — запускает `finishEffects` и `BeginFinishing(true)` (замедление `winnerSlowMotion` на `slowMotionDuration` реального времени).
- `NotifyEliminated(racer)`: добавляет в `eliminatedOrder`, событие `RacerEliminated`; если в `Racing` не осталось активных — `BeginFinishing(false)`.
- `FinishSequence`: ждёт `RoundComplete()` (все неактивны, либо не-финальный раунд набрал `QualifyTarget` финишёров) не дольше `maxWaitAfterWinner` (20 с), затем `resultsDelay` (2.5 с), `ParkForResults()` для оставшихся на трассе, состояние `Results`, событие `ResultsShown`.
- `HasNextRound`, `Champion`, `IsQualified`, `QualifiedCount` — вычисляются через `RaceFlowRules`.
- `Continue()`: если есть следующий раунд — собирает `displayName` квалифицировавшихся, вызывает `Tournament.Advance(...)`, перезагружает активную сцену; иначе вызывает `Restart()`.
- `Restart()`: `Tournament.Reset()` + перезагрузка сцены; защита от повторного вызова через `loading`.
- `Update()`: R — рестарт; Space/Enter — пропуск интро или `Continue()` на экране результатов; авто-переход через `autoNextRoundDelay` (12 с), если есть следующий раунд.
- `GetProgress` — `InverseLerp(startZ, finishZ, z)`; `NearestLane` — ближайшая из `lanes`; `GetStandings` — финишёры, затем бегущие по z, затем выбывшие в обратном порядке; `GetLeader`.

### 4.2 Турнир и правила потока

- `Tournament` (статический класс, переживает перезагрузку сцены): `QualifyPerRound = {5, 3, 1}`, `RoundNames = {"QUALIFIER", "SEMI-FINAL", "GRAND FINAL"}`, `RoundIndex`, `Alive` (HashSet имён с регистронезависимым сравнением `StringComparer.OrdinalIgnoreCase`; `null` = все), `EpisodeStartRealtime`.
  - В текущем рабочем дереве класс очищен от `UnityEngine`; время эпизода и старт передаются аргументом (`EpisodeTime(float)`, `MarkEpisodeStart(float)`), сброс статики вынесен в `TournamentReset` (`[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`).
- `RaceFlowRules` (чистый C#, untracked):
  - `HasNextRound(tournamentMode, isFinalRound, qualifiedCount)` → `tournamentMode && !isFinalRound && qualifiedCount >= 2`.
  - `HasChampion(showResults, isFinalRound, hasNextRound, finishCount)` → чемпион только на экране результатов финального раунда (или одиночной гонки при `tournamentMode=false`), если нет следующего раунда и есть финишёры.
  - `CanContinue(showResults, loading)`, `CanRestart(loading)` — защита от двойного перехода во время загрузки сцены.
  - `QualifyTarget(isFinalRound, configuredTarget, racerCount)`: финал — 1; иначе цель зажимается в `[min(2, max), max]`, где `max = racerCount > 2 ? racerCount - 1 : racerCount` (при 0 гонщиков возвращает 1).
- `TournamentReset` (untracked) сбрасывает статическое состояние при старте Play (важно при отключённой доменной перезагрузке).

### 4.3 `Racer` — гонщик и AI

Класс разбит на три partial-файла. Общее: `Rigidbody` (mass 70, FreezeRotation, Interpolate, ContinuousDynamic), `CapsuleCollider` (height 1.8, radius 0.35, центр 0.9), `Animator`, опциональный `RacerStyle`; pivot в ногах.

**Состояния** (`RacerState`): `Idle`, `Running`, `Knocked`, `Respawning`, `Finished`, `Eliminated`.
- `StartRunning()` переводит `Idle → Running` (вызывается `RaceManager` после отсчёта).
- `Knock(velocityChange)` — только из `Running`: сбрасывает навигацию, `Knocked`, счётчик `Knockdowns`, толчок, trigger `hit`, событие `RacerKnocked`.
- `Recover()` после `fallDuration + getUpDuration`: неуязвимость `invulnerabilityAfterRecover`, ускорение `recoverBoost`; если уже финишировал — `EnterFinished()`, иначе `Running`.
- `Finish(place, time)`: `HasFinished`, `Place`, `FinishTime`; если не лежит — `EnterFinished()` (бег до `finishStopZ = z + finishRunout`, прыжки для топ-3).
- `Respawn()` / `RespawnRoutine`: перенос на последний `Checkpoint` (или старт) в случайную полосу из `manager.lanes`; 0.6 с кинематики, `FindGround`, сброс скорости, неуязвимость 1.5 с. Используется при застревании/блокировке/таймауте парома.
- `ParkForResults()`: для не финишировавших и не выбывших останавливает корутины, сбрасывает навигацию, `Idle`, делает тело кинематическим.
- `Update`: восстанавливает сохранённую позу jump overlay перед оценкой Animator; поворот `visual` к `MotionVelocity`; параметр `RunSpeed` (0.35..1.6 от `animationReferenceSpeed`); `Waiting` (Idle/ожидание/остановка после финиша).
- `LateUpdate` (только при непустом `characterSlot`, humanoid Animator, `AlwaysAnimate`): процедурный «jump pose» — доворот бёдер при отрыве от земли; физического прыжка в игре нет. Перед наложением сохраняются `localRotation` костей и флаг `jumpPoseApplied`; `Update`/`OnDisable` восстанавливают позу, поэтому доворот не накапливается между кадрами.
- `TryHit` (из `OnCollisionEnter/Stay`): если `Running`, не действует неуязвимость и коллайдер под `Hazard` — берёт скорость точки опасности, проверяет `minImpactSpeed`, толкает в горизонтальном направлении + вверх; при почти нулевой скорости опасности (закрытая дверь) вызывает `ForceLaneChange()`. Также записывает `LastBumpTime` при столкновении с другим гонщиком и `RecordPlatformContact` для паромов.
- `UpdateGround`: `SphereCastNonAlloc` вниз (радиус 0.78 от капсулы), игнорирует гонщиков, наклоны < 0.62, `Hazard`; выбирает ближайшую опору.
- `GetSurfaceVelocity`: `FerryPlatform.Velocity`, `SurfaceFlow.velocity`, `KinematicMover.GetPointVelocity`, кроме `Hazard`.

**Навигация (`Racer.Navigation.cs`):**
- Константы: `SampleSpacing = 0.32`, `ContactGrace = 0.12`.
- `RunOnTrack`: сначала `TryCrossFerry`; затем руление к `laneX` и целевой скорости (`baseSpeed` ± `speedVariance` по PerlinNoise, `recoverBoost`); без опоры — управление с `airControl`.
- Проверка края: `GroundDistance(pos, brakeRange)` (серия проб `StaticFootprint` — 3 луча на точку по ширине капсулы), `brakeRange = max(2.6, v²/(2·braking) + v·dt + 1.3)`.
- `UpdateLane` (раз в `laneDecisionInterval`, с кулдауном): если свободный путь по текущей полосе меньше `lookAhead - 0.65`, перебирает `manager.lanes`, оценивая `FreeDistance` (минь `ObstacleDistance` и `GroundDistance`, с учётом паромов) минус штраф за смену; учитывает `LateralPathClear` (проверка опоры и `SphereCast` против `Blocker`).
- `TryDetour` / `Detour` (`Retreat → Shift → Clear`): при опасном крае ищет полосу и точку отхода назад по текущей опоре, проверяет статическую опору, препятствия и паромный маршрут; при неудаче помечает полосу в `failedLanes` на участок. Если безопасного пути нет — тормозит, `Hold()`; если `room < 0.09` дольше `max(4, resumeDelay+2)` — `Respawn()`.
- `UpdateStuck`: если z не растёт на 0.75 за 2 с — `ForceLaneChange`, за 6 с — `Respawn`.
- `ObstacleDistance`: горизонтальный `SphereCast` вперёд; учитывает `Blocker`, не-breakable `BreakableDoor` (даже до появления `Blocker` после первого контакта, чтобы `ForceLaneChange` видел закрытую дверь в том же кадре) и (при `traffic=true`) других гонщиков в определённых условиях (лежит/ждёт/медленнее/близко). **Опасности (`Hazard`) и breakable-двери до столкновения не учитываются.**
- `StaticGround`: лучи вниз; игнорирует `Racer`, `Blocker`, `Hazard`, любые коллайдеры под `KinematicMover` (в том числе паромы и движущиеся платформы). `LateralPathClear` и `ObstacleDistance` дополнительно считают не-breakable `BreakableDoor` преградой через `IsLockedDoor` (быстрая проверка `TryGetComponent` на самом коллайдере).
- `TryCrossFerry`: состояния `None/Wait/Board/Ride/Exit`; ожидание у кромки, проверка окна через `FerryDockTiming.HasWindow`, движение относительно палубы (`ferry.Velocity`), ожидание схода, таймаут → `Respawn()`. Дополнительно `RecordPlatformContact` подтверждает контакт с палубой по нормали.

**Вода (`Racer.Water.cs`):**
- `EnterWater(surfaceY, droplets)` из `KillZone.OnTriggerEnter`, `Eliminate()` при `pos.y < manager.killY`.
- `BeginElimination`: запрещено после финиша/повторно/на экране результатов; останавливает корутины, `Eliminated`, гасит скорость, запускает `Waterborne`/`WaterFall` (или `animator.speed = 0`, если состояния нет), уведомляет `RaceManager`.
- `UpdateWater`: при пересечении `waterY` создаёт `WaterSplash` (ParticleSystem, 32 частицы, меш-сфера, материал `splashMaterial`); погружение 1.25 с (`Submersion`), после чего тело кинематическое, капсула выключена, `visual` скрыт.
- Респаун из воды невозможен — это терминальное состояние.

### 4.4 Препятствия и окружение

| Компонент | Назначение | Ключевые детали |
|---|---|---|
| `KinematicMover` (abstract) | База для движущихся объектов | `[DefaultExecutionOrder(-100)]`, `RequireComponent(Rigidbody)`; в `Awake` делает тело кинематическим, `Evaluate(CurrentTime())`; в `FixedUpdate` `MovePosition/MoveRotation`, считает `StepVelocity`, хранит `previousPose/currentPose`; `PositionAtStepStart(secondsAhead)` для прогноза; `GetPointVelocity(worldPoint)` для удара/переноса |
| `Oscillator` | Возвратно-поступательное движение | `offset`, `period`, `symmetric`, `sharpness`; `phase` и `speed` из базы |
| `Pendulum` | Качающийся молот | `axis`, `amplitude` (0..89°), `period`; pivot в origin |
| `Rotator` | Вращение (свиперы, мельницы, молоты) | `axis`, `degreesPerSecond` |
| `Hazard` | Метка «сбивает с ног» | `knockbackForce`, `upwardForce`, `minImpactSpeed`; скорость точки берёт у `KinematicMover` в родителях; статичная опасность без mover имеет скорость 0 |
| `Blocker` | Статическая преграда для AI | Маркер без логики; используется в `ObstacleDistance`/`LateralPathClear`/`StaticGround` |
| `FerryPlatform` | Паром | `nearBank/farBank`, `Oscillator` + `BoxCollider`; `Active` (static list), `Deck`, `Velocity` (`StepVelocity`), `CurrentDeck` (bounds на начало шага), `PredictDisplacement` (Z-смещение через `PositionAtStepStart`), `FitsLane`; `Rigidbody.collisionDetectionMode = ContinuousSpeculative` |
| `FerryDockTiming` (internal static) | Прогноз окна посадки/схода | `HasWindow(...)`: симуляция до 0.7 с шагами `dt` с ускорением `DockAcceleration=16`/`BoardSpeed=4.8`, `DockTolerance=0.13`; чистая функция, покрыта консольными проверками |
| `SurfaceFlow` | Конвейер | `velocity` (переносится на гонщика), `textureScale`; в `Update` скроллит `mainTextureOffset` |
| `BreakableDoor` | Дверь в стене | `breakable`, `revealedColor`, `knockback`, `upward`; `Start` добавляет `Hazard` (minImpact 0) для не-breakable; `OnCollisionEnter` с `Racer`: breakable → `Fall()` (анимация падения, коллайдер выключается сразу), locked → один раз добавляет `Blocker` и красит в `revealedColor`; `Racer` дополнительно распознаёт не-breakable дверь через `IsLockedDoor` до появления `Blocker` |
| `DoorWall` | Стена из дверей | В `Awake` сбрасывает `breakable=false` у всех детей, случайно выбирает `breakableCount` (2) дверей |
| `StartGate` | Стартовая калитка | Кинематический `Rigidbody`; `Open()` запускает плавное опускание на `dropDistance` за `duration` в `FixedUpdate` |
| `Checkpoint` | Триггер чекпоинта | `index`; `OnTriggerEnter` → `racer.ReachCheckpoint(this)` |
| `FinishLine` | Триггер финиша | `OnTriggerEnter` → `RaceManager.NotifyFinish`; дублируется проверкой `pos.z >= finishZ` в `Racer.FixedUpdate` |
| `KillZone` | Триггер воды | `surfaceY`, `splashMaterial`; `OnTriggerEnter` → `racer.EnterWater(surfaceY, splashMaterial)` |

### 4.5 `RaceHUD` (`Assets/project/Scripts/Race/RaceHUD.cs`)

- Полностью собирает UI в `Start()`/`BuildUI()`: Canvas `ScreenSpaceOverlay` (sortingOrder 10), CanvasScaler 1920×1080 match 0.5; создаёт `EventSystem` с `InputSystemUIInputModule`, если его нет.
- Спрайты генерируются в коде (`MakeRounded`, лучи 256×256); шрифт `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` с fallback на Arial OS; используется legacy `UnityEngine.UI.Text` + Outline/Shadow.
- Элементы: intro-экран с чипами участников и подсказкой Space; верхняя панель (раунд, таймер, счётчик квалификации/выбывших, время эпизода); таблица standings (строки по числу `manager.racers`); баннеры с очередью; лента событий справа снизу (до 4 чипов, 5 с); countdown; name tags над головами (WorldToScreenPoint, скрываются за 70 м); результаты с лучами, карточками, кнопками `NEXT ROUND`/`NEW EPISODE` и `RESTART`, текстом авто-перехода.
- Подписки на события `CountdownTick`, `RaceStarted`, `RacerFinished`, `RacerKnocked`, `RacerEliminated`, `ResultsShown`; отписка в `OnDestroy`.
- Клавиши: H — скрыть/показать HUD (`hudGroup.alpha`), N — name tags; обновление состояния опросом `manager.State` в `Update`.
- Тексты результатов: `ROUND N RESULTS` / `CHAMPION!` / `WINNER!` / `NOBODY MADE IT!` / `ROUND ENDED EARLY`. Экран результатов строит карточки для всего состава без жёсткого лимита: 1 колонка до 8 участников, 2 колонки до 16, 3 колонки свыше; размеры/шрифты масштабируются под число строк (высота области 540 px). Теги: `CHAMPION`, `QUALIFIED` (при следующем раунде), `ELIMINATED` (только `IsEliminated`), `FINISHED` (финишировал, но не квалифицировался/не чемпион), `DNF` (не финишировал и не выбыл — остановлен `ParkForResults`); время: `FinishTime`, `SPLASH` для выбывших, `DNF` для остальных. Standings-панель строится на число участников.

### 4.6 `RaceCameraDirector`

- `RequireComponent(Camera)`; настройки авторежиссёра (`autoDirector`, `minShotTime 4.5`, `maxShotTime 7.5`, `knockdownCutChance 0.6`), кадрирования и смещений.
- Режимы (`Shot`): `Intro`, `Chase`, `Side`, `Front`, `Overhead`, `Follow`, `Orbit`.
- Подписки: `StateChanged` (на Countdown при авто — Chase), `RaceStarted` (план следующего cut), `RacerFinished` (первое место → принудительно auto + Orbit вокруг победителя), `RacerKnocked` (шанс cut на Follow), `RacerEliminated` (в `Racing` — Follow на 2.8 с).
- Авто-последовательность: Chase → Side → Follow → Front → Chase → Overhead → Follow; `Follow` попеременно на лидера и случайного не выбывшего.
- Клавиши: C — переключить авто/ручной; 1–3 — Follow за первыми тремя в `manager.racers`; 4 Chase, 5 Side, 6 Front, 7 Overhead, 8 Orbit за лидером.
- Сглаживание в `LateUpdate` по `Time.unscaledDeltaTime` (`SmoothDamp` + Slerp), при смене шота — мгновенный snap.

### 4.7 `RacerStyle`

- Добавляется билдером на базовый `Racer.prefab` (script GUID `ede095...`), у managed-персонажей удаляется Character Manager'ом.
- `Start`: находит кости через `Animator.GetBoneTransform`/имена, увеличивает голову/кисти/ступни/тело (bone/local scale), `tintBody` (MaterialPropertyBlock), строит глаза, аксессуар (9 вариантов: Mohawk, Beanie, Antenna, Sprout, WizardHat, BunnyEars, TopHat, Crown) и звёзды из примитивов (коллайдеры удаляются `DestroyImmediate`), измеряя голову через `SkinnedMeshRenderer.BakeMesh`.
- `Update`/`OnDisable`: восстанавливает сохранённые `localRotation` костей перед оценкой Animator; `LateUpdate`: аддитивно накладывает беговой наклон, мах рук, качание головы, дыхание, повороты головы в ожидании, squash/stretch с пружиной (подшаги до 1/120 с), страх/взмахи при опасности/падении/выбывании, звёзды при `Knocked`, поднятие рук и покачивание для призёров, моргание, погружение (сжатие/исчезновение по `Submersion`).
- Создаёт собственные `Material`-копии (`ownedMaterials`) и уничтожает их в `OnDestroy`.

### 4.8 Ввод (`RaceInput`)

- Статическая обёртка `GetKeyDown(KeyCode)`: при `ENABLE_INPUT_SYSTEM` читает `Keyboard.current[...].wasPressedThisFrame`; маппинг: R, H, C, N, Space, Return, Escape, Alpha1–Alpha8. Legacy-ветка есть только под `ENABLE_LEGACY_INPUT_MANAGER` (в проекте выключена).

## 5. Взаимодействие компонентов

1. **Старт сцены.** `RaceManager.Awake` (порядок -100) инициализирует singleton, фильтрует состав по `Tournament.Alive`, считает `QualifyTarget`; `Racer.Awake` настраивает Rigidbody/Animator-хэши; `Racer.Start` получает `RaceManager.Instance`, ближайшую полосу, проверяет параметры Animator (`hit`, `RunSpeed`, `Waterborne`, `Waiting`). `RaceHUD.Start` и `RaceCameraDirector.Start` подписываются на события.
2. **Гонка.** `RaceManager.Flow` управляет таймлайном; по `RaceStarted` гонщики начинают `RunOnTrack`. `Racer` в `FixedUpdate` читает `RaceManager.killY/finishZ/lanes`, состояния препятствий; коллизии с `Hazard` вызывают `NotifyKnocked`, с `FinishLine`/z — `NotifyFinish`, с `KillZone` — `NotifyEliminated`. `ParkForResults`/`Restart`/`Continue` управляют завершением.
3. **Обратная связь.** `RaceManager` рассылает события; `RaceHUD` показывает баннеры/ленту/результаты, `RaceCameraDirector` переключает планы; `RacerStyle` опрашивает свойства `Racer` (`State`, `MotionVelocity`, `IsWaiting`, `FallingTowardWater`, `SeesDanger`, `Submersion`, `LastHitTime`, `LastBumpTime`, `IsCelebrating`).
4. **Переход между раундами.** `RaceManager.Continue` → `Tournament.Advance(qualified)` → `SceneManager.LoadScene` → новая сцена стартует с сохранённым `RoundIndex/Alive` → `Awake` отключает выбывших и оставляет только `Alive` → новый раунд на той же трассе. `Restart` → `Tournament.Reset()` → та же перезагрузка с первого раунда.
5. **Editor-контур.** `ObstacleRaceBuilder.Build` пересоздаёт ассеты и сцену; Character Manager сохраняет managed prefab'ы и обновляет сцену; при следующем `Build` `ReadManagedRoster` переносит их в новую сцену. `Validate Roster` проверяет структуру и проигрывает состояния Animator на временной копии.

## 6. Последовательность игрового процесса

**Подтверждено по коду:**

1. Загрузка основной сцены → `Intro` (4 с; в следующих раундах 3 с; Space/Enter пропускает).
2. `Countdown` от 3 до 0 (события `CountdownTick`), затем `StartGate.Open()`, `StartRunning()`, `Racing`; таймер гонки стартует от `Time.time` в этот момент.
3. В `Racing`: финиш фиксируется при `z >= finishZ` или триггером `FinishLine`; первый финишёр запускает замедление и `Finishing`; выбывшие в воду попадают в `eliminatedOrder`; если активных не осталось — `Finishing` без замедления.
4. В `Finishing`: остальные добегают/выбывают; раунд завершается, когда активных нет, либо (не финальный раунд) число финишёров достигло `QualifyTarget`, либо истёк `maxWaitAfterWinner` (20 с); затем пауза `resultsDelay` (2.5 с) и `ParkForResults()`.
5. `Results`: показ экрана результатов; для не-финальных раундов с `QualifiedCount >= 2` доступен следующий раунд (`Enter`/Space/кнопка `NEXT ROUND` или авто через 12 с), иначе `NEW EPISODE`/`R` — новый эпизод (сброс турнира и перезагрузка). В финале после результатов — только новый эпизод.
6. Квалификация: `QUALIFIER` — до 5 из 8; `SEMI-FINAL` — до 3 из 5; `GRAND FINAL` — 1 победитель. При малом числе участников `RaceFlowRules.QualifyTarget` не даёт не-финальному раунду отсеять всех/оставить одного (для 2 гонщиков — 2, для 3 — 2, для 1 — 1); если квалифицировалось меньше 2 — эпизод досрочно завершается без чемпиона.
7. `R` в любом состоянии — немедленный рестарт эпизода (сброс турнира + перезагрузка сцены).

## 7. Сцены и префабы

### 7.1 `Assets/project/Scenes/ObstacleRace.unity` (каноническая, build index 0)

Подтверждено разбором YAML и кодом билдера:
- 978 GameObject, 986 Transform, 190 MonoBehaviour, 8 экземпляров префабов.
- Корневые объекты: `Main Camera` (Camera, AudioListener, URP Additional Camera Data, `RaceCameraDirector`), `Sun`, `PostProcessVolume`, `RaceManager`, `RaceHUD`, `Track`, `Obstacles`, `Environment`, `Racers`.
- `RaceManager` (serialized): `lanes = [-4.5,-3,-1.5,0,1.5,3,4.5]`, `startZ = -6`, `finishZ = 214`, `killY = -6`, `introDuration 4`, `nextRoundIntroDuration 3`, `countdownFrom 3`, `winnerSlowMotion 0.35`, `slowMotionDuration 1.5`, `maxWaitAfterWinner 20`, `resultsDelay 2.5`, `tournamentMode true`, `autoNextRoundDelay 12`, 8 ссылок на `Racer`, `startGate`, 3 `finishEffects` (конфетти).
- Гонщики: 7 экземпляров `Racer.prefab` (X Bot + `RacerStyle`) и 1 экземпляр managed `Racer_BLAZE.prefab` (Character.fbx, без `RacerStyle`); имена BLAZE, FROST, BOLT, MINTY, ZIGZAG, PEACHES, COCO, NOVA; стартовые позиции: ряд z=-6 (x=-4.5,-1.5,1.5,4.5), ряд z=-8.5 (x=-3.75,-1.25,1.25,3.75); скорости 5.25..5.6.
- Трек (константы билдера, подтверждены наличием объектов в сцене):

| Участок | Z | Верх пола | Содержимое |
|---|---|---|---|
| Start | -16..4 | 0 | стартовая решётка, арка START, `StartGate` (z=-3) |
| Sweeper | 4..20 | 0 | вращающаяся балка `Sweeper` (z=12, 50°/с) |
| Pendulums | 20..46 | 0 | 3 маятника (z=26, 32, 38; period 3.2; amplitude 52°) |
| Pit | 46..62 | — | вода, 2 парома `Ferry_L/Ferry_R` (x=±3.25, период 6 с, фазы 0/3, deck 5.8×0.6×6), разделитель x=0, стены ямы |
| Slalom | 62..86 | 0 | барьеры z=67/73/79, поршни z=70/76, столбики z=85.3 |
| Windmills | 86..110 | 0 | мельницы z=92/99 (70/-75 °/с), `Spinner` z=105 (-110 °/с) |
| Ramp | 110..118 | 0→1 | наклонный подъём |
| Final | 118..134 | 1 | 2 вращающихся молота z=126 (x=±3, ±120 °/с) |
| Bridges | 134..160 | 1 | 3 моста x=-3/0/+3 шириной 2.4; `BridgeSweeper` z=143 (-1.5, 75°/с) и z=152 (1.5, -85°/с) |
| Conveyors | 160..182 | 1 | 4 ленты (x=-4.6875,-1.5625,1.5625,4.6875); внешние +2.4 м/с, внутренние -2.0 м/с |
| Doors + финиш | 182..230 | 1 | `DoorWall_A` z=188, `DoorWall_B` z=198 (5 дверей, 2 ломаются случайно), `FinishTrigger`/арка z=214, подиум z=226 (метки «1/2/3» — на его передней грани, z≈224.98), `EndWall` z=230.3 |

- Чекпоинты (name, индекс, z, y): `Checkpoint_0..8` на z = 20, 42, 64, 87, 108.5 (y=0) и 121, 162, 184, 202 (y=1).
- Вода: плоскость на y=-3.2; `KillZone_Water` — триггер-коробка center (0,-2.6,105), size (60,1,340), `surfaceY=-3.2`; `killY=-6`.
- Окружение: флаги, 14 воздушных шаров, 18 островов (часть с `Oscillator`), трибуны с 76 «фанатами» (`Oscillator`), билборд; всего в сцене 100 `Oscillator`, 8 `Rotator`, 3 `Pendulum`, 22 `Blocker`, 13 `Hazard`, 10 `BreakableDoor`, 4 `SurfaceFlow`, 2 `DoorWall`, 2 `FerryPlatform`, 9 `Checkpoint`, 1 `KillZone`, 1 `FinishLine`, 1 `StartGate`.

### 7.2 Префабы

- **`Assets/project/Prefabs/Racer.prefab`** (GUID `dbecd3b4...`, генерируется билдером): корень `Racer` с Rigidbody (70, FreezeRotation, Interpolate, ContinuousDynamic), CapsuleCollider (h 1.8, r 0.35, центр 0.9, `RacerNoFriction`), `Racer`, `RacerStyle`; дочерний `Model` — экземпляр X Bot (`X Bot.fbx`), Animator с `RaceRacer.controller`, `applyRootMotion=false`, `cullingMode=AlwaysAnimate`; значения `lookAhead=8`, `maxWaitTime=25`, `minRunAnimSpeed=0.3`, `fallDuration/getUpDuration` вычислены из длины клипов (≈1.63/2.62 с).
- **`Assets/project/Prefabs/Managed/C_42a004935c524e999642794fe19b0ab8/Racer_BLAZE.prefab`** (GUID `e4600a4e...`, закоммичен в `cc3279f`): `Racer_BLAZE`, `characterSlot: BLAZE`, `displayName: BLAZE`, `baseSpeed 5.35`, Rigidbody/CapsuleCollider, `Racer` без `RacerStyle`; `Model` → вложенный префаб `Character.fbx` (GUID `72f1251f...`), материалы `Surface_0..6.mat` (URP Lit, созданы Character Manager), Animator с `RaceRacer.controller`. В сцене используется как prefab instance.
- **`Assets/project/Prefabs/Runner*.prefab`** (untracked): три шаблонных префаба `Runner`, `Runner 1`, `Runner 2` с `Racer` + моделью `Character.fbx`, без `RacerStyle`, не ссылаются из канонической сцены/билдера (вероятно, промежуточные артефакты импорта; предположение).
- `Assets/project/Prefabs/Managed.meta` — untracked meta папки (сама папка с managed-ассетами закоммичена в `cc3279f`).

### 7.3 Прочие сцены

- **`Assets/project/Scenes/MainScene.unity`** — ранний прототип: `StartPlatform`, `Track`, `FinishPlatform`, `FinishTrigger` (`RaceFinish`), `RotatingHammer` (`RotatingObstacle`), 3 гонщика `Racer_01..03` с `AutoRunner` и вложенным X Bot; не в Build Settings; к V3-логике отношения не имеет.
- **`Assets/Scenes/SampleScene.unity`** — шаблон URP, включён в Build Settings (индекс 1).
- **`ObstacleRace.unity` в корне репозитория** — untracked копия, отличается от канонической: 1010 GameObject, 9 prefab instances, содержит дополнительный корневой `Character(Clone)` (импортированная модель с Rigidbody), вероятно ручной тест/бэкап; не входит в Build Settings и не может редактироваться Character Manager (проверяет точный путь сцены).

## 8. Основные точки входа и инструменты

| Точка входа | Где | Что делает |
|---|---|---|
| Запуск игры | `Assets/project/Scenes/ObstacleRace.unity`, Play | `RaceManager.Awake/Start` → `Flow()`; весь рантайм стартует из сцены |
| Сборка сцены | Меню `Tools → Obstacle Race → Build Race Scene` (`ObstacleRaceBuilder.BuildMenu`) | Подтверждение перезаписи сцены, `Build()`, диалог результата |
| Открыть сцену | `Tools → Obstacle Race → Open Race Scene` | Открывает или собирает сцену |
| Batch-сборка | `Unity -batchmode -projectPath <path> -executeMethod ObstacleRace.EditorTools.ObstacleRaceBuilder.BuildBatch -quit` | `Build()` + `SaveAssets()` без диалогов |
| Character Manager | Меню `Obstacle Race → Characters → Character Manager` (и `Import Character`) | Замена/добавление персонажа, сохранение managed prefab, обновление сцены |
| Validate Roster | `Obstacle Race → Characters → Validate Roster` | Проверка списка участников и проигрывание состояний Animator на копии; лог `Roster OK: N, managed: M` |
| Консольные проверки | `dotnet run --project Tools/ObstacleRace.Checks` | 21 проверка `FerryDockTiming` + 45 проверок `Tournament`/`RaceFlowRules` (в текущем рабочем дереве проходят) |
| Blender-проверка скина | `blender -b --factory-startup --python-exit-code 1 -P Tools/check_runner_skin.py` | Проверка `Assets/project/Characters/Custom/Runner/Character.fbx`: один корень `Hips`, веса, 7 однотонных `RaceColorN` 8×8, наличие группы LeftUpperLeg (требует Blender) |
| Документация | `Assets/project/Scripts/Race/README.md`, `Tools/CharacterManager.md` | Описание V3 и сценарий Character Manager (на русском) |

Клавиши (подтверждено кодом): Space/Enter — пропуск интро, Enter/Space на результатах — далее, R — рестарт эпизода, C — авто/ручная камера, 1–3 — следовать за гонщиком, 4–7 — планы, 8 — орбита лидера, H — скрыть HUD, N — имена.

## 9. Анимация, физика, рендер

- **Animator.** `RaceRacer.controller` (GUID `db335930...`): параметры `hit` (Trigger), `RunSpeed` (Float), `Waiting` (Bool), `IdlePose` (Float, 0.97), `Waterborne` (Bool); состояния `Idle` (default, поза из GetUp на времени 0.97), `Running` (клип X Bot Running, speedParameter RunSpeed), `Fall`, `GetUp`, `WaterFall` (поза GetUp, без выходов); any-state → `Fall` по `hit` и не `Waterborne`; any-state → `WaterFall` по `Waterborne`; `Running ↔ Idle` по `Waiting`; `Fall → GetUp → Idle/Running` по exit time. Скорость Fall/GetUp подобрана так, чтобы суммарно укладываться в `MaxKnockedTime = 4.2 с`. Импорт Fall/GetUp перестраивается билдером (bake root motion в позу, `loopTime=false`). `RacerAnimator.controller` — старый контроллер для legacy `MainScene`.
- **RacerStyle** и **jump pose** у managed — два разных визуальных контура (см. 4.3/4.7).
- **Физика.** Racer — динамический Rigidbody с нулевым трением (`RacerNoFriction`, friction/bounce combine Minimum), массой 70, заморозкой вращения. Движущиеся препятствия — кинематические Rigidbody с `MovePosition/MoveRotation` в `FixedUpdate`. Все raycast/SphereCast-запросы в `Racer` используют маску `~0` и фильтруют коллайдеры по компонентам (`IsRacerCollider`, `Blocker`, `Hazard`, `KinematicMover`).
- **Рендер.** URP, PC_RPAsset, пост-обработка через глобальный `PostProcessVolume` (Bloom, Neutral Tonemapping, Color Adjustments, Vignette), skybox Procedural, линейный туман 90..340 м, камера 55° FOV, near 0.1, far 600, SMAA High, MSAA-настройки в URP-ассетах. Конфетти и всплески — процедурные `ParticleSystem` (URP Particles/Unlit для конфетти; для всплеска — переданный `splashMaterial`).

## 10. Тесты и проверки

- `Tools/ObstacleRace.Checks` (.NET 8, `TreatWarningsAsErrors=true`) линкует исходники `FerryDockTiming.cs`, `RaceFlowRules.cs`, `Tournament.cs`; запуск в рабочем дереве после стабилизации (`-c Release`):
  - `PASS: 21 ferry timing checks (stationary/closing docks, both phases, four fixed timesteps).`
  - `PASS: 45 tournament flow checks (normal episode, early finish, two-racer final, duplicate Continue/Restart).` (в проверку включено регистронезависимое сравнение `Alive`)
- Проверки покрывают только чистые алгоритмы; не проверяют PhysX, коллизии, Animator, UI, камеру, сцену, Character Manager. Это прямо оговорено в README.
- Unity Test Framework установлен, но тестов в `Assets` нет; `Validate Roster` — редакторная проверка структуры/состояний, не Play Mode.
- Blender-скрипт проверяет только bundled sample `Character.fbx`, не произвольные FBX.

## 11. Текущее состояние репозитория

**Git (не менялся при стабилизации):**
- Ветка `fix/tournament-logic` (HEAD `cc3279f Add Character Manager and managed racer support`), отслеживает `origin/feature/obstacle-race-v3` (тот же коммит). `origin/main` — `bbfc73f` (merge PR #3 из feature/obstacle-race-v3), т.е. фикс-ветка ещё не влита в main. В `git stash` есть запись `stash@{0}: On main: Backup before V3 recovery`.
- История: `fe1bc2a` initial → `49a2b9a` первая играбельная версия → `8599d5d`/`d419066` V2 → `1020149` V3 improvements → `cc3279f` Character Manager; параллельно `origin/main` merge `bbfc73f`.
- Коммиты и push при стабилизации не выполнялись; ветки не переключались; файлы/ассеты не удалялись.

**Изменённые tracked-файлы относительно HEAD (рабочее дерево):**
- `Assets/project/Scripts/Race/Tournament.cs`, `TournamentReset.cs` (новый, untracked), `RaceFlowRules.cs` (новый, untracked) — чистые правила турнира и сброс статики;
- `Assets/project/Scripts/Race/RaceManager.cs` — интеграция `RaceFlowRules`, `ParkForResults`, защита `Continue/Restart`, финиш раунда с нулевым составом;
- `Assets/project/Scripts/Race/Racer.cs`, `Racer.Navigation.cs`, `Racer.Water.cs` — `ParkForResults`, запрет респауна/выбывания на результатах, защита от повторного `Eliminate`, восстановление позы jump overlay, распознавание закрытых дверей;
- `Assets/project/Scripts/Race/RaceHUD.cs` — «ROUND ENDED EARLY», динамическая сетка результатов без лимита 8, классификация `CHAMPION/QUALIFIED/FINISHED/ELIMINATED/DNF`;
- `Assets/project/Scripts/Race/RaceCameraDirector.cs` — исправлен устаревший комментарий;
- `Assets/project/Scripts/Race/Editor/ObstacleRaceBuilder.cs` — координаты меток подиума (224.98 вместо 147.98);
- `Assets/project/Scenes/ObstacleRace.unity` — вручную изменены только три `m_LocalPosition.z` меток `Label_1/2/3` (тот же фикс, что в билдере; пересборка сцены не запускалась);
- `Assets/project/Scripts/Race/README.md` — актуализированы трасса, пересборка, проверки;
- `Tools/ObstacleRace.Checks/ObstacleRace.Checks.csproj`, `Program.cs` — подключены `RaceFlowRules`/`Tournament`, 45 flow-проверок (включая регистронезависимый `Alive`);
- документы `PROJECT_ARCHITECTURE.md`, `AGENTS.md` (untracked).

**Прочие untracked-файлы (не создавались этой стабилизацией, не удалялись):**
- `Assets/project/Prefabs/Managed.meta` — meta папки managed-префабов (нужна для консистентности git);
- `Assets/project/Prefabs/Runner.prefab`, `Runner 1.prefab`, `Runner 2.prefab` (+`.meta`) — не используются канонической сценой;
- `Character.blend.meta` в корне — посторонний meta; его GUID совпадает с `Assets/project/Characters/Custom/Runner/Character.blend.meta` (дубль вне `Assets`);
- `ObstacleRace.unity` в корне (копия сцены с `Character(Clone)`), `character-import-0971c7b.patch`;
- `Assets/project/Scripts/Race/RaceFlowRules.cs.meta`, `TournamentReset.cs.meta` — необходимые meta новых скриптов.

**Предлагаемый безопасный порядок коммитов (не выполнен, нужно разрешение владельца):**
1. Турнирная логика и тесты: `RaceFlowRules.cs` (+meta), `TournamentReset.cs` (+meta), `Tournament.cs`, `RaceManager.cs`, `Racer.cs`, `Racer.Navigation.cs`, `Racer.Water.cs`, `RaceHUD.cs`, `Tools/ObstacleRace.Checks/*` (+ при необходимости `Managed.meta` отдельным коммитом ассетов).
2. Исправления сцены/билдера/документации: `ObstacleRaceBuilder.cs`, `Assets/project/Scenes/ObstacleRace.unity` (3 строки меток), `RaceCameraDirector.cs`, `README.md`, `PROJECT_ARCHITECTURE.md`, `AGENTS.md`.
3. `Managed.meta` — вместе с ассетами Character Manager (или в коммите 1).
4. `Runner*.prefab`, корневые `Character.blend.meta`, `ObstacleRace.unity`, `character-import-0971c7b.patch` — **не включать** без отдельного решения владельца (не удалять).

## 12. Текущие технические ограничения

**Подтверждено:**
- Один трек и один формат соревнования (3 раунда на одной и той же трассе, между раундами сцена перезагружается). Нет сохранений, профилей, настроек, таблиц рекордов.
- Нет звука: в проекте нет аудиоклипов/`AudioSource` (есть только `AudioListener` на камере); нет музыки/озвучки.
- Нет мультиплеера/сетевой игры (пакет `com.unity.multiplayer.center` не используется).
- Управление только клавиатурное (хардкод в `RaceInput`); нет геймпада, ремаппинга, мобильного ввода.
- AI не использует NavMesh/`com.unity.ai.navigation`; только raycast-эвристики и фиксированный набор из 7 полос. Физического прыжка нет (jump pose — только визуальная надстройка у managed-персонажей).
- Кастомизация персонажей ограничена Humanoid FBX: Generic не поддержан, Auto Humanoid создаёт копию `Rig.fbx` в managed-папке, внешние ссылки на отдельные кости не переносятся, материалы конвертируются в URP Lit с эвристикой поиска текстур (прозрачность/нестандартные шейдеры не гарантируются), игрок не может создавать персонажей — только Editor-инструмент.
- Managed-персонажи лишаются `RacerStyle` (нет процедурных глаз/аксессуаров/вторичной анимации); для них работает только процедурный jump pose в `Racer.LateUpdate`.
- `Validate Roster` и `Character Manager` работают только в Editor, только с активной единственной сценой по точному пути `Assets/project/Scenes/ObstacleRace.unity`, вне Play Mode и Prefab Mode.
- UI строится в runtime из кода, без префабов/анимаций/локализации, на legacy `UnityEngine.UI.Text` со встроенным шрифтом; ссылочная раскладка 1920×1080, карточки результатов масштабируются под состав (до 3 колонок), таблица standings растёт по числу участников.
- Все проверки правил — только консольный проект .NET 8; Unity-тестов (EditMode/PlayMode) нет. Blender-проверка — только для sample-модели.
- `ObstacleRaceBuilder` — генератор «с нуля»: ручные правки сгенерированной сцены/префаба/материалов будут перезаписаны при `Build Race Scene` (кроме персональных managed-префабов, которые переносятся по scene roster).
- README `Assets/project/Scripts/Race/README.md` обновлён при стабилизации: удалено устаревшее утверждение о ранней сцене с финишем z=136.5, добавлено описание текущей трассы, пересборки и проверок турнира.

## 13. Проблемные места и риски

### 13.1 Критические риски (потеря работы / сломанная сборка / блокеры)

1. **Незакоммиченное состояние и скрытые зависимости (подтверждено).** Изменённые tracked-файлы (`RaceManager.cs`, `RaceHUD.cs`, `Tournament.cs`, `Racer.cs`, `Racer.Water.cs`, `Racer.Navigation.cs`, `RaceCameraDirector.cs`, `ObstacleRaceBuilder.cs`, `ObstacleRace.unity`, `README.md` и проверки) зависят от untracked `RaceFlowRules.cs` и `TournamentReset.cs`. Если закоммитить/перенести только modified-файлы без новых, ветка перестанет компилироваться. Плюс в рабочем дереве лежат untracked prefabs/сцена/мета — их происхождение и судьбу должен решить владелец.
2. **Деструктивная перегенерация сцены и ассетов (подтверждено).** `Build Race Scene` и `BuildBatch` пересоздают `ObstacleRace.unity`, `Racer.prefab`, материалы, текстуры, `RaceVolumeProfile.asset`, правят `RaceRacer.controller` и импорт Fall/GetUp. Любые ручные правки сцены/префаба/материалов (кроме managed-префабов) теряются; `BuildBatch` не имеет диалога подтверждения. Исправления меток подиума внесены и в билдер, и в текущую сцену вручную, чтобы не запускать пересборку.
3. **Хрупкость Character Manager (подтверждено).** Требует ровно одну открытую сцену, точный путь `Assets/project/Scenes/ObstacleRace.unity`, отсутствие `isDirty`, один `RaceManager`; при ошибке после создания папки остаются осиротевшие префабы/материалы/папки в `Managed`; `Managed.meta` пока не в git. Untracked-копия сцены в корне для него недоступна.
4. **Проверка в Unity.** Компиляция через batch mode выполняется на этапе финальной проверки (см. раздел 17); Play Mode, физика, анимации, UI и Character Manager в интерактивном Unity не проверялись — это остаётся ручным этапом. Консольные проверки покрывают только `FerryDockTiming`/`Tournament`/`RaceFlowRules`.

**Исправлено при стабилизации (бывший критический пункт 4):** экран результатов больше не ограничен 8 карточками — строится динамическая сетка на весь состав (1 колонка до 8, 2 до 16, 3 свыше), см. раздел 17.

### 13.2 Архитектурные недостатки

1. **Дублирование источников истины и магических констант.** Трасса, полосы, финиш, вода, чекпоинты, состав гонщиков задаются одновременно в `ObstacleRaceBuilder` (константы `HalfWidth`, `FinishZ`, `EndZ`, `TopY`, `Lanes`, `RacerDefs`), в сериализованных полях сцены (`RaceManager.lanes/startZ/finishZ/killY`, `FerryPlatform.nearBank/farBank`, `KillZone.surfaceY`), в дефолтах компонентов и в тестах (`Program.cs` хардкодит 46/62/радиус 0.35/braking 16). Нет общего конфига/ScriptableObject; рассинхрон возможен без ошибки компиляции.
2. **`RaceManager` — центральный «божественный объект».** Совмещает state machine, фильтрацию состава по турниру, подсчёт квалификации, slow-motion/timeScale, перезагрузку сцены, standings, ссылки на эффекты и сцену; `RaceHUD`/`RaceCameraDirector` жёстко зависят от его публичных полей и событий. Расширение логики легко ломает другие системы.
3. **Глобальное статическое состояние турнира.** `Tournament` живёт между перезагрузками сцены; сброс завязан на `RuntimeInitializeOnLoadMethod` (`TournamentReset`) и ручной `Reset()` в `Restart()`; при ошибке порядка вызовов или запуске тестов/нескольких сцен состояние может «протечь». Вынесение `RaceFlowRules` улучшило тестируемость, но статический `Alive` по строкам-именам остаётся хрупким.
4. **AI и физика завязаны на конкретную геометрию сцены.** Фиксированные 7 полос, `lookAhead`, эвристики проб по осям X/Z, предположения о ширине мостов/паромов/чекпоинтов; нет навигационного графа/сетки, нет абстракции «сенсоры → решение → управление», нет ScriptableObject-тюнинга. `Racer` — три partial-файла общим объёмом ~1200 строк с десятками публичных полей.
5. **Два визуальных контура персонажей.** Базовые гонщики — X Bot + `RacerStyle` (глаза, аксессуары, вторичная анимация), managed — произвольный Humanoid FBX без `RacerStyle` (только jump pose и Animator). Поведение и качество картинки неравноценны; `RacerStyle` жёстко привязан к Humanoid-костям и URP Lit.
6. **UI как один большой runtime-конструктор.** `RaceHUD` (~675 строк) в коде создаёт спрайты, шрифты, Canvas, все элементы, обрабатывает события и анимации; сложно верстать/локализовать/тестировать, используется legacy `Text` и встроенный шрифт, нет префабов/ScriptableObject-тем.
7. **Отсутствие asmdef и границ модулей.** Все runtime-скрипты в `Assembly-CSharp`, editor — в `Assembly-CSharp-Editor`; нет интерфейсов/контрактов, много прямых `GetComponent`/`FindObjectsByType`, статические синглтоны (`RaceManager.Instance`, `Tournament`, `FerryPlatform.Active`, `RaceInput`). Перекомпиляция всего проекта при любом изменении; сложнее писать изолированные тесты.
8. **Legacy-слой рядом с актуальным кодом.** `AutoRunner`, `RaceFinish` (к тому же с повреждённой кодировкой комментария), `RotatingObstacle`, `MainScene.unity`, `RacerAnimator.controller`, `SampleScene` в Build Settings, `Assets/TutorialInfo`, `Readme.cs` — мёртвый/шаблонный код и ассеты, создающие путаницу и лишние сущности в сборке/поиске.
9. **Тестирование только чистых функций.** Нет EditMode/PlayMode-тестов Unity, нет автотестов сцены, Character Manager, UI, физики; регрессии в навигации/паромах/анимации ловятся только ручным Play Mode.

### 13.3 Ошибки и потенциальные баги

| # | Проблема | Подтверждение / уверенность | Статус после стабилизации |
|---|---|---|---|
| 1 | Экран результатов обрезает участников после 8-го (`i < 8`) | Подтверждено: `RaceHUD.cs`, `OnResultsShown`; Character Manager `FreeSlot` допускает 15 позиций | **Исправлено:** динамическая сетка 1–3 колонок, карточки для всего состава (логика рассчитана на 15+; нужна визуальная проверка в Play Mode) |
| 2 | Числовые метки подиума «1/2/3» висят над зоной мостов (z≈148), а не над подиумом (z=226) | Подтверждено кодом `ObstacleRaceBuilder.cs` (`Podium` в z=226, `Label(..., 147.98f)`) и YAML сцены; визуальный баг | **Исправлено:** z=224.98 в билдере и в текущей сцене (три Transform) |
| 3 | В результатах не финишировавшие/не квалифицировавшиеся получают тег `ELIMINATED` | Подтверждено: `RaceHUD.OnResultsShown` ветка `else { tag = "ELIMINATED"; }` | **Исправлено:** `ELIMINATED` только для `IsEliminated`; `FINISHED` для финишировавших; `DNF` для остановленных без финиша/выбывания |
| 4 | Раунд с нулём гонщиков после фильтрации по `Tournament.Alive` зависает в `Racing` навсегда | Подтверждено кодом: `RaceManager.Awake` не проверял пустой список, `Flow()` запускал гонку без участников | **Исправлено:** после `RaceStarted` при `racers.Count == 0` вызывается `BeginFinishing(false)` → результаты |
| 5 | `Tournament.Alive` — регистрозависимый `HashSet<string>` | Подтверждено кодом; Character Manager проверяет имена регистронезависимо | **Исправлено:** `StringComparer.OrdinalIgnoreCase`, проверка добавлена в flow-checks |
| 6 | `ForceLaneChange()` после удара о закрытую дверь может не увидеть свежедобавленный `Blocker` | Предположение (порядок `OnCollisionEnter` не гарантирован) | **Исправлено:** `Racer.Navigation` распознаёт не-breakable `BreakableDoor` через `IsLockedDoor` в `ObstacleDistance`/`LateralPathClear` до появления `Blocker` (в `StaticGround` не добавлялось, чтобы не утяжелять горячий цикл проб опоры) |
| 7 | `BreakableDoor`: коллайдер выключается, дверь остаётся визуальным объектом; выбор breakable-дверей случаен при каждой загрузке сцены | Подтверждено кодом; не баг, недетерминированность раундов | Оставлено как есть (осознанное поведение) |
| 8 | `Racer.LateUpdate` (jump pose) накладывает поворот на кости без сохранения/восстановления позы | Подтверждено кодом; потенциальный дрейф при паузе/остановке Animator | **Исправлено:** сохранение/восстановление `localRotation` в `Update`/`OnDisable` + `jumpPoseApplied` (как в `RacerStyle`) |
| 9 | `Racer.FixedUpdate`: проверка `pos.y < killY` вызывает `Eliminate()` у уже финишировавшего гонщика каждый физический тик | Подтверждено кодом | **Исправлено:** условие дополнено `&& !HasFinished` |
| 10 | Комментарий в `RaceCameraDirector` про «9: leader» не соответствует коду/README | Подтверждено | **Исправлено:** комментарий обновлён (1–3 = первые гонщики, 8 = орбита лидера) |
| 11 | `RaceHUD` создаёт `EventSystem` только при отсутствии любого `EventSystem`; возможен старый `StandaloneInputModule` | Предположение/условие; в текущей сцене EventSystem создаётся в runtime | Не менялось (в текущей сцене не проявляется) |
| 12 | `RaceCharacterImport` оставляет промежуточные ассеты при ошибке; `Validate Roster` не проверяет ссылки `RaceManager` целиком | Подтверждено кодом; известное ограничение | Не менялось (описано в `CharacterManager.md`) |
| 13 | `RaceManager.Awake` при дубликате вызывает `Destroy(gameObject)` и `return`, другие компоненты могут успеть выполниться в том же кадре | Предположение; дубликатов в сцене нет | Не менялось |
| 14 | README устарел в части «сохранённая сцена — ранняя геометрия с финишем z=136.5» | Подтверждено сравнением README и YAML сцены | **Исправлено:** README обновлён; комментарий `RaceHUD` про «8-row» также обновлён |
| 15 | Untracked-артефакты: `Character.blend.meta` в корне, `ObstacleRace.unity` в корне, `Runner*.prefab` | Подтверждено `git status` и разбором файлов; риск случайного коммита/путаницы | Не удалялись (запрещено правилами); исключены из предлагаемого порядка коммитов, решение за владельцем |

### 13.4 Дублирование логики

- Константы трассы/полос/финиша/воды/ростера — в билдере, сериализованной сцене, дефолтах компонентов и тестах (см. 13.2.1).
- Правила квалификации/чемпиона/переходов частично дублируются в `RaceManager` (свойства) и `RaceHUD` (тексты/условия показа `next`, `champion`, тегов) — после выноса `RaceFlowRules` часть проверок в `RaceManager` консолидирована, но UI по-прежнему повторяет классификацию.
- Две системы визуала/анимации (`RacerStyle` для X Bot vs jump pose + Animator для managed) и два Animator-контроллера (`RaceRacer` и legacy `RacerAnimator`).
- Legacy-прототип (`AutoRunner`, `RaceFinish`, `RotatingObstacle`, `MainScene`) дублирует понятия гонки/финиша рядом с V3.
- `RaceCharacterImport` содержит собственные `Check`/`Sample`, пересекающиеся с `ValidateRoster` и нормализацией модели в билдере.

### 13.5 Слабые места производительности

1. **Дорогой AI-сенсинг в `FixedUpdate` (подтверждено).** На каждого grounded-гонщика каждый физический тик: `UpdateGround` (1 `SphereCastNonAlloc`) + `GroundDistance` на `brakeRange` ≈ 2.6–2.93 м → 9–10 точек × 3 луча = 27–30 `RaycastNonAlloc`. `UpdateLane` раз в 0.2 с: для текущей полосы `ObstacleDistance` (1 SphereCast) + `GroundDistance` до 8 м (25 точек × 3 = 75 лучей); при препятствии — до 6 других полос, для каждой `LateralPathClear` (два `GroundSegment` + SphereCast) и `FreeDistance` (1 SphereCast + до 75 лучей) — вплоть до ~700 запросов за одно решение. `TryDetour` перебирает полосы и точки отхода с шагом 0.5 м (до ~17 шагов), для каждой — `GroundSegment`, `LateralPathClear`, `GroundDistance`, `ObstacleDistance`; в худшем случае это тысячи запросов за вызов. При смене полосы `LateralPathClear` вызывается в `RunOnTrack` каждый тик (`pos.x` отличается от `laneX`), добавляя до ~30–90 лучей на тик. Даже без препятствий 8 гонщиков дают ≈ 28–30 запросов/тик каждый (~11–14 тыс. запросов/с при 50 Гц), 15 гонщиков — примерно вдвое больше. Все запросы идут с маской `~0`, без layer mask. Конкретный план оптимизации — в разделе 16.
2. **`GetComponentInParent` в горячих циклах.** `StaticGround`/`LateralPathClear`/`ObstacleDistance`/`UpdateGround`/`GetSurfaceVelocity` вызывают `GetComponentInParent<T>` для каждого попадания; `OnCollisionStay` каждый физический кадр вызывает `TryHit` (плюс `RecordPlatformContact`) для каждого контакта.
3. **100 `Oscillator`/`KinematicMover` в сцене**, включая декоративных фанатов (76), шары и острова; каждый имеет кинематический Rigidbody и обновляется в `FixedUpdate`, хотя большинство не влияет на геймплей (только визуал).
4. **`RaceHUD` в `Update`**: `UpdateStandings` каждый кадр вызывает `GetStandings` (сортировка списка), обновляет строки; `UpdateNameTags` каждый кадр делает `WorldToScreenPoint` для всех гонщиков; лента создаёт/уничтожает GameObject'ы на каждое событие; `OnResultsShown` пересоздаёт карточки. При малом числе событий это умеренно, но при большом ростроте/частых нокаутах растёт.
5. **`RacerStyle.LateUpdate`**: пружина с подшагами (до 1/120 с на шаг, до ~12 итераций при dt=0.1), десятки тригонометрических операций и `Bone`-трансформаций на гонщика каждый кадр; `BuildHeadDecor` делает `BakeMesh` для всех `SkinnedMeshRenderer` в `Start` (единоразово, но заметно при массовом добавлении персонажей).
6. **Отсутствие пулинга** для частиц всплеска (`WaterSplash` создаёт GameObject + ParticleSystem + 32 `EmitParams` на каждое выбывание) — частота низкая, но при массовых падениях возможны пики.

### 13.6 AI: слабые места и возможности улучшения

**Слабые места (подтверждено кодом):**
- AI реагирует на движущиеся опасности (`Hazard`) только постфактум, через `OnCollisionEnter/Stay`; в `ObstacleDistance`/`UpdateLane`/`TryDetour` `Hazard` не учитываются. Свиперы, маятники, поршни, мельницы, молоты, спицы мостов и вращающиеся молоты не прогнозируются.
- Двери: не-breakable дверь теперь распознаётся AI как преграда до появления `Blocker` (`IsLockedDoor`), но AI всё ещё не запоминает, какие breakable-двери уже сломаны/проверены, и не оценивает состояние дверей других типов; при смене случайного набора дверей каждый раунд поведение зависит от фазы/удачи.
- Полосы фиксированы (7 значений в `RaceManager.lanes`), выбор полосы — жадная эвристика по прямой на `lookAhead`; нет глобального планирования через несколько препятствий, учёта фаз паромов при выборе полосы (только `HasFerryRoute`), учёта скопления других гонщиков при выборе полосы/очереди на паром.
- Индивидуальность ограничена `baseSpeed` (5.25..5.6), Perlin-шумом скорости, `Personality` (seed для анимации/скорости) и случайным выбором полосы при респауне; все используют один и тот же алгоритм, нет риск-профилей (осторожный/агрессивный), задержки реакции, вероятности ошибки, предпочтений полос.
- Нет физического прыжка и нет механик уклонения/рывка; `airControl` только для уже возникшего полёта; спасение от падения — только `GroundDistance`/detour/hold/respawn.
- Восстановление после блокировки — телепорт на чекпоинт (`Respawn`), что может выглядеть неестественно в видео; локального «выпутывания» (обход назад/в сторону) немного: `Retreat/Shift`, но при неудаче через 5 с полоса помечается failed и при `room < 0.09` через ~4 с происходит `Respawn`.
- Очередь на паром: `Crossing.Wait/Board/Ride/Exit` проверяет `ObstacleDistance` (трафик) и окно, но нет явного учёта занятости палубы несколькими гонщиками/приоритета; при большом числе гонщиков возможны толкотня и таймауты с респауном.

**Возможные направления (без реализации на этом этапе):**
- Прогноз траекторий `KinematicMover` на горизонте 0.5–1.5 с (у компонентов уже есть `PositionAtStepStart`/`Evaluate`/`GetPointVelocity`) и принятие решений «пройти/подождать/сменить полосу» до контакта; учитывать `Hazard.minImpactSpeed` и фазу.
- Сенсорный слой с layer mask и кэшированием результатов между тиками/гонщиками (единый пространственный запрос на кадр), чтобы снизить стоимость и открыть место для более сложного планирования.
- Граф/сетка трассы (полосы × сегменты с состоянием: край, Blocker, Hazard-зона, паром, дверь) с A*/flow-field планированием и динамическим пересчётом при изменении состояния (сломанная дверь, положение парома); хранить память о дверях и опасностях для каждого гонщика.
- Профили поведения и параметры сложности (ScriptableObject/структуры): скорость реакции, дистанция прогноза, склонность к риску, предпочтение полос, вероятность ошибки, «личность» для разнообразия заездов в YouTube-формате; детерминированный seed для воспроизводимых заездов.
- Улучшить паромный менеджер: учёт занятости палубы/очереди, приоритет, синхронизация с окнами `FerryDockTiming`, безопасные альтернативные маршруты.
- Отделить навигацию/принятие решений от `Racer` (компонент/интерфейс), покрыть чистыми юнит-тестами и профилировать в Unity Profiler; сравнить с NavMesh (`com.unity.ai.navigation` уже установлен), но для движущихся паромов/узких мостов, вероятно, полезнее кастомный граф.

## 14. Приложение: быстрая карта файлов и ролей

| Файл | Роль |
|---|---|
| `RaceManager.cs` | Оркестрация гонки, состояний, финишей/выбываний, раундов, рестарта |
| `Tournament.cs`, `RaceFlowRules.cs`, `TournamentReset.cs` | Чистые правила эпизода/квалификации, статическое состояние, сброс |
| `Racer.cs`, `Racer.Navigation.cs`, `Racer.Water.cs` | Физика, состояния, AI-навигация, вода/выбывание |
| `FerryPlatform.cs`, `FerryDockTiming.cs` | Паром и прогноз окна посадки/схода |
| `KinematicMover.cs`, `Oscillator.cs`, `Pendulum.cs`, `Rotator.cs` | Движущиеся препятствия/платформы |
| `Hazard.cs`, `Blocker.cs`, `BreakableDoor.cs`, `DoorWall.cs` | Опасности, преграды, двери |
| `KillZone.cs`, `Checkpoint.cs`, `FinishLine.cs`, `StartGate.cs`, `SurfaceFlow.cs` | Триггеры/зоны/конвейеры/калитка |
| `RaceHUD.cs` | Runtime-UI |
| `RaceCameraDirector.cs` | Broadcast-камера |
| `RacerStyle.cs` | Процедурный вид и вторичная анимация X Bot |
| `RaceInput.cs` | Ввод (Input System) |
| `Editor/ObstacleRaceBuilder*.cs` | Генерация сцены/ассетов/префаба |
| `Editor/RaceCharacterImport.cs` | Character Manager / Validate Roster |
| `Assets/project/Scripts/{AutoRunner,RaceFinish,RotatingObstacle}.cs` | Legacy-прототип (не используется в V3-сцене) |
| `Tools/ObstacleRace.Checks/*` | Консольные проверки чистых правил |
| `Tools/check_runner_skin.py` | Blender-проверка sample-модели |

## 15. Предложение по единому источнику конфигурации (не внедрено)

**Подтверждённое дублирование (изучено, не перерабатывалось):**
- Границы и параметры трассы: `ObstacleRaceBuilder` (`HalfWidth=6.25`, `FinishZ=214`, `EndZ=230`, `TopY=1`, `Lanes={-4.5,-3,-1.5,0,1.5,3,4.5}`, чекпоинты, координаты препятствий), сериализованные поля `RaceManager` в сцене (`lanes`, `startZ=-6`, `finishZ=214`, `killY=-6`), дефолты `RaceManager`/`FerryPlatform`/`KillZone`, значения в `ObstacleRaceBuilder.Obstacles.cs` и захардкоженные числа в `Tools/ObstacleRace.Checks/Program.cs` (`46/62/0.35/16`, период и амплитуда парома).
- Вода/высота: `Water` plane y=-3.2 и `KillZone.surfaceY=-3.2` в билдере/сцене.
- Ростер: `RacerDefs` (8 имён, цвета, аксессуары, скорости, стартовые x/z) в билдере; `Racer.characterSlot`/`displayName`/`baseSpeed` в managed-префабе; значения по умолчанию в `Racer.cs`/`Racer.prefab`; сетка свободных слотов `FreeSlot` (3×5, шаг 2 м, z от -10.6) в `RaceCharacterImport.cs`.
- Параметры анимации/контроллера: имена параметров/состояний в `Racer.cs`, `RaceCharacterImport.cs`, `ObstacleRaceBuilder.Assets.cs`; длительности Fall/GetUp вычисляются в билдере и сериализуются в `Racer.prefab`.

**Предложение (требует отдельного согласования, не реализовано):**
1. Ввести `RaceTrackSpec.cs` — чистый C# (без `UnityEngine`, как `RaceFlowRules`), содержащий `Lanes`, `StartZ`, `FinishZ`, `KillY`/`WaterY`, `HalfWidth`/`TopY`/`EndZ`, параметры паромов (`nearBank`, `farBank`, период, фаза, размеры палубы), список чекпоинтов, таблицу `RacerDefs` и константы сетки стартовых слотов. При необходимости разделить на `RaceTrackSpec` и `RaceRosterSpec`.
2. Билдер берёт все значения из спецификации и записывает их в сцену/компоненты (как сейчас, но без дублирования чисел); `RaceManager.Awake` может валидировать сериализованные поля сцены против спецификации (лог-предупреждение при расхождении).
3. `Tools/ObstacleRace.Checks` линкует `RaceTrackSpec.cs` и использует его константы вместо магических чисел (`Program.cs`), `Check`-проект остаётся свободным от Unity API.
4. `RaceCharacterImport.FreeSlot` берёт размеры/шаг стартовой сетки из спецификации; при желании добавить Editor-пункт `Validate Track Config`, сверяющий сцену со спецификацией без её пересборки.
5. Этапы: (а) добавить `RaceTrackSpec` и перевести на него проверки; (б) перевести билдер; (в) добавить валидацию сцены; (г) только потом менять дефолты компонентов. Каждый этап проверяется консольными проверками и ручным Play Mode.

**Риски:** изменение сгенерированной сцены требует ручной миграции либо пересборки (запрещена без согласования); ошибка в спецификации затронет все системы сразу; нужно сохранить Humanoid/managed-ростер и не сломать `ReadManagedRoster`. Поэтому внедрение отложено.

## 16. План оптимизации AI (не внедрён, требует согласования)

**Базовые измерения по коду (без запуска Profiler):** см. раздел 13.5, пункт 1 — 27–30 лучей на гонщика каждый `FixedUpdate` только на `GroundDistance`, плюс 1 SphereCast `UpdateGround`, плюс до ~76 запросов на скан текущей полосы раз в 0.2 с, до ~700 на полный перебор полос и до тысяч в `TryDetour`; при смене полосы `LateralPathClear` вызывается каждый тик.

**Этап A — низкий риск, без изменения правил поведения (ожидаемый эффект 60–85% сокращения физических запросов в обычном беге):**
1. **Кэш статической опоры по полосам.** Один раз при старте (или лениво по сегментам) построить для каждой из 7 полос таблицу «есть опора / высота» с шагом 0.32 м (0.32 × 7 × ~240 м ≈ 5 тыс. точек, память < 1 МБ), проверяя 3 точки по ширине капсулы теми же лучами, что `StaticFootprint`. `GroundDistance`/`GroundSegment`/`FreeDistance` читают таблицу для статического пола (рампы, мостов, конвейеров, финишной зоны), а динамические объекты (паромы, двери) по-прежнему проверяются живыми запросами. Ожидаемый эффект: почти полностью убирает 27–30 лучей/тик/гонщика и ~75 лучей на каждую проверку полосы; риск: точность на узких мостах/рампе/краях, необходимость fallback для несгенерированной геометрии, изменение ощущения краёв — обязательно ручное тестирование.
2. **Кэш `LateralPathClear` на 0.1–0.2 с** по ключу (округлённая позиция, полоса) и переиспользование результата между тиками смены полосы; статические `Blocker`/закрытые двери меняются редко, при сломанной двери — инвалидация по событию/времени. Ожидаемый эффект: убирает пики 30–90 лучей/тик при смене полосы; риск: устаревание статуса у двери/движущегося препятствия (сейчас `LateralPathClear` и так смотрит только `Blocker`/`BreakableDoor` и статическую опору).
3. **Кэш ссылок поверхности в `UpdateGround`.** Хранить найденный `groundCollider` и заранее закэшированные `FerryPlatform`/`SurfaceFlow`/`KinematicMover`/`Hazard` вместо `GetComponent*` каждый тик. Поведение не меняется; экономит CPU/GC-давление.
4. **Ограничить частоту полного перебора полос** (`laneDecisionInterval` 0.2 → 0.3 с; или сканировать только 2–3 ближайшие полосы первыми и прекращать после хорошего результата) и уменьшить шаг отхода в `TryDetour` (0.5 → 0.75 м с адаптивным добором). Ожидаемый эффект: ещё 20–40% в местах с препятствиями; риск: чуть более поздняя реакция AI, нужно сравнить заезды/результаты.

**Этап B — LayerMask и фильтрация (после этапа A):**
- Завести слои (например, `Racer`, `Track`, `Obstacle`, `Hazard`, `Blocker`, `Ferry`, `Decor`) в `TagManager`, проставлять их в билдере и (после согласования) мигрировать существующую сцену; в `Racer` использовать `LayerMask` вместо `~0` и убрать `GetComponentInParent`-фильтры для заведомо ненужных слоёв. Ожидаемый эффект: меньше попаданий в broadphase и меньше `GetComponent*` в горячем цикле (обычно 5–15% стоимости оставшихся запросов); риск высокий: массовая миграция сцены вручную/скриптом, ошибка слоя ломает коллизии/триггеры/проверки, поэтому только отдельной задачей с тестами.

**Этап C — визуальные/декоративные `KinematicMover` (вне AI, отдельно):**
- 100 `Oscillator` включают 76 фанатов, шары и часть островов без геймплейных коллайдеров; их кинематические `Rigidbody` обновляются в `FixedUpdate`. Для чисто декоративных объектов можно оставить только `Transform`-анимацию в `Update` (или один менеджер), убрав `Rigidbody`; экономит ~100 кинематических тел, но требует проверки, что у них действительно нет коллайдеров/геймплейного влияния.

**Как измерять и принимать:** добавить Development-счётчики вызовов `Physics.RaycastNonAlloc`/`SphereCastNonAlloc` (или маркеры Profiler) и снять 3 прогона на 8 и 15 гонщиках до/после; критерии приёмки — заметное снижение Physics-времени при отсутствии регрессий по падениям с мостов/паромов, застреваниям, дверям и времени круга. Без согласования масштабная оптимизация не выполняется.

## 17. Итоги стабилизации (17.12.2026)

**Что исправлено:**
- Турнир: `Tournament.Alive` — регистронезависимое сравнение; защита `Continue/Restart` сохранена и покрыта проверками; `TournamentReset` сбрасывает статику; `ParkForResults` останавливает незавершивших гонщиков на результатах; пустой состав после `RaceStarted` завершает раунд через `BeginFinishing(false)` вместо зависания.
- HUD/результаты: убран лимит 8 карточек — динамическая сетка 1–3 колонок с масштабированием (рассчитана на 15+ участников; нужна ручная проверка в Play Mode); теги `CHAMPION/QUALIFIED/FINISHED/ELIMINATED/DNF`; `DNF` и `FINISHED` больше не называются `ELIMINATED`; текст «ROUND ENDED EARLY» для досрочного завершения не-финального раунда.
- Racer: `Eliminate()` не вызывается повторно у финишировавших; jump pose сохраняет/восстанавливает `localRotation` (нет накопления); не-breakable двери распознаются AI как преграда до появления `Blocker` (исправлен возможный пропуск в `ForceLaneChange`).
- Сцена/билдер: метки подиума «1/2/3» перенесены на переднюю грань подиума (z=224.98) в коде билдера и вручную в трёх Transform текущей сцены; `Build Race Scene`/`BuildBatch` не запускались.
- Документация: обновлены `README.md`, комментарии `RaceCameraDirector`/`RaceHUD`, `PROJECT_ARCHITECTURE.md`, `AGENTS.md`; добавлены предложения по единому конфигу (раздел 15) и план оптимизации AI (раздел 16).

**Результаты проверок (этап 6):**
- `dotnet run --project Tools/ObstacleRace.Checks -c Release`: PASS — 21 ferry timing check + 45 tournament flow checks.
- Unity Batch Mode (`Unity.exe -batchmode -nographics -quit -projectPath ... -logFile ...`, версия 6000.3.29f1): завершение с кодом 0, `CompileScripts` прошёл, ошибок `error CS`/исключений компиляции в логе нет. Play Mode не запускался.
- `git diff --check`: ошибок пробелов/конфликтов нет (только предупреждения Git о LF→CRLF при будущем checkout).
- GUID/`.meta`: 185 уникальных guid в `Assets/**/*.meta` + корневых `.meta`; дубликат один — посторонний корневой `Character.blend.meta` совпадает с `Assets/project/Characters/Custom/Runner/Character.blend.meta` (вне `Assets`, не удалялся). У новых скриптов/префабов/папки `Managed` `.meta` присутствуют. Ссылки сцены/префабов не менялись.
- `Assets/project/Scenes/ObstacleRace.unity`: diff содержит только 3 строки `m_LocalPosition.z` меток подиума; `RaceCharacterImport.cs`, `Managed/C_42a004.../Racer_BLAZE.prefab` и остальные managed-ассеты не изменялись. `Racer_BLAZE.prefab` по-прежнему используется в сцене.

**Ручная проверка в Unity Play Mode (осталось пользователю):**
1. Открыть `Assets/project/Scenes/ObstacleRace.unity`, дождаться импорта, проверить Console (нет ошибок), `Obstacle Race → Characters → Validate Roster` → ожидается `Roster OK: 8, managed: 1`.
2. Полный эпизод: QUALIFIER → SEMI-FINAL → GRAND FINAL; проверить Enter/Space, кнопку NEXT ROUND, авто-переход 12 с, R (рестарт), повторное нажатие Enter во время загрузки (не должно пропускать раунд), чемпиона только после финала, «ROUND ENDED EARLY» без чемпиона при 0–1 квалифицировавшихся (например, при массовом выбывании в квалификаторе/полуфинале).
3. Экран результатов: при 8 участниках — как раньше; в копии проекта добавить через Character Manager персонажей до 15 и проверить двухколоночную сетку, все карточки, теги `QUALIFIED/FINISHED/ELIMINATED/DNF`, время `SPLASH/DNF`.
4. Метки «1/2/3» у финиша (z≈224.98) — на передней грани подиума; в сцене и в Play Mode.
5. BLAZE (managed) и базовые X Bot: бег, удар → Fall → GetUp, падение в воду → WaterFall → выбывание (один всплеск), jump pose при отрыве от земли без накопления/дрейфа, финиш и празднование.
6. Дверные стены: гонщики обходят закрытые двери/выбирают проходимые, не застревают у стен; завершают трассу.
7. Паромы, мосты, конвейеры, поршни, мельницы — визуально и по завершаемости заезда; проверить отсутствие ошибок в Console после нескольких раундов и рестартов.
