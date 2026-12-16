# AGENTS.md — правила для AI-агентов в проекте Obstacle Race

Этот файл обязателен для всех будущих AI-агентов, работающих с репозиторием.
Перед началом работы прочитайте `PROJECT_ARCHITECTURE.md` (архитектура, сцены, риски) и `Assets/project/Scripts/Race/README.md`.

## Контекст проекта (кратко)

- Unity **6000.3.29f1**, URP **17.3.0**, Input System **1.20.1** (в проекте включён только новый Input System, `activeInputHandler: 1`).
- Основная сцена: `Assets/project/Scenes/ObstacleRace.unity` (генерируется редакторным билдером `ObstacleRaceBuilder`).
- Runtime-код: `Assets/project/Scripts/Race/` (namespace `ObstacleRace`, без asmdef — сборка `Assembly-CSharp`).
- Editor-код: `Assets/project/Scripts/Race/Editor/` (`ObstacleRaceBuilder*.cs`, `RaceCharacterImport.cs`).
- Чистые правила без UnityEngine (`FerryDockTiming.cs`, `RaceFlowRules.cs`, `Tournament.cs`) линкуются в консольный проект `Tools/ObstacleRace.Checks`.
- Устаревший прототип: `AutoRunner.cs`, `RaceFinish.cs`, `RotatingObstacle.cs`, `MainScene.unity`, `RacerAnimator.controller` — не часть основной V3-сцены.
- Рабочая ветка на момент создания документа: `fix/tournament-logic`, рабочее дерево содержит незакоммиченные изменения и untracked-файлы. Не считайте их своими и не откатывайте.

## Работа с кодом

