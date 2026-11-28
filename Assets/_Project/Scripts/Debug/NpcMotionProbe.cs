using System.Collections.Generic;
using System.Text;
using ProjectC.AI;
using ProjectC.World.NpcPrimum;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectC.DebugTools
{
    /// <summary>
    /// T-JITTER-NPC (временный зонд): измеряет, ЧТО именно дрожит у NPC.
    /// Различает три источника: корень (NavMeshAgent), визуал (localPosition) и кость
    /// (поза/скиннинг) — по покадровым дельтам в LateUpdate. Работает только в редакторе
    /// и debug-сборке, сам себя выключает через SampleSeconds.
    /// </summary>
    public sealed class NpcMotionProbe : MonoBehaviour
    {
        private const float SampleSeconds = 35f;
        private const float IdleVelocity = 0.05f;
        private const float IdleMoveEpsilon = 0.0005f; // 0.5 мм
        private const int MaxTargets = 12;

        private sealed class Target
        {
            public string label;
            public Transform root;
            public NavMeshAgent agent;
            public Transform head;
            public Transform visual;
            public Renderer[] renderers;
            public Animator animator;
            public bool crowd;

            public bool primed;
            public Vector3 lastRoot;
            public Vector3 lastHead;
            public Vector3 lastVisual;

            public int frames, idleFrames, idleMoveFrames, movingFrames, agentToggles, rendererToggles, animatorToggles;
            public float maxIdleDelta, maxMoveDelta, maxHeadRelDelta, maxVisualDelta, sumIdleDelta;
            public float minIdleDelta = float.MaxValue;
            public bool lastAgentEnabled;
            public int lastRendererCount;
            public bool lastAnimatorEnabled;
        }

        private readonly List<Target> _targets = new List<Target>();
        private float _scanAt;
        private float _stopAt;
        private float _nextLogAt;
        private int _scans;
        private GameObject _worldRoot;
        private Vector3 _lastRootPos;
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
            _nextLogAt = Time.unscaledTime + 5f;
            Debug.Log("[NPCMOTION] зонд запущен: 35 с замера, строки раз в 5 с.");
        }

        private void LateUpdate()
        {
            if (_done) return;
            float now = Time.unscaledTime;
            if (now >= _scanAt && _scans < 5)
            {
                _scans++;
                _scanAt = now + 5f;
                Scan();
            }

            for (int i = 0; i < _targets.Count; i++) Sample(_targets[i]);

            if (_worldRoot != null)
            {
                Vector3 rp = _worldRoot.transform.position;
                if ((rp - _lastRootPos).sqrMagnitude > 1f)
                    Debug.Log("[NPCMOTION] FO-сдвиг: " + _lastRootPos.ToString("F1") + " -> " + rp.ToString("F1"));
                _lastRootPos = rp;
            }

            if (now >= _nextLogAt)
            {
                _nextLogAt = now + 5f;
                Log();
            }

            if (now >= _stopAt)
            {
                Log();
                _done = true;
                Debug.Log("[NPCMOTION] замер завершён.");
            }
        }

        private void Scan()
        {
            _worldRoot = GameObject.Find("WorldRoot_0_0");
            var found = new HashSet<Transform>();
            for (int i = 0; i < _targets.Count; i++) if (_targets[i].root != null) found.Add(_targets[i].root);

            PrimumCrowdNpc[] crowd = Object.FindObjectsByType<PrimumCrowdNpc>(FindObjectsSortMode.None);
            int addedCrowd = 0;
            for (int i = 0; i < crowd.Length && addedCrowd < 5; i++)
            {
                if (crowd[i] == null || !found.Add(crowd[i].transform)) continue;
                AddTarget(crowd[i].name, crowd[i].transform, crowd[i].Agent, true);
                addedCrowd++;
            }

            NpcBrain[] brains = Object.FindObjectsByType<NpcBrain>(FindObjectsSortMode.None);
            int addedMerchants = 0;
            for (int i = 0; i < brains.Length && addedMerchants < 5; i++)
            {
                if (brains[i] == null || !brains[i].name.StartsWith("MERCHANT_")) continue;
                if (!found.Add(brains[i].transform)) continue;
                AddTarget(brains[i].name, brains[i].transform, brains[i].GetComponent<NavMeshAgent>(), false);
                addedMerchants++;
            }

            var player = Object.FindAnyObjectByType<ProjectC.Player.NetworkPlayer>();
            if (player != null && found.Add(player.transform))
                AddTarget("PLAYER", player.transform, player.GetComponent<NavMeshAgent>(), false);

            Debug.Log("[NPCMOTION] целей: " + _targets.Count + " (толпа=" + addedCrowd + ", торговцы=" + addedMerchants +
                      (player != null ? ", игрок=1" : "") + ")");
        }

        private void AddTarget(string label, Transform root, NavMeshAgent agent, bool crowd)
        {
            Animator animator = root.GetComponentInChildren<Animator>(true);
            Transform head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform visual = root.Find("Visual");
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            _targets.Add(new Target
            {
                label = label,
                root = root,
                agent = agent,
                head = head,
                visual = visual,
                renderers = renderers,
                animator = animator,
                crowd = crowd,
                lastAgentEnabled = agent != null && agent.enabled,
                lastAnimatorEnabled = animator != null && animator.enabled,
                lastRendererCount = CountEnabled(renderers)
            });
        }

        private static int CountEnabled(Renderer[] renderers)
        {
            if (renderers == null) return 0;
            int n = 0;
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null && renderers[i].enabled) n++;
            return n;
        }

        private void Sample(Target t)
        {
            if (t.root == null) return;
            Vector3 p = t.root.position;
            if (!t.primed)
            {
                t.primed = true;
                t.lastRoot = p;
                t.lastHead = t.head != null ? t.head.position : p;
                t.lastVisual = t.visual != null ? t.visual.localPosition : Vector3.zero;
                return;
            }

            float d = (p - t.lastRoot).magnitude;
            Vector3 head = t.head != null ? t.head.position : p;
            float headRel = ((head - t.lastHead) - (p - t.lastRoot)).magnitude;
            float visualDelta = t.visual != null ? (t.visual.localPosition - t.lastVisual).magnitude : 0f;
            float v = t.agent != null ? t.agent.velocity.magnitude : 0f;
            bool idle = v < IdleVelocity;

            t.frames++;
            if (idle)
            {
                t.idleFrames++;
                if (d > IdleMoveEpsilon) t.idleMoveFrames++;
                if (d > t.maxIdleDelta) t.maxIdleDelta = d;
                if (d < t.minIdleDelta) t.minIdleDelta = d;
                t.sumIdleDelta += d;
                if (headRel > t.maxHeadRelDelta) t.maxHeadRelDelta = headRel;
            }
            else
            {
                t.movingFrames++;
                if (d > t.maxMoveDelta) t.maxMoveDelta = d;
            }
            if (visualDelta > t.maxVisualDelta) t.maxVisualDelta = visualDelta;

            if (t.agent != null && t.agent.enabled != t.lastAgentEnabled)
            {
                t.agentToggles++;
                t.lastAgentEnabled = t.agent.enabled;
            }
            int rc = CountEnabled(t.renderers);
            if (rc != t.lastRendererCount)
            {
                t.rendererToggles++;
                t.lastRendererCount = rc;
            }
            if (t.animator != null && t.animator.enabled != t.lastAnimatorEnabled)
            {
                t.animatorToggles++;
                t.lastAnimatorEnabled = t.animator.enabled;
            }

            t.lastRoot = p;
            t.lastHead = head;
            if (t.visual != null) t.lastVisual = t.visual.localPosition;
        }

        private void Log()
        {
            var sb = new StringBuilder();
            sb.Append("[NPCMOTION] t=").Append(Time.unscaledTime.ToString("F1"));
            sb.Append(" root=").Append(_worldRoot != null ? _worldRoot.transform.position.ToString("F1") : "?");
            Camera cam = Camera.main;
            sb.Append(" cam=").Append(cam != null ? cam.transform.position.ToString("F1") : "?");
            for (int i = 0; i < _targets.Count; i++)
            {
                Target t = _targets[i];
                if (t.root == null) { sb.Append(" | ").Append(t.label).Append(":destroyed"); continue; }

                NavMeshAgent a = t.agent;
                string agent = a == null
                    ? "noAgent"
                    : "onMesh=" + a.isOnNavMesh + " en=" + a.enabled + " updPos=" + a.updatePosition +
                      " vel=" + a.velocity.magnitude.ToString("F2");
                float meanIdle = t.idleFrames > 0 ? t.sumIdleDelta / t.idleFrames * 1000f : 0f;
                sb.Append(" | ").Append(t.label).Append(": ")
                  .Append("idle=").Append(t.idleFrames).Append('/').Append(t.idleFrames + t.movingFrames)
                  .Append(" idleMove=").Append(t.idleMoveFrames)
                  .Append(" meanIdle=").Append(meanIdle.ToString("F3")).Append("mm")
                  .Append(" maxIdle=").Append((t.maxIdleDelta * 1000f).ToString("F2")).Append("mm")
                  .Append(" maxMove=").Append((t.maxMoveDelta * 1000f).ToString("F1")).Append("mm")
                  .Append(" headRel=").Append((t.maxHeadRelDelta * 1000f).ToString("F2")).Append("mm")
                  .Append(" visΔ=").Append((t.maxVisualDelta * 1000f).ToString("F2")).Append("mm")
                  .Append(" toggles(a/r/anim)=").Append(t.agentToggles).Append('/').Append(t.rendererToggles).Append('/').Append(t.animatorToggles)
                  .Append(" {").Append(agent).Append('}');
            }
            Debug.Log(sb.ToString());
        }
    }
}
