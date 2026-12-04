// ParomStation.cs — T-PAROM-28 / T-PAROM-32
// Визуал станции парома на точке-якоре: будка/платформа/навес с локальным
// смещением, доворотом и масштабом. Живое превью в редакторе (DontSave).

using UnityEngine;
using Unity.Netcode;

namespace ProjectC.World.Parom
{
    /// <summary>
    /// T-PAROM-28: визуал станции парома, назначаемый на сам якорь ветки.
    /// До этого у ветки был только префаб кабинки; станции оставались пустыми
    /// точками. Компонент вешается на GameObject-якорь (стартовый, промежуточный,
    /// конечный) и задаёт его визуал: будку, платформу, навес, указатель.
    ///
    /// В Play визуал создаётся один раз ребёнком якоря. Якоря лежат под корнем
    /// WorldScene_* → Floating Origin везёт его бесплатно (FO 🟢), как тросы и
    /// кабинку ParomRoute.
    ///
    /// В редакторе тот же расчёт показывает живое превью: объект помечен
    /// HideFlags.DontSave, в сцену и билд не попадает. Двигайте/вращайте якорь
    /// или правьте Local Offset / Yaw Offset / Visual Scale — превью сразу
    /// встаёт туда, где визуал будет в игре. Удобно подгонять будку под
    /// остановившуюся кабинку (предвизуал ParomRoute → «Показать префаб на станциях»).
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public class ParomStation : MonoBehaviour
    {
        /// <summary>Имя временного превью-объекта (в сцену не сохраняется).</summary>
        public const string PreviewObjectName = "__PREVIEW_StationVisual";

        [Header("Визуал станции")]
        [Tooltip("Префаб визуала станции: будка, платформа, навес, указатель. Пусто = станция без визуала.")]
        [SerializeField] private GameObject _visualPrefab;

        [Tooltip("Смещение визуала относительно якоря в его осях (м): X — вбок, Y — вверх, Z — по forward якоря.")]
        [SerializeField] private Vector3 _localOffset;

        [Tooltip("Доворот визуала вокруг Y относительно якоря (°): 0 — смотрит по forward якоря, 180 — навстречу.")]
        [SerializeField] private float _yawOffsetDegrees;

        [Tooltip("Множитель масштаба визуала: 1 — как в префабе.")]
        [Min(0.01f)] [SerializeField] private float _visualScale = 1f;

        [Header("Превью в редакторе")]
        [Tooltip("Показывать визуал прямо в сцене без Play. Объект DontSave: в сцену и билд не попадает.")]
        [SerializeField] private bool _showPreviewInEditor = true;

        private GameObject _runtimeVisual;

        /// <summary>Назначенный префаб визуала (может быть null).</summary>
        public GameObject VisualPrefab => _visualPrefab;

        /// <summary>Есть ли у станции визуал.</summary>
        public bool HasVisual => _visualPrefab != null;

        /// <summary>Показано ли превью в редакторе (для инспектора ветки).</summary>
        public bool PreviewVisibleInEditor => _showPreviewInEditor;

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                EnsureRuntimeVisual();
                return;
            }
#if UNITY_EDITOR
            // T-PAROM-32: создание превью меняет иерархию якоря. В edit-режиме
            // OnEnable может прийти из импорта/инстанцирования — откладываем.
            SchedulePreviewRefresh();
#endif
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                if (_runtimeVisual != null)
                {
                    Destroy(_runtimeVisual);
                    _runtimeVisual = null;
                }
                return;
            }
            RemovePreviewObjects();
        }

        private void OnValidate()
        {
            _visualScale = Mathf.Max(_visualScale, 0.01f);
            if (Application.isPlaying) return;
#if UNITY_EDITOR
            // T-PAROM-32: внутри OnValidate нельзя менять иерархию (InstantiatePrefab /
            // DestroyImmediate шлют OnTransformChildrenChanged, и Unity пишет
            // «SendMessage cannot be called during Awake, CheckConsistency, or OnValidate»).
            // Поэтому превью пересобирается отложенно, после выхода из OnValidate.
            SchedulePreviewRefresh();
#endif
        }

        private void Update()
        {
            if (Application.isPlaying) return;
            if (!_showPreviewInEditor) return;
            UpdatePreviewPose();
        }

        private void OnDestroy()
        {
            if (Application.isPlaying && _runtimeVisual != null)
            {
                Destroy(_runtimeVisual);
                _runtimeVisual = null;
            }
#if UNITY_EDITOR
            else if (!Application.isPlaying)
            {
                // Компонент сняли с якоря — превью не должно остаться в сцене.
                RemovePreviewObjects();
            }
#endif
        }

        // --- Runtime ---

        private void EnsureRuntimeVisual()
        {
            if (_runtimeVisual != null || _visualPrefab == null) return;

            // Станция — чистый визуал. Сетевой префаб тут создал бы неспавненный
            // NetworkObject и сломал бы closed-world/NGO-дисциплину ветки.
            if (_visualPrefab.GetComponentInChildren<NetworkObject>(true) != null)
            {
                Debug.LogError(
                    $"[ParomStation:{name}] визуал станции '{_visualPrefab.name}' содержит NetworkObject. " +
                    "Станция должна быть чистым визуалом — префаб не создан.", this);
                return;
            }

            // Enter Play Mode с выключенным Reload Scene: DontSave-превью переживает
            // вход в Play; убираем его, иначе рядом встанет второй экземпляр.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child != null && child.name == PreviewObjectName)
                    Destroy(child.gameObject);
            }

            GameObject inst = Instantiate(_visualPrefab, transform, false);
            inst.name = _visualPrefab.name + "_Station";
            ApplyConfiguredPose(inst.transform);
            _runtimeVisual = inst;
        }

        /// <summary>
        /// Поза визуала относительно якоря. Базовая поза берётся из корня префаба
        /// (у FBX она бывает не нулевой), поверх неё — Local Offset / Yaw / Scale.
        /// Один и тот же расчёт у рантайм-инстанса и у превью: что видно в
        /// редакторе, то и в игре.
        /// </summary>
        private void GetConfiguredPose(out Vector3 localPosition, out Quaternion localRotation, out Vector3 localScale)
        {
            Transform src = _visualPrefab != null ? _visualPrefab.transform : null;
            Vector3 basePos = src != null ? src.localPosition : Vector3.zero;
            Quaternion baseRot = src != null ? src.localRotation : Quaternion.identity;
            Vector3 baseScale = src != null ? src.localScale : Vector3.one;

            // Yaw — вокруг вертикали якоря (ось Y трансформа-родителя), поэтому
            // доворот идёт СЛЕВА от базового поворота префаба. Если умножить
            // справа (baseRot * yaw), у префабов с осью FBX (корень повёрнут на
            // −90° по X) доворот уходит в крен — станция валится на бок.
            Quaternion yawRotation = Quaternion.Euler(0f, _yawOffsetDegrees, 0f);
            localPosition = yawRotation * basePos + _localOffset;
            localRotation = yawRotation * baseRot;
            localScale = baseScale * Mathf.Max(_visualScale, 0.01f);
        }

        private void ApplyConfiguredPose(Transform visual)
        {
            GetConfiguredPose(out Vector3 pos, out Quaternion rot, out Vector3 scale);
            visual.localPosition = pos;
            visual.localRotation = rot;
            visual.localScale = scale;
        }

