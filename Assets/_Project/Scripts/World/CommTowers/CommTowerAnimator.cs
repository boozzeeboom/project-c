// CommTowerAnimator.cs (T-COMMT10) — вращение подвижных узлов башни.
// Каждый узел (радар, тарелка, вентилятор, анемометр, антенный крест) — отдельный
// объект из FBX с пивотом на оси. Скрипт крутит их локально, без Animator и без
// AnimatorController: на десятках башен это дешевле, чем по Animator на префаб.
// Дальше animateDistance вращение останавливается — экономия Update-стоимости.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerAnimator : MonoBehaviour
    {
        public enum SpinAxis { Up = 0, Right = 1, Forward = 2 }

        [Serializable]
        public sealed class SpinUnit
        {
            [Tooltip("Меш вращающейся детали. Ориджин должен быть на оси (из Blender).")]
            public Transform target;

            [Tooltip("Ось вращения в пространстве корня префаба.")]
            public SpinAxis axis = SpinAxis.Up;

            [Tooltip("Обороты в минуту. Отрицательное значение — обратное вращение.")]
            public float rpm = 8f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние детали не были синхронными.")]
            [Range(0f, 1f)] public float phase;
        }

        [Header("Узлы")]
        [SerializeField] private List<SpinUnit> _spinners = new List<SpinUnit>();

        [Header("Работа")]
        [SerializeField] private bool _running = true;
        [Tooltip("Дальше этой дистанции до камеры вращение останавливается, м.")]
        [Min(50f)] [SerializeField] private float _animateDistance = 1600f;
        [Tooltip("Как часто проверяется камера, с.")]
        [Range(0.1f, 2f)] [SerializeField] private float _cameraPollInterval = 0.5f;

        private Quaternion[] _baseRotations;
        private Vector3[] _axes;
        private float[] _angles;
        private Camera _camera;
        private float _poll;
        private bool _near = true;

        public bool Running
        {
            get => _running;
            set => _running = value;
        }

        public int SpinnerCount => _spinners != null ? _spinners.Count : 0;
        public IReadOnlyList<SpinUnit> Spinners => _spinners;

        private void Awake()
        {
            int count = _spinners != null ? _spinners.Count : 0;
            _baseRotations = new Quaternion[count];
            _axes = new Vector3[count];
            _angles = new float[count];

            for (int i = 0; i < count; i++)
            {
                SpinUnit unit = _spinners[i];
                if (unit == null || unit.target == null) continue;
                _baseRotations[i] = unit.target.localRotation;
                _axes[i] = ResolveAxis(unit.target, unit.axis);
                _angles[i] = Mathf.Repeat(unit.phase * 360f, 360f);
            }
        }

        private void Update()
        {
            if (!_running) return;

            _poll -= Time.deltaTime;
            if (_poll <= 0f)
            {
                _poll = _cameraPollInterval;
                _near = IsCameraNear();
            }
            if (!_near) return;

            float dt = Time.deltaTime;
            for (int i = 0; i < _spinners.Count; i++)
            {
                SpinUnit unit = _spinners[i];
                if (unit == null || unit.target == null) continue;
                _angles[i] = Mathf.Repeat(_angles[i] + unit.rpm * 6f * dt, 360f);
                // Ось задана в пространстве родителя: поворот мира применяем ДО
                // базовой позы меша (FBX приносит -90° X на объектах).
                unit.target.localRotation = Quaternion.AngleAxis(_angles[i], _axes[i]) *
                                            _baseRotations[i];
            }
        }

        private Vector3 ResolveAxis(Transform target, SpinAxis axis)
        {
            Vector3 rootAxis = axis == SpinAxis.Up ? Vector3.up :
                               axis == SpinAxis.Right ? Vector3.right : Vector3.forward;
            Vector3 worldAxis = transform.TransformDirection(rootAxis);
            Transform parent = target.parent != null ? target.parent : transform;
            return parent.InverseTransformDirection(worldAxis).normalized;
        }

        private bool IsCameraNear()
        {
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null)
            {
                Camera[] cameras = Camera.allCameras;
                for (int i = 0; i < cameras.Length; i++)
                {
                    if (cameras[i] != null && cameras[i].isActiveAndEnabled)
                    {
                        _camera = cameras[i];
                        break;
                    }
                }
            }
            if (_camera == null) return true;

            float sqr = (_camera.transform.position - transform.position).sqrMagnitude;
            return sqr <= _animateDistance * _animateDistance;
        }

        /// <summary>Сборщик префаба: привязывает узлы, найденные в FBX.</summary>
        public void Bind(List<SpinUnit> spinners)
        {
            _spinners = spinners ?? new List<SpinUnit>();
        }
    }
}
