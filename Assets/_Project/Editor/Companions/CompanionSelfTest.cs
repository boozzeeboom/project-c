// CompanionSelfTest.cs (T-COMP01)
// Меню: ProjectC/Companions/3. Run Edit-Mode Movement Self-Test
//
// Прогоняет обоих компаньонов по плоской тестовой площадке без Play Mode:
// двигает "владельца" на 21.6 м и вызывает Simulate() напрямую. Проверяет,
// что агент не падает, держит дистанцию и (для гусеничного) остаётся на земле.

#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Text;
using ProjectC.Companions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectC.EditorTools.Companions
{
    public static class CompanionSelfTest
    {
        private const string SentryItem = "Assets/_Project/Resources/Items/Companions/Item_Companion_SentryBall.asset";
        private const string CrawlerItem = "Assets/_Project/Resources/Items/Companions/Item_Companion_Crawler.asset";
        private const int TestLayer = 30;
        private const float StepSeconds = 1f / 60f;
        private const float OwnerStep = 0.09f;
        private const int Steps = 240;

        [MenuItem("ProjectC/Companions/3. Run Edit-Mode Movement Self-Test", false, 502)]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[CompanionSelfTest] Остановите Play Mode.");
                return;
            }

            var report = new StringBuilder();
            bool allPassed = true;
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
                ground.name = "__CompanionSelfTestGround";
                ground.layer = TestLayer;
                ground.transform.position = new Vector3(0f, -0.05f, 0f);
                ground.transform.localScale = new Vector3(200f, 0.1f, 200f);
                Physics.SyncTransforms();

                owner = new GameObject("__CompanionSelfTestOwner");
                Physics.SyncTransforms();

                allPassed &= RunCase(SentryItem, true, owner, report);
                allPassed &= RunCase(CrawlerItem, false, owner, report);
            }
            catch (Exception ex)
            {
                allPassed = false;
                report.AppendLine("EXCEPTION: " + ex);
            }
            finally
            {
                if (owner != null) Object.DestroyImmediate(owner);
                if (ground != null) Object.DestroyImmediate(ground);
                if (temp.IsValid()) EditorSceneManager.CloseScene(temp, true);
                if (previous.IsValid()) SceneManager.SetActiveScene(previous);
            }

            if (allPassed) Debug.Log("[CompanionSelfTest] PASS\n" + report);
            else Debug.LogError("[CompanionSelfTest] FAIL\n" + report);
        }

        private static bool RunCase(string itemPath, bool flying, GameObject owner,
            StringBuilder report)
        {
            var data = AssetDatabase.LoadAssetAtPath<CompanionItemData>(itemPath);
            if (data == null)
            {
                report.AppendLine($"{itemPath}: MISSING");
                return false;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(data.companionPrefab);
            if (instance == null)
            {
                report.AppendLine($"{data.itemName}: PREFAB MISSING");
                return false;
            }

            try
            {
                var agent = instance.GetComponent<CompanionAgent>();
                if (agent == null)
                {
                    report.AppendLine($"{data.itemName}: NO CompanionAgent");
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
                    report.AppendLine($"{data.itemName}: Simulate not found");
                    return false;
                }

                float maxDistance = 0f;
                float lastDistance = 0f;
                float minY = float.MaxValue;
                float maxY = float.MinValue;

                for (int i = 0; i < Steps; i++)
                {
                    owner.transform.position += new Vector3(0f, 0f, OwnerStep);
                    ownerVelocity.SetValue(agent, new Vector3(0f, 0f, OwnerStep / StepSeconds));
                    simulate.Invoke(agent, new object[] { StepSeconds });

                    Vector3 delta = agent.transform.position - owner.transform.position;
                    delta.y = 0f;
                    lastDistance = delta.magnitude;
                    maxDistance = Mathf.Max(maxDistance, lastDistance);
                    minY = Mathf.Min(minY, agent.transform.position.y);
                    maxY = Mathf.Max(maxY, agent.transform.position.y);
                }

                bool distanceOk = lastDistance < 6f && maxDistance < 8f;
                bool heightOk = flying
                    ? minY > 1.2f && maxY < 2.1f
                    : minY > -0.2f && maxY < 0.3f;
                bool passed = distanceOk && heightOk;

                report.AppendLine($"{data.itemName}: {(passed ? "PASS" : "FAIL")} " +
                                  $"kind={agent.Kind} dist={lastDistance:F2}/{maxDistance:F2} " +
                                  $"y=[{minY:F2},{maxY:F2}]");
                return passed;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
#endif
