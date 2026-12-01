# Obstacle Race — демо-гонка (Unity 6.3 / URP 17.3 / Input System)

## Сборка сцены
1. Открыть проект в Unity 6000.3, дождаться компиляции (ошибок быть не должно).
2. Меню **Tools > Obstacle Race > Build Race Scene**.
   Генерируется `Assets/project/Scenes/ObstacleRace.unity` (ставится первой в Build Settings), плюс:
   - `Assets/project/Prefabs/Racer.prefab` — единый префаб участника (X Bot + Rigidbody + CapsuleCollider + Racer);
   - `Assets/project/Characters/Controllers/RaceRacer.controller` — Running (скорость = RunSpeed) / Fall / GetUp, триггер `hit`;
   - `Assets/project/Materials/Race/*` — материалы URP Lit, процедурные текстуры, skybox, профиль пост-обработки, физматериал.
   Повторный запуск пересобирает сцену и ассеты. MainScene и старые скрипты не изменяются.
   Batch: `Unity -batchmode -projectPath <path> -executeMethod ObstacleRace.EditorTools.ObstacleRaceBuilder.BuildBatch -quit`
3. Game view: разрешение 1920x1080 (16:9). Play.

## Гонка
Интро (4 c, Space — пропустить) → отсчёт 3-2-1-GO → ворота опускаются → гонка → финиш победителя
(замедление, конфетти, орбита камеры) → экран результатов (место, время, падения) → R или кнопка RESTART.

Трасса (z от -6 до финиша 136.5): вращающаяся балка → 3 маятника-молота → бассейн с двумя паромами
(движутся в противофазе) → слалом из барьеров + боковые поршни → 2 мельницы + крестовина → подъём →
2 вращающихся молота → финиш. Падение в воду — респаун на последнем чекпоинте.

## Клавиши
| Клавиша | Действие |
|---|---|
| C | автокамера вкл/выкл |
| 1-3 | следовать за участником |
| 4 / 5 / 6 / 7 / 8 | погоня / сбоку / спереди / сверху / орбита лидера |
| H | скрыть HUD (чистая запись) |
| N | имена над головами |
| R | рестарт |

## Скрипты (namespace ObstacleRace)
RaceManager — состояние гонки, порядок финиша, победитель, рестарт. Racer — движение, полосы и обгон, падение/
подъём, ожидание платформы, респаун. KinematicMover (Rotator, Pendulum, Oscillator) — движущиеся объекты на
kinematic Rigidbody. Hazard — сбивает с ног; Blocker — статичное препятствие, которое объезжают. Checkpoint,
KillZone, FinishLine, StartGate. RaceCameraDirector — режиссёр камеры. RaceHUD — UI (строится в runtime).
RaceInput — клавиатура через Input System.
