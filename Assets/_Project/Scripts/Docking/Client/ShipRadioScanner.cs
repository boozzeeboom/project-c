// T-COMM-01: ShipRadioScanner — сервис сканирования радиоэфира корабля.
// Переиспользует существующие модули:
//   • NpcProximityZone.AwarenessRadius — радиус корабельной комм-связи (default 400 м)
//   • NpcShipZoneRegistry.All — реестр всех активных NPC-кораблей в мире
//   • ShipCrewSpawner / ShipCrewManifest — определение капитана корабля и его NpcDefinition
//   • DockingZoneRegistry.All — поиск ближайшей диспетчерской станции вне OuterCommZone
//   • WorldNorth — расчёт магнитного пеленга и румба (N, NE, E...)
//   • ShipModuleManager — T-COMM-02: установленная антенна расширяет дальность связи

using System;
using System.Collections.Generic;
using ProjectC.Docking.Network;
using ProjectC.Localization;
using ProjectC.PeacefulShip.Crew;
using ProjectC.PeacefulShip.Network;
using ProjectC.PeacefulShip.Stations;
using ProjectC.Player;
using ProjectC.Quests;
using ProjectC.Ship;
using ProjectC.World;
using ProjectC.World.Scene;
using UnityEngine;

namespace ProjectC.Docking.Client
{
    public static class ShipRadioScanner
    {
        public const float DefaultShipCommRange = 400f;

        /// <summary>
        /// T-COMM-02: связь «на всю сцену» для антенны 4-го тира. Диагональ grid-сцены
        /// 80×80 км ≈ 113 км, поэтому 1.5×SCENE_SIZE перекрывает любую пару точек сцены.
        /// </summary>
        public const float FullSceneCommRange = SceneID.SCENE_SIZE * 1.5f;

        public struct RadioContactInfo
        {
            public NpcShipController NpcShip;
            public ShipController Ship;
            public ulong ShipNetworkObjectId;
            public string ShipDisplayName;
            public ShipFlightClass FlightClass;
            public string CaptainNpcId;
            public string CaptainDisplayName;
            public float DistanceMeters;
            public float CommRangeMeters;
            public float SignalQuality01;
            public float BearingDegrees;
            public string CardinalLabel;
            public NpcShipController.NavMode NavMode;
            public bool IsDocked;

            public bool CanHailCaptain => !string.IsNullOrEmpty(CaptainNpcId);
        }

        private static Dictionary<string, NpcDefinition> _fallbackCaptainsByShipKey;

        /// <summary>
        /// Возвращает радиус комм-связи корабля: база из NpcProximityZone.AwarenessRadius
        /// (или 400 м), умноженная на лучший установленный модуль-антенну (T-COMM-02).
        /// </summary>
        public static float GetShipCommRange(ShipController ship)
        {
            if (ship == null) return DefaultShipCommRange;

            float baseRange = DefaultShipCommRange;
            if (ship.TryGetComponent<NpcProximityZone>(out var prox) && prox.AwarenessRadius > 1f)
                baseRange = prox.AwarenessRadius;

            var modules = ship.ShipModuleManager;
            if (modules == null) ship.TryGetComponent(out modules);
            // T-SOC-50: «Картограф», «Этикет связи», «Радист», «Звёздочёт» расширяют радиус.
            float socialRange = ProjectC.Skills.SocialSkillService.GetLocalProfile().CommRangeMult;
            if (modules == null) return baseRange * socialRange;

            float range = baseRange * Mathf.Max(1f, modules.GetCommRangeMultiplier());
            if (modules.HasSceneWideCommRange())
                range = Mathf.Max(range, FullSceneCommRange);
            return range * socialRange;
        }

        /// <summary>
        /// Эффективный радиус радиосвязи между двумя кораблями.
        /// </summary>
        public static float GetEffectiveCommRange(ShipController shipA, ShipController shipB)
        {
            return Mathf.Max(GetShipCommRange(shipA), GetShipCommRange(shipB));
        }

