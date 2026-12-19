using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Wires
{
    public enum CableKind
    {
        Rope = 0,
        Cable = 1,
        Wire = 2
    }

    /// <summary>Точка крепления. Хранится в локальном пространстве сети.</summary>
    [System.Serializable]
    public struct CableAnchor
    {
        public Vector3 Position;
        [Tooltip("Нормаль поверхности в точке крепления (локально).")]
        public Vector3 Normal;
    }

    /// <summary>Пролёт между двумя точками. Отрицательные Sag/Thickness = «из профиля».</summary>
    [System.Serializable]
    public struct CableRun
    {
        public int From;
        public int To;
        public CableKind Kind;
        public float Sag;
        public float Thickness;
        public int Bundle;
        public uint Seed;
        [Tooltip("Скрутка пучка, витков на метр; ≤0 = из профиля.")]
        public float Twist;
    }

    /// <summary>
    /// Сеть тросов: один объект на район / корабль. Внутри — якоря и пролёты,
    /// точки правятся кистью в Scene View (Cable Studio), а не пустышками.
    /// Всё хранится в ЛОКАЛЬНОМ пространстве: Floating Origin двигает корень,
    /// и тросы едут вместе с миром без каких-либо хуков.
    /// Геометрия чисто визуальная: ни коллайдеров, ни Rigidbody. T-WIRE01.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CableWireSparks))]
    [AddComponentMenu("ProjectC/Wires/Cable Network")]
    public sealed class CableNetwork : MonoBehaviour
    {
        public const string ChunkPrefix = "WIRE_CHUNK_";
        public const int KindCount = 3;

        [Header("Данные (правятся в Cable Studio)")]
        [SerializeField] private List<CableAnchor> _anchors = new List<CableAnchor>();
        [SerializeField] private List<CableRun> _runs = new List<CableRun>();

        [Header("Профили по типу")]
        [SerializeField] private CableProfile[] _profiles = new CableProfile[KindCount];

        [Header("Сборка")]
        [Tooltip("Размер чанка в метрах. 0 = один меш на всю сеть. Рабочий диапазон 150–250 м.")]
        [SerializeField] private float _cellSize = 200f;

        [SerializeField, HideInInspector] private string _assetKey = string.Empty;

        public IReadOnlyList<CableAnchor> Anchors => _anchors;
        public IReadOnlyList<CableRun> Runs => _runs;
        public int AnchorCount => _anchors.Count;
        public int RunCount => _runs.Count;
        public CableProfile[] Profiles => _profiles;

        public float CellSize
        {
            get => _cellSize;
            set => _cellSize = Mathf.Max(0f, value);
        }

        /// <summary>Стабильный суффикс для папки сгенерированных мешей: две сети с одинаковым именем не конфликтуют.</summary>
        public string AssetKey
        {
            get
            {
                if (string.IsNullOrEmpty(_assetKey))
                    _assetKey = System.Guid.NewGuid().ToString("N").Substring(0, 8);

                return _assetKey;
            }
        }

        // ============================================================
        // Якоря
        // ============================================================

        public CableAnchor GetAnchor(int index) => _anchors[index];

        public void SetAnchor(int index, CableAnchor anchor)
        {
            if (index < 0 || index >= _anchors.Count) return;
            _anchors[index] = anchor;
        }

        public int AddAnchor(CableAnchor anchor)
        {
            if (anchor.Normal.sqrMagnitude < 1e-6f)
                anchor.Normal = Vector3.up;

            _anchors.Add(anchor);
            return _anchors.Count - 1;
        }

        public int AddAnchor(Vector3 worldPosition, Vector3 worldNormal)
        {
            Transform t = transform;
            return AddAnchor(new CableAnchor
            {
                Position = t.InverseTransformPoint(worldPosition),
                Normal = t.InverseTransformDirection(worldNormal).normalized
            });
        }

        public void RemoveAnchor(int index)
        {
            if (index < 0 || index >= _anchors.Count) return;

            _anchors.RemoveAt(index);

            var kept = new List<CableRun>(_runs.Count);
            for (int i = 0; i < _runs.Count; i++)
            {
                CableRun run = _runs[i];
                if (run.From == index || run.To == index) continue;
                if (run.From > index) run.From--;
                if (run.To > index) run.To--;
                kept.Add(run);
            }

            _runs = kept;
        }

        // ============================================================
        // Пролёты
        // ============================================================

        public CableRun GetRun(int index) => _runs[index];

        public bool HasRun(int a, int b)
        {
            for (int i = 0; i < _runs.Count; i++)
            {
                CableRun run = _runs[i];
                if ((run.From == a && run.To == b) || (run.From == b && run.To == a))
                    return true;
            }

            return false;
        }

        public int Degree(int anchorIndex)
        {
            int degree = 0;
            for (int i = 0; i < _runs.Count; i++)
            {
                if (_runs[i].From == anchorIndex || _runs[i].To == anchorIndex)
                    degree++;
            }

            return degree;
        }

        public bool AddRun(int from, int to, CableKind kind,
            float sag = -1f, float thickness = -1f, int bundle = 0, uint seed = 0, float twist = -1f)
        {
            if (from == to) return false;
            if (from < 0 || to < 0 || from >= _anchors.Count || to >= _anchors.Count) return false;
            if (HasRun(from, to)) return false;

            _runs.Add(new CableRun
            {
                From = from,
                To = to,
                Kind = kind,
                Sag = sag,
                Thickness = thickness,
                Bundle = bundle,
                Seed = seed != 0 ? seed : HashEdge(from, to),
                Twist = twist
            });
            return true;
        }

        public void ClearRuns() => _runs.Clear();

        public bool SetRunOverrides(int index, float sag, float thickness, int bundle, float twist)
        {
            if (index < 0 || index >= _runs.Count) return false;

            CableRun run = _runs[index];
            if (Mathf.Approximately(run.Sag, sag) &&
                Mathf.Approximately(run.Thickness, thickness) &&
                run.Bundle == bundle &&
                Mathf.Approximately(run.Twist, twist))
                return false;

            run.Sag = sag;
            run.Thickness = thickness;
            run.Bundle = bundle;
            run.Twist = twist;
            _runs[index] = run;
            return true;
        }

        public bool RemoveRun(int index)
        {
            if (index < 0 || index >= _runs.Count) return false;
            _runs.RemoveAt(index);
            return true;
        }

        public void ClearAll()
        {
            _anchors.Clear();
            _runs.Clear();
        }

        // ============================================================
        // Профили
        // ============================================================

        public CableProfile GetProfile(CableKind kind)
        {
            int index = (int)kind;
            if (_profiles == null || index < 0 || index >= _profiles.Length) return null;
            return _profiles[index];
        }

        public void SetProfile(CableKind kind, CableProfile profile)
        {
            EnsureProfileSlots();
            int index = (int)kind;
            if (index >= 0 && index < _profiles.Length)
                _profiles[index] = profile;
        }

        public void EnsureProfileSlots()
        {
            if (_profiles != null && _profiles.Length == KindCount) return;

            var resized = new CableProfile[KindCount];
            if (_profiles != null)
            {
                for (int i = 0; i < _profiles.Length && i < KindCount; i++)
                    resized[i] = _profiles[i];
            }

            _profiles = resized;
        }

        // ============================================================
        // Утилиты
        // ============================================================

        private void Awake()
        {
            // Эффекты искр добавляются сами: для сетей, созданных до их появления,
            // и для сборок, где компонент не успели сохранить в сцену.
            if (!TryGetComponent(out CableWireSparks _))
                gameObject.AddComponent<CableWireSparks>();
        }

        public Vector3 AnchorWorldPosition(int index) => transform.TransformPoint(_anchors[index].Position);

        /// <summary>Корень не должен быть повёрнут/масштабирован: меши строятся в его локальных координатах.</summary>
        public bool IsTransformValid(out string error)
        {
            error = null;
            Transform t = transform;

            float angle = Quaternion.Angle(t.rotation, Quaternion.identity);
            if (angle > 0.05f)
            {
                error = "Поворот сети должен быть 0 (меши строятся в локальных координатах).";
                return false;
            }

            Vector3 scale = t.lossyScale;
            if (Mathf.Abs(scale.x - 1f) > 1e-3f || Mathf.Abs(scale.y - 1f) > 1e-3f || Mathf.Abs(scale.z - 1f) > 1e-3f)
            {
                error = "Масштаб сети должен быть 1 (1,1,1).";
                return false;
            }

            return true;
        }

        public int FindNearestAnchor(Vector3 localPosition, float maxDistance)
        {
            int best = -1;
            float bestSqr = maxDistance * maxDistance;
            for (int i = 0; i < _anchors.Count; i++)
            {
                float sqr = (_anchors[i].Position - localPosition).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }

            return best;
        }

        private static uint HashEdge(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return h == 0u ? 1u : h;
            }
        }

        private void OnValidate()
        {
            _cellSize = Mathf.Max(0f, _cellSize);
            EnsureProfileSlots();

            if (_runs == null) return;
            for (int i = 0; i < _runs.Count; i++)
            {
                CableRun run = _runs[i];
                run.From = Mathf.Clamp(run.From, 0, Mathf.Max(0, _anchors.Count - 1));
                run.To = Mathf.Clamp(run.To, 0, Mathf.Max(0, _anchors.Count - 1));
                _runs[i] = run;
            }
        }
    }
}
