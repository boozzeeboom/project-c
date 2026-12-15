# T-PERF65: Точный таймлайн последнего выхода из Play Mode (после Фаз 0+1 и ужатия сцены до 130 МБ)

**Тикет:** T-PERF65 · **Дата:** 2026-12-15 · **Тип:** анализ по `Logs/Editor.log` (код не менялся, Play Mode не запускался, Unity MCP не использовался)

Сессия: Enter Play Mode — строки 54270–54272; выход — строки 55798–55834 (последний в логе).
Предыдущий замер для сравнения: `docs/dev/T-PERF63_EXIT_PLAYMODE.md` (выход на строках 42766–42800).

## TL;DR

- **Измеренная часть выхода: 72,3 с** (было 70,8 с) — Deserialize бэкапа 0: **52,1 с**,
  Integration: **12,2 с**, GC-выгрузка: **7,7 с**, бэкап 1 + Asset Pipeline Refresh после: ~0,23 с.
- Гипотеза «Deserialize упирается в число документов, а не в байты» **подтверждена**:
  после ужатия сцены (751→130 МБ) и Фаз 0+1 (T-PERF64) Deserialize не изменился
  (49,8 с → 52,1 с, в пределах шума), Loaded Objects те же **1 603 236**.
- Фазы 0+1 выход не ускорили и не могли: они про runtime-кадр. Толпа на выходе жива полностью —
  директора логируют `NPC=1000/826/196` (55804–55806) в момент смерти камер при teardown;
  парковка агентов фазы 1 число тел не снижает.
- Нетимируемый остаток (владелец: «~2+ минуты» всего) ≈ **40–50 с**: нативный teardown
  развёрнутой play-сцены (порядок 250–350 тыс. GO: город ~104 тыс. рендереров по логу 54380,
  толпа 2022 тела с агентами/аниматорами/костями, 23 корабля), два Editor-скана на
  `ExitingPlayMode`/`EnteredEditMode` и перестройка GPU Resident Drawer. Managed shutdown
  проекта (сейвы, деспавны, Restore-циклы бюджетов) суммарно — доли секунды, доказано §4.

## 1. Таймлайн последнего выхода (строки 55797–55835)

Stop нажат после строки 55797 (игровые логи идут до 55714, автосейв 55716–55717 — ещё в игре).
До shutdown в логе две «чужие» пары строк, не часть выхода: периодический автосейв
`[SkillsWorld.BuildSaveData]`/`[StatsWorld.BuildSaveData]` (55716–55717;
`StatsServer.cs:727-735,911` — каждые 30 с) и два Asset Pipeline Refresh
(55720: 0,653 с; 55762: 0,713 с; оба `deleted=1`, счётчик скриптов 5642→5641 между ними —
внешнее удаление файла во время игры, не выход).

