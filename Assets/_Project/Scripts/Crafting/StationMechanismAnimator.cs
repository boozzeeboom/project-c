// T-GT01: драйвер движущихся частей станции без Animator.
// Находит детей с токенами _MECH_/_MACH_ в имени (Blender-объекты не сливаются по материалу
// и сохраняют имена после билдера), гоняет их только в фазе InProgress по реплицированному
// CraftingJobState станции. Сеть не трогаем: каждый клиент считает анимацию локально.
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Crafting
{
    [DisallowMultipleComponent]
    public class StationMechanismAnimator : MonoBehaviour
    {
        private enum MechMode { Rotate, Translate }

        private sealed class MechPart
        {
            public Transform Target;
            public MechMode Mode;
            public Vector3 Axis;
            public Vector3 BasePosition;
            public Quaternion BaseRotation;
        }

        [SerializeField] private CraftingStation _station;

        private readonly List<MechPart> _parts = new List<MechPart>();
        private float _speedFactor;       // 0..1, плавный разгон/торможение
        private float _angleDegrees;      // накопительный угол вращения (§: без скачков на переходах фаз)
        private float _phase;             // фаза возвратно-поступательного хода
        private CraftingJobState _prevState;
        private bool _collected;

        /// <summary>Число найденных движущихся частей (для валидатора/билдера).
        /// На префаб-ассете Awake не вызывается — собираем лениво при первом обращении.</summary>
        public int MechPartCount
        {
            get
            {
                // На префаб-ассете несериализуемые поля (_parts/_collected) могут
                // приехать от сценовой инстанции билдера пустыми при _collected=true.
                if (_parts.Count == 0) CollectParts();
                return _parts.Count;
            }
        }

        private void Awake()
        {
            if (_station == null) _station = GetComponent<CraftingStation>();
            CollectParts();
            _prevState = _station != null ? _station.CurrentState : CraftingJobState.Empty;
        }

        private void CollectParts()
        {
            _collected = true;
            _parts.Clear();
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
            {
                if (t == transform) continue;
                string n = t.name;
                bool isMech = n.Contains("_MECH_");
                bool isMach = n.Contains("_MACH_");
                if (!isMech && !isMach) continue;
                _parts.Add(ParsePart(t, n, isMech));
            }
        }

        // Имя: <CODE>_MECH_<Kind><Axis>_<NN> (RotorZ_01, PistonY_01). Kind без оси — ось по умолчанию.
        private static MechPart ParsePart(Transform t, string objectName, bool isMech)
        {
            string token = isMech ? "_MECH_" : "_MACH_";
            int idx = objectName.IndexOf(token, System.StringComparison.Ordinal);
            string rest = idx >= 0 ? objectName.Substring(idx + token.Length) : objectName;
            int lastUnderscore = rest.LastIndexOf('_');
            string kindAxis = lastUnderscore > 0 ? rest.Substring(0, lastUnderscore) : rest;

            Vector3 axis = Vector3.zero;
            string kind = kindAxis;
            if (kindAxis.Length >= 2)
            {
                char axisChar = char.ToUpperInvariant(kindAxis[kindAxis.Length - 1]);
                if (axisChar == 'X' || axisChar == 'Y' || axisChar == 'Z')
                {
                    kind = kindAxis.Substring(0, kindAxis.Length - 1);
                    axis = axisChar == 'X' ? Vector3.right : axisChar == 'Y' ? Vector3.up : Vector3.forward;
                }
            }

            bool translate = kind.Contains("Piston") || kind.Contains("Rammer") ||
                             kind.Contains("PressArm") || kind.Contains("Slide") || kind.Contains("Plunger");
            if (axis == Vector3.zero) axis = translate ? Vector3.up : Vector3.forward;

            return new MechPart
            {
                Target = t,
                Mode = translate ? MechMode.Translate : MechMode.Rotate,
                Axis = axis,
                BasePosition = t.localPosition,
                BaseRotation = t.localRotation,
            };
        }

        private void LateUpdate()
        {
            if (_station == null || !_station.IsClient) return;
            if (_parts.Count == 0) return;

            var state = _station.CurrentState;
            bool working = state == CraftingJobState.InProgress;
            _speedFactor = Mathf.MoveTowards(_speedFactor, working ? 1f : 0f, Time.deltaTime * 2f);

            if (_speedFactor > 0.001f)
            {
                _angleDegrees += 140f * _speedFactor * Time.deltaTime; // ~2.4 рад/с
                _phase += 3.2f * _speedFactor * Time.deltaTime;
                foreach (var p in _parts)
                {
                    if (p.Mode == MechMode.Rotate)
                        p.Target.localRotation = p.BaseRotation * Quaternion.AngleAxis(_angleDegrees, p.Axis);
                    else
                        p.Target.localPosition = p.BasePosition + p.Axis * (Mathf.Sin(_phase) * 0.12f);
                }
            }
            else if (state == CraftingJobState.Empty || state == CraftingJobState.Buffered)
            {
                // Движение погасло: мягкий возврат к базе и сброс накопителей
                float k = Mathf.Clamp01(Time.deltaTime * 4f);
                foreach (var p in _parts)
                {
                    p.Target.localPosition = Vector3.Lerp(p.Target.localPosition, p.BasePosition, k);
                    p.Target.localRotation = Quaternion.Slerp(p.Target.localRotation, p.BaseRotation, k);
                }
                if (Mathf.Approximately(_angleDegrees, 0f) == false && _parts[0].Mode == MechMode.Rotate)
                {
                    // Сбрасываем после возврата, когда углы визуально легли в базу
                    _angleDegrees = 0f;
                    _phase = 0f;
                }
            }

            _prevState = state;
        }
    }
}
