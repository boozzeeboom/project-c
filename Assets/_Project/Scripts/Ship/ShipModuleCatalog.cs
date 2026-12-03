using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Ship
{
    /// <summary>
    /// ShipModuleCatalog — статический реестр всех ShipModule в проекте.
    /// Инициализируется из ModuleShopDatabase при загрузке.
    /// Используется ShipModuleServer для lookup'а модулей по moduleId на клиенте.
    /// </summary>
    public static class ShipModuleCatalog
    {
        private static readonly Dictionary<string, ShipModule> _modulesById = new Dictionary<string, ShipModule>();
        private static bool _initialized;

        public static bool IsInitialized => _initialized;

        /// <summary>Инициализировать каталог из ModuleShopDatabase.</summary>
        public static void Initialize(ModuleShopDatabase database)
        {
            if (database == null)
            {
                if (!_initialized)
                    Debug.LogWarning("[ShipModuleCatalog] Initialize: database is null");
                return;
            }

            int before = _modulesById.Count;
            foreach (var mod in database.entries)
            {
                if (mod != null && !string.IsNullOrEmpty(mod.moduleId))
                {
                    _modulesById[mod.moduleId] = mod;
                }
            }

            if (!_initialized || _modulesById.Count != before)
            {
                _initialized = true;
                Debug.Log($"[ShipModuleCatalog] Initialized with {_modulesById.Count} modules");
            }
        }

        /// <summary>
        /// T-ALT02: серверный старт может не открывать RepairManagerWindow, а restore
        /// модулей уже требует каталог. Ищем базу у живых держателей в загруженных сценах.
        /// </summary>
        public static void EnsureInitializedFromScene()
        {
            if (_initialized) return;

            var window = UnityEngine.Object.FindAnyObjectByType<ProjectC.Ship.UI.RepairManagerWindow>();
            if (window != null && window.ShopDatabase != null)
            {
                Initialize(window.ShopDatabase);
                return;
            }

            var manager = UnityEngine.Object.FindAnyObjectByType<RepairManager>();
            if (manager != null && manager.ShopDatabase != null)
            {
                Initialize(manager.ShopDatabase);
                return;
            }

            Debug.LogWarning("[ShipModuleCatalog] EnsureInitializedFromScene: ModuleShopDatabase not found; module restore will be skipped.");
        }

        /// <summary>Сбросить каталог (при смене сцены).</summary>
        public static void Reset()
        {
            _modulesById.Clear();
            _initialized = false;
        }

        /// <summary>Найти ShipModule по moduleId.</summary>
        public static ShipModule Find(string moduleId)
        {
            if (string.IsNullOrEmpty(moduleId)) return null;
            _modulesById.TryGetValue(moduleId, out var module);
            return module;
        }

        /// <summary>Все зарегистрированные модули.</summary>
        public static IEnumerable<ShipModule> AllModules => _modulesById.Values;

        /// <summary>Количество модулей в каталоге.</summary>
        public static int Count => _modulesById.Count;
    }
}