| Фаза | Строки лога | Время |
|---|---|---|
| **ExitingPlayMode-обработчики редактора** (молчат): `AudioShutdownGuard.Silence()` — `FindObjectsByType<AudioSource>(Include)` (`AudioShutdownGuard.cs:52,63-68`); `LightGroupPlayModeCapture.Capture()` — `Resources.FindObjectsOfTypeAll` по всем загруженным объектам (`Editor/Lighting/LightGroupPlayModeCapture.cs:54-57,138-139`) | до 55798 | **не таймится** (оценка §4: суммарно ~1–6 с) |
| NGO/managed shutdown: `[NetworkPlayer] UnregisterFromCombatServer` (55798); BuildSaveData×2 (55799–55800); `[StatsServer] FLUSHED save` (55801); `[ContractWorld] shutdown` (55802); `[QuestWorld] Shutdown.` (55803); толпа ещё жива: `[PrimumCrowd] LOD-камера … NPC=1000/826/196` (55804–55806); `[QuestClientState] OnDestroy` (55807) | 55798–55807 | плотно, без пауз-маркеров; отдельная цифра не измеряется |
| **Нативный teardown play-сцены** (OnDisable/OnDestroy всех объектов движком, физика, рендеры, агенты, аниматоры, NGO-деспавн сцены) — в логе не таймится; граница конца — `Unloading 1 Unused Serialized files` (55808) | между 55798 и 55808 | **не измерено** (оценка: остаток §5) |
| `Loaded scene 'Temp/__Backupscenes/0.backup'` (WorldScene_0_0): **Deserialize 52 091,7 ms**, **Integration 12 186,0 ms**, Integration of assets 96,3 ms, Thread Wait −88,5 ms, **Total 64 285,5 ms** | 55809–55814 | **64,29 с** |
| `Unloading 1642 unused Assets / (98.8 MB). Loaded Objects now: 1603236` (55815); память 10,17 → 10,08 ГБ (55816); GC: **FindLiveObjects 198,2 ms, CreateObjectMapping 2 009,1 ms, MarkObjects 5 498,4 ms, DeleteObjects 43,5 ms**, **Total 7 749,3 ms** (55817) | 55815–55817 | **7,75 с** |
| `Loaded scene 'Temp/__Backupscenes/1.backup'` (BootstrapScene): Deserialize 93,3 ms, Integration 90,1 ms, **Total 188,4 ms** | 55819–55824 | **0,19 с** |
| `GPU Resident Drawer disposed.` / `created with GPU Occlusion Culling.` — обе строки без тайминга, между ними и соседями тишина | 55826–55827 | **не измерено** (перестройка по восстановленной сцене) |
| `LightGroupPlayModeCapture.Restore()` на `EnteredEditMode` — второй `FindObjectsOfTypeAll` по 1,6 млн объектов (`LightGroupPlayModeCapture.cs:58-61,104,138-139`); логов нет (молчит при пустом snapshot) | между 55827 и 55830 | не таймится, входит в остаток |
| Asset Pipeline Refresh после выхода ×3 | 55830, 55832, 55833 | 0,029 + 0,007 + 0,006 ≈ **0,04 с** |
| Domain Reload после выхода | — | **нет** (между Enter 54270 и выходом 55809 ни одной строки `Domain Reload Profiling`; опции выключены 54270–54272) |
| `[BUSY]` в сессии | — | **нет ни одной** (54270–55834) |
| Редактор жив: MCP `Client connected` сразу после (55835) | 55835 | — |

**Итого измерено:** 64,286 + 7,749 + 0,188 + 0,042 ≈ **72,3 с**.

