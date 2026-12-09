// Project C: Equipment Visual System — Phase 2 (2026-06-29)
// CharacterEquipmentVisualApplier: применяет ItemData.visualPrefab к персонажу M на основе
// EquipmentSnapshotDto. Спавнит/уничтожает GameObject под каждый slot, parent к кости.
//
// Аналог NpcVisualApplier (T-NPC-05, Assets/_Project/Scripts/AI/), но для equipment slots
// на скелете персонажа (parent → HumanBodyBones, не root).
//
// Триггер: EquipmentClientState.OnEquipmentUpdated (T-P10, существующее событие).
// Логика: diff snapshot ↔ _currentItems, spawn/destroy по слоту.
// Anti-restrictive: если Animator не humanoid или EquipmentClientState.Instance == null —
// warning + no-op, без падения.
//
// Design: docs/Character/EquipmentVisual/00_DESIGN.md §3.2, 02_CHARACTER_APPLIER.md.
// Additive-only: новый компонент. Не модифицирует NetworkPlayer / EquipmentServer /
// EquipmentClientState / ItemData (поля visualPrefab добавлены в Phase 1).

using System.Collections.Generic;
using ProjectC.Customisation;
using ProjectC.Equipment;
using ProjectC.Equipment.Dto;
using ProjectC.Equipment.Visual;
using ProjectC.Items;
using UnityEngine;

