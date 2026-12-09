// Project C: дистанционный куллинг мелких деталей мира (T-LOD01, ревизия T-LOD01b)
//
// Хостер: скрытый DontDestroyOnLoad-объект ViewDistanceRuntime (создаёт ViewDistanceApplier).
//
// Что изменилось против первой версии:
//   • RuinsValleys — это 496 ПРЯМЫХ детей (отдельных обломков), а не 60 хамлетов,
//     поэтому группировка по детям корня давала 496 групп по одному рендереру.
//     Теперь детали кластеризуются в чанки по сетке chunkSize и переключаются целиком.
//   • Дальние чанки больше не висят в графе сцены: SetActive(false) на GameObject,
//     а не Renderer.enabled. Из списка рендеринг-кандидатов они уходят полностью.
//   • Корень ищется GameObject.Find (дешёвый поиск по имени), с backoff до 8 с;
//     первая версия каждые 0.5 с делала FindObjectsByType по всей сцене и
//     крутила это вечно в Bootstrap/меню, где RuinsValleys нет (теперь backoff до 2 с).
//   • Дистанция считается до AABB чанка, а не до пивота: крупный чанк не гаснет,
//     когда игрок стоит у его края.
//   • Пока камера стоит на месте и пресет дальности не менялся — проверка не идёт.
//
// Позиции читаются живьём каждый чек; мировых Vector3 между кадрами не хранится.

using System.Collections.Generic;
using ProjectC.Core;
using UnityEngine;

namespace ProjectC.World
{
    public class DetailDistanceCuller : MonoBehaviour
    {
        [Header("Дальность прорисовки (T-LOD01)")]
        [Tooltip("Корень деталей. Пусто = авто-поиск по имени (сцена может ещё грузиться).")]
        [SerializeField] private Transform detailRoot;

        [Tooltip("Имя корня для авто-поиска.")]
        [SerializeField] private string detailRootName = "RuinsValleys";

        [Tooltip("Интервал перепроверки (с), как updateInterval у WorldStreamingManager.")]
        [SerializeField] private float checkInterval = 0.5f;

        [Header("Чанки")]
        [Tooltip("Шаг сетки кластеризации деталей, м. Один чанк переключается целиком.")]
        [Min(50f)] [SerializeField] private float chunkSize = 300f;

        [Tooltip("Сколько метров должна проехать камера, чтобы пересчитать дистанции.")]
        [Min(2f)] [SerializeField] private float moveThreshold = 20f;

        [Tooltip("Принудительный пересчёт при простое, с (смена пресета и т.п.).")]
        [Min(1f)] [SerializeField] private float idleInterval = 5f;

        [Tooltip("Писать в консоль сводку построения чанков.")]
        [SerializeField] private bool logOnBuild = true;

        private sealed class Chunk
        {
            // Центр в ЛОКАЛЬНЫХ координатах корня: FO-ребейз двигает корень, и
            // закэшированные мировые bounds устарели бы. Размер от сдвига не зависит.
            public Vector3 localCenter;
            public Vector3 size;
            public GameObject[] pieces;
            public bool culled;
        }

        private readonly List<Chunk> _chunks = new List<Chunk>();

        private Transform _root;
        private int _detailMask;
        private bool _built;
        // T-PERF55: инкрементная сборка срезами по кадрам (первый тик стоил 46 мс).
        private bool _building;
        private Renderer[] _buildRenderers;
        private Dictionary<Transform, Bounds> _buildPieces;
        private int _buildIndex;
        private float _timer;
        private float _retryDelay = 0.5f;
        private float _nextRetry;
        private float _nextIdleCheck;
        private float _lastCullDistance = -1f;
        private Vector3 _lastCameraPos;
        private bool _hasCameraPos;

        // T-CULL01/Stage 0: камера-фокус и момент следующего пере-поиска. Camera.main не используется.
        private Camera _focusCamera;
        private float _nextFocusSearch;