- **Перед изменениями изучайте существующую реализацию.** Читайте связанные скрипты, префабы/сцены и документацию, прослеживайте вызовы и ссылки, а не ориентируйтесь только на имена файлов.
- **Не создавайте дублирующие системы без необходимости.** Сначала проверьте, нет ли уже подходящего компонента/правила (например, `RaceFlowRules`, `Hazard`, `Blocker`, `KinematicMover`, `RaceInput`, `RaceCharacterImport`). Расширяйте существующее вместо параллельной реализации.
- **Сохраняйте текущую архитектуру, если нет обоснованных причин её менять.** Сцена собирается билдером, runtime-логика живёт в `Race/`, чистые правила не зависят от UnityEngine. Любое архитектурное изменение обоснуйте и согласуйте, если оно затрагивает несколько систем.
- **Не переписывайте большие части проекта ради небольших исправлений.** Делайте минимальные точечные изменения, сохраняйте стиль (C#, `ObstacleRace` namespace, существующие имена/паттерны, `partial`-файлы `Racer`).
- **Не удаляйте существующие функции без согласования.** Не удаляйте legacy-файлы, managed-префабы, исходные FBX/текстуры, `.meta`, а также «неиспользуемые» на первый взгляд ассеты или сцены без явного разрешения владельца.
- **Не выдумывайте отсутствующие функции.** В коде нет физического прыжка, звука, мультиплеера, сохранений, NavMesh-навигации и т.п. — не описывайте их как существующие и не добавляйте скрытно.
- **Новые runtime-правила, которые должны тестироваться консольно, держите свободными от `UnityEngine`** (как `RaceFlowRules`/`FerryDockTiming`/`Tournament`). Если добавляете файл в `Tools/ObstacleRace.Checks/ObstacleRace.Checks.csproj`, он не должен тянуть Unity API.
- **Новые файлы и папки в `Assets` сопровождайте `.meta`** (их генерирует Unity). Не редактируйте `.meta` вручную без необходимости; при добавлении/переносе ассетов сохраняйте существующие `.meta` рядом с ними.
- **Не меняйте сигнатуры сериализуемых полей компонентов и имена состояний/параметров Animator без проверки последствий** — на них завязаны сцены, префабы и сохранённые значения. Переименование публичного поля ломает сериализованные данные.
- **Учитывайте взаимодействие сцены и билдера.** `ObstacleRaceBuilder.Build()` перезаписывает `ObstacleRace.unity`, `Racer.prefab`, материалы, текстуры, `RaceRacer.controller`, `RacerNoFriction.asset`, `RaceVolumeProfile.asset`. Ручные правки сгенерированной сцены/префаба/материалов исчезнут при следующей пересборке; изменения геометрии/ростера/препятствий по возможности вносите в билдер, а не только в сцену. Исключение — персональные managed-префабы (`Assets/project/Prefabs/Managed`), которые билдер переносит через `ReadManagedRoster`.

## Работа с Unity

- **Учитывайте версию Unity и установленные пакеты.** Проект на Unity `6000.3.29f1` (Unity 6), URP `17.3.0`, Input System `1.20.1`, `com.unity.ai.navigation 2.0.16`, `com.unity.ugui 2.0.0` и др. (полный список — `Packages/manifest.json`). Используйте API, совместимые с этой версией (например, `Rigidbody.linearVelocity`, а не устаревшее `velocity`; `FindFirstObjectByType`/`FindObjectsByType`; новый Input System).
- **Не используйте legacy `UnityEngine.Input`** — активен только новый Input System. Для клавиш используйте `RaceInput.GetKeyDown(KeyCode)`; для UI — `InputSystemUIInputModule`.
- **Не изменяйте `.meta` GUID без необходимости.** GUID — основа ссылок сцен/префабов/скриптов; смена GUID ломает ссылки. Не удаляйте `.meta` у существующих ассетов и не создавайте копии ассетов в обход Unity.
- **Не ломайте ссылки между сценами, префабами и компонентами.** Проверяйте, что после изменений не появились `Missing Script`, `Missing Reference`, потерянные `Racer.animator`/`Racer.visual`, ссылки `RaceManager.racers/startGate/finishEffects`, `RaceHUD.worldCamera` и т.п. Для managed-персонажей используйте Character Manager / `Validate Roster`, а не ручную правку иерархии.
- **Проверяйте совместимость изменений с существующей версией Unity.** Не используйте API из других версий без проверки; не меняйте формат сцен/префабов вручную; учитывайте, что Prefab/Scene YAML редактируется Unity, а не вручную.
- **Не запускайте пересборку сцены и изменяющие batch-команды без явного разрешения.** `Tools → Obstacle Race → Build Race Scene` и `ObstacleRaceBuilder.BuildBatch` деструктивны для сгенерированных ассетов. Перед любыми экспериментами с билдером или Character Manager делайте резервную копию/убеждайтесь, что изменения сохранены в git (но не делайте commit без разрешения).
- **Character Manager (`Obstacle Race → Characters → Character Manager`)** работает только в Editor, вне Play Mode/Prefab Mode, ровно с одной открытой сценой по точному пути `Assets/project/Scenes/ObstacleRace.unity` без несохранённых изменений. Он поддерживает только Humanoid FBX (Auto Humanoid делает копию `Rig.fbx`), удаляет `RacerStyle` у managed-персонажей, не переносит внешние ссылки на отдельные кости и может оставлять промежуточные ассеты при ошибке. Не считайте `Validate Roster OK` доказательством корректности Play Mode — проверяйте поведение в игре.
- **Сцена `ObstacleRace.unity` в корне репозитория и `Runner*.prefab` — посторонние/неподтверждённые untracked-артефакты.** Не используйте их как каноническую сцену, не удаляйте и не коммитьте без согласования.
- **В канонической сцене `Assets/project/Scenes/ObstacleRace.unity` вручную исправлены три позиции меток подиума (z≈224.98), синхронно с `ObstacleRaceBuilder.cs`.** Не запускайте пересборку сцены и не перезаписывайте эту правку без согласования; проверка сцены через `git diff` должна показывать только эти три Transform, если вы их не меняли.
- **Проверяйте ввод и совместимость UI:** HUD строится в runtime на uGUI (`RaceHUD.cs`), использует legacy `UnityEngine.UI.Text` и встроенный шрифт; учитывайте это при изменении UI и не подключайте TMP/новые пакеты без согласования.

## Git

- **Перед работой проверяйте `git status` и текущую ветку** (`git branch --show-current`, `git log --oneline -5`). Учитывайте, что в дереве могут быть изменения пользователя/другого агента.
- **Не удаляйте и не перезаписывайте пользовательские изменения.** Не редактируйте чужие незакоммиченные правки, не откатывайте файлы, не используйте `git restore`/`git checkout -- <file>`/`git stash` без явного разрешения. Untracked-файлы (включая `RaceFlowRules.cs`, `TournamentReset.cs`, `Managed.meta`, `Runner*.prefab`, `ObstacleRace.unity` в корне и др.) не удаляйте и не перемещайте без согласования.
- **Не выполняйте разрушительные команды:** `git reset --hard`, `git clean -fd`/`git clean -fdx`, принудительный checkout (`git checkout -f`, `git switch -f`), `git push --force`, удаление веток/stash и т.п. — запрещены.
- **Не делайте commit и push без моего разрешения.** Не создавайте коммиты, не меняйте индекс (`git add`) и не отправляйте изменения в remote, пока пользователь явно не попросил.
- **По возможности выполняйте изменения небольшими логическими этапами.** Разделяйте рефакторинг, исправление и генерацию ассетов; не смешивайте несвязанные правки.
- **Помните о зависимостях modified/untracked.** В текущем состоянии изменённые `RaceManager.cs`/`Tournament.cs`/`Racer*.cs`/`RaceHUD.cs`/`Tools/ObstacleRace.Checks/*` зависят от untracked `RaceFlowRules.cs`/`TournamentReset.cs`; не «очищайте» дерево и не коммитьте частично без проверки сборки.
- **Новые ассеты и папки коммитьте вместе с их `.meta`** (когда коммит разрешён), иначе ссылки по GUID потеряются у других. Убедитесь, что `.gitignore` не скрывает нужные файлы (он игнорирует `Library/`, `Temp/`, `obj/`, `Logs/`, `UserSettings/`, `*.csproj` кроме `Tools/ObstacleRace.Checks/ObstacleRace.Checks.csproj`, `*.sln`, `*.slnx`).

## Контроль качества

- **Проверяйте изменения на ошибки компиляции.** После правок C# убедитесь, что код компилируется (в Unity Editor — Console без ошибок; для чистых правил — `dotnet run --project Tools/ObstacleRace.Checks`, где включён `TreatWarningsAsErrors`). При изменении общих файлов проверяйте также `Tools/ObstacleRace.Checks.csproj`.
- **Анализируйте потенциальные побочные эффекты.** Проверьте: не сломаны ли serialized-ссылки/имена полей, не изменился ли GUID, не затронуты ли другие сцены/префабы, как изменение влияет на `ObstacleRaceBuilder`, Character Manager, сохранённые managed-префабы, производительность AI-запросов, поток состояний `RaceManager`, события HUD/камеры.
- **После работы предоставляйте список изменённых файлов** (включая новые и удалённые, с пометкой modified/untracked, если уместно).
- **Объясняйте, что именно было изменено и как это проверить.** Давайте конкретные шаги: команда, пункт меню Unity, сцена, ожидаемое поведение в Play Mode.
- **Если невозможно проверить результат в Unity Editor, прямо сообщайте об этом.** Не утверждайте, что Play Mode/сцена/анимация проверены, если запускали только `dotnet`-проверки или статический анализ. Формулируйте: «в Unity Editor не проверялось» и перечисляйте, что осталось проверить вручную.
- **Помните об ограничениях проверок:** `Tools/ObstacleRace.Checks` проверяет только `FerryDockTiming`, `Tournament` и `RaceFlowRules` (21 + 45 проверок в текущем дереве); он не проверяет PhysX, коллизии, Animator, UI, камеру и Character Manager. `Validate Roster` проверяет структуру и проигрывание состояний на временной копии, но не переходы и не геймплей.
- **Если задача неоднозначна или требует изменения архитектуры/удаления функций/пересборки сцены — сначала уточните у пользователя**, не принимайте разрушительных решений самостоятельно.
- **Документация должна соответствовать фактам.** Если меняете поведение, обновляйте `PROJECT_ARCHITECTURE.md`, `Assets/project/Scripts/Race/README.md`, `Tools/CharacterManager.md` по необходимости; не выдумывайте функции и явно разделяйте подтверждённые факты и предположения.

## Быстрые команды

- Проверка чистых правил (не требует Unity):
  `dotnet run --project Tools/ObstacleRace.Checks`
- Полная проверка Unity-проекта (только с разрешения, если запускаете Editor/batch): открыть проект в Unity `6000.3.29f1`, дождаться компиляции, открыть `Assets/project/Scenes/ObstacleRace.unity`, проверить Console, Play Mode; при необходимости `Obstacle Race → Characters → Validate Roster`.
- Пересборка основной сцены (деструктивно, только с разрешения и после резервной копии):
  меню `Tools → Obstacle Race → Build Race Scene` или
  `Unity -batchmode -projectPath <path> -executeMethod ObstacleRace.EditorTools.ObstacleRaceBuilder.BuildBatch -quit`
- Blender-проверка sample-скина (требует Blender):
  `blender -b --factory-startup --python-exit-code 1 -P Tools/check_runner_skin.py`
