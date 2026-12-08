// T-COMP02: валидация и edit-mode прогон всех 20 компаньонов.
// Меню: ProjectC/Companions/Roster/2. Validate Roster
//       ProjectC/Companions/Roster/3. Run Roster Self-Test

#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Text;
using ProjectC.Companions;
using ProjectC.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionRosterSelfTest
    {
        private const int TestLayer = 30;
        private const float StepSeconds = 1f / 60f;
        private const float OwnerStep = 0.09f;
        private const int Steps = 240;

        [MenuItem("ProjectC/Companions/Roster/2. Validate Roster", false, 602)]
        public static void Validate()
        {
            var sb = new StringBuilder();
            int failed = 0;
            var registry = AssetDatabase.LoadAssetAtPath<ItemRegistry>(CompanionRosterDefs.RegistryPath);
            var entries = registry != null ? registry.GetEntries() : null;

            foreach (var e in CompanionRosterDefs.All)
            {
                string itemPath = CompanionRosterDefs.ItemRoot + "/Item_Companion_" + e.ShortName + ".asset";
                var item = AssetDatabase.LoadAssetAtPath<CompanionItemData>(itemPath);
                if (item == null) { Fail(sb, e, "нет предмета"); failed++; continue; }

                if (item.companionKind != e.Kind) { Fail(sb, e, "kind не совпадает"); failed++; }
                if (item.companionPrefab == null) { Fail(sb, e, "нет prefab"); failed++; continue; }
                var agent = item.companionPrefab.GetComponent<CompanionAgent>();
                if (agent == null) { Fail(sb, e, "нет CompanionAgent"); failed++; }
                else if (e.Kind == CompanionKind.Flying && !(agent is FlyingCompanionAgent))
                { Fail(sb, e, "ожидался FlyingCompanionAgent"); failed++; }
                else if (e.Kind == CompanionKind.Ground && !(agent is GroundCompanionAgent))
                { Fail(sb, e, "ожидался GroundCompanionAgent"); failed++; }

                if (item.visualPrefab == null) { Fail(sb, e, "нет visualPrefab"); failed++; }
                else
                {
                    string orientation = CheckVisualOrientation(item.companionPrefab, item.visualPrefab);
                    if (orientation != null) { Fail(sb, e, orientation); failed++; }
                }
                if (item.companionPrefab.GetComponent<CompanionVisualMotion>() == null)
                { Fail(sb, e, "нет CompanionVisualMotion"); failed++; }
                if (item.companionPrefab.GetComponent<CompanionPalette>() == null)
                { Fail(sb, e, "нет CompanionPalette"); failed++; }
                var audio = item.companionPrefab.GetComponent<CompanionAudio>();
                if (audio == null) { Fail(sb, e, "нет CompanionAudio"); failed++; }
                else if (audio.IdleClip == null || audio.MoveClip == null)
                { Fail(sb, e, "не назначены loop-клипы"); failed++; }
                var vfx = item.companionPrefab.GetComponent<CompanionVfx>();
                if (vfx == null) { Fail(sb, e, "нет CompanionVfx"); failed++; }
                else if (e.Kind == CompanionKind.Flying && !vfx.HasThrust)
                { Fail(sb, e, "нет thrust VFX"); failed++; }
                else if (e.Kind == CompanionKind.Ground && !vfx.HasDust)
                { Fail(sb, e, "нет dust VFX"); failed++; }

                string pickupPath = CompanionRosterDefs.PrefabRoot + "/Pickup_Companion_" + e.ShortName + ".prefab";
                var pickup = AssetDatabase.LoadAssetAtPath<GameObject>(pickupPath);
                if (pickup == null || pickup.GetComponent<PickupItem>() == null)
                { Fail(sb, e, "нет pickup-префаба"); failed++; }
                else if (item.visualPrefab != null)
                {
                    string pickupOrientation = CheckVisualOrientation(pickup, item.visualPrefab);
                    if (pickupOrientation != null) { Fail(sb, e, "pickup: " + pickupOrientation); failed++; }
                }

                bool registered = false;
                if (entries != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (entries[i].item == item && entries[i].id == e.ItemId)
                        {
                            registered = true;
                            break;
                        }
                    }
                }
                if (!registered) { Fail(sb, e, $"id {e.ItemId} не в реестре"); failed++; }
            }

            if (failed == 0) Debug.Log("[CompanionRoster] Валидация PASS (20/20).\n" + sb);
            else Debug.LogError($"[CompanionRoster] Валидация FAIL: {failed} проблем.\n" + sb);
        }

        [MenuItem("ProjectC/Companions/Roster/3. Run Roster Self-Test", false, 603)]
        public static void RunSimulation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CompanionRoster] Остановите Play Mode.");
                return;
            }

            var report = new StringBuilder();
            int passed = 0;
            int failed = 0;
            Scene previous = SceneManager.GetActiveScene();
            Scene temp = default;
            GameObject ground = null;
            GameObject owner = null;

            try
            {
                StageUtility.GoToMainStage();
                temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(temp);

                ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.name = "__CompanionRosterTestGround";
                ground.layer = TestLayer;
                ground.transform.position = new Vector3(0f, -0.05f, 0f);
                ground.transform.localScale = new Vector3(400f, 0.1f, 400f);
                Physics.SyncTransforms();

                owner = new GameObject("__CompanionRosterTestOwner");
                Physics.SyncTransforms();

                foreach (var e in CompanionRosterDefs.All)
                {
                    if (RunCase(e, owner, report)) passed++;
                    else failed++;
                }
            }
            catch (Exception ex)
            {
                failed++;
                report.AppendLine("EXCEPTION: " + ex);
            }
            finally
            {
                if (owner != null) Object.DestroyImmediate(owner);
                if (ground != null) Object.DestroyImmediate(ground);
                if (temp.IsValid()) EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }

            if (failed == 0) Debug.Log($"[CompanionRoster] Self-Test PASS ({passed}/20).\n" + report);
            else Debug.LogError($"[CompanionRoster] Self-Test FAIL ({failed} из 20).\n" + report);
        }

        private static bool RunCase(CompanionRosterEntry e, GameObject owner, StringBuilder report)
        {
            string itemPath = CompanionRosterDefs.ItemRoot + "/Item_Companion_" + e.ShortName + ".asset";
            var data = AssetDatabase.LoadAssetAtPath<CompanionItemData>(itemPath);
            if (data == null || data.companionPrefab == null)
            {
                report.AppendLine($"{e.ShortName}: MISSING");
                return false;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(data.companionPrefab);
            try
            {
                var agent = instance.GetComponent<CompanionAgent>();
                if (agent == null)
                {
                    report.AppendLine($"{e.ShortName}: NO AGENT");
                    return false;
                }

                var motion = instance.GetComponent<CompanionVisualMotion>();
                if (motion != null)
                {
                    var awake = typeof(CompanionVisualMotion).GetMethod("Awake",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    awake?.Invoke(motion, null);
                    if (motion.DiscoveredPartCount == 0)
                    {
                        report.AppendLine($"{e.ShortName}: 0 animated parts");
                        return false;
                    }
                }
                else
                {
                    report.AppendLine($"{e.ShortName}: NO MOTION");
                    return false;
                }

                var baseType = typeof(CompanionAgent);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                baseType.GetField("_groundMask", flags).SetValue(agent, (LayerMask)(1 << TestLayer));
                baseType.GetField("_obstacleMask", flags).SetValue(agent, (LayerMask)0);
                var ownerVelocity = baseType.GetField("_ownerVelocity", flags);

                owner.transform.position = Vector3.zero;
                owner.transform.rotation = Quaternion.identity;
                Physics.SyncTransforms();

                agent.Initialize(owner.transform, data);

                MethodInfo simulate = agent.GetType().GetMethod("Simulate", flags);
                if (simulate == null)
                {
                    report.AppendLine($"{e.ShortName}: Simulate not found");
                    return false;
                }

                float maxDistance = 0f;
                float lastDistance = 0f;
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                bool nan = false;

                for (int i = 0; i < Steps; i++)
                {
                    owner.transform.position += new Vector3(0f, 0f, OwnerStep);
                    ownerVelocity.SetValue(agent, new Vector3(0f, 0f, OwnerStep / StepSeconds));
                    simulate.Invoke(agent, new object[] { StepSeconds });

                    Vector3 p = agent.transform.position;
                    if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)) { nan = true; break; }

                    Vector3 delta = p - owner.transform.position;
                    delta.y = 0f;
                    lastDistance = delta.magnitude;
                    maxDistance = Mathf.Max(maxDistance, lastDistance);
                    minY = Mathf.Min(minY, p.y);
                    maxY = Mathf.Max(maxY, p.y);
                }

                bool distanceOk = lastDistance < 7f && maxDistance < 9f;
                bool heightOk = e.Kind == CompanionKind.Flying
                    ? minY > 1.1f && maxY < 2.5f
                    : minY > -0.15f && maxY < 0.45f;
                bool ok = !nan && distanceOk && heightOk && motion.DiscoveredPartCount > 0;

                report.AppendLine($"{e.ShortName}: {(ok ? "PASS" : "FAIL")} parts={motion.DiscoveredPartCount} " +
                                  $"dist={lastDistance:F2}/{maxDistance:F2} y=[{minY:F2},{maxY:F2}]" +
                                  (nan ? " NaN" : string.Empty));
                return ok;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static void Fail(StringBuilder sb, CompanionRosterEntry e, string message)
        {
            sb.AppendLine($"{e.ShortName}: {message}");
        }

        /// <summary>
        /// T-COMP02: визуал обязан сохранять корневую осевую поправку FBX
        /// (у Blender-моделей это 270° X). Без неё модель ложится набок.
        /// </summary>
        private static string CheckVisualOrientation(GameObject prefab, GameObject model)
        {
            Transform visual = FindVisualRoot(prefab.transform, model);
            if (visual == null) return "не найден корень Visual";
            if (Quaternion.Angle(visual.localRotation, model.transform.localRotation) > 0.5f)
                return "осевая поправка визуала потеряна";
            return null;
        }

        private static Transform FindVisualRoot(Transform root, GameObject model)
        {
            var transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(transforms[i].gameObject) == model)
                    return transforms[i];
            }
            return null;
        }
    }
}
#endif