        private void OnEnable()
        {
            // Та же сцена и живые чанки — состояние валидно, перестраивать нечего
            // (у выключенных деталей bounds читать нельзя).
            if (_root != null) return;
            _built = false;
            _building = false;
            _buildRenderers = null;
            _buildPieces = null;
            _buildIndex = 0;
            _chunks.Clear();
            _retryDelay = 0.5f;
            _nextRetry = 0f;
        }

        private void Update()
        {
            // T-PERF55: пока идёт сборка — срезы каждый кадр (мимо checkInterval), иначе деталям
            // пришлось бы ждать 0.5 с между срезами; после сборки — прежний ритм.
            if (_building)
            {
                BuildStep();
                if (!_built) return;
            }
            else
            {
                _timer += Time.deltaTime;
                if (_timer < checkInterval) return;
                _timer = 0f;

                if (!_built)
                {
                    if (Time.unscaledTime < _nextRetry) return;
                    if (!TryStartBuild()) return;
                    BuildStep();
                    if (!_built) return;
                }
                else if (_root == null)
                {
                    // Сцена выгрузилась — следующий мир даст новый корень.
                    _built = false;
                    _chunks.Clear();
                    return;
                }
            }

            Check();
        }

        // ============================================================
        // Построение
        // ============================================================

        private bool TryStartBuild()
        {
            Transform root = detailRoot;
            if (root == null)
            {
                GameObject found = GameObject.Find(detailRootName);
                if (found != null) root = found.transform;
            }

            if (root == null)
            {
                // Мир ещё не загружен (Bootstrap/меню) — не долбим сцену каждые 0.5 с.
                // Потолок 2 с: GameObject.Find дешёвый, а ждать руин 8 с после
                // загрузки мира нельзя — всё это время они рисуются целиком.
                _retryDelay = Mathf.Min(_retryDelay * 2f, 2f);
                _nextRetry = Time.unscaledTime + _retryDelay;
                return false;
            }

            // T-PERF55: только старт массивов здесь; перебор рендереров — срезами в BuildStep.
            _root = root;
            _buildRenderers = root.GetComponentsInChildren<Renderer>(true);
            _buildPieces = new Dictionary<Transform, Bounds>(512);
            _buildIndex = 0;
            _building = true;
            return true;
        }

        /// <summary>
        /// Собирает «куски» (верхний объект под корнем, у которого есть рендереры)
        /// и раскладывает их по чанкам сетки. Переключение идёт по верхнему объекту,
        /// поэтому вложенные дети гаснут вместе с ним.
        /// T-PERF55: перебор рендереров — срезами по кадрам (BuildStep), раскладка по чанкам
        /// в FinishBuild; первый полный проход стоил 46 мс одним кадром (захват 17:40, f10).
        /// </summary>
        private const int BuildBatchRenderers = 1500;

        private void BuildStep()
        {
            Renderer[] renderers = _buildRenderers;
            Transform root = _root;
            int end = Mathf.Min(_buildIndex + BuildBatchRenderers, renderers.Length);
            for (int i = _buildIndex; i < end; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                Transform piece = r.transform;
                while (piece.parent != null && piece.parent != root)
                    piece = piece.parent;
                if (piece.parent != root) continue; // не под нашим корнем

                Bounds b = BoundsOf(r);
                if (_buildPieces.TryGetValue(piece, out Bounds acc))
                {
                    acc.Encapsulate(b);
                    _buildPieces[piece] = acc;
                }
                else
                {
                    _buildPieces.Add(piece, b);
                }
            }
            _buildIndex = end;
            if (_buildIndex < renderers.Length) return;
            FinishBuild();
        }