namespace ProjectC.Player
{
    /// <summary>
    /// Phase 2: визуальный аппликатор экипировки на персонаже M (HumanM_Model).
    /// Подписывается на EquipmentClientState.OnEquipmentUpdated и поддерживает
    /// _spawnedVisuals в синхронизации со снапшотом.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterEquipmentVisualApplier : MonoBehaviour
    {
        [Tooltip("Animator с humanoid rig (должен быть на Visual_Model или root). " +
                 "Если не задан — FindFirstValidAnimator() ищет первый Animator с непустым " +
                 "runtimeAnimatorController.")]
        [SerializeField] private Animator _animator;

        [Tooltip("Показывать warning при отсутствии visualPrefab/кости/Animator. " +
                 "Default true для debug; можно отключить в release.")]
        [SerializeField] private bool _logWarnings = true;

        // slot → spawned visual GameObjects (пусто если слот пуст или без визуала)
        private readonly Dictionary<EquipSlot, List<GameObject>> _spawnedVisuals = new();

        // slot → ItemData (для diff'а snapshot vs current)
        private readonly Dictionary<EquipSlot, ItemData> _currentItems = new();

        private EquipmentClientState _clientState;
        private CharacterCustomisationApplier _customisationApplier;

        // === Lifecycle ===

        private void Awake()
        {
            if (_animator == null)
            {
                _animator = FindFirstValidAnimator();
            }

            // Whole-model swap: подписываемся в Awake, чтобы гарантированно получить
            // BodySwapped до CharacterCustomisationApplier.OnEnable (respawn race).
            var applier = GetComponent<CharacterCustomisationApplier>();
            _customisationApplier = applier;
            if (applier != null)
                applier.BodySwapped += OnBodySwapped;
        }

        private void OnEnable()
        {
            _clientState = EquipmentClientState.Instance;
            if (_clientState == null)
            {
                if (_logWarnings)
                {
                    Debug.LogWarning($"[CharacterEquipmentVisualApplier] EquipmentClientState.Instance == null on '{name}'. Visual equip skipped (anti-restrictive).", this);
                }
                return;
            }

            _clientState.OnEquipmentUpdated += OnEquipmentUpdated;

            // Race: если snapshot уже пришёл до OnEnable — применить немедленно.
            if (_clientState.CurrentSnapshot.HasValue)
            {
                OnEquipmentUpdated(_clientState.CurrentSnapshot.Value);
            }
        }

        private void OnDisable()
        {
            if (_clientState != null)
            {
                _clientState.OnEquipmentUpdated -= OnEquipmentUpdated;
                _clientState = null;
            }
            DestroyAllVisuals();
            _currentItems.Clear();
        }

        private void OnBodySwapped(Animator newAnimator)
        {
            _animator = newAnimator;
            Reapply();
        }

        private void OnDestroy()
        {
            var applier = GetComponent<CharacterCustomisationApplier>();
            if (applier != null)
                applier.BodySwapped -= OnBodySwapped;
        }

        // === Snapshot handler ===

        private void OnEquipmentUpdated(EquipmentSnapshotDto snapshot)
        {
            if (_animator == null || !_animator.isHuman)
            {
                if (_logWarnings)
                {
                    Debug.LogWarning($"[CharacterEquipmentVisualApplier] Animator not humanoid on '{name}'. Visual equip skipped.", this);
                }
                return;
            }

            // Идём по всем EquipSlot (None пропускаем).
            foreach (EquipSlot slot in System.Enum.GetValues(typeof(EquipSlot)))
            {
                if (slot == EquipSlot.None) continue;
                ProcessSlot(slot, snapshot);
            }
        }

        private void ProcessSlot(EquipSlot slot, EquipmentSnapshotDto snapshot)
        {
            // Получить ItemData для слота из снапшота.
            ItemData newItem = null;
            if (snapshot.equip.TryGetItemId(slot, out int itemId) && itemId > 0)
            {
                var inv = InventoryWorld.Instance;
                if (inv != null)
                {
                    newItem = inv.GetItemDefinition(itemId);
                }
            }

            _currentItems.TryGetValue(slot, out ItemData oldItem);

            // Diff: нет изменений → continue (избегаем flicker и лишних операций).
            if (ReferenceEquals(newItem, oldItem)) return;

            // 1. Убрать старый визуал, если был.
            if (oldItem != null)
            {
                DestroyVisual(slot);
            }

            // 2. Навесить новый, если есть И у него есть equippedVisualPrefab или visualPrefab.
            if (newItem != null && (newItem.equippedVisualPrefab != null || newItem.visualPrefab != null))
            {
                SpawnVisual(slot, newItem);
            }

            // 3. Обновить tracking.
            if (newItem != null)
            {
                _currentItems[slot] = newItem;
            }
            else
            {
                _currentItems.Remove(slot);
            }
        }

        // === Spawn / Destroy ===

        private void SpawnVisual(EquipSlot slot, ItemData item)
        {
            if (item.equippedVisualPrefab != null)
            {
                GameObject root = Instantiate(item.equippedVisualPrefab);
                var skinMounts = root.GetComponentsInChildren<EquipmentSkinMount>(true);
                var mounts = root.GetComponentsInChildren<EquipmentMirrorMount>(true);
                if ((skinMounts != null && skinMounts.Length > 0) || (mounts != null && mounts.Length > 0))
                {
                    var list = new List<GameObject>(mounts.Length);

                    // Скин-узлы (суставные детали: башмаки/ноги/кисти): не парентятся к кости,
                    // получают кости текущего скелета и трансформ тела (bind pose билдера).
                    if (skinMounts != null)
                    {
                        bool female = IsFemaleBody();
                        foreach (var skinMount in skinMounts)
                        {
                            if (skinMount == null) continue;
                            if (!ApplySkinMountToBody(_animator, skinMount, female))
                            {
                                if (_logWarnings)
                                {
                                    Debug.LogWarning($"[CharacterEquipmentVisualApplier] Skin mount '{skinMount.name}' failed to bind for slot {slot} on '{name}'.", this);
                                }
                                continue;
                            }
                            GameObject skinNode = skinMount.gameObject;
                            foreach (var col in skinNode.GetComponentsInChildren<Collider>(true))
                            {
                                if (col != null) col.enabled = false;
                            }
                            list.Add(skinNode);
                        }
                    }

                    foreach (var mount in mounts)
                    {
                        if (mount == null) continue;
                        Transform boneTransform = ResolveMountBone(_animator, mount.bone, slot, item.attachBoneOverride, out HumanBodyBones effectiveBone);
                        if (boneTransform == null)
                        {
                            if (_logWarnings)
                            {
                                Debug.LogWarning($"[CharacterEquipmentVisualApplier] Bone '{mount.bone}' not found for slot {slot} on '{name}'. Mount '{mount.name}' skipped.", this);
                            }
                            continue;
                        }

                        GameObject node = mount.gameObject;
                        ApplyMountToBone(_animator, mount, effectiveBone, boneTransform);

                        foreach (var col in node.GetComponentsInChildren<Collider>(true))
                        {
                            if (col != null) col.enabled = false;
                        }

                        list.Add(node);
                    }

                    if (root != null && !list.Contains(root))
                    {
                        if (Application.isPlaying) Destroy(root);
                        else DestroyImmediate(root);
                    }

                    if (list.Count > 0)
                    {
                        _spawnedVisuals[slot] = list;
                    }
                    return;
                }

                if (Application.isPlaying) Destroy(root);
                else DestroyImmediate(root);
            }

            if (item.visualPrefab == null) return;

            // 1. Resolve bone (override или default).
            if (!EquipSlotToBone.TryGetBoneTransformWithOverride(
                    slot, item.attachBoneOverride, _animator, out Transform bone))
            {
                if (_logWarnings)
                {
                    Debug.LogWarning($"[CharacterEquipmentVisualApplier] Bone not found for slot {slot} (override={item.attachBoneOverride}) on '{name}'. Visual skipped for '{item.itemName}'.", this);
                }
                return;
            }

            // 2. Instantiate visualPrefab.
            GameObject go = Instantiate(item.visualPrefab);
            Vector3 prefabAuthoredScale = go.transform.localScale;
            Quaternion prefabAuthoredRot = go.transform.localRotation;
            go.name = $"Visual_{slot}_{SanitizeName(item.itemName)}";

            // 3. Parent + transform.
            go.transform.SetParent(bone, worldPositionStays: false);
            float invRigScale = GetInverseRigScale(_animator != null ? _animator.transform : null, bone);
            HumanBodyBones targetBoneEnum = item.attachBoneOverride != HumanBodyBones.LastBone ? item.attachBoneOverride : HumanBodyBones.LastBone;
            go.transform.localPosition = AdjustLocalPositionForSkeleton(_animator, targetBoneEnum, bone, item.attachPositionOffset, invRigScale);
            go.transform.localRotation = Quaternion.Euler(item.attachRotationOffset) * prefabAuthoredRot;
            go.transform.localScale = Vector3.Scale(prefabAuthoredScale, item.attachScale) * invRigScale;

            // 4. Disable colliders (visual only — нет физики на экипировке).
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
            {
                if (col != null) col.enabled = false;
            }

            // 5. Track.
            _spawnedVisuals[slot] = new List<GameObject>(1) { go };

            if (Debug.isDebugBuild && _logWarnings)
            {
                Debug.Log($"[CharacterEquipmentVisualApplier] Spawned '{go.name}' on bone '{bone.name}' (slot={slot}).", this);
            }
        }

        private void DestroyVisual(EquipSlot slot)
        {
            if (!_spawnedVisuals.TryGetValue(slot, out List<GameObject> list)) return;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var go = list[i];
                    if (go == null) continue;
                    if (Application.isPlaying) Destroy(go);
                    else DestroyImmediate(go);
                }
                list.Clear();
            }
            _spawnedVisuals.Remove(slot);
        }

        private void DestroyAllVisuals()
        {
            foreach (var kvp in _spawnedVisuals)
            {
                if (kvp.Value == null) continue;
                for (int i = 0; i < kvp.Value.Count; i++)
                {
                    var go = kvp.Value[i];
                    if (go == null) continue;
                    if (Application.isPlaying) Destroy(go);
                    else DestroyImmediate(go);
                }
            }
            _spawnedVisuals.Clear();
        }

        // === Skeleton-Adaptive Mount Placement ===

        /// <summary>
        /// Находит целевую кость для EquipmentMirrorMount с защитой от Hips-арматуры (1_5.fbx)
        /// и fallback'ом Chest -> Spine.
        /// </summary>
        public static Transform ResolveMountBone(
            Animator animator,
            HumanBodyBones mountBone,
            EquipSlot fallbackSlot,
            HumanBodyBones itemOverrideBone,
            out HumanBodyBones effectiveBone)
        {
            effectiveBone = mountBone;
            if (animator == null || !animator.isHuman) return null;

            if (mountBone != HumanBodyBones.LastBone)
            {
                if (mountBone == HumanBodyBones.Hips)
                {
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                    if (EquipSlotToBone.IsArmatureRootHips(animator.transform, hips, spine))
                    {
                        effectiveBone = HumanBodyBones.Spine;
                        return spine;
                    }
                    return hips;
                }
                if (mountBone == HumanBodyBones.Chest)
                {
                    Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                    if (chest != null) return chest;
                    effectiveBone = HumanBodyBones.Spine;
                    return animator.GetBoneTransform(HumanBodyBones.Spine);
                }
                Transform bt = animator.GetBoneTransform(mountBone);
                if (bt != null) return bt;
            }

            effectiveBone = itemOverrideBone;
            EquipSlotToBone.TryGetBoneTransformWithOverride(fallbackSlot, itemOverrideBone, animator, out Transform resolved);
            return resolved;
        }

        /// <summary>
        /// Прикрепляет узел с EquipmentMirrorMount к кости с компенсацией FBX-масштаба арматуры
        /// (например localScale=100 на B-hips у женской модели 1_5.fbx) и анатомической разницы
        /// между скелетами Male/Female (высота пивота Head, ширина ключицы Shoulder, длина предплечья).
        /// </summary>
        public static void ApplyMountToBone(
            Animator animator,
            EquipmentMirrorMount mount,
            HumanBodyBones effectiveBone,
            Transform boneTransform)
        {
            if (mount == null || boneTransform == null) return;
            Transform nodeTransform = mount.transform;
            nodeTransform.SetParent(boneTransform, worldPositionStays: false);

            float invRigScale = GetInverseRigScale(animator != null ? animator.transform : null, boneTransform);
            nodeTransform.localPosition = AdjustLocalPositionForSkeleton(
                animator, effectiveBone, boneTransform, mount.localPosition, invRigScale);
            nodeTransform.localEulerAngles = mount.localEulerAngles;
            nodeTransform.localScale = mount.localScale * invRigScale;
        }

        /// <summary>
        /// Женский ли скелет: явный CurrentBodyType кастомизации, фолбэк — rigScale (женская 1_5.fbx даёт 0.01).
        /// </summary>
        public bool IsFemaleBody()
        {
            var ca = _customisationApplier != null ? _customisationApplier : GetComponent<CharacterCustomisationApplier>();
            if (ca != null) return ca.CurrentBodyType == CharacterBodyType.Female;
            if (_animator == null || !_animator.isHuman) return false;
            Transform foot = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            return GetInverseRigScale(_animator.transform, foot) < 0.05f;
        }

        /// <summary>
        /// Тело персонажа — самый большой SkinnedMeshRenderer под аниматором.
        /// Скин-экипировка повторяет его трансформ/родителя: меши запечены в bind pose тела.
        /// </summary>
        public static SkinnedMeshRenderer FindBodySkinnedMeshRenderer(Animator animator)
        {
            if (animator == null) return null;
            SkinnedMeshRenderer best = null;
            int bestVerts = -1;
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int vc = smr.sharedMesh != null ? smr.sharedMesh.vertexCount : 0;
                if (vc > bestVerts) { bestVerts = vc; best = smr; }
            }
            return best;
        }

        /// <summary>
        /// Привязывает SMR-узел экипировки к скелету: кости по HumanBodyBones, rootBone тела,
        /// вариант меша под пол скелета, трансформ — копия трансформа тела.
        /// Возвращает false, если кость/тело не найдены (узел пропускается).
        /// </summary>
        public static bool ApplySkinMountToBody(Animator animator, EquipmentSkinMount mount, bool female)
        {
            if (animator == null || mount == null) return false;
            var smr = mount.GetComponent<SkinnedMeshRenderer>();
            if (smr == null) return false;

            SkinnedMeshRenderer bodySmr = FindBodySkinnedMeshRenderer(animator);
            if (bodySmr == null) return false;

            Mesh chosen = female && mount.femaleMesh != null ? mount.femaleMesh : mount.maleMesh;
            if (chosen == null) return false;

            if (mount.bones == null || mount.bones.Length == 0) return false;
            var bones = new Transform[mount.bones.Length];
            for (int i = 0; i < mount.bones.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(mount.bones[i]);
                if (bones[i] == null) return false;
            }

            Transform node = mount.transform;
            Transform parent = bodySmr.transform.parent != null ? bodySmr.transform.parent : animator.transform;
            node.SetParent(parent, false);
            node.localPosition = bodySmr.transform.localPosition;
            node.localRotation = bodySmr.transform.localRotation;
            node.localScale = bodySmr.transform.localScale;

            smr.sharedMesh = chosen;
            smr.bones = bones;
            Transform rootBone = animator.GetBoneTransform(mount.rootBone);
            smr.rootBone = rootBone != null ? rootBone : bodySmr.rootBone;
            smr.updateWhenOffscreen = true;
            smr.enabled = true;
            return true;
        }

        /// <summary>
        /// Возвращает 1 / rigScale, где rigScale — внутренний множитель масштаба костей внутри FBX
        /// относительно корня Animator (равен 1.0 для HumanM/testing.fbx и 100.0 для 1_5.fbx).
        /// Внешний масштаб персонажа (Visual_Model.localScale для роста/ширины) не компенсируется,
        /// поэтому броня масштабируется вместе с пропорциями персонажа.
        /// </summary>
        public static float GetInverseRigScale(Transform animatorRoot, Transform boneTransform)
        {
            if (boneTransform == null) return 1f;
            float rigScale = 1f;
            Transform cur = boneTransform;
            int guard = 0;
            while (cur != null && cur != animatorRoot && guard++ < 64)
            {
                rigScale *= Mathf.Abs(cur.localScale.x);
                cur = cur.parent;
            }
            if (rigScale < 1e-4f) return 1f;
            return Mathf.Abs(rigScale - 1f) > 0.01f ? (1f / rigScale) : 1f;
        }

        /// <summary>
        /// Адаптирует эталонный localPosition (рассчитанный для HumanM_Model, где rigScale=1)
        /// под анатомические особенности текущего скелета (например Female 1_5.fbx).
        /// </summary>
        public static Vector3 AdjustLocalPositionForSkeleton(
            Animator animator,
            HumanBodyBones bone,
            Transform boneTransform,
            Vector3 authoredLocalPosMeters,
            float invRigScale)
        {
            Vector3 pos = authoredLocalPosMeters * invRigScale;
            if (animator == null || !animator.isHuman || boneTransform == null) return pos;

            // 1. Head: у Female (1_5.fbx) пивот B-head расположен на 6.7 см выше над B-neck (0.140 м против 0.073 м у Male),
            // хотя сама голова находится на той же высоте от шеи. Компенсируем сдвиг пивота вдоль +Y кости Head.
            if (bone == HumanBodyBones.Head)
            {
                Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (neck != null)
                {
                    float rootScaleY = Mathf.Max(1e-4f, Mathf.Abs(animator.transform.lossyScale.y));
                    float neckToHeadMeters = Vector3.Distance(neck.position, boneTransform.position) / rootScaleY;
                    const float RefNeckToHeadMeters = 0.073f;
                    float extraPivotHeight = neckToHeadMeters - RefNeckToHeadMeters;
                    if (Mathf.Abs(extraPivotHeight) > 0.008f)
                    {
                        pos.y -= (extraPivotHeight * 0.80f) * invRigScale;
                        pos.z += 0.018f * invRigScale;
                    }
                }
            }
            // 2. Shoulders: у Male расстояние от B-shoulder до B-upperArm вдоль оси +Y ключицы равно 0.2008 м,
            // а у Female — 0.154 м. Сдвигаем наплечник вдоль ключицы точно на плечевой сустав текущего скелета.
            else if (bone == HumanBodyBones.LeftShoulder || bone == HumanBodyBones.RightShoulder)
            {
                HumanBodyBones upperArmBone = bone == HumanBodyBones.LeftShoulder
                    ? HumanBodyBones.LeftUpperArm
                    : HumanBodyBones.RightUpperArm;
                Transform upperArm = animator.GetBoneTransform(upperArmBone);
                if (upperArm != null)
                {
                    float currentClavLenMeters = boneTransform.InverseTransformPoint(upperArm.position).y / Mathf.Max(1e-5f, invRigScale);
                    const float RefClavLenMeters = 0.2008f;
                    float deltaClav = currentClavLenMeters - RefClavLenMeters;
                    if (Mathf.Abs(deltaClav) > 0.004f)
                    {
                        pos.y += deltaClav * invRigScale;
                    }
                }
            }
            // 3. Forearms (наручи): масштабируем позицию вдоль предплечья пропорционально длине кости от локтя до кисти.
            else if (bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm)
            {
                HumanBodyBones handBone = bone == HumanBodyBones.LeftLowerArm
                    ? HumanBodyBones.LeftHand
                    : HumanBodyBones.RightHand;
                Transform hand = animator.GetBoneTransform(handBone);
                if (hand != null)
                {
                    float currentForearmMeters = boneTransform.InverseTransformPoint(hand.position).y / Mathf.Max(1e-5f, invRigScale);
                    const float RefForearmMeters = 0.1954f;
                    if (currentForearmMeters > 0.05f)
                    {
                        pos.y *= (currentForearmMeters / RefForearmMeters);
                    }
                }
            }

            return pos;
        }

        // === Helpers ===

        /// <summary>
        /// Найти первый валидный Animator (с непустым runtimeAnimatorController).
        /// Копия логики NetworkPlayer.FindFirstValidAnimator — ищет на root и в детях.
        /// </summary>
        private Animator FindFirstValidAnimator()
        {
            var animators = GetComponentsInChildren<Animator>(true);
            foreach (var a in animators)
            {
                if (a != null && a.runtimeAnimatorController != null)
                {
                    return a;
                }
            }
            return null;
        }

        /// <summary>
        /// Убрать невалидные символы из имени для имени spawned GO (Unity naming rules).
        /// </summary>
        private static string SanitizeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Item";
            // Убираем пробелы (могут ломать path queries) и спецсимволы.
            var chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == ' ' || chars[i] == '/' || chars[i] == '\\' || chars[i] == '.')
                {
                    chars[i] = '_';
                }
            }
            return new string(chars);
        }

        // === Public API (для тестов и отладки) ===

        /// <summary>Сколько visual'ов сейчас на персонаже (для UI/debug).</summary>
        public int ActiveVisualCount => _spawnedVisuals.Count;

        /// <summary>Попытка получить первый visual GameObject для слота.</summary>
        public bool TryGetVisual(EquipSlot slot, out GameObject visual)
        {
            visual = null;
            if (_spawnedVisuals.TryGetValue(slot, out var list) && list != null && list.Count > 0)
            {
                visual = list[0];
                return visual != null;
            }
            return false;
        }

        /// <summary>VisualPrefab для слота (или null).</summary>
        public GameObject GetVisualForSlot(EquipSlot slot)
        {
            return TryGetVisual(slot, out var go) ? go : null;
        }

        /// <summary>
        /// Полная перепривязка после смены модели тела: сбрасывает кэш слотов
        /// и заново спавнит визуалы на костях нового скелета.
        /// Вызывается из CharacterCustomisationApplier.ApplyBodyType после смены bodyType.
        /// </summary>
        public void Reapply()
        {
            DestroyAllVisuals();
            _currentItems.Clear();
            if (_clientState != null && _clientState.CurrentSnapshot.HasValue)
            {
                OnEquipmentUpdated(_clientState.CurrentSnapshot.Value);
            }
        }

        /// <summary>
        /// Принудительно переприменить текущий snapshot (для отладки/Editor).
        /// </summary>
        [ContextMenu("DEBUG: Force re-apply current snapshot")]
        public void DebugReapply()
        {
            if (_clientState != null && _clientState.CurrentSnapshot.HasValue)
            {
                OnEquipmentUpdated(_clientState.CurrentSnapshot.Value);
            }
            else if (_logWarnings)
            {
                Debug.LogWarning($"[CharacterEquipmentVisualApplier] No client state / snapshot — nothing to re-apply.", this);
            }
        }
    }
}
