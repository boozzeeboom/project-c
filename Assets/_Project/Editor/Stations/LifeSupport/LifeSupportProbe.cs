#if UNITY_EDITOR
using System.Text;
using ProjectC.World.LifeSupport;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Stations
{
    public static class LifeSupportProbe
    {
        private const string PrefabDir = "Assets/_Project/Prefabs/Stations/LifeSupport";

        public static void Execute()
        {
            var sb = new StringBuilder();
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir });
            int count = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                count++;
                var mechanism = prefab.GetComponent<LifeSupportMechanism>();
                var audio = prefab.GetComponent<LifeSupportAudio>();
                var colliders = prefab.GetComponents<BoxCollider>();
                var systems = prefab.GetComponentsInChildren<ParticleSystem>(true);
                var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
                Bounds bounds = renderers.Length > 0 ? renderers[0].bounds
                    : new Bounds(Vector3.zero, Vector3.one);
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                int rotors = mechanism != null ? mechanism.RotorCount : 0;
                int dampers = mechanism != null ? mechanism.DamperCount : 0;
                int pistons = mechanism != null ? mechanism.PistonCount : 0;
                int slides = mechanism != null ? mechanism.SlideCount : 0;
                sb.AppendLine(string.Format(
                    "{0} | {1}x{2}x{3} m | R{4} D{5} P{6} S{7} | audio {8}/{9} | vfx {10} | col {11}",
                    prefab.name, bounds.size.x.ToString("F1"), bounds.size.y.ToString("F1"),
                    bounds.size.z.ToString("F1"), rotors, dampers, pistons, slides,
                    audio != null && audio.HasAllClips, audio != null && audio.HasAllSources,
                    systems.Length, colliders.Length));
            }
            Debug.Log("[LifeSupportProbe] Префабов: " + count + "\n" + sb);
        }

        public static void ExecuteSample()
        {
            var sb = new StringBuilder();
            foreach (string name in new[] { "HTR_BoilerHouse_Small_01",
                                            "WSP_AeroSpike_01",
                                            "SHL_SignalBeacon_01" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + name + ".prefab");
                if (prefab == null) { sb.AppendLine(name + ": MISSING"); continue; }
                var model = prefab.transform.Find("Model");
                sb.AppendLine("== " + name);
                if (model != null && model.childCount > 0)
                {
                    var geo = model.GetChild(0);
                    sb.AppendLine("model scale=" + geo.localScale + " rot=" + geo.localEulerAngles +
                                  " pos=" + geo.localPosition);
                }
                var materials = new StringBuilder();
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (var m in r.sharedMaterials)
                        materials.Append(m != null ? m.name : "NULL").Append(' ');
                }
                sb.AppendLine("materials: " + materials);
                var audio = prefab.GetComponent<LifeSupportAudio>();
                if (audio != null)
                {
                    foreach (var src in prefab.GetComponentsInChildren<AudioSource>(true))
                        sb.AppendLine("source " + src.name + " blend=" + src.spatialBlend +
                                      " min=" + src.minDistance + " max=" + src.maxDistance +
                                      " loop=" + src.loop + " clip=" +
                                      (src.clip != null ? src.clip.name : "NULL"));
                }
                foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    sb.AppendLine("vfx " + ps.name + " mat=" +
                                  (r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "NULL") +
                                  " size=" + ps.main.startSize.constantMin + ".." +
                                  ps.main.startSize.constantMax);
                }
            }
            Debug.Log("[LifeSupportProbeSample]\n" + sb);
        }
    }
}
#endif
