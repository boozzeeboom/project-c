# Добыча — звук (T-MINE-REV01, аудио)

> **Файл:** `docs/Mining/30_AUDIO.md`
> **Статус:** ✅ реализовано; Play Mode проверяет пользователь.

## 1. Что звучит

| Материал | `GatherSfxKind` | Клипы | Характер |
|---|---|---|---|
| Железная жила | `OreHeavy` | `Gather_OreHeavy_Hit_01..04` | тяжёлый металлический удар + низкое тело |
| Медная жила | `OreBright` | `Gather_OreBright_Hit_01..04` | звонкий металл, выше по частоте |
| Тиковое дерево | `Wood` | `Gather_Wood_Chop_01..04` | глухой удар + треск древесины |
| Кристаллическая друза | `Crystal` | `Gather_Crystal_Hit_01..04` | высокий звон + искры |
| Сырой антигравий | `Antigrav` | `Gather_Antigrav_Hit_01..03` | низкий гул + электрический свист |
| — | — | `Gather_Complete_01..02` | мягкий аккорд после успешного сбора |
| — | — | `Gather_Depleted_01..02` | осыпание жилы при истощении |
| — | — | `Gather_Denied_01` | короткий глухой отказ (нет инструмента/далеко) |

Клипы — 44.1 kHz mono PCM, Decompress On Load, Preload Audio Data.
Все 24 WAV лежат в `Assets/_Project/Resources/Audio/Gather/`. Банк не используется:
`GatherSfxBank.LoadFromResources()` группирует клипы по префиксам имён, поэтому
контент может жить в Lore VCS без GUID-ссылок из Git.

## 2. Как это устроено

```
сервер (GatheringServer)
  ├─ старт сбора / каждый тик (не чаще 0.35 c) ──► BroadcastGatherSfxRpc(hit)
  ├─ завершение ────────────────────────────────► BroadcastGatherSfxRpc(complete/depleted)
  └─ отказ (нет инструмента, далеко, занято) ───► BroadcastGatherSfxRpc(denied)
                │ SendTo.Everyone, InvokePermission = Server
                ▼
клиент: GatherSfxController.Instance.PlayNetworked(pos, kind, event)
        └─ пул из 12 AudioSource, 3D, Linear rolloff 4…60 м, SFX-группа микшера
```

- `ResourceNodeConfig._sfxKind` задаёт материал узла; поле выставлено у всех 5 конфигов.
- Серверный `ActiveGatherJob.LastHitTime` не даёт двум ударам слипнуться, если сбор начался прямо перед тиком.
- Звук слышат все клиенты рядом с узлом, не только добывающий.
- Контроллер создаётся на DontDestroyOnLoad-корне `[GatheringClientState]` в `NetworkManagerController`.

## 3. Генерация и настройка

Меню **ProjectC/Audio/Gather/Build Procedural Hit SFX**:
1. синтезирует 24 WAV (детерминированные seed'ы, каждый вариант немного отличается);
2. выставляет импорт-настройки;
3. группирует клипы по именам (проверка, что все группы собрались);
4. проставляет `_sfxKind` конфигам (`Iron=OreHeavy`, `Copper=OreBright`, `Tree=Wood`, `PlantHerb=Crystal`, `RawAntigrav=Antigrav`).

Меню **ProjectC/Audio/Gather/Verify Gather SFX** проверяет наличие/длительность клипов и привязку всех конфигов.

Громкость/дальность — `GatherSfxController`: `PlayRandom(..., volume, pitchMin, pitchMax)`, `minDistance=4`, `maxDistance=60`.
Общая громкость — группа `SFX` микшера (`Resources/Audio/ProjectMixer`).

## 4. Проверка

- Компиляция: `check_compile_errors` — 0 ошибок.
- `Verify Gather SFX` → `ALL PASS! 19 ударов + 2 complete + 2 depleted + 1 denied; 5/5 конфигов привязаны к банку.`
- Play Mode (пользователь): подойти к жиле с инструментом, нажать F — слышны ритмичные удары, в конце аккорд; без инструмента — короткий глухой отказ вместе с красным тостом.
