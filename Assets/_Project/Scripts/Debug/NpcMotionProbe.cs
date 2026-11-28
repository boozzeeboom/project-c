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
    /// T-JITTER-NPC (временный зонд): пишет СОБЫТИЯ движения NPC, а не только максимумы.
    /// Меряет только тех, кто рядом с игровой камерой (то, что реально видно), и различает
    /// корень (NavMeshAgent), кость (поза/скиннинг) и переключения LOD/визуала.
    /// Кадр FO-сдвига пропускается. Работает в редакторе и debug-сборке, сам останавливается.
    /// </summary>
    public sealed class NpcMotionProbe : MonoBehaviour
    {
        private const float SampleSeconds = 35f;
        private const float NearRadius = 60f;
        private const float IdleVelocity = 0.05f;
        private const float RootEventMeters = 0.001f;    // 1 мм за кадр в покое
        private const float BoneEventMeters = 0.004f;    // 4 мм смещения кости относительно корня
        private const int MaxEvents = 400;

        private sealed class Target
        {
            public string label;
            public Transform root;
            public NavMeshAgent agent;
            public Transform head;
            public Transform visual;
            public Renderer[] renderers;
            public Animator animator;

            public bool primed;
            public Vector3 lastRoot;
            public Vector3 lastHead;
            public Vector3 lastVisual;

            public int rootEvents, boneEvents, renderEvents, animEvents;
            public float maxRootDelta, maxBoneDelta;
            public int lastRendererCount;
            public bool lastAnimatorEnabled;
        }

        private readonly List<Target> _targets = new List<Target>();
        private GameObject _worldRoot;
        private Camera _camera;
        private Vector3 _lastRootPos;
        private float _scanAt;
        private float _stopAt;
        private float _nextSummaryAt;
        private int _scans;
        private int _events;
        private bool _done;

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
            _scanAt = Time.unscaledTime + 2f;
            _stopAt = Time.unscaledTime + SampleSeconds;
            _nextSummaryAt = Time.unscaledTime + 6f;
            Debug.Log("[NPCMOTION] зонд: события движения рядом с камерой, лимит " + MaxEvents + " событий.");
        }

        private void LateUpdate()
        {
            if (_done) return;
            float now = Time.unscaledTime;
            if (now >= _scanAt && _scans < 6)
            {
                _scans++;
                _scanAt = now + 4f;
                Scan();
            }

            ResolveCamera();
            if (_camera == null) return;
            Vector3 camPos = _camera.transform.position;

            bool foFrame = false;
            if (_worldRoot != null)
            {
                Vector3 rp = _worldRoot.transform.position;
                if ((rp - _lastRootPos).sqrMagnitude > 1f)
                {
                    Debug.Log("[NPCMOTION] FO-сдвиг " + _lastRootPos.ToString("F1") + " -> " + rp.ToString("F1"));
                    foFrame = true;
                }
                _lastRootPos = rp;
            }

            for (int i = 0; i < _targets.Count; i++) Sample(_targets[i], camPos, foFrame);

            if (now >= _nextSummaryAt)
            {
                _nextSummaryAt = now + 6f;
                Summary(camPos);
            }

            if (now >= _stopAt)
            {
                Summary(camPos);
                _done = true;
                Debug.Log("[NPCMOTION] замер завершён.");
            }
        }

        private void ResolveCamera()
        {
            var rig = Object.FindAnyObjectByType<SpringArmCamera>();
            Camera cam = rig != null ? rig.CameraComponent : null;
            if (cam == null) cam = Camera.main;
            if (cam != _camera)
            {
                _camera = cam;
                if (cam != null)
                    Debug.Log("[NPCMOTION] камера: " + cam.name + " @ " + cam.transform.position.ToString("F1") +
                              " (rig=" + (rig != null ? rig.name : "нет") + ")");
            }
        }

        private void Scan()
        {
            _worldRoot = GameObject.Find("WorldRoot_0_0");
            var known = new HashSet<Transform>();
            for (int i = 0; i < _targets.Count; i++) if (_targets[i].root != null) known.Add(_targets[i].root);

            int added = 0;
            PrimumCrowdNpc[] crowd = Object.FindObjectsByType<PrimumCrowdNpc>(FindObjectsSortMode.None);
            for (int i = 0; i < crowd.Length && added < 8; i++)
            {
                if (crowd[i] == null || !known.Add(crowd[i].transform)) continue;
                AddTarget(crowd[i].name, crowd[i].transform, crowd[i].Agent);
                added++;
            }

            NpcBrain[] brains = Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
            for (int i = 0; i < brains.Length && added < 16; i++)
            {
                if (brains[i] == null || !brains[i].name.StartsWith("MERCHANT_")) continue;
                if (!known.Add(brains[i].transform)) continue;
                AddTarget(brains[i].name, brains[i].transform, brains[i].GetComponent<NavMeshAgent>());
                added++;
            }

            Debug.Log("[NPCMOTION] всего целей в замере: " + _targets.Count);
        }

        private void AddTarget(string label, Transform root, NavMeshAgent agent)
        {
            Animator animator = root.GetComponentInChildren<Animator>(true);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            _targets.Add(new Target
            {
                label = label,
                root = root,
                agent = agent,
                head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null,
                visual = root.Find("Visual"),
                renderers = renderers,
                animator = animator,
                lastRendererCount = CountEnabled(renderers),
                lastAnimatorEnabled = animator != null && animator.enabled
            });
        }

        private static int CountEnabled(Renderer[] renderers)
        {
            if (renderers == null) return 0;
            int n = 0;
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null && renderers[i].enabled) n++;
            return n;
        }

        private void Sample(Target t, Vector3 camPos, bool foFrame)
        {
            if (t.root == null) return;
            Vector3 p = t.root.position;
            Vector3 head = t.head != null ? t.head.position : p;

            if (!t.primed || foFrame)
            {
                t.primed = true;
                t.lastRoot = p;
                t.lastHead = head;
                t.lastVisual = t.visual != null ? t.visual.localPosition : Vector3.zero;
                t.lastRendererCount = CountEnabled(t.renderers);
                t.lastAnimatorEnabled = t.animator != null && t.animator.enabled;
                return;
            }

            float dist = (p - camPos).magnitude;
            if (dist > NearRadius) return;

            Vector3 dRoot = p - t.lastRoot;
            float rootDelta = dRoot.magnitude;
            float boneDelta = ((head - t.lastHead) - dRoot).magnitude;
            float visDelta = t.visual != null ? (t.visual.localPosition - t.lastVisual).magnitude : 0f;
            float vel = t.agent != null ? t.agent.velocity.magnitude : 0f;
            bool idle = vel < IdleVelocity;

            if (rootDelta > t.maxRootDelta) t.maxRootDelta = rootDelta;
            if (boneDelta > t.maxBoneDelta) t.maxBoneDelta = boneDelta;

            if (idle && rootDelta > RootEventMeters)
            {
                t.rootEvents++;
                Event(t, "ROOT", "d=" + (rootDelta * 1000f).ToString("F1") + "mm visΔ=" + (visDelta * 1000f).ToString("F1") +
                      "mm vel=" + vel.ToString("F2") + " dist=" + dist.ToString("F0"));
            }
            if (idle && boneDelta > BoneEventMeters)
            {
                t.boneEvents++;
                Event(t, "BONE", "d=" + (boneDelta * 1000f).ToString("F1") + "mm dist=" + dist.ToString("F0"));
            }

            int rc = CountEnabled(t.renderers);
            if (rc != t.lastRendererCount)
            {
                t.renderEvents++;
                Event(t, "REND", rc + "<-" + t.lastRendererCount + " dist=" + dist.ToString("F0"));
                t.lastRendererCount = rc;
            }
            if (t.animator != null && t.animator.enabled != t.lastAnimatorEnabled)
            {
                t.animEvents++;
                Event(t, "ANIM", (t.animator.enabled ? "on" : "off") + " dist=" + dist.ToString("F0"));
                t.lastAnimatorEnabled = t.animator.enabled;
            }

            t.lastRoot = p;
            t.lastHead = head;
            if (t.visual != null) t.lastVisual = t.visual.localPosition;
        }

        private void Event(Target t, string kind, string detail)
        {
            if (_events >= MaxEvents) return;
            _events++;
            Debug.Log("[NPCMOTION] +" + Time.unscaledTime.ToString("F2") + "s " + kind + " " + t.label + ": " + detail);
        }

        private void Summary(Vector3 camPos)
        {
            var sb = new StringBuilder("[NPCMOTION] сводка t=" + Time.unscaledTime.ToString("F1"));
            int near = 0;
            for (int i = 0; i < _targets.Count; i++)
            {
                Target t = _targets[i];
                if (t.root == null) continue;
                float dist = (t.root.position - camPos).magnitude;
                if (dist > NearRadius) continue;
                near++;
                sb.Append(" | ").Append(t.label)
                  .Append(" d=").Append(dist.ToString("F0")).Append("m")
                  .Append(" root=").Append(t.rootEvents)
                  .Append(" bone=").Append(t.boneEvents)
                  .Append(" rend=").Append(t.renderEvents)
                  .Append(" anim=").Append(t.animEvents)
                  .Append(" maxRoot=").Append((t.maxRootDelta * 1000f).ToString("F1")).Append("mm")
                  .Append(" maxBone=").Append((t.maxBoneDelta * 1000f).ToString("F0")).Append("mm");
            }
            sb.Append(" (рядом=").Append(near).Append('/').Append(_targets.Count).Append(')');
            Debug.Log(sb.ToString());
        }
    }
}
