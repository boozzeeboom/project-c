using System;
using System.Collections.Generic;
using System.Text;
using ProjectC.World.Generation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectC.EditorTools
{
    /// <summary>
    /// Адаптивные опоры ферм до террейна (T-FARMGEN02, вариант A′; T-FARMGEN03 — без сегментов в префабе).
    ///
    /// Этот инструмент после постановки фермы в сцену печёт ферменные башни
    /// (PlatformSupportTrussBuilder) от низа настила до скалы, с фарм-пресетом.
    /// Forced-точки: у старых ферм — мировые XZ штатных Support_*-детей холдера;
    /// у новых (T-FARMGEN03, сегментов в префабе нет) — выводятся из геометрии Visual
    /// холдера: углы rect с отступом 3.5 м от кромок, 3 точки хаба по кругу r=4.2, центр Annex.
    /// Группа опор — сиблинг инстанса фермы (не внутрь префаба), поэтому едет с
    /// WorldRoot_* при Floating Origin и попадает в FO-каталог как обычный контент сцены.
    ///
    /// ВНИМАНИЕ: инспекторная кнопка «Пересобрать опоры» городского тула пересоберёт
    /// фермные таргеты обычным гридом — для ферм использовать только меню
    /// Tools/ProjectC/World/Farm Supports.
    /// </summary>
    public static class FarmPlatformSupportTool
    {
        private const string StructuralMaterialPath = "Assets/_Project/Materials/Iron/M_PC_IronRust.mat";
        private const string BraceMaterialPath = "Assets/_Project/Materials/Steel/M_PC_Steel_v2_Dark.mat";
        private const string FootingMaterialPath = "Assets/_Project/Materials/Concrete/M_PC_Concrete.mat";

        // ============================================================
        // Меню
        // ============================================================

        [MenuItem("Tools/ProjectC/World/Farm Supports/1. Build/Rebuild under selected farm", false, 931)]
        public static void BuildMenu()
        {
            LogResult(Build(Selection.activeGameObject));
        }

        [MenuItem("Tools/ProjectC/World/Farm Supports/2. Dry run selected farm", false, 932)]
        public static void DryRunMenu()
        {
            LogResult(DryRun(Selection.activeGameObject));
        }

        [MenuItem("Tools/ProjectC/World/Farm Supports/3. Remove supports under selected farm", false, 933)]
        public static void RemoveMenu()
        {
            LogResult(Remove(Selection.activeGameObject));
        }

        [MenuItem("Tools/ProjectC/World/Farm Supports/4. Activate farm supports", false, 934)]
        public static void ActivateMenu()
        {
            LogResult(Activate(Selection.activeGameObject));
        }

        private static void LogResult(string result)
        {
            if (string.IsNullOrEmpty(result)) return;
            if (result.IndexOf("ERROR", StringComparison.Ordinal) >= 0)
                Debug.LogError(result);
            else
                Debug.Log(result);
        }

        // ============================================================
        // Публичные операции (меню — тонкие обёртки над ними)
        // ============================================================

        /// <summary>
        /// Build/Rebuild адаптивных опор под выделенной (или переданной) фермой.
        /// Создаёт/переиспользует группу-сиблинг и таргеты, печёт башни в forced-позициях.
        /// </summary>
        public static string Build(GameObject selected)
        {
            GameObject farmRoot = ResolveFarmRoot(selected);
            string error = ValidateFarm(farmRoot, true, out Transform platformsGroup);
            if (error != null) return error;

            Material structural = AssetDatabase.LoadAssetAtPath<Material>(StructuralMaterialPath);
            Material brace = AssetDatabase.LoadAssetAtPath<Material>(BraceMaterialPath);
            Material footing = AssetDatabase.LoadAssetAtPath<Material>(FootingMaterialPath);
            if (structural == null || brace == null || footing == null)
            {
                return "[FarmSupports] ERROR: не нашлись материалы фарм-пресета " +
                       "(" + StructuralMaterialPath + ", " + BraceMaterialPath + ", " + FootingMaterialPath + ").";
            }

            List<HolderEntry> holders = EnumerateHolders(platformsGroup);
            Transform group = EnsureSupportsGroup(farmRoot);
            if (group == null)
                return "[FarmSupports] ERROR: не удалось создать группу опор (нет родителя у корня фермы).";

            var sb = new StringBuilder();
            int totalTowers = 0;

            foreach (HolderEntry holder in holders)
            {
                var entries = new List<TargetEntry>();

                var platformTarget = EnsureTarget(group, holder.holder.name + "_SUPPORTS", holder.visual,
                                                  holder.holder.name, farmRoot, structural, brace, footing);
                entries.Add(new TargetEntry
                {
                    target = platformTarget,
                    forced = CollectPlatformForced(holder),
                    label = holder.holder.name
                });

                foreach (PadEntry pad in holder.pads)
                {
                    string targetName = ResolvePadTargetName(group, pad.padId + "_SUPPORTS",
                                                             holder.holder.name + "_" + pad.padId + "_SUPPORTS",
                                                             pad.padVisual);
                    var padTarget = EnsureTarget(group, targetName, pad.padVisual,
                                                 holder.holder.name + "_" + pad.padId, farmRoot,
                                                 structural, brace, footing);
                    entries.Add(new TargetEntry
                    {
                        target = padTarget,
                        forced = CollectPadForced(holder.supports, pad, holder.pads),
                        label = holder.holder.name + "/" + pad.padId
                    });
                }

                int holderTowers = 0;
                foreach (TargetEntry entry in entries)
                {
                    string result = PlatformSupportTrussBuilder.Rebuild(entry.target, entry.forced);
                    Debug.Log(result);
                    holderTowers += entry.target.GeneratedTowers;
                    sb.AppendLine("[FarmSupports] " + entry.label + ": forced " + entry.forced.Count +
                                  ", башен " + entry.target.GeneratedTowers + ".");
                }

                totalTowers += holderTowers;

                // Штатные сегменты холдера скрываем только если адаптивные башни реально
                // построились; при малом просвете (<~9 м) башен нет — сегменты остаются.
                if (holder.supports != null)
                {
                    bool shouldBeActive = holderTowers == 0;
                    if (holder.supports.gameObject.activeSelf != shouldBeActive)
                    {
                        Undo.RecordObject(holder.supports.gameObject, "Farm stock supports visibility");
                        holder.supports.gameObject.SetActive(shouldBeActive);
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(farmRoot.scene);

            sb.Insert(0, "[FarmSupports] «" + farmRoot.name + "»: башен всего " + totalTowers +
                         " по " + holders.Count + " платформам. Штатные сегменты (если есть) скрыты там, где построены адаптивные башни.\n");
            if (totalTowers == 0)
                sb.AppendLine("[FarmSupports] ⚠ Ни одной башни не построено (просвет мал/велик или нет террейна) — штатные сегменты оставлены активными.");
            return sb.ToString();
        }

        /// <summary>
        /// Оценка плана без создания объектов: считает forced-точки, просветы по
        /// Terrain.SampleHeight и классификацию (план/мелко/глубоко/без террейна).
        /// Низ настила — приближённо bounds.min.y визуала; точный путь — Rebuild билдера с dryRun.
        /// </summary>
        public static string DryRun(GameObject selected)
        {
            GameObject farmRoot = ResolveFarmRoot(selected);
            string error = ValidateFarm(farmRoot, true, out Transform platformsGroup);
            if (error != null) return error;

            Terrain[] terrains = CollectSceneTerrains();
            List<HolderEntry> holders = EnumerateHolders(platformsGroup);

            var sb = new StringBuilder();
            sb.AppendLine("[FarmSupports] Dry run «" + farmRoot.name +
                          "» (оценка, объекты не создаются): MinDrop 5 / MaxDrop 160, minShaft 3.");

            int totalForced = 0;
            int totalPlanned = 0;
            foreach (HolderEntry holder in holders)
            {
                AppendDryRunHolder(sb, holder.holder.name, holder.visual,
                                   CollectPlatformForced(holder), terrains,
                                   ref totalForced, ref totalPlanned);
                foreach (PadEntry pad in holder.pads)
                {
                    AppendDryRunHolder(sb, holder.holder.name + "/" + pad.padId, pad.padVisual,
                                       CollectPadForced(holder.supports, pad, holder.pads), terrains,
                                       ref totalForced, ref totalPlanned);
                }
            }

            sb.AppendLine("[FarmSupports] Итого: точек " + totalForced + ", по плану башен " + totalPlanned + ".");
            return sb.ToString();
        }

        /// <summary>Снос адаптивных опор: меши/папки, группа, возврат штатных сегментов.</summary>
        public static string Remove(GameObject selected)
        {
            GameObject farmRoot = ResolveFarmRoot(selected);
            string error = ValidateFarm(farmRoot, false, out Transform platformsGroup);
            if (error != null) return error;

            Transform parent = farmRoot.transform.parent;
            Transform group = parent != null ? parent.Find(SupportsGroupName(farmRoot)) : null;
            if (group == null)
                return "[FarmSupports] «" + farmRoot.name + "»: группы опор нет — удалять нечего.";

            var sb = new StringBuilder();
            var targets = group.GetComponentsInChildren<PlatformSupportTruss>(true);
            foreach (PlatformSupportTruss target in targets)
                sb.AppendLine(PlatformSupportTrussBuilder.Remove(target));

            Undo.DestroyObjectImmediate(group.gameObject);

            // Вернуть штатные сегменты: без адаптивных башен ферма не должна остаться без опор.
            foreach (HolderEntry holder in EnumerateHolders(platformsGroup))
            {
                if (holder.supports == null || holder.supports.gameObject.activeSelf) continue;
                Undo.RecordObject(holder.supports.gameObject, "Farm stock supports restored");
                holder.supports.gameObject.SetActive(true);
            }

            EditorSceneManager.MarkSceneDirty(farmRoot.scene);
            sb.Insert(0, "[FarmSupports] «" + farmRoot.name + "»: адаптивные опоры удалены, штатные сегменты возвращены.\n");
            return sb.ToString();
        }

        /// <summary>Включение уже собранных объектов (после доменной перезагрузки) + снятие Static-флагов.</summary>
        public static string Activate(GameObject selected)
        {
            GameObject farmRoot = ResolveFarmRoot(selected);
            string error = ValidateFarm(farmRoot, false, out _);
            if (error != null) return error;

            Transform parent = farmRoot.transform.parent;
            Transform group = parent != null ? parent.Find(SupportsGroupName(farmRoot)) : null;
            if (group == null)
                return "[FarmSupports] «" + farmRoot.name + "»: группы опор нет — сначала Build/Rebuild.";

            var sb = new StringBuilder();
            var targets = group.GetComponentsInChildren<PlatformSupportTruss>(true);
            foreach (PlatformSupportTruss target in targets)
                sb.AppendLine(PlatformSupportTrussBuilder.ActivateGenerated(target));

            int cleared = PlatformSupportTrussBuilder.ClearStaticFlags(group.gameObject);
            if (cleared > 0) sb.AppendLine("[FarmSupports] Снято Static-флагов: " + cleared + ".");

            EditorSceneManager.MarkSceneDirty(farmRoot.scene);
            return sb.ToString();
        }

        // ============================================================
        // Резолв фермы и валидация
        // ============================================================

        private static GameObject ResolveFarmRoot(GameObject selected)
        {
            if (selected == null) return null;
            GameObject outermost = PrefabUtility.GetOutermostPrefabInstanceRoot(selected);
            return outermost != null ? outermost : selected;
        }

        private static string ValidateFarm(GameObject farmRoot, bool requireTerrain, out Transform platformsGroup)
        {
            platformsGroup = null;
            if (farmRoot == null)
                return "[FarmSupports] ERROR: выделите корень фермы (инстанс префаба) и повторите.";

            // Группа Platforms — прямой ребёнок корня фермы (FarmGenerator.BuildPlatforms).
            platformsGroup = farmRoot.transform.Find("Platforms");
            if (platformsGroup == null)
                return "[FarmSupports] ERROR: у «" + farmRoot.name + "» нет группы Platforms — это не инстанс фермы FarmGenerator.";

            // FO-безопасность: без предка WorldRoot_* опоры не должны печься —
            // при ребейзе геометрия осталась бы на старых мировых координатах.
            bool underWorldRoot = false;
            for (Transform p = farmRoot.transform.parent; p != null; p = p.parent)
            {
                if (p.name.StartsWith("WorldRoot_", StringComparison.Ordinal)) { underWorldRoot = true; break; }
            }
            if (!underWorldRoot)
                return "[FarmSupports] ERROR: «" + farmRoot.name + "» не под WorldRoot_* — бейк опор запрещён (Floating Origin).";

            if (requireTerrain && CollectSceneTerrains().Length == 0)
                return "[FarmSupports] ERROR: в загруженных сценах нет ни одного террейна — бейк запрещён " +
                       "(фолбэк-рейкаст мог бы ударить по собственным сегментам фермы).";

            return null;
        }

        private static Terrain[] CollectSceneTerrains()
        {
            Terrain[] all = Resources.FindObjectsOfTypeAll<Terrain>();
            var result = new List<Terrain>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                Terrain t = all[i];
                if (t == null || t.terrainData == null) continue;
                if (!t.gameObject.scene.IsValid() || !t.gameObject.scene.isLoaded) continue;
                if (!t.isActiveAndEnabled) continue;
                result.Add(t);
            }
            return result.ToArray();
        }

        // ============================================================
        // Холдеры, пады, forced-позиции
        // ============================================================

        private sealed class HolderEntry
        {
            public Transform holder;
            public Transform visual;
            public Transform supports; // может быть null
            public readonly List<PadEntry> pads = new List<PadEntry>();
        }

        private sealed class PadEntry
        {
            public string padId;
            public Transform padRoot;
            public Transform padVisual;
        }

        private sealed class TargetEntry
        {
            public PlatformSupportTruss target;
            public List<Vector2> forced;
            public string label;
        }

        private static List<HolderEntry> EnumerateHolders(Transform platformsGroup)
        {
            var result = new List<HolderEntry>();
            for (int i = 0; i < platformsGroup.childCount; i++)
            {
                Transform holder = platformsGroup.GetChild(i);
                Transform visual = holder.Find("Visual");
                if (visual == null) continue; // Props и прочие не-платформы пропускаем

                var entry = new HolderEntry
                {
                    holder = holder,
                    visual = visual,
                    supports = holder.Find("Supports")
                };

                Transform dockings = holder.Find("Dockings");
                if (dockings != null)
                {
                    for (int p = 0; p < dockings.childCount; p++)
                    {
                        Transform padRoot = dockings.GetChild(p);
                        Transform padVisual = padRoot.Find("PadVisual");
                        if (padVisual == null) continue;
                        entry.pads.Add(new PadEntry { padId = padRoot.name, padRoot = padRoot, padVisual = padVisual });
                    }
                }

                result.Add(entry);
            }
            return result;
        }

        // T-FARMGEN03: forced-точки холдера. Старые фермы — прямые дети Supports (включая неактивные),
        // позиции с живых трансформов. Новые фермы сегментов не имеют — точки выводятся из геометрии.
        private static List<Vector2> CollectPlatformForced(HolderEntry holder)
        {
            var result = new List<Vector2>();
            if (holder.supports != null)
            {
                for (int i = 0; i < holder.supports.childCount; i++)
                {
                    Transform child = holder.supports.GetChild(i);
                    if (!child.name.StartsWith("Support_", StringComparison.Ordinal)) continue;
                    Vector3 wp = child.position;
                    result.Add(new Vector2(wp.x, wp.z));
                }
                if (result.Count > 0) return result;
            }
            return DerivePlatformForced(holder);
        }

        /// <summary>
        /// T-FARMGEN03: forced-точки из габаритов Visual холдера (локально холдеру, затем в мир).
        /// Соответствуют прежним позициям штатных сегментов FarmGenerator.BuildSupports:
        /// rect — 4 угла с отступом 3.5 м от кромок измеренного настила (было 0.25+3.2 от номинала),
        /// Hub — 3 точки по кругу r=4.2 (углы 90°/210°/330°), Annex — центр.
        /// </summary>
        private static List<Vector2> DerivePlatformForced(HolderEntry holder)
        {
            var result = new List<Vector2>();
            if (holder.visual == null || holder.holder == null) return result;
            if (!TryGetLocalBounds(holder.visual, holder.holder, out Bounds b)) return result;

            var centre = new Vector2(b.center.x, b.center.z);
            var locals = new List<Vector3>();
            if (holder.holder.name.IndexOf("Hub", StringComparison.Ordinal) >= 0)
            {
                const float radius = 4.2f;
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.PI * 0.5f + i * Mathf.PI * 2f / 3f;
                    locals.Add(new Vector3(centre.x + Mathf.Cos(a) * radius, 0f, centre.y + Mathf.Sin(a) * radius));
                }
            }
            else if (holder.holder.name.IndexOf("Annex", StringComparison.Ordinal) >= 0)
            {
                locals.Add(new Vector3(centre.x, 0f, centre.y));
            }
            else
            {
                float ox = Mathf.Max(0f, b.extents.x - 3.5f);
                float oz = Mathf.Max(0f, b.extents.z - 3.5f);
                foreach (float sx in new[] { -1f, 1f })
                    foreach (float sz in new[] { -1f, 1f })
                        locals.Add(new Vector3(centre.x + sx * ox, 0f, centre.y + sz * oz));
            }

            foreach (var lp in locals)
            {
                Vector3 wp = holder.holder.TransformPoint(lp);
                result.Add(new Vector2(wp.x, wp.z));
            }
            return result;
        }

        /// <summary>Габариты объекта в локальной системе указанного трансформа (углы AABB рендереров).</summary>
        private static bool TryGetLocalBounds(Transform target, Transform space, out Bounds bounds)
        {
            bounds = default(Bounds);
            if (target == null || space == null) return false;
            var toLocal = space.worldToLocalMatrix;
            bool has = false;
            foreach (var r in target.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer ||
                    r is LineRenderer || r is SkinnedMeshRenderer) continue;
                var wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = wb.center + new Vector3(
                        (i & 1) == 0 ? -wb.extents.x : wb.extents.x,
                        (i & 2) == 0 ? -wb.extents.y : wb.extents.y,
                        (i & 4) == 0 ? -wb.extents.z : wb.extents.z);
                    var lp = toLocal.MultiplyPoint3x4(corner);
                    if (!has) { bounds = new Bounds(lp, Vector3.zero); has = true; }
                    else bounds.Encapsulate(lp);
                }
            }
            return has;
        }

        // PadSupport_* (только старые фермы до T-FARMGEN03) лежат в общей группе Supports холдера
        // со смещением пада, вшитым в позицию, — относим каждый к ближайшему паду.
        private static List<Vector2> CollectPadForced(Transform supports, PadEntry pad, List<PadEntry> holderPads)
        {
            var result = new List<Vector2>();
            if (supports == null) return result;
            for (int i = 0; i < supports.childCount; i++)
            {
                Transform child = supports.GetChild(i);
                if (!child.name.StartsWith("PadSupport_", StringComparison.Ordinal)) continue;
                if (!IsNearestPad(child.position, pad, holderPads)) continue;
                result.Add(new Vector2(child.position.x, child.position.z));
            }
            return result;
        }

        private static bool IsNearestPad(Vector3 pos, PadEntry mine, List<PadEntry> pads)
        {
            float best = (pos - mine.padRoot.position).sqrMagnitude;
            foreach (PadEntry other in pads)
            {
                if (ReferenceEquals(other, mine)) continue;
                float d = (pos - other.padRoot.position).sqrMagnitude;
                if (d < best) return false;
            }
            return true;
        }

        // ============================================================
        // Группа и таргеты
        // ============================================================

        private static string SupportsGroupName(GameObject farmRoot)
        {
            return farmRoot.name + "_AdaptiveSupports";
        }

        private static Transform EnsureSupportsGroup(GameObject farmRoot)
        {
            Transform parent = farmRoot.transform.parent;
            if (parent == null) return null;

            string groupName = SupportsGroupName(farmRoot);
            Transform existing = parent.Find(groupName);
            if (existing != null) return existing;

            var go = new GameObject(groupName);
            Undo.RegisterCreatedObjectUndo(go, "Farm adaptive supports group");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.layer = farmRoot.layer;
            GameObjectUtility.SetStaticEditorFlags(go, (StaticEditorFlags)0);
            return go.transform;
        }

        // PadId уникален по ферме у генератора, но если вдруг повторится на другом холдере —
        // не затираем чужой таргет, а уходим на префиксное имя.
        private static string ResolvePadTargetName(Transform group, string preferredName, string fallbackName, Transform platform)
        {
            Transform existing = group.Find(preferredName);
            if (existing == null) return preferredName;
            var component = existing.GetComponent<PlatformSupportTruss>();
            if (component == null || component.Platform == platform) return preferredName;
            return fallbackName;
        }

        private static PlatformSupportTruss EnsureTarget(Transform group, string targetName, Transform platform,
                                                         string idKey, GameObject farmRoot,
                                                         Material structural, Material brace, Material footing)
        {
            Transform existing = group.Find(targetName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(targetName);
                Undo.RegisterCreatedObjectUndo(go, "Farm support target");
                go.transform.SetParent(group, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }

            var component = go.GetComponent<PlatformSupportTruss>();
            if (component == null) component = go.AddComponent<PlatformSupportTruss>();

            Undo.RecordObject(component, "Farm support preset");
            component.PlatformOverride = platform;
            component.FootprintFilter = "";
            component.RectangleFallback = false;

            // Фарм-пресет A′ (см. docs/dev/FarmParts/T-FARMGEN02_ADAPTIVE_SUPPORTS.md).
            component.Spacing = 20f;
            component.Jitter = 0f;
            component.EdgeInset = 3.2f;
            component.MinDrop = 5f;
            component.MaxDrop = 160f;
            component.TopWidth = 5f;
            component.Batter = 0.008f;
            component.MaxBaseWidth = 8f;
            component.TierHeight = 8f;
            component.ChordSize = 0.38f;
            component.BeltSize = 0.26f;
            component.BraceSize = 0.18f;
            component.CapitalSpread = 0.8f;
            component.FootingHeight = 2.5f;
            component.FootingEmbed = 1.2f;
            component.FootingOversize = 1.15f;
            component.LateralTies = false;
            component.Arches = false;
            component.MegaDiagonals = false;
            component.Seed = StableHash(targetName);
            component.StructuralMaterial = structural;
            component.BraceMaterial = brace;
            component.FootingMaterial = footing;

            // Id папки мешей задаём ДО первого Rebuild: иначе ResolveId билдера
            // возьмёт имя сцены/объекта, и переименование фермы осиротит меши.
            if (string.IsNullOrWhiteSpace(component.GeneratedId))
            {
                string sceneName = farmRoot.scene.IsValid() ? farmRoot.scene.name : "Scene";
                string baseId = SanitizeId(sceneName + "_" + farmRoot.name + "_" + idKey);
                component.GeneratedId = ResolveUniqueId(baseId, component);
            }

            EditorUtility.SetDirty(component);
            return component;
        }

        private static string ResolveUniqueId(string baseId, PlatformSupportTruss owner)
        {
            string id = baseId;
            int suffix = 2;
            while (IdBelongsToDifferentTarget(id, owner))
            {
                id = baseId + "_" + suffix;
                suffix++;
            }
            return id;
        }

        // Папка с таким id занята чужим таргетом (тот же GeneratedId, другая площадка) — нужен суффикс.
        private static bool IdBelongsToDifferentTarget(string id, PlatformSupportTruss owner)
        {
            string folder = PlatformSupportTrussBuilder.GeneratedRoot + "/" + id;
            if (!AssetDatabase.IsValidFolder(folder)) return false;

            var all = Resources.FindObjectsOfTypeAll<PlatformSupportTruss>();
            var scene = owner.gameObject.scene;
            for (int i = 0; i < all.Length; i++)
            {
                PlatformSupportTruss candidate = all[i];
                if (candidate == null || candidate == owner) continue;
                if (!candidate.gameObject.scene.IsValid() || candidate.gameObject.scene != scene) continue;
                if (candidate.EffectiveId != id) continue;
                if (candidate.Platform == owner.Platform) continue;
                return true;
            }
            return false;
        }

        private static string SanitizeId(string value)
        {
            var sb = new StringBuilder(value.Length);
            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') sb.Append(c);
                else if (c == ' ' || c == '.' || c == '/') sb.Append('_');
            }
            return sb.ToString().Trim('_');
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = 17;
                foreach (char c in value) hash = hash * 31 + c;
                return hash;
            }
        }

        // ============================================================
        // Dry run (оценка без создания объектов)
        // ============================================================

        private static void AppendDryRunHolder(StringBuilder sb, string label, Transform platformVisual,
                                               List<Vector2> forced, Terrain[] terrains,
                                               ref int totalForced, ref int totalPlanned)
        {
            if (!TryGetRendererBounds(platformVisual, out Bounds bounds))
            {
                sb.AppendLine("[FarmSupports] " + label + ": нет рендереров площадки — пропуск.");
                return;
            }

            // Оценка: низ визуала без коллайдеров/пробы настила (точный путь — в билдере).
            float deckBottom = bounds.min.y;
            int planned = 0, shallow = 0, deep = 0, noTerrain = 0;
            float minDrop = float.MaxValue, maxDrop = float.MinValue;

            foreach (Vector2 p in forced)
            {
                if (!TrySampleTerrainWorld(terrains, p.x, p.y, out float terrainY))
                {
                    noTerrain++;
                    continue;
                }

                float drop = deckBottom - terrainY;
                minDrop = Mathf.Min(minDrop, drop);
                maxDrop = Mathf.Max(maxDrop, drop);

                if (drop < 5f) { shallow++; continue; }
                if (drop > 160f) { deep++; continue; }

                // Оценка шахты как в TryAddTower: footingTop ≈ terrain + 2.5,
                // капитель clamp((drop - 2.5) * 0.25, 5, 10), шахта = drop - капитель - 2.5 + 2.
                float capital = Mathf.Clamp((drop - 2.5f) * 0.25f, 5f, 10f);
                float shaft = drop - capital - 2.5f + 2f;
                if (shaft < 3f) { shallow++; continue; }

                planned++;
            }

            totalForced += forced.Count;
            totalPlanned += planned;

            string range = forced.Count > 0 && maxDrop > float.MinValue
                ? minDrop.ToString("F1") + "…" + maxDrop.ToString("F1") + " м"
                : "—";
            sb.AppendLine("[FarmSupports] " + label + ": точек " + forced.Count + ", план " + planned +
                          ", мелко " + shallow + ", глубоко " + deep + ", без террейна " + noTerrain +
                          ", просвет " + range + " (оценка по bounds.min.y).");
        }

        private static bool TryGetRendererBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer ||
                    r is LineRenderer || r is SkinnedMeshRenderer) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return has;
        }

        private static bool TrySampleTerrainWorld(Terrain[] terrains, float x, float z, out float worldY)
        {
            worldY = 0f;
            for (int i = 0; i < terrains.Length; i++)
            {
                Terrain t = terrains[i];
                Vector3 p = t.transform.position;
                Vector3 size = t.terrainData.size;
                if (x < p.x || x > p.x + size.x || z < p.z || z > p.z + size.z) continue;
                worldY = p.y + t.SampleHeight(new Vector3(x, 0f, z));
                return true;
            }
            return false;
        }
    }
}