        /// <summary>
        /// Сканирует все NPC-корабли в радиусе корабельной радиосвязи от корабля игрока.
        /// Результаты сортируются по возрастанию дистанции.
        /// </summary>
        public static int ScanNearbyShips(
            ShipController localShip,
            List<RadioContactInfo> results,
            bool includeOutOfRange = false)
        {
            if (results == null) return 0;
            results.Clear();
            if (localShip == null) return 0;

            Vector3 myPos = localShip.transform.position;
            float myCommRange = GetShipCommRange(localShip);
            var social = ProjectC.Skills.SocialSkillService.GetLocalProfile();

            var allNpcs = NpcShipZoneRegistry.All;
            foreach (var kv in allNpcs)
            {
                var npcShip = kv.Value;
                if (npcShip == null || !npcShip.isActiveAndEnabled) continue;

                var otherShip = npcShip.Ship;
                if (otherShip == null || otherShip == localShip) continue;
                // Пропускаем корабль, если им сейчас управляет игрок
                if (npcShip.IsPlayerControlled || otherShip.PilotCount > 0) continue;

                Vector3 otherPos = otherShip.transform.position;
                float dist = Vector3.Distance(myPos, otherPos);
                float targetRange = GetShipCommRange(otherShip);
                float effectiveRange = Mathf.Max(myCommRange, targetRange);

                if (!includeOutOfRange && dist > effectiveRange)
                    continue;

                Vector3 toOther = otherPos - myPos;
                toOther.y = 0f;
                float bearing = toOther.sqrMagnitude > 0.01f ? WorldNorth.GetHeadingDegrees(toOther) : 0f;
                string cardinal = WorldNorth.GetCardinalLabel(bearing);

                ResolveCaptainInfo(npcShip, otherShip, out string captainNpcId, out string captainName);
                string shipName = ResolveShipDisplayName(otherShip, npcShip);
                float signal01 = effectiveRange > 1f ? Mathf.Clamp01(1f - (dist / effectiveRange)) : 1f;
                if (social.ScannerDetail > 0)
                    signal01 = Mathf.Clamp01(signal01 + 0.08f * social.ScannerDetail);

                results.Add(new RadioContactInfo
                {
                    NpcShip = npcShip,
                    Ship = otherShip,
                    ShipNetworkObjectId = otherShip.NetworkObjectId,
                    ShipDisplayName = shipName,
                    FlightClass = otherShip.ShipFlightClass,
                    CaptainNpcId = captainNpcId,
                    CaptainDisplayName = captainName,
                    DistanceMeters = dist,
                    CommRangeMeters = effectiveRange,
                    SignalQuality01 = signal01,
                    BearingDegrees = bearing,
                    CardinalLabel = cardinal,
                    NavMode = npcShip.CurrentMode,
                    IsDocked = otherShip.IsDocked || npcShip.CurrentMode == NpcShipController.NavMode.Docked
                });
            }

            results.Sort((a, b) => a.DistanceMeters.CompareTo(b.DistanceMeters));
            return results.Count;
        }

        /// <summary>
        /// Находит ближайшую диспетчерскую станцию в мире (полезно, когда корабль вне OuterCommZone).
        /// </summary>
        public static bool TryFindNearestStation(
            Vector3 fromWorldPos,
            out DockStationController nearestStation,
            out float distanceMeters,
            out float bearingDegrees,
            out string cardinalLabel)
        {
            nearestStation = null;
            distanceMeters = float.MaxValue;
            bearingDegrees = 0f;
            cardinalLabel = "N";

            foreach (var kv in DockingZoneRegistry.All)
            {
                var st = kv.Value;
                if (st == null || !st.isActiveAndEnabled) continue;
                float d = Vector3.Distance(fromWorldPos, st.transform.position);
                if (d < distanceMeters)
                {
                    distanceMeters = d;
                    nearestStation = st;
                }
            }

            if (nearestStation == null) return false;

            Vector3 toStation = nearestStation.transform.position - fromWorldPos;
            toStation.y = 0f;
            if (toStation.sqrMagnitude > 0.01f)
            {
                bearingDegrees = WorldNorth.GetHeadingDegrees(toStation);
                cardinalLabel = WorldNorth.GetCardinalLabel(bearingDegrees);
            }
            return true;
        }

