using System;
using System.Collections.Generic;
using ProjectC.Trade;
using UnityEngine;

namespace ProjectC.Trade.Config
{
    /// <summary>
    /// Immutable-at-runtime catalog for contract locations, route distances and
    /// publishable contract type definitions.
    /// </summary>
    [CreateAssetMenu(
        fileName = "ContractCatalog",
        menuName = "ProjectC/Trade/Contract Catalog")]
    public sealed class ContractCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class LocationDefinition
        {
            [Tooltip("Canonical location ID. Runtime lookups use uppercase trimmed values.")]
            public string locationId = "";

            [Tooltip("Location is available for contract generation.")]
            public bool enabled = true;
        }

        [Serializable]
        public sealed class DistanceDefinition
        {
            public string fromLocationId = "";
            public string toLocationId = "";

            [Min(0f)]
            public float distanceKm;
        }

        [Serializable]
        public sealed class ContractTypeDefinition
        {
            public ContractType type = ContractType.Standard;

            [Tooltip("Only publishable definitions are generated on the offer board.")]
            public bool publishable = true;

            [Tooltip("Reward multiplier applied after the common delivery formula.")]
            [Min(0f)]
            public float rewardMultiplier = 1f;

            [Tooltip("Legacy fixed time limit in seconds. Used only when referenceSpeedMps <= 0. 0 = no limit.")]
            [Min(0f)]
            public float timeLimitSeconds = 300f;

            // T-CON01: срок от дистанции (см. docs/world/economics/05_CONTRACTS.md §4).
            [Tooltip("Опорная скорость игрока (м/с) для расчёта срока от дистанции. 0 = срок из timeLimitSeconds (легаси).")]
            [Min(0f)]
            public float referenceSpeedMps;

            [Tooltip("Множитель чистого времени перелёта (distanceKm*1000/referenceSpeedMps).")]
            [Min(0f)]
            public float timeLimitFactor = 1f;

            [Tooltip("Буфер в секундах поверх перелёта: закупка груза, стыковка, выдача по расписке.")]
            [Min(0f)]
            public float timeBufferSeconds;

            [Tooltip("Минимальный срок в секундах даже на коротком плече.")]
            [Min(0f)]
            public float minTimeLimitSeconds;

            /// <summary>T-CON01: срок контракта по дистанции маршрута; легаси-режим — из timeLimitSeconds.</summary>
            public float ComputeTimeLimitSeconds(float distanceKm)
            {
                if (referenceSpeedMps <= 0f) return Mathf.Max(0f, timeLimitSeconds);
                float travelSeconds = Mathf.Max(0f, distanceKm) * 1000f / referenceSpeedMps;
                float limit = travelSeconds * Mathf.Max(0f, timeLimitFactor) + Mathf.Max(0f, timeBufferSeconds);
                return Mathf.Max(Mathf.Max(0f, minTimeLimitSeconds), limit);
            }

            [Tooltip("Contract-owned cargo is issued by the server through the Receipt acceptance flow.")]
            public bool isReceiptContract;

            [Tooltip("Localization key for the contract type badge in client UI.")]
            public string localizationKey = "";

            [Tooltip("USS class for the contract type badge in client UI.")]
            public string uiClass = "";

            [Tooltip("Fallback text used in server-side operation messages.")]
            public string displayNameFallback = "";

            [ColorUsage(false, true)]
            public Color uiColor = Color.white;
        }

        [Header("Locations")]
        public List<LocationDefinition> locations = new List<LocationDefinition>();

        [Header("Route distances")]
        public List<DistanceDefinition> distances = new List<DistanceDefinition>();

        [Header("Contract types")]
        public List<ContractTypeDefinition> contractTypes = new List<ContractTypeDefinition>();

        public bool HasLocation(string locationId)
        {
            string key = MarketConfigCollector.NormalizeLocationId(locationId);
            if (string.IsNullOrEmpty(key) || locations == null) return false;

            for (int i = 0; i < locations.Count; i++)
            {
                var location = locations[i];
                if (location != null
                    && location.enabled
                    && MarketConfigCollector.NormalizeLocationId(location.locationId) == key)
                {
                    return true;
                }
            }

            return false;
        }