Внешняя wall-clock привязка (mtime файлов): `character_0.json` (1294 байта,
`%LocalLow%\DefaultCompany\ProjectC_client\Character\`) перезаписан **10:00:41** — это момент
flash-сейва 55801 (±секунды); измеренные фазы после него заканчиваются ≈10:01:53;
профайлер владельца сохранён в 10:02:49 (`ProfilerCaptures/ProjectC_client_2026-12-15_10-02-46.data`, 1,47 ГБ).
Длительность нетимируемой фазы из mtime не выводится (нет момента нажатия Stop) — нужен секундомер (§6).

Контекст сессии (для сопоставимости объёмов): толпа спавнилась полностью —
город 1000 (`спавн завершён: n=1000/1000`, 54900), фермы 826 (54923) и 196 (54553);
корабли `Found 23 ShipControllers` (54875), `Restored 23/23` (54876);
`MineScene_0_0` догружена аддитивно (54606–54611, 0,38 с);
GPU Resident Drawer на входе тоже disposed/created (54406–54407).

## 2. Сравнение с предыдущим выходом (T-PERF63, строки 42766–42800)

| Фаза | Было (130 МБ, до Фаз 0+1) | Стало (после Фаз 0+1) | Δ |
|---|---|---|---|
| Deserialize backup 0 | 49 834,6 ms (42779) | **52 091,7 ms** (55810) | +2,26 с (+4,5 %, шум) |
| Integration backup 0 | 13 230,0 ms (42780) | **12 186,0 ms** (55811) | −1,04 с |
| Total backup 0 | 63 071 ms (42783) | **64 285,5 ms** (55814) | +1,21 с |
| GC Total | 7 505,8 ms (42786) | **7 749,3 ms** (55817) | +0,24 с |
| — MarkObjects | 5 359 ms | **5 498,4 ms** | +0,14 с |
| — CreateObjectMapping | 1 890 ms | **2 009,1 ms** | +0,12 с |
| — FindLiveObjects / DeleteObjects | 206 / 50 ms | **198,2 / 43,5 ms** | ~0 |
| Loaded Objects now | 1 603 071 | **1 603 236** | +165 |
| Unloading assets | 1634 / 99,9 МБ | **1642 / 98,8 МБ** | ~0 |
| Память редактора | 12,22 → 12,13 ГБ | 10,17 → 10,08 ГБ | состояние кучи другое, выводов не даёт |
| Backup 1 (Bootstrap) | 0,20 с | **0,19 с** | 0 |
| APR после выхода | 0,04 с | **0,04 с** | 0 |
| **Измеренный итог** | **70,8 с** | **72,3 с** | **+1,5 с (шум)** |

Вывод: ужатие мешей и Фазы 0+1 на измеренные фазы выхода **не повлияли** — гипотеза
«Deserialize платит за 87 332 документа / 8 469 PrefabInstance / 311 тыс. propertyPath,
а не за байты мешей» держится уже на третьей точке замера (было 53,8 / 48,3 / 49,8 / 52,1 с).
Файл сцены по-прежнему 130 374 106 байт (mtime 09:08), число документов не менялось.

## 3. Что именно могло стоить десятки секунд в нетимируемой фазе (аудит по коду)

Системный поиск по всем телам `OnDestroy/OnDisable/OnNetworkDespawn/OnApplicationQuit`
(`Scripts/` + `Trade/` + `Quests/`) и всем `ExitingPlayMode`-обработчикам. Тяжёлых
managed-операций (FindObjects*, DestroyImmediate, синхронная запись файлов) внутри
destroy-тел **не найдено** — кандидаты ниже все нативные/редакторные либо формально
тяжёлые, но дешёвые на фактических объёмах. Это дополняет T-PERF63 §3, а не повторяет его.

### 3.1. Сейвы при деспавне — отклонено с цифрами

- `StatsServer.OnNetworkDespawn` (`Scripts/Stats/StatsServer.cs:161-183`): на игрока (1)
  `BuildFullSaveData` + `_repo.Save` → `JsonCharacterDataRepository.Save`
  (`Scripts/Stats/Persistence/JsonCharacterDataRepository.cs:93-116`):
  `JsonUtility.ToJson` + `File.WriteAllText(tmp)` + `Delete` + `Move` в
  `persistentDataPath/Character/character_0.json`. Фактический файл — **1294 байта**.
  Миллисекунды и доли. Лог 55801.
- `ContractWorld.Shutdown` (55802), `QuestWorld.Shutdown` (55803) — те же оценки T-PERF63 §3,
  в этой сессии порядок строк идентичен.

### 3.2. Найденные ловушки-кандидаты (проверено, все дёшевы на текущих объёмах)

| Место | Что делает на выходе | Оценка |
|---|---|---|
| `Scripts/World/Npc/Primum/CrowdHitProxy.cs:93-103` (`OnDestroy` ×2022) | `AliveProxies.Remove(this)` — `List.Remove` O(N) (`:26,95`), + `CombatServer.UnregisterTarget/Attacker` — `Dictionary.Remove` (`Combat/Network/CombatServer.cs:173-174`) | формально O(N²) на 2022 телах ≈ 2 млн сравнений ≈ **единицы мс** |
| `Quests/NpcController.cs:143-147` (`OnDisable` ×2022) | `Registry.Remove(NpcId)` — словарь | ~0 |
| `Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs:326-329` (`OnDisable`) | только `Instances.Remove(this)`; `ClearCrowd/ClearNpcs` (`:361-386`) на выходе не вызывается — тела директор не деспавнит, их сносит движок | ~0 managed |
| `Scripts/World/Npc/Primum/PrimumCrowdNpc.cs` — `OnDestroy` **нет вообще** | стоимость тела полностью нативная: NavMeshAgent (шаблон `PrimumCrowdNpc_Template.prefab`: агент+капсула+3 скрипта+неймплейт), Animator humanoid `AlwaysAnimate` (`:173,182`), визуал-кость (`:158-175`) | см. §3.4 |
| `Scripts/AI/NpcBrain.cs:735-745` (`OnNetworkDespawn`) | `Destroy(_proxyGo)` — отложенное уничтожение прокси-агента на каждый мозг (~130 штатных NPC + экипажи) | входит в нативный teardown |
| `Scripts/Player/ShipController.cs:714-718,940-968` | `OnDestroy` — одна отписка; `OnNetworkDespawn` — флаги/словари; `EnableNpcPilot(false)` (`:300-304`) — присвоение bool | ~0 managed ×23 |
| `Scripts/Ship/ShipDeckNav.cs:267-273,394-397` | `OnDisable`/`OnNetworkDespawn` → `Unregister()` → `_instance.Remove()` — нативное снятие NavMeshDataInstance палубы, ×23 корабля (палуб может быть несколько на корабль) | кандидат на единицы секунд суммарно только если Remove дорогой; спавн-аналог `NotifyNavMeshAdded` стоил 85 мс с GC (`:305-311`) — у Remove GC нет, нужен A/B (§6) |
| Бюджеты при `OnDisable`: `CityShadowBudget.Restore` (`World/CityShadowBudget.cs:449-469`), `DoorVisibilityBudget.RestoreShadows/RestoreCameras` (`World/DoorVisibilityBudget.cs:130-165`), `ShadowBudget.Restore` (`World/ShadowBudget.cs:240-255`), `VisibilityDirector.RestoreAll` (`World/VisibilityDirector.cs:967-996`) | циклы по записям с нативными сеттерами. Объёмы — из этой сессии: город **104 001 рендереров** (54380), двери **13 832 рендерера + 13 789 коллайдеров** (54382), дальняя геометрия 1148 (54383), VisibilityDirector — 5585 направляемых + HLOD 24 блока (54386) | ~120 тыс. нативных сетов ≈ **0,05–0,3 с суммарно** |
| `VisibilityDirector.OnDestroy` (`:414-417,1252-1258`) | `Destroy(_hlodRoot)` в Play (отложенный Destroy, не Immediate) — HLOD-корень (24 L1-блока + импостор, 54386) уходит в общий нативный teardown | минорно |

### 3.3. Отклонённые ложные срабатывания (чтобы не искать там)

- `CombatServer.cs:101-157` — четыре `FindObjectsByType` живут в `RecoverExistingEntities`,
  вызываемой `Invoke` после спавна (`:92`), а не в деспавне: `OnNetworkDespawn` (`:95-99`) тривиален.
- `AdditionalLightIntensityController.cs:700` `FindObjectsByType<Light>` — периодический рескан
  `RefreshLights`, не destroy (`OnDestroy :665-669` — только отписка).
- `SpringArmCamera.cs:722` — `EnsureAudioListener` на спавне; `OnDestroy` (`:703-708`) →
  `ReleaseAudioListener` (`:729-733`) тривиален.
- `NpcShipServer.cs:94` — `DiscoverNpcShipsDelayed` через 2 с после спавна; деспавн (`:64-80`) лёгкий.
- `DestroyImmediate` в рантайме: только спавн-дедуп UI
  (`Core/NetworkManagerController.cs:825,868,884` в `Create*`) и edit-превью
  (`World/Parom/ParomStation.cs:277,327`); в группах `CharacterCustomisationApplier.cs:300,314`
  — замена тела игрока в игре. На выходе не исполняются.
- Editor: `PrimumHlodEditModeCleanup` (`Editor/Culling/PrimumHlodBaker.cs:1661-1677`) на
  `EnteredEditMode` делает `DestroyImmediate` HLOD-корня, если остался, — в этой сессии
  строки `[PrimumHlodBaker] Удалён…` нет ⇒ корня не было, стоимость 0. `Stage3ShipBench`
  (`Editor/Culling/Stage3ShipBench.cs:225-228`) в Off только пишет строку в свой файл.

### 3.4. Главный нативный объём teardown (оценка по объектам, не managed-код)

Развёрнутая play-сцена по логам этой сессии: город ~104 тыс. рендереров (54380;
VisibilityDirector Misc-группа — 121 975r, 54386), корабли 5907r в 23 группах (54386),
толпа **2022 тела** (1000+826+196, 55804–55806), у каждого тела: NavMeshAgent +
CapsuleCollider + humanoid-Animator + SkinnedMeshRenderer с костями (≳55–75 GO на тело
оценочно ⇒ **110–150 тыс. GO**) + TMP-неймплейт + 3 скрипта с реестрами.
Плюс файл сцены: 18 851 GO, 14 863 BoxCollider, двери 13 789 коллайдеров,
корабельные иерархии. Итого движок уничтожает **порядок 250–350 тыс. GO** с
дерегистрацией из рендера (вкл. GPU Resident Drawer), физики, NavMesh и анимационной
системы. При редакторной цене ~0,1–0,2 мс/GO это 25–70 с — согласуется с остатком
§5 и с профайлером владельца (кадр выхода ~113 с почти весь нативный `EditorLoop`).

## 4. Editor-фаза до/после (уже была в T-PERF63, цифры уточнены по этой сессии)

- `AudioShutdownGuard.Silence` (`Scripts/Audio/AudioShutdownGuard.cs:52,63-68`):
  `FindObjectsByType<AudioSource>(FindObjectsInactive.Include)` + `Stop()` каждому —
  скан всех загруженных сцен с толпой/станциями. Оценка 0,3–2 с (как раньше).
- `LightGroupPlayModeCapture` (`Editor/Lighting/LightGroupPlayModeCapture.cs:54-61,138-139`):
  `Resources.FindObjectsOfTypeAll<AdditionalLightIntensityController>()` — проход по всем
  **1 603 236** Loaded Objects, дважды за выход (Capture на `ExitingPlayMode`, Restore на
  `EnteredEditMode`). Оценка 1–4 с ×2. Оба обработчика молчат — логов от них в сессии нет,
  время целиком в нетимируемом остатке.
- GPU Resident Drawer disposed/created (55826–55827): перестройка резидентных батчей и
  GPU Occlusion Culling по восстановленной сцене (~100 тыс. рендереров города).
  Тайминга нет; кандидат на секунды внутри остатка. На входе та же пара (54406–54407).

## 5. Сводная таблица фаз и главный пожиратель

| Фаза | Секунды | Доказательство |
|---|---|---|
| ExitingPlayMode-сканы (AudioGuard + LightGroupCapture) | не измерено, ~0,3–6 с оценочно | код `AudioShutdownGuard.cs:63`, `LightGroupPlayModeCapture.cs:138`; Loaded Objects 1 603 236 (55815) |
| Managed shutdown (сейвы, NGO-деспавны, Restore бюджетов) | ≲0,5 с суммарно | строки 55798–55807 плотные; сейв 1294 байта (§3.1); Restore-циклы §3.2 |
| **Нативный teardown play-сцены** | **не измерено; остаток ≈ 35–45 с** | границы 55798→55808; объёмы §3.4 |
| Deserialize backup 0 | **52,09** | 55810 |
| Integration backup 0 (+assets) | **12,28** | 55811–55812 |
| GC-выгрузка (MarkObjects 5,50 + CreateObjectMapping 2,01 + FindLive 0,20 + Delete 0,04) | **7,75** | 55815–55817 |
| Backup 1 (Bootstrap) | 0,19 | 55819–55824 |
| GPU Resident Drawer rebuild + LightGroup Restore (второй скан) | не измерено, входит в остаток | 55826–55827, §4 |
| APR после | 0,04 | 55830–55833 |
| **Измерено логом** | **72,3** | |
| **Остаток (владелец ~120 с всего)** | **≈ 40–50** | 120 − 72,3 (если кадр профайлера ~113 с как в прошлый раз — остаток ≈ 40) |

**Главный пожиратель измеренной части — Deserialize бэкапа (52,1 с, 72 % измеренного).**
Главный пожиратель всего выхода — нативный teardown развёрнутой сцены+толпы (остаток),
внутри которого поименно пока не разделены: сцена, толпа, корабли, GPU Drawer, Editor-сканы
(разделение — только A/B §6).

## 6. План A/B-замеров владельцу (вручную, без кода)

Общий протокол каждого замера: секундомер от нажатия Stop (T0) до строки-аналога
`Unloading 1 Unused Serialized files` в `Logs/Editor.log` (T1) и до отклика редактора (T2).
Нетимируемый остаток = T1−T0; измеренная часть — сумма
`Total Operation Time` backup 0 + GC `Total:` + backup 1 + APR после.
Смотреть в логе после каждого выхода: строки `Loaded scene 'Temp/__Backupscenes/0.backup'`,
`Deserialize/Integration/Total`, `Unloading … Loaded Objects now` + `Total: … (FindLiveObjects/…)`,
`GPU Resident Drawer disposed/created` (позиция относительно backup 1), число
`[PrimumCrowd] NPC=` в shutdown-блоке, наличие `[BUSY]`/`Domain Reload Profiling`.

| # | Замер | Как | Что разделяет / ожидаемый сигнал |
|---|---|---|---|
| A | Профайлер ON vs OFF | уже есть два: capture 09:15 (2,37 ГБ) и 10:02 (1,47 ГБ) — если этот был с OFF, повторить пару | если остаток T1−T0 одинаков ⇒ профайлер на выход не влияет; если OFF быстрее на Δ ⇒ вклад flush буферов |
| B | Ранний Stop | Play → Stop сразу после загрузки мира (толпа ещё спавнится, корабли не отреставрились — маркер `RestoreCoroutine: waiting 6s`, аналог 54680) | остаток раннего выхода = сцена почти без толпы/кораблей; разница с полным ⇒ толпа+корабли |
| C | Толпа выключена | перед Play снять галку `spawnOnStart` у трёх директоров толпы в инспекторе (**сцену не сохранять**, после замера вернуть) — `PrimumNpcCrowdDirector.cs:331-334` | остаток C vs полный ⇒ цена 2022 тел (агенты+аниматоры+кости) в teardown |
| D | Пустая Bootstrap (контроль) | открыть только `BootstrapScene`, Play→Stop | ожидается ~1–3 с всего (backup1 0,19 с + GC по малому числу объектов): подтверждает, что ~вся цена — WorldScene_0_0 |
| E | GPU Resident Drawer OFF | отключить GPU Resident Drawer / GPU Occlusion Culling в графических настройках редактора на время замера, вернуть после | разница остатка + позиция строк `GPU Resident Drawer disposed/created` (55826–55827) ⇒ цена rebuild |
| F | SceneView закрыт | на выходе держать закрытую вкладку SceneView (GameView оставить) | разница остатка ⇒ цена редакторного рендера восстановленной сцены внутри `EditorLoop` |

Минимальный достаточный набор: **B + C + D** (разделяют сцена/толпа/контроль);
A/E/F — уточняющие.

## 7. Что даст Фаза 2 (бинарные меши + монстр PRIMUM_CITY) по фазам

Цели — из `T-PERF63_SYNTHESIS.md:54-58` (Deserialize+Integration 63 с → цель 15–25 с);
ниже — пересчёт на измеренные сейчас 64,3 с и честное разделение вкладов.

| Фаза выхода | Сейчас | После Фазы 2 (оценка) | Δ | Чем достигается |
|---|---|---|---|---|
| Deserialize backup 0 | 52,09 с | ~12–20 с (−32…−40) | монстр без оверрайдов + мерж: документов кратно меньше. **Бинарь мешей сам по себе на backup-Deserialize почти не влияет** (бэкап бинарный, меши сцены уже ужаты до 14,9 МБ) — его выигрыш в открытии сцены из YAML и импорте ассетов, не в выходе |
| Integration backup 0 | 12,28 с | ~3–6 с (−6…−9) | меньше PrefabInstance-модификаций (311 тыс. propertyPath, из них 174 тыс. — монстр) |
| GC-выгрузка | 7,75 с (Mark 5,50) | ~5–7,5 с (−0…−3, неуверенно) | MarkObjects ∝ Loaded Objects; бинарь мешей число объектов не снижает, монстр снизит только если уберёт ассеты-сабассеты. Загадка 1,6 млн предварительно требует Memory Profiler (P2 из T-PERF63) |
| Нативный teardown (остаток) | ~40–50 с всего | сцена-часть ↓ пропорционально мёржу (104 тыс. рендереров → тысячи); толпа 2022 и корабли **без изменений** | монстр; толпа лечится только Фазой 3 (стриминг, T-PERF64-будущее) |
| GPU Resident Drawer rebuild | не измерено (в остатке) | ↓ пропорционально числу рендереров | монстр |
| Editor-сканы (LightGroupCapture ×2) | не измерено | без изменений, пока не починен сам скан и не уменьшены Loaded Objects | отдельная правка (`FindControllers` только по сценам) |
| Bootstrap backup 1 + APR | 0,23 с | 0,23 с | — |
| **Итого выход** | **~120 с** | **~35–65 с** (цель синтеза 20–40 с достижима только если монстр заберёт и большую часть teardown-сцены; толпа+корабли останутся) | |

## 8. Проверка (вручную, владельцем; агент Play Mode не запускает)

1. Compile: Console → 0 errors (код в этом тикете не менялся).
2. Tests: на усмотрение владельца (регрессий не вносилось).
3. Manual: A/B по §6 (минимум B+C+D) с секундомером T0/T1/T2 и выпиской строк
   `Total Operation Time` / GC `Total:` / `Loaded Objects now` после каждого выхода.
4. Memory Profiler в Edit Mode (сцена открыта): снапшот → топ типов по количеству —
   источник 1 603 236 Loaded Objects (неизменный след для GC 7,7 с).

## Связанные тикеты

- T-PERF63 — прошлый замер выхода и аудит shutdown; T-PERF63_SYNTHESIS — план фаз 0–3.
- T-PERF64 — реализация Фаз 0+1 (этот выход — первый замер после неё, Δ в шуме).
- T-PERF62 — ужатие сцены 751→130 МБ.