#if UNITY_EDITOR
        // --- Превью в редакторе ---
        private GameObject _warnedNetworkedPrefab;
        private bool _previewRefreshScheduled;
        private bool _previewBusy;

        /// <summary>
        /// T-PAROM-32: отложенный пересчёт превью. Вызывается из OnValidate/OnEnable,
        /// где менять иерархию нельзя; повторные запросы в одном кадре схлопываются.
        /// </summary>
        private void SchedulePreviewRefresh()
        {
            if (_previewRefreshScheduled) return;
            _previewRefreshScheduled = true;
            UnityEditor.EditorApplication.delayCall += DelayedPreviewRefresh;
        }

        private void DelayedPreviewRefresh()
        {
            UnityEditor.EditorApplication.delayCall -= DelayedPreviewRefresh;
            _previewRefreshScheduled = false;
            if (this == null || Application.isPlaying) return;
            EnsurePreview(false);
        }

        /// <summary>Пересоздать превью (кнопка инспектора / меню).</summary>
        [ContextMenu("Превью: пересоздать")]
        public void RebuildPreview()
        {
            if (Application.isPlaying) return;
            EnsurePreview(true);
        }

        /// <summary>Убрать превью из сцены (кнопка инспектора / меню).</summary>
        [ContextMenu("Превью: убрать")]
        public void ClearPreview()
        {
            if (Application.isPlaying) return;
            RemovePreviewObjects();
        }

        /// <summary>Включить/выключить превью из инспектора ветки (T-PAROM-28).</summary>
        public void SetPreviewVisible(bool visible)
        {
            if (Application.isPlaying) return;
            _showPreviewInEditor = visible;
            if (visible) EnsurePreview(false);
            else RemovePreviewObjects();
        }

        private void EnsurePreview(bool forceRebuild)
        {
            // Защита от рекурсии: InstantiatePrefab/DestroyImmediate ниже могут
            // дёрнуть OnValidate на дочерних компонентах превью.
            if (_previewBusy) return;

            if (_visualPrefab == null || !_showPreviewInEditor)
            {
                RemovePreviewObjects();
                return;
            }

            // Сетевой префаб не превьюим и не спавним: его NetworkObject попал бы
            // в обход closed-world каталога / NGO-спавна.
            if (_visualPrefab.GetComponentInChildren<NetworkObject>(true) != null)
            {
                RemovePreviewObjects();
                if (_warnedNetworkedPrefab != _visualPrefab)
                {
                    _warnedNetworkedPrefab = _visualPrefab;
                    Debug.LogWarning(
                        $"[ParomStation:{name}] префаб '{_visualPrefab.name}' содержит NetworkObject — " +
                        "превью и рантайм-визуал станции не создаются.", this);
                }
                return;
            }

            _previewBusy = true;
            try
            {
                Transform existing = transform.Find(PreviewObjectName);
                if (existing != null)
                {
                    GameObject source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(existing.gameObject);
                    bool sameSource = source == _visualPrefab;
                    if (!forceRebuild && sameSource)
                    {
                        UpdatePreviewPose(existing);
                        return;
                    }
                    DestroyImmediate(existing.gameObject);
                }

                GameObject inst = CreateEditorInstance();
                if (inst == null) return;
                inst.name = PreviewObjectName;
                SetHideFlagsRecursive(inst, HideFlags.DontSave);
                DisableColliders(inst);
                ApplyConfiguredPose(inst.transform);
            }
            finally
            {
                _previewBusy = false;
            }
        }

        private GameObject CreateEditorInstance()
        {
            if (UnityEditor.PrefabUtility.IsPartOfPrefabAsset(_visualPrefab))
                return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(_visualPrefab, transform);
            // Не префаб-ассет (например, объект из сцены) — обычная копия, тоже DontSave.
            return Instantiate(_visualPrefab, transform, false);
        }

        private void UpdatePreviewPose()
        {
            Transform preview = transform.Find(PreviewObjectName);
            if (preview == null) return;
            UpdatePreviewPose(preview);
        }

        private void UpdatePreviewPose(Transform preview)
        {
            GetConfiguredPose(out Vector3 pos, out Quaternion rot, out Vector3 scale);
            bool changed = (preview.localPosition - pos).sqrMagnitude > 0.0000001f
                || Quaternion.Angle(preview.localRotation, rot) > 0.01f
                || (preview.localScale - scale).sqrMagnitude > 0.0000001f;
            if (!changed) return;

            preview.localPosition = pos;
            preview.localRotation = rot;
            preview.localScale = scale;
        }

        private void RemovePreviewObjects()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child != null && child.name == PreviewObjectName)
                    DestroyImmediate(child.gameObject);
            }
        }

        private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
        {
            Transform[] all = go.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++) all[i].gameObject.hideFlags = flags;
        }

        private static void DisableColliders(GameObject go)
        {
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
        }
#endif
#if UNITY_EDITOR
        private void Reset()
        {
            // Превью включено по умолчанию: сразу видно, что назначено.
            _showPreviewInEditor = true;
        }
#endif
    }
}