        public List<string> GetEnabledLocationIds()
        {
            var result = new List<string>();
            if (locations == null) return result;

            var seen = new HashSet<string>();
            for (int i = 0; i < locations.Count; i++)
            {
                var location = locations[i];
                if (location == null || !location.enabled) continue;

                string key = MarketConfigCollector.NormalizeLocationId(location.locationId);
                if (!string.IsNullOrEmpty(key) && seen.Add(key))
                    result.Add(key);
            }

            return result;
        }

        // T-CON01: кэш пар дистанций. Полная матрица на 72 локации = 2556 записей; без кэша
        // Validate() (вызывается при спавне сервера) делает ~6.5M нормализаций строк.
        // Каталог immutable-at-runtime; в редакторе кэш сбрасывается в OnValidate.
        private readonly Dictionary<string, float> _distanceCache = new Dictionary<string, float>();

        public bool TryGetDistance(string fromLocationId, string toLocationId, out float distanceKm)
        {
            string fromKey = MarketConfigCollector.NormalizeLocationId(fromLocationId);
            string toKey = MarketConfigCollector.NormalizeLocationId(toLocationId);
            distanceKm = 0f;

            if (string.IsNullOrEmpty(fromKey) || string.IsNullOrEmpty(toKey) || distances == null)
                return false;

            string cacheKey = string.CompareOrdinal(fromKey, toKey) <= 0
                ? fromKey + "|" + toKey
                : toKey + "|" + fromKey;
            if (_distanceCache.TryGetValue(cacheKey, out float cached))
            {
                distanceKm = cached;
                return true;
            }

            // Холодный кэш: построить всю таблицу одним проходом (2556 записей),
            // иначе Validate() платит линейный скан на каждую пару.
            if (_distanceCache.Count == 0)
            {
                for (int i = 0; i < distances.Count; i++)
                {
                    var entry = distances[i];
                    if (entry == null) continue;
                    string a = MarketConfigCollector.NormalizeLocationId(entry.fromLocationId);
                    string b = MarketConfigCollector.NormalizeLocationId(entry.toLocationId);
                    if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a == b) continue;
                    string key = string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
                    if (!_distanceCache.ContainsKey(key))
                        _distanceCache[key] = Mathf.Max(0f, entry.distanceKm);
                }

                if (_distanceCache.TryGetValue(cacheKey, out cached))
                {
                    distanceKm = cached;
                    return true;
                }

                return false;
            }

            for (int i = 0; i < distances.Count; i++)
            {
                var distance = distances[i];
                if (distance == null) continue;

                string entryFrom = MarketConfigCollector.NormalizeLocationId(distance.fromLocationId);
                string entryTo = MarketConfigCollector.NormalizeLocationId(distance.toLocationId);
                if ((entryFrom == fromKey && entryTo == toKey)
                    || (entryFrom == toKey && entryTo == fromKey))
                {
                    distanceKm = Mathf.Max(0f, distance.distanceKm);
                    _distanceCache[cacheKey] = distanceKm;
                    return true;
                }
            }