        private void FinishBuild()
        {
            var pieces = _buildPieces;
            _building = false;
            _buildRenderers = null;
            _buildPieces = null;
            _built = true;
            _retryDelay = 0.5f;
            _nextRetry = 0f;
            Transform root = _root;
            _chunks.Clear();

            if (pieces.Count == 0) return;

            // Чанк = ячейка сетки chunkSize по XZ, ключ упакован в long.
            var buckets = new Dictionary<long, Chunk>(pieces.Count);
            float inv = 1f / Mathf.Max(1f, chunkSize);

            foreach (KeyValuePair<Transform, Bounds> pair in pieces)
            {
                Bounds b = pair.Value;
                int cx = Mathf.FloorToInt(b.center.x * inv);
                int cz = Mathf.FloorToInt(b.center.z * inv);
                long key = ((long)cx << 32) ^ (uint)cz;

                if (!buckets.TryGetValue(key, out Chunk chunk))
                {
                    chunk = new Chunk { localCenter = b.center, size = b.size, culled = false };
                    buckets.Add(key, chunk);
                }
                else
                {
                    Bounds merged = new Bounds(chunk.localCenter, chunk.size);
                    merged.Encapsulate(b);
                    chunk.localCenter = merged.center;
                    chunk.size = merged.size;
                }
                Append(ref chunk.pieces, pair.Key.gameObject);
            }

            foreach (Chunk c in buckets.Values) _chunks.Add(c);

            // Мировые центры → локальные координаты корня (FO-safe).
            for (int i = 0; i < _chunks.Count; i++)
            {
                Chunk c = _chunks[i];
                c.localCenter = root.InverseTransformPoint(c.localCenter);
            }

            _detailMask = 0;
            foreach (Chunk c in _chunks)
            {
                GameObject[] parts = c.pieces;
                for (int p = 0; p < parts.Length; p++)
                {
                    if (parts[p] != null) _detailMask |= 1 << parts[p].layer;
                }
            }

            if (logOnBuild)
            {
                Debug.Log($"[RuinsCull] {root.name}: деталей {pieces.Count}, " +
                          $"чанков {_chunks.Count} (сетка {chunkSize:0} м).");
            }
        }

        private static void Append(ref GameObject[] array, GameObject item)
        {
            int n = array != null ? array.Length : 0;
            var next = new GameObject[n + 1];
            for (int i = 0; i < n; i++) next[i] = array[i];
            next[n] = item;
            array = next;
        }

        /// <summary>
        /// Габарит рендерера в мире через localBounds и матрицу. Не читает
        /// Renderer.bounds: тот у выключенных объектов может быть невалиден,
        /// а строить куллер надо и до первого включения.
        /// </summary>
        private static Bounds BoundsOf(Renderer r)
        {
            Bounds local = r.localBounds;
            Matrix4x4 m = r.localToWorldMatrix;
            Vector3 center = m.MultiplyPoint3x4(local.center);
            Vector3 scale = m.lossyScale;
            Vector3 size = new Vector3(
                local.size.x * Mathf.Abs(scale.x),
                local.size.y * Mathf.Abs(scale.y),
                local.size.z * Mathf.Abs(scale.z));
            return new Bounds(center, size);
        }

        // ============================================================
        // Куллинг
        // ============================================================