        /// <summary>
        /// T-COMM-02: активная диспетчерская станция для рации. Сначала — штатная зона
        /// OuterCommZone (LocalPlayerShipStation / LocalPlayerStation), иначе — ближайшая
        /// станция, до которой достаёт установленная антенна. insideZone = true только
        /// для штатной зоны; связь по антенне даёт insideZone = false.
        /// </summary>
        public static bool TryResolveDispatcherStation(
            ShipController ship,
            out DockStationController station,
            out bool insideZone,
            out float distanceMeters)
        {
            station = DockingZoneRegistry.LocalPlayerShipStation ?? DockingZoneRegistry.LocalPlayerStation;
            distanceMeters = float.MaxValue;

            if (station != null)
            {
                insideZone = true;
                if (ship != null)
                    distanceMeters = Vector3.Distance(ship.transform.position, station.transform.position);
                return !string.IsNullOrEmpty(station.StationId);
            }

            insideZone = false;
            if (ship == null) return false;

            if (!TryFindNearestStation(ship.transform.position, out station, out distanceMeters, out _, out _))
                return false;

            if (distanceMeters <= GetShipCommRange(ship))
                return !string.IsNullOrEmpty(station.StationId);

            station = null;
            distanceMeters = float.MaxValue;
            return false;
        }