            return false;
        }

        public List<ContractTypeDefinition> GetPublishableContractTypes()
        {
            var result = new List<ContractTypeDefinition>();
            if (contractTypes == null) return result;

            var seen = new HashSet<ContractType>();
            for (int i = 0; i < contractTypes.Count; i++)
            {
                var definition = contractTypes[i];
                if (definition == null || !definition.publishable || !seen.Add(definition.type)) continue;
                result.Add(definition);
            }

            return result;
        }

        public bool TryGetContractType(ContractType type, out ContractTypeDefinition definition)
        {
            definition = null;
            if (contractTypes == null) return false;

            for (int i = 0; i < contractTypes.Count; i++)
            {
                var candidate = contractTypes[i];
                if (candidate != null && candidate.type == type)
                {
                    definition = candidate;
                    return true;
                }
            }

            return false;
        }

        public bool Validate(out List<string> errors)
        {
            errors = new List<string>();
            var locationIds = new HashSet<string>();
            int enabledLocationCount = 0;

            if (locations == null || locations.Count == 0)
            {
                errors.Add("locations is empty");
            }
            else
            {
                for (int i = 0; i < locations.Count; i++)
                {
                    var location = locations[i];
                    if (location == null)
                    {
                        errors.Add($"locations[{i}] is null");
                        continue;
                    }

                    string key = MarketConfigCollector.NormalizeLocationId(location.locationId);
                    if (string.IsNullOrEmpty(key))
                    {
                        errors.Add($"locations[{i}] has an empty locationId");
                        continue;
                    }

                    if (!locationIds.Add(key))
                        errors.Add($"duplicate locationId '{key}'");
                    if (location.enabled) enabledLocationCount++;
                }
            }

            if (enabledLocationCount < 2)
                errors.Add("at least two enabled locations are required");

            if (distances != null)
            {
                for (int i = 0; i < distances.Count; i++)
                {
                    var distance = distances[i];
                    if (distance == null)
                    {
                        errors.Add($"distances[{i}] is null");
                        continue;
                    }

                    string from = MarketConfigCollector.NormalizeLocationId(distance.fromLocationId);
                    string to = MarketConfigCollector.NormalizeLocationId(distance.toLocationId);
                    if (!locationIds.Contains(from) || !locationIds.Contains(to))
                        errors.Add($"distances[{i}] references an unknown location");
                    if (from == to)
                        errors.Add($"distances[{i}] references the same location twice");
                    if (distance.distanceKm <= 0f)
                        errors.Add($"distances[{i}] must have distanceKm > 0");
                }
            }

            var enabledLocationIds = GetEnabledLocationIds();
            for (int i = 0; i < enabledLocationIds.Count; i++)
            {
                for (int j = i + 1; j < enabledLocationIds.Count; j++)
                {
                    if (!TryGetDistance(enabledLocationIds[i], enabledLocationIds[j], out _))
                    {
                        errors.Add($"missing distance for '{enabledLocationIds[i]}' ↔ '{enabledLocationIds[j]}'");
                    }
                }
            }

            var types = new HashSet<ContractType>();
            bool hasPublishableType = false;
            if (contractTypes == null || contractTypes.Count == 0)
            {
                errors.Add("contractTypes is empty");
            }
            else
            {
                for (int i = 0; i < contractTypes.Count; i++)
                {
                    var definition = contractTypes[i];
                    if (definition == null)
                    {
                        errors.Add($"contractTypes[{i}] is null");
                        continue;
                    }

                    if (!types.Add(definition.type))
                        errors.Add($"duplicate contract type '{definition.type}'");
                    if (definition.publishable) hasPublishableType = true;

                    if (string.IsNullOrWhiteSpace(definition.localizationKey))
                        errors.Add($"contractTypes[{i}] localizationKey is empty");
                    if (string.IsNullOrWhiteSpace(definition.uiClass))
                        errors.Add($"contractTypes[{i}] uiClass is empty");
                    if (string.IsNullOrWhiteSpace(definition.displayNameFallback))
                        errors.Add($"contractTypes[{i}] displayNameFallback is empty");
                    if (definition.rewardMultiplier < 0f)
                        errors.Add($"contractTypes[{i}] rewardMultiplier must be >= 0");
                    if (definition.timeLimitSeconds < 0f)
                        errors.Add($"contractTypes[{i}] timeLimitSeconds must be >= 0");
                    // T-CON01: поля дистанционного срока.
                    if (definition.referenceSpeedMps < 0f)
                        errors.Add($"contractTypes[{i}] referenceSpeedMps must be >= 0");
                    if (definition.timeLimitFactor < 0f)
                        errors.Add($"contractTypes[{i}] timeLimitFactor must be >= 0");
                    if (definition.timeBufferSeconds < 0f)
                        errors.Add($"contractTypes[{i}] timeBufferSeconds must be >= 0");
                    if (definition.minTimeLimitSeconds < 0f)
                        errors.Add($"contractTypes[{i}] minTimeLimitSeconds must be >= 0");
                }
            }

            if (!hasPublishableType)
                errors.Add("no publishable contract type is configured");

            return errors.Count == 0;
        }

        /// <summary>
        /// Runtime fallback preserving the current four locations, distances and
        /// Standard/Urgent/Receipt behavior when no catalog asset is present.
        /// </summary>
        public static ContractCatalog CreateDefaultRuntime()
        {
            var catalog = CreateInstance<ContractCatalog>();
            catalog.hideFlags = HideFlags.HideAndDontSave;

            catalog.locations = new List<LocationDefinition>
            {
                new LocationDefinition { locationId = "PRIMIUM" },
                new LocationDefinition { locationId = "SECUNDUS" },
                new LocationDefinition { locationId = "TERTIUS" },
                new LocationDefinition { locationId = "QUARTUS" }
            };

            // T-CON01: те же городские дистанции, что в shipped ContractCatalog.asset
            // (раньше здесь были выдуманные 100–200 км — фолбэк вежливо врал).
            catalog.distances = new List<DistanceDefinition>
            {
                new DistanceDefinition { fromLocationId = "PRIMIUM", toLocationId = "SECUNDUS", distanceKm = 31.706f },
                new DistanceDefinition { fromLocationId = "PRIMIUM", toLocationId = "TERTIUS", distanceKm = 51.99f },
                new DistanceDefinition { fromLocationId = "PRIMIUM", toLocationId = "QUARTUS", distanceKm = 46.965f },
                new DistanceDefinition { fromLocationId = "SECUNDUS", toLocationId = "TERTIUS", distanceKm = 60.067f },
                new DistanceDefinition { fromLocationId = "SECUNDUS", toLocationId = "QUARTUS", distanceKm = 60.597f },
                new DistanceDefinition { fromLocationId = "TERTIUS", toLocationId = "QUARTUS", distanceKm = 98.762f }
            };

            catalog.contractTypes = new List<ContractTypeDefinition>
            {
                new ContractTypeDefinition
                {
                    type = ContractType.Standard,
                    publishable = true,
                    rewardMultiplier = 1f,
                    timeLimitSeconds = 0f,
                    referenceSpeedMps = 20f,
                    timeLimitFactor = 1f,
                    timeBufferSeconds = 600f,
                    minTimeLimitSeconds = 900f,
                    isReceiptContract = false,
                    localizationKey = "ui.contract.type.standard",
                    uiClass = "type-standard",
                    displayNameFallback = "[Стандарт]",
                    uiColor = new Color(0.3f, 0.6f, 1f)
                },
                new ContractTypeDefinition
                {
                    type = ContractType.Urgent,
                    publishable = true,
                    rewardMultiplier = 1.5f,
                    timeLimitSeconds = 0f,
                    referenceSpeedMps = 40f,
                    timeLimitFactor = 1f,
                    timeBufferSeconds = 420f,
                    minTimeLimitSeconds = 900f,
                    isReceiptContract = false,
                    localizationKey = "ui.contract.type.urgent",
                    uiClass = "type-urgent",
                    displayNameFallback = "[Срочный]",
                    uiColor = new Color(1f, 0.5f, 0f)
                },
                new ContractTypeDefinition
                {
                    type = ContractType.Receipt,
                    publishable = true,
                    rewardMultiplier = 1f,
                    timeLimitSeconds = 0f,
                    referenceSpeedMps = 25f,
                    timeLimitFactor = 1f,
                    timeBufferSeconds = 900f,
                    minTimeLimitSeconds = 1200f,
                    isReceiptContract = true,
                    localizationKey = "ui.contract.type.receipt",
                    uiClass = "type-receipt",
                    displayNameFallback = "[Расписка]",
                    uiColor = new Color(0.3f, 1f, 0.3f)
                }
            };

            return catalog;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            _distanceCache.Clear();
            if (locations != null)
            {
                for (int i = 0; i < locations.Count; i++)
                {
                    if (locations[i] != null)
                        locations[i].locationId = MarketConfigCollector.NormalizeLocationId(locations[i].locationId);
                }
            }

            if (distances != null)
            {
                for (int i = 0; i < distances.Count; i++)
                {
                    if (distances[i] == null) continue;
                    distances[i].fromLocationId = MarketConfigCollector.NormalizeLocationId(distances[i].fromLocationId);
                    distances[i].toLocationId = MarketConfigCollector.NormalizeLocationId(distances[i].toLocationId);
                }
            }
        }
#endif
    }
}
