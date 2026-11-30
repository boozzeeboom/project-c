// T-MERCH80c: read-only runtime snapshot for the "merchant NPCs jitter / FO not applied" report.
// Works in Play Mode: call Snapshot() through Aura execute_script while the game runs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.EditorTools.Merchants
{
    public static class FoMerchantRuntimeProbe
    {
        private const string WorldPath = "Assets/_Project/Scenes/World/WorldScene_0_0.unity";
        private const string GroupName = "NPC_PRIMUM_MERCHANTS";

        public static string Snapshot()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("play=" + Application.isPlaying);

                var slice = UnityEngine.Object.FindAnyObjectByType<ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice>();
                if (slice == null) sb.AppendLine("slice=MISSING");
                else sb.AppendLine("slice frame=" + slice.FrameGeneration + " participants=" + slice.RegisteredParticipantCount
                    + " transactionActive=" + slice.IsTransactionActive
                    + " cumulative=" + ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset.ToString("F1")
                    + " cumulativeFrame=" + ProjectC.World.FloatingOrigin.Network.GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame);

                var scene = SceneManager.GetSceneByPath(WorldPath);
                if (!scene.IsValid() || !scene.isLoaded) { sb.AppendLine("world scene not loaded"); return sb.ToString(); }

                var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "WorldRoot_0_0");
                if (root == null) { sb.AppendLine("WorldRoot_0_0 missing"); return sb.ToString(); }
                sb.AppendLine("WorldRoot_0_0 world=" + V(root.transform.position));

                var container = root.transform.Find(GroupName);
                if (container == null) { sb.AppendLine(GroupName + " missing"); return sb.ToString(); }

                int total = container.childCount, far = 0, onMesh = 0, offMesh = 0, interpOn = 0;
                float maxDist = 0f;
                var samples = new List<string>();
                foreach (Transform c in container)
                {
                    float dist = c.position.magnitude;
                    if (dist > maxDist) maxDist = dist;
                    if (dist > 1000f) far++;
                    var agent = c.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    if (agent != null) { if (agent.isOnNavMesh) onMesh++; else offMesh++; }
                    var nt = c.GetComponent<Unity.Netcode.Components.NetworkTransform>();
                    if (nt != null && nt.Interpolate) interpOn++;
                    if (samples.Count < 3)
                    {
                        var model = c.Find("Visual") != null && c.Find("Visual").childCount > 0 ? c.Find("Visual").GetChild(0) : null;
                        samples.Add("  " + c.name + " world=" + V(c.position) + " dist=" + dist.ToString("F1")
                            + " agentOnMesh=" + (agent != null ? agent.isOnNavMesh.ToString() : "n/a")
                            + " agentEnabled=" + (agent != null ? agent.enabled.ToString() : "n/a")
                            + " moveSpeed=" + (agent != null ? agent.speed.ToString("F2") : "n/a")
                            + " ntInterp=" + (nt != null ? nt.Interpolate.ToString() : "n/a")
                            + " model=" + (model != null ? model.name : "none"));
                    }
                }
                sb.AppendLine("merchants=" + total + " farFromOrigin(>1km)=" + far + " maxDist=" + maxDist.ToString("F1") + " agentsOnMesh=" + onMesh + " offMesh=" + offMesh + " ntInterpOn=" + interpOn);
                foreach (var s in samples) sb.AppendLine(s);

                var mirage = root.GetComponentsInChildren<ProjectC.Quests.NpcController>(true)
                    .FirstOrDefault(c => c.Definition != null && c.Definition.npcId == "mira_01");
                sb.AppendLine("mira=" + (mirage != null ? V(mirage.transform.position) + " dist=" + mirage.transform.position.magnitude.ToString("F1") : "missing"));

                var player = Unity.Netcode.NetworkManager.Singleton != null ? Unity.Netcode.NetworkManager.Singleton.LocalClient?.PlayerObject : null;
                sb.AppendLine("player=" + (player != null ? V(player.transform.position) + " dist=" + player.transform.position.magnitude.ToString("F1") : "none"));
                return sb.ToString();
            }
            catch (Exception ex) { return "EXCEPTION: " + ex; }
        }

        private static string V(Vector3 v) { return "(" + v.x.ToString("F1") + "," + v.y.ToString("F1") + "," + v.z.ToString("F1") + ")"; }
    }
}
