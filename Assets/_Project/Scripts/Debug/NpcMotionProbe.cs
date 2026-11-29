using System.Collections.Generic;
using System.Text;
using ProjectC.AI;
using ProjectC.Core;
using ProjectC.World.NpcPrimum;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectC.DebugTools
{
    /// <summary>
    /// T-JITTER-NPC (временный зонд). Отвечает на один вопрос: что именно дёргается у NPC.
    /// Меряет только видимых (рядом с игровой камерой) и разделяет:
    ///   ROOT — смещение корня в мире (NavMeshAgent/FO),
    ///   BONE — смещение кости в ЛОКАЛЬНЫХ координатах корня (скелет/скиннинг),
    ///   VIS  — Visual.localPosition (выравнивание по земле),
    ///   REND/ANIM — переключение LOD,
    ///   кадры — длительность кадра (рывки).
    /// Пишет только аномалии и итог. Кадр FO-сдвига пропускается.
    /// </summary>
    public sealed class NpcMotionProbe : MonoBehaviour
    {
        private const float SampleSeconds = 30f;
        private const float NearRadius = 40f;
        private const int MaxTargets = 8;
        private const float IdleVelocity = 0.05f;
        private const float RootThreshold = 0.002f;    // 2 мм/кадр
        private const float BoneThreshold = 0.003f;    // 3 мм/кадр локально
        private const float HitchMs = 34f;
        private const int MaxEvents = 120;

        private static readonly int AnimSpeedParam = Animator.StringToHash("Speed");

        private sealed class Target
        {
            public string label;
            public Transform root;
            public NavMeshAgent agent;
            public Animator animator;
            public Transform head;
            public Transform visual;
            public Renderer bodyRenderer;
            public bool primed;
            public Vector3 prevRoot;
            public Quaternion prevRot;
            public Vector3 prevHeadLocal;
            public Vector3 prevVisual;
            public int rootMaxMm, boneMaxMm, rotMaxDegX100, animToggles, rendToggles;
            public int speedCrossings, stateFlips;
            public float prevSpeed = -1f;
            public int lastStateHash = int.MinValue;
            public int lastAnimator = -1;
            public int lastRenderer = -1;
        }

        private readonly List<Target> _targets = new List<Target>();
        private GameObject _worldRoot;
        private Camera _camera;
        private Vector3 _lastRootPos;
        private float _scanAt, _stopAt, _nextLogAt;
        private int _scans, _events;
        private bool _done;

        private int _frames, _hitches, _veryHitches;
        private float _sumMs, _maxMs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Application.isEditor && !Debug.isDebugBuild) return;
            if (Object.FindAnyObjectByType<NpcMotionProbe>() != null) return;
            var go = new GameObject("[NpcMotionProbe]");
            DontDestroyOnLoad(go);
            go.AddComponent<NpcMotionProbe>();
        }

        private void Start()
        {
            _scanAt = Time.unscaledTime + 1f;
            _stopAt = Time.unscaledTime + SampleSeconds;
            _nextLogAt = Time.unscaledTime + 5f;
            Debug.Log("[NPCMOTION] старт: 30 с, только NPC в радиусе " + NearRadius + " м от игровой камеры.");
        }

        private void LateUpdate()
        {
            if (_done) return;
            float now = Time.unscaledTime;
            float ms = Time.unscaledDeltaTime * 1000f;
            _frames++; _sumMs += ms;
            if (ms > _maxMs) _maxMs = ms;
            if (ms >= HitchMs) { _hitches++; if (ms >= 50f) _veryHitches++; }

            bool foFrame = false;
            if (_worldRoot != null)
            {
                Vector3 rp = _worldRoot.transform.position;
                if ((rp - _lastRootPos).sqrMagnitude > 1f)
                {
                    Debug.Log("[NPCMOTION] FO-сдвиг " + _lastRootPos.ToString("F0") + " -> " + rp.ToString("F0"));
                    foFrame = true;
                }
                _lastRootPos = rp;
            }

            if (now >= _scanAt && _scans < 10) { _scans++; _scanAt = now + 3f; Scan(); }
            ResolveCamera();
            if (_camera != null)
                for (int i = 0; i < _targets.Count; i++) Sample(_targets[i], _camera.transform.position, foFrame);

            if (now >= _nextLogAt) { _nextLogAt = now + 5f; Window(); }
            if (now >= _stopAt)
            {
                Window();
                Final();
                _done = true;
            }
        }

        private void ResolveCamera()
        {
            var rig = Object.FindAnyObjectByType<SpringArmCamera>();
            Camera cam = rig != null ? rig.CameraComponent : null;
            if (cam != null && cam != _camera)
            {
                _camera = cam;
                Debug.Log("[NPCMOTION] игровая камера: " + cam.name + " @ " + cam.transform.position.ToString("F1"));
            }
        }

        private void Scan()
        {
            _worldRoot = GameObject.Find("WorldRoot_0_0");
            if (_worldRoot == null) return;
            Vector3 origin = _camera != null ? _camera.transform.position : Vector3.zero;

            var candidates = new List<Transform>();
            PrimumCrowdNpc[] crowd = Object.FindObjectsByType<PrimumCrowdNpc>(FindObjectsSortMode.None);
            for (int i = 0; i < crowd.Length; i++)
                if (crowd[i] != null) candidates.Add(crowd[i].transform);
            NpcBrain[] brains = Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
            for (int i = 0; i < brains.Length; i++)
                if (brains[i] != null && brains[i].name.StartsWith("MERCHANT_")) candidates.Add(brains[i].transform);

            candidates.RemoveAll(t => (t.position - origin).sqrMagnitude > NearRadius * NearRadius);
            candidates.Sort((a, b) => (a.position - origin).sqrMagnitude.CompareTo((b.position - origin).sqrMagnitude));

            var list = new List<Target>();
            for (int i = 0; i < candidates.Count && i < MaxTargets; i++) list.Add(MakeTarget(candidates[i]));
            _targets.Clear();
            _targets.AddRange(list);

            var sb = new StringBuilder("[NPCMOTION] целей рядом с камерой: " + _targets.Count);
            for (int i = 0; i < _targets.Count; i++)
                sb.Append("\n  ").Append(_targets[i].label).Append(" @ ").Append(_targets[i].root.position.ToString("F1"))
                  .Append(" (").Append((int)(_targets[i].root.position - origin).magnitude).Append("m)");
            Debug.Log(sb.ToString());
        }

        private Target MakeTarget(Transform root)
        {
            Animator animator = root.GetComponentInChildren<Animator>(true);
            Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
            Renderer body = null;
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] is SkinnedMeshRenderer) { body = rs[i]; break; }
                if (body == null) body = rs[i];
            }
            return new Target
            {
                label = root.name,
                root = root,
                agent = root.GetComponent<NavMeshAgent>(),
                animator = animator,
                head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null,
                visual = root.Find("Visual"),
                bodyRenderer = body
            };
        }

        private void Sample(Target t, Vector3 camPos, bool foFrame)
        {
            if (t.root == null) return;
            Vector3 p = t.root.position;
            Vector3 headLocal = t.head != null ? t.root.InverseTransformPoint(t.head.position) : Vector3.zero;
            Vector3 visLocal = t.visual != null ? t.visual.localPosition : Vector3.zero;

            if (!t.primed || foFrame)
            {
                t.primed = true;
                t.prevRoot = p; t.prevRot = t.root.rotation;
                t.prevHeadLocal = headLocal; t.prevVisual = visLocal;
                t.lastAnimator = t.animator != null && t.animator.enabled ? 1 : 0;
                t.lastRenderer = t.bodyRenderer != null && t.bodyRenderer.enabled ? 1 : 0;
                return;
            }

            if ((p - camPos).magnitude > NearRadius) return;

            float rootMm = (p - t.prevRoot).magnitude * 1000f;
            float boneMm = (headLocal - t.prevHeadLocal).magnitude * 1000f;
            float visMm = (visLocal - t.prevVisual).magnitude * 1000f;
            float rotDeg = Quaternion.Angle(t.prevRot, t.root.rotation);
            float vel = t.agent != null ? t.agent.velocity.magnitude : 0f;
            bool idle = vel < IdleVelocity;

            int ai = t.animator != null && t.animator.enabled ? 1 : 0;
            if (ai != t.lastAnimator)
            {
                t.animToggles++;
                Event("ANIM " + t.label + ": " + (ai == 1 ? "on" : "off") + " dist=" + (int)(p - camPos).magnitude);
                t.lastAnimator = ai;
            }
            int ri = t.bodyRenderer != null && t.bodyRenderer.enabled ? 1 : 0;
            if (ri != t.lastRenderer)
            {
                t.rendToggles++;
                Event("REND " + t.label + ": " + (ri == 1 ? "on" : "off") + " dist=" + (int)(p - camPos).magnitude);
                t.lastRenderer = ri;
            }

            if (rootMm > t.rootMaxMm) t.rootMaxMm = (int)rootMm;
            if (boneMm > t.boneMaxMm) t.boneMaxMm = (int)boneMm;
            if ((int)(rotDeg * 100f) > t.rotMaxDegX100) t.rotMaxDegX100 = (int)(rotDeg * 100f);

            // T-JITTER-NPC: дребезг состояния Idle↔Walk. Порог в контроллере — Speed < 0.05.
            if (t.animator != null)
            {
                float sp = t.animator.GetFloat(AnimSpeedParam);
                if (t.prevSpeed >= 0f && ((t.prevSpeed > 0.05f) != (sp > 0.05f))) t.speedCrossings++;
                t.prevSpeed = sp;
                int hash = t.animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                if (t.lastStateHash != int.MinValue && hash != t.lastStateHash)
                {
                    t.stateFlips++;
                    Event("STATE " + t.label + ": hash=" + hash + " speed=" + sp.ToString("F3") +
                          " dist=" + (int)(p - camPos).magnitude);
                }
                t.lastStateHash = hash;
            }

            if (rootMm > RootThreshold * 1000f)
                Event("ROOT " + t.label + ": " + rootMm.ToString("F1") + "mm idle=" + idle +
                      " vel=" + vel.ToString("F2") + " dist=" + (int)(p - camPos).magnitude);
            if (idle && rotDeg > 0.05f)
                Event("ROT " + t.label + ": " + rotDeg.ToString("F3") + "deg/frame vel=" + vel.ToString("F3") +
                      " desired=" + (t.agent != null ? t.agent.desiredVelocity.magnitude.ToString("F3") : "-") +
                      " updateRot=" + (t.agent != null && t.agent.updateRotation));
            if (boneMm > BoneThreshold * 1000f)
                Event("BONE " + t.label + ": " + boneMm.ToString("F1") + "mm idle=" + idle +
                      " anim=" + (t.animator != null && t.animator.enabled) +
                      " vis=" + (t.bodyRenderer != null && t.bodyRenderer.isVisible));
            if (visMm > 1f)
                Event("VIS " + t.label + ": " + visMm.ToString("F1") + "mm");

            t.prevRoot = p; t.prevRot = t.root.rotation;
            t.prevHeadLocal = headLocal; t.prevVisual = visLocal;
        }

        private void Event(string text)
        {
            if (_events >= MaxEvents) return;
            _events++;
            Debug.Log("[NPCMOTION] " + text);
        }

        private void Window()
        {
            if (_frames == 0) return;
            float avg = _sumMs / _frames;
            Debug.Log("[NPCMOTION] кадры: avg=" + avg.ToString("F1") + "ms, max=" + _maxMs.ToString("F0") +
                      "ms, >=34ms: " + _hitches + ", >=50ms: " + _veryHitches + " из " + _frames);
            _frames = 0; _hitches = 0; _veryHitches = 0; _sumMs = 0; _maxMs = 0;
        }

        private void Final()
        {
            var sb = new StringBuilder("[NPCMOTION] итог");
            for (int i = 0; i < _targets.Count; i++)
            {
                Target t = _targets[i];
                sb.Append(" | ").Append(t.root != null ? t.label : "destroyed")
                  .Append(" rootMax=").Append(t.rootMaxMm).Append("mm")
                  .Append(" boneMax=").Append(t.boneMaxMm).Append("mm")
                  .Append(" rotMax=").Append((t.rotMaxDegX100 / 100f).ToString("F2")).Append("deg/frame")
                  .Append(" speed×").Append(t.speedCrossings)
                  .Append(" state×").Append(t.stateFlips)
                  .Append(" anim×").Append(t.animToggles)
                  .Append(" rend×").Append(t.rendToggles);
            }
            Debug.Log(sb.ToString());
            Debug.Log("[NPCMOTION] событий записано: " + _events + " из " + MaxEvents);
        }
    }
}