        private void Check()
        {
            Camera cam = ResolveFocusCamera();
            if (cam == null) return;

            float cullDist = ViewDistanceApplier.GetPreset(SettingsManager.ViewDistance).detailCullDistance;
            // 0 — куллинг выключен пресетом: показываем всё, а не оставляем выключенное.
            if (cullDist <= 0f) cullDist = float.MaxValue;

            Vector3 camPos = cam.transform.position;
            bool moved = !_hasCameraPos ||
                         (camPos - _lastCameraPos).sqrMagnitude > moveThreshold * moveThreshold;
            bool presetChanged = !Mathf.Approximately(cullDist, _lastCullDistance);
            bool idleExpired = Time.unscaledTime >= _nextIdleCheck;
            if (!moved && !presetChanged && !idleExpired) return;

            _lastCameraPos = camPos;
            _hasCameraPos = true;
            _lastCullDistance = cullDist;
            _nextIdleCheck = Time.unscaledTime + idleInterval;

            float cullSqr = cullDist * cullDist;
            float unCull = cullDist * 0.9f;
            float unCullSqr = unCull * unCull;

            for (int i = 0; i < _chunks.Count; i++)
            {
                Chunk chunk = _chunks[i];
                float sqr = SqrDistanceToBounds(camPos, ChunkBounds(chunk));
                bool wantCulled = chunk.culled ? sqr > unCullSqr : sqr > cullSqr;
                if (wantCulled == chunk.culled) continue;

                chunk.culled = wantCulled;
                bool visible = !wantCulled;
                GameObject[] parts = chunk.pieces;
                for (int p = 0; p < parts.Length; p++)
                {
                    GameObject go = parts[p];
                    if (go != null && go.activeSelf != visible) go.SetActive(visible);
                }
            }
        }

        /// <summary>Мировые bounds чанка на текущий момент (после ребейза — новые).</summary>
        private Bounds ChunkBounds(Chunk chunk)
        {
            Vector3 center = _root != null
                ? _root.TransformPoint(chunk.localCenter)
                : chunk.localCenter;
            return new Bounds(center, chunk.size);
        }

        /// <summary>Квадрат расстояния от точки до AABB: 0, если точка внутри.</summary>
        private static float SqrDistanceToBounds(Vector3 point, Bounds bounds)
        {
            Vector3 d = point - bounds.ClosestPoint(point);
            return d.sqrMagnitude;
        }

        /// <summary>
        /// T-CULL01/Stage 0: точка отсчёта дистанции куллинга.
        /// Camera.main здесь не годится: тег MainCamera есть и у статичной камеры BootstrapScene
        /// (она в 240 км от города), и у геймплейного рига — Camera.main возвращает статичную,
        /// поэтому дистанции считались не от игрока и руины выключались целиком.
        /// Берём активную камеру, ближайшую к самим чанкам деталей (тот же приём, что
        /// PrimumLightPool.FindFocusCamera). Поиск не чаще раза в секунду.
        /// </summary>
        private Camera ResolveFocusCamera()
        {
            if (_focusCamera != null && _focusCamera.isActiveAndEnabled && Time.unscaledTime < _nextFocusSearch)
                return _focusCamera;

            _focusCamera = FindFocusCamera();
            _nextFocusSearch = Time.unscaledTime + 1f;
            return _focusCamera;
        }

        /// <summary>Активная камера, у которой ближайший чанк деталей ближе всех остальных камер.</summary>
        private Camera FindFocusCamera()
        {
            if (_chunks.Count == 0) return null;

            // Камера должна вообще рисовать слои деталей: меню-камера AtmosphereCamera
            // (cullingMask = слой PCMM_Atmosphere, far 10) не рендерит руины.
            int detailMask = _detailMask;
            if (detailMask == 0) return null;

            Camera[] cams = Camera.allCameras;
            Camera best = null;
            float bestNearestSqr = float.MaxValue;

            for (int c = 0; c < cams.Length; c++)
            {
                Camera cam = cams[c];
                if (cam == null || !cam.isActiveAndEnabled) continue;
                if (cam.targetTexture != null) continue; // RT-камеры не рисуют мир в Game View
                if ((cam.cullingMask & detailMask) == 0) continue;
                Vector3 camPos = cam.transform.position;

                float nearestSqr = float.MaxValue;
                for (int g = 0; g < _chunks.Count; g++)
                {
                    float d = SqrDistanceToBounds(camPos, ChunkBounds(_chunks[g]));
                    if (d < nearestSqr) nearestSqr = d;
                }

                if (nearestSqr < bestNearestSqr)
                {
                    bestNearestSqr = nearestSqr;
                    best = cam;
                }
            }

            return best;
        }
    }
}