        /// <summary>
        /// Серверная проверка для QuestServer: находится ли корабль игрока в радиусе корабельной
        /// радиосвязи с кораблём, на котором служит указанный NPC (капитан / экипаж).
        /// </summary>
        public static bool IsPlayerWithinShipRadioRangeOfNpc(
            ShipController playerShip,
            NpcController npcCtrl,
            string npcId,
            float hysteresisMultiplier = 1.15f)
        {
            if (playerShip == null || string.IsNullOrEmpty(npcId)) return false;

            Vector3 playerShipPos = playerShip.transform.position;
            float playerCommRange = GetShipCommRange(playerShip);

            // 1. Если NpcController есть на сцене и привязан к иерархии корабля — проверяем напрямую
            if (npcCtrl != null)
            {
                var parentShip = npcCtrl.GetComponentInParent<ShipController>();
                if (parentShip != null)
                {
                    float range = Mathf.Max(playerCommRange, GetShipCommRange(parentShip)) * hysteresisMultiplier;
                    if (Vector3.Distance(playerShipPos, parentShip.transform.position) <= range)
                        return true;
                }
            }

            // 2. Проверяем все активные NPC-корабли в NpcShipZoneRegistry (включая палубный экипаж через ShipCrewSpawner)
            foreach (var kv in NpcShipZoneRegistry.All)
            {
                var npcShip = kv.Value;
                if (npcShip == null || !npcShip.isActiveAndEnabled) continue;
                var otherShip = npcShip.Ship;
                if (otherShip == null) continue;

                float range = Mathf.Max(playerCommRange, GetShipCommRange(otherShip)) * hysteresisMultiplier;
                float dist = Vector3.Distance(playerShipPos, otherShip.transform.position);
                if (dist > range) continue;

                // Проверяем манифест экипажа этого корабля
                if (npcShip.TryGetComponent<ShipCrewSpawner>(out var spawner) && spawner.Manifest != null && spawner.Manifest.members != null)
                {
                    var members = spawner.Manifest.members;
                    for (int i = 0; i < members.Length; i++)
                    {
                        var m = members[i];
                        if (m != null && m.npcDefinition != null &&
                            string.Equals(m.npcDefinition.npcId, npcId, StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }

                // Проверяем резолв капитана (включая fallback по имени корабля)
                ResolveCaptainInfo(npcShip, otherShip, out string resolvedCaptainId, out _);
                if (!string.IsNullOrEmpty(resolvedCaptainId) &&
                    string.Equals(resolvedCaptainId, npcId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            // 3. Если сам NpcController находится в радиусе корабельной связи и его ID — капитанский
            if (npcCtrl != null && npcId.IndexOf("captain", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                float range = playerCommRange * hysteresisMultiplier;
                if (Vector3.Distance(playerShipPos, npcCtrl.transform.position) <= range)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Определяет человекочитаемое название корабля.
        /// </summary>
        public static string ResolveShipDisplayName(ShipController ship, NpcShipController npcShip = null)
        {
            if (ship != null && !string.IsNullOrWhiteSpace(ship.CustomDisplayName))
                return ship.CustomDisplayName.Trim();

            if (ship != null && ship.KeyItemData != null && !string.IsNullOrWhiteSpace(ship.KeyItemData.itemName))
            {
                string keyName = ship.KeyItemData.itemName.Trim();
                const string prefixRu = "Ключ от корабля ";
                if (keyName.StartsWith(prefixRu, StringComparison.OrdinalIgnoreCase))
                    return keyName.Substring(prefixRu.Length).Trim('«', '»', '"', ' ');
            }

            if (ship != null)
            {
                string raw = ship.gameObject.name;
                int cloneIdx = raw.IndexOf("(Clone)", StringComparison.Ordinal);
                if (cloneIdx > 0) raw = raw.Substring(0, cloneIdx);
                return raw.Trim();
            }

            if (npcShip != null && npcShip.Schedule != null && !string.IsNullOrWhiteSpace(npcShip.Schedule.displayName))
                return npcShip.Schedule.displayName;

            return Loc.Get("ui.comm.unknown_ship", "Неизвестный борт");
        }

        /// <summary>
        /// Разрешает NpcId и отображаемое имя капитана корабля.
        /// </summary>
        public static void ResolveCaptainInfo(
            NpcShipController npcShip,
            ShipController ship,
            out string captainNpcId,
            out string captainDisplayName)
        {
            captainNpcId = "";
            captainDisplayName = "";

            GameObject rootGo = ship != null ? ship.gameObject : (npcShip != null ? npcShip.gameObject : null);
            if (rootGo == null) return;

            // 1. Штатный путь: ShipCrewSpawner.Manifest на корне корабля
            if (rootGo.TryGetComponent<ShipCrewSpawner>(out var spawner) && spawner.Manifest != null)
            {
                if (TryExtractCaptainFromManifest(spawner.Manifest, out var def))
                {
                    captainNpcId = def.npcId;
                    captainDisplayName = Loc.Get(def.displayName, def.displayName);
                    return;
                }
            }

            // 2. Дочерний NpcController на палубе корабля
            var childNpc = rootGo.GetComponentInChildren<NpcController>();
            if (childNpc != null && childNpc.Definition != null && !string.IsNullOrEmpty(childNpc.Definition.npcId))
            {
                captainNpcId = childNpc.Definition.npcId;
                captainDisplayName = Loc.Get(childNpc.Definition.displayName, childNpc.Definition.displayName);
                return;
            }

            // 3. Fallback: поиск в кэше Resources/PeacefulShip/ShipCrewManifest_*
            EnsureFallbackManifestCache();
            if (_fallbackCaptainsByShipKey != null && _fallbackCaptainsByShipKey.Count > 0)
            {
                string shipNameKey = NormalizeKey(ResolveShipDisplayName(ship, npcShip));
                string goNameKey = NormalizeKey(rootGo.name);

                if ((!string.IsNullOrEmpty(shipNameKey) && _fallbackCaptainsByShipKey.TryGetValue(shipNameKey, out var def))
                    || (!string.IsNullOrEmpty(goNameKey) && _fallbackCaptainsByShipKey.TryGetValue(goNameKey, out def)))
                {
                    captainNpcId = def.npcId;
                    captainDisplayName = Loc.Get(def.displayName, def.displayName);
                    return;
                }
            }

            captainDisplayName = Loc.Get("ui.comm.autopilot_only", "Автопилот (без капитана)");
        }

        private static bool TryExtractCaptainFromManifest(ShipCrewManifest manifest, out NpcDefinition definition)
        {
            definition = null;
            if (manifest == null || manifest.members == null) return false;

            // Приоритет 1: Captain
            if (manifest.TryGetRole(ShipCrewRole.Captain, out var captainEntry) && captainEntry?.npcDefinition != null)
            {
                definition = captainEntry.npcDefinition;
                return true;
            }
            // Приоритет 2: Pilot
            if (manifest.TryGetRole(ShipCrewRole.Pilot, out var pilotEntry) && pilotEntry?.npcDefinition != null)
            {
                definition = pilotEntry.npcDefinition;
                return true;
            }
            // Приоритет 3: любой член экипажа с NpcDefinition
            for (int i = 0; i < manifest.members.Length; i++)
            {
                if (manifest.members[i]?.npcDefinition != null)
                {
                    definition = manifest.members[i].npcDefinition;
                    return true;
                }
            }
            return false;
        }

        private static void EnsureFallbackManifestCache()
        {
            if (_fallbackCaptainsByShipKey != null) return;
            _fallbackCaptainsByShipKey = new Dictionary<string, NpcDefinition>(StringComparer.OrdinalIgnoreCase);

            var manifests = Resources.LoadAll<ShipCrewManifest>("PeacefulShip");
            if (manifests == null) return;

            for (int i = 0; i < manifests.Length; i++)
            {
                var m = manifests[i];
                if (!TryExtractCaptainFromManifest(m, out var def) || def == null) continue;

                if (!string.IsNullOrEmpty(m.shipId))
                    _fallbackCaptainsByShipKey[NormalizeKey(m.shipId)] = def;

                if (!string.IsNullOrEmpty(def.displayName))
                {
                    // "Капитан Альбатрос" -> "Альбатрос"
                    string dn = def.displayName;
                    const string capPrefix = "Капитан ";
                    if (dn.StartsWith(capPrefix, StringComparison.OrdinalIgnoreCase))
                        dn = dn.Substring(capPrefix.Length);
                    _fallbackCaptainsByShipKey[NormalizeKey(dn)] = def;
                }
            }
        }

        private static string NormalizeKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            int cloneIdx = value.IndexOf("(Clone)", StringComparison.Ordinal);
            if (cloneIdx > 0) value = value.Substring(0, cloneIdx);
            return value.Replace("_", "").Replace("-", "").Replace(" ", "").Trim().ToLowerInvariant();
        }

        public static string FormatFlightClassShort(ShipFlightClass cls) => cls switch
        {
            ShipFlightClass.Light => Loc.Get("ui.comm.class.light", "Лёгкий"),
            ShipFlightClass.Medium => Loc.Get("ui.comm.class.medium", "Средний"),
            ShipFlightClass.Heavy => Loc.Get("ui.comm.class.heavy", "Тяжёлый"),
            ShipFlightClass.HeavyII => Loc.Get("ui.comm.class.heavy2", "Сверхтяж."),
            _ => cls.ToString()
        };

        public static string FormatNavModeStatus(NpcShipController.NavMode mode, bool isDocked)
        {
            if (isDocked || mode == NpcShipController.NavMode.Docked)
                return Loc.Get("ui.comm.nav.docked", "На стоянке");

            return mode switch
            {
                NpcShipController.NavMode.Lifting => Loc.Get("ui.comm.nav.lifting", "Взлёт"),
                NpcShipController.NavMode.Berthing => Loc.Get("ui.comm.nav.berthing", "Заход на пад"),
                NpcShipController.NavMode.GateApproach => Loc.Get("ui.comm.nav.approach", "Подход к порту"),
                NpcShipController.NavMode.CorridorLeg => Loc.Get("ui.comm.nav.corridor", "Воздушный коридор"),
                NpcShipController.NavMode.Avoiding => Loc.Get("ui.comm.nav.avoiding", "Манёвр расхождения"),
                NpcShipController.NavMode.AvoidYield => Loc.Get("ui.comm.nav.yield", "Пропускает борт"),
                NpcShipController.NavMode.WallFollow => Loc.Get("ui.comm.nav.wall", "Обход рельефа"),
                _ => Loc.Get("ui.comm.nav.cruising", "В полёте")
            };
        }

        public static string FormatSignalBars(float signal01)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(signal01 * 100f), 1, 100);
            return $"Сигнал {pct}%";
        }

        /// <summary>Компактная запись дальности: "850 м" / "6.0 км" / "120.0 км".</summary>
        public static string FormatRange(float meters)
        {
            if (meters >= 1000f)
                return $"{meters / 1000f:0.#} км";
            return $"{Mathf.RoundToInt(meters)} м";
        }
    }
}
