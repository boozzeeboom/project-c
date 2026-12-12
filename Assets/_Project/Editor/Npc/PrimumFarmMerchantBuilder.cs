#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using ProjectC.Quests;
using ProjectC.World.NpcPrimum;

namespace ProjectC.EditorTools.Npc
{
    /// <summary>
    /// T-FARMGEN02 (этап маркет-NPC): префабы стационарных фермеров-торговцев для FarmGenerator.
    ///
    /// Собирает по одному префабу на взрослую модель из каталога PrimumFarmCrowdConfig
    /// (аналогично сборке визуала в PrimumCrowdNpc.Initialize: инстанс FBX как Visual,
    /// гендерный аниматор-контроллер толпы, Speed=0), но без рантайм-компонентов толпы:
    /// PrimumCrowdNpc / NavMeshAgent / NpcController удалены — торговец стоит на месте,
    /// а E-key должен доходить до MarketZone, который генератор добавит позже сам.
    /// MarketZone в префабы НЕ кладём (его серит/ставит FarmGenerator.BuildManagers).
    ///
    /// Идемпотентно: существующие префабы перезаписываются.
    /// </summary>
    public static class PrimumFarmMerchantBuilder
    {
        private const string ConfigPath = "Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset";
        private const string OutputFolder = "Assets/_Project/Prefabs/NPC/PrimumCrowd/FarmMerchant";

        // Значения — как в шаблоне толпы (PrimumCrowdBuilder.CreateTemplate).
        private const float CapsuleRadius = 0.35f;
        private const float CapsuleHeight = 1.9f;
        private const float SphereRadius = 14f; // MarketZone.Awake перезапишет radius := tradeRadius

        [MenuItem("Tools/Project C/NPC/Primum Farm Merchant/Build Prefabs", priority = 320)]
        public static void BuildMenu() => Build(true);

        public static bool Build(bool log)
        {
            var config = AssetDatabase.LoadAssetAtPath<PrimumCrowdConfig>(ConfigPath);
            if (config == null)
            {
                Debug.LogError("[PrimumFarmMerchantBuilder] Нет конфига " + ConfigPath);
                return false;
            }

            // Общие шаблон/контроллеры — те же ассеты, что у города и ферм (GUID не трогаем).
            if (!PrimumCrowdBuilder.EnsureSharedAssets(false, out var sharedTemplate, out var sharedFemale, out var sharedMale))
            {
                Debug.LogError("[PrimumFarmMerchantBuilder] Не удалось собрать общий шаблон/контроллеры толпы.");
                return false;
            }

            var template = config.npcTemplate != null ? config.npcTemplate : sharedTemplate;
            var femaleController = config.animatorControllerFemale != null ? config.animatorControllerFemale : sharedFemale;
            var maleController = config.animatorControllerMale != null ? config.animatorControllerMale : sharedMale;
            if (template == null || femaleController == null || maleController == null)
            {
                Debug.LogError("[PrimumFarmMerchantBuilder] Нет шаблона или аниматор-контроллеров.");
                return false;
            }

            // Пул торговцев: взрослые модели фермерского каталога (Child — только в толпу).
            var pool = new List<GameObject>();
            if (config.modelCatalog != null)
            {
                for (int i = 0; i < config.modelCatalog.Length; i++)
                {
                    var model = config.modelCatalog[i];
                    if (model == null) continue;
                    if (model.name.IndexOf("Child", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    pool.Add(model);
                }
            }
            if (pool.Count == 0)
            {
                Debug.LogError("[PrimumFarmMerchantBuilder] Пул пуст: в " + ConfigPath + " нет взрослых моделей каталога.");
                return false;
            }

            EnsureFolder(OutputFolder);

            int built = 0;
            int problems = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                var model = pool[i];
                string shortName = ShortName(model);
                var controller = ResolveController(model, femaleController, maleController);
                string info;
                if (BuildOne(model, shortName, template, controller, config.childModelScale, out info))
                    built++;
                else
                    problems++;
                if (log) Debug.Log("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
            }

            AssetDatabase.SaveAssets();
            if (log)
                Debug.Log("[PrimumFarmMerchantBuilder] Готово: префабов=" + built + "/" + pool.Count +
                          ", проблем=" + problems + ", папка=" + OutputFolder);
            return problems == 0 && built == pool.Count;
        }

        private static bool BuildOne(GameObject model, string shortName, GameObject template,
            RuntimeAnimatorController controller, float childModelScale, out string info)
        {
            info = string.Empty;
            string destPath = OutputFolder + "/PrimumFarmMerchant_" + shortName + ".prefab";

            // Аудит модели до сборки: валидный humanoid-аватар (как в CollectHumanoidModels).
            if (!HasValidHumanoidAvatar(model))
            {
                info = "ПРОБЛЕМА: нет валидного humanoid-аватара у " + AssetDatabase.GetAssetPath(model);
                Debug.LogError("[PrimumFarmMerchantBuilder] " + info);
                return false;
            }
            if (controller == null)
            {
                info = "ПРОБЛЕМА: не выбран аниматор-контроллер";
                Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
                return false;
            }

            GameObject inst = PrefabUtility.InstantiatePrefab(template) as GameObject;
            if (inst == null)
            {
                info = "ПРОБЛЕМА: не удалось инстансить шаблон " + AssetDatabase.GetAssetPath(template);
                Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
                return false;
            }

            try
            {
                // Клон шаблона без префаб-связи: дальше правим сценовый объект и сохраняем своим ассетом.
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                inst.name = "PrimumFarmMerchant_" + shortName;
                inst.layer = 0;
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                // Торговец стационарен и не ведёт диалог: компоненты толпы удаляем полностью.
                var crowd = inst.GetComponent<PrimumCrowdNpc>();
                if (crowd != null) UnityEngine.Object.DestroyImmediate(crowd);
                var agent = inst.GetComponent<NavMeshAgent>();
                if (agent != null) UnityEngine.Object.DestroyImmediate(agent);
                var npcController = inst.GetComponent<NpcController>();
                if (npcController != null) UnityEngine.Object.DestroyImmediate(npcController);

                // Тело-блокатор на месте шаблонной триггер-капсулы.
                var capsule = inst.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = inst.AddComponent<CapsuleCollider>();
                capsule.isTrigger = false;
                capsule.radius = CapsuleRadius;
                capsule.height = CapsuleHeight;
                capsule.center = new Vector3(0f, CapsuleHeight * 0.5f, 0f);

                // Сфера зоны рынка: MarketZone добавит генератор, его Awake выставит radius=tradeRadius.
                var sphere = inst.GetComponent<SphereCollider>();
                if (sphere == null) sphere = inst.AddComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.radius = SphereRadius;
                sphere.center = Vector3.zero;

                // Nameplate из шаблона оставляем, но неактивным (тик директора его больше не включит).
                var plate = inst.transform.Find("Nameplate");
                if (plate != null)
                    plate.gameObject.SetActive(false);
                else
                    Debug.LogWarning("[PrimumFarmMerchantBuilder] " + shortName + ": в шаблоне нет Nameplate — пропускаем.");

                // Визуал — как в PrimumCrowdNpc.Initialize: инстанс FBX целиком (свой аватар/аниматор из ассета).
                var visual = PrefabUtility.InstantiatePrefab(model, inst.transform) as GameObject;
                if (visual == null)
                {
                    info = "ПРОБЛЕМА: не удалось инстансить модель " + AssetDatabase.GetAssetPath(model);
                    Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
                    return false;
                }
                visual.name = "Visual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
                bool isChild = model.name.IndexOf("Child", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isChild && childModelScale > 0f)
                    visual.transform.localScale = Vector3.one * childModelScale;

                var animator = visual.GetComponentInChildren<Animator>(true);
                if (animator == null)
                {
                    info = "ПРОБЛЕМА: на модели нет Animator";
                    Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
                    return false;
                }
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                // Speed остаётся дефолтным 0 контроллера PrimumCrowd_* — поза Idle.

                // Аудит: ровно один SkinnedMeshRenderer на модель.
                var skinned = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skinned.Length != 1)
                    Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": SkinnedMeshRenderer=" + skinned.Length + " (ждём 1)");

                // Подъём Visual: низ меша — в корень (аналог AlignVisualToGround; корень сейчас в начале мира).
                float lift = 0f;
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    float bottom = renderers[0].bounds.min.y;
                    for (int i = 1; i < renderers.Length; i++)
                        bottom = Mathf.Min(bottom, renderers[i].bounds.min.y);
                    lift = -bottom;
                    var lp = visual.transform.localPosition;
                    visual.transform.localPosition = new Vector3(lp.x, lp.y + lift, lp.z);
                }

                if (AssetDatabase.LoadAssetAtPath<GameObject>(destPath) != null)
                    AssetDatabase.DeleteAsset(destPath);
                var saved = PrefabUtility.SaveAsPrefabAsset(inst, destPath);
                if (saved == null)
                {
                    info = "ПРОБЛЕМА: SaveAsPrefabAsset не сохранил " + destPath;
                    Debug.LogError("[PrimumFarmMerchantBuilder] " + shortName + ": " + info);
                    return false;
                }

                info = "controller=" + controller.name + ", liftY=" + lift.ToString("F3") + ", prefab=" + destPath;
                return true;
            }
            finally
            {
                if (inst != null) UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        /// <summary>Короткое имя модели: имя FBX без суффикса _Rigged_NPC_Humanoid.</summary>
        private static string ShortName(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            string file = Path.GetFileNameWithoutExtension(path);
            return file.Replace("_Rigged_NPC_Humanoid", string.Empty);
        }

        /// <summary>
        /// Гендерный контроллер — та же логика, что PrimumNpcCrowdDirector.ResolveController:
        /// Female раньше Male; нейтральная модель (Child) получает женский набор.
        /// </summary>
        private static RuntimeAnimatorController ResolveController(GameObject model,
            RuntimeAnimatorController female, RuntimeAnimatorController male)
        {
            switch (PrimumNpcModelGenderUtil.Resolve(model))
            {
                case PrimumNpcModelGender.Male:
                    return male != null ? male : female;
                case PrimumNpcModelGender.Female:
                default:
                    return female != null ? female : male;
            }
        }

        private static bool HasValidHumanoidAvatar(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            if (string.IsNullOrEmpty(path)) return false;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Avatar avatar && avatar.isValid && avatar.isHuman) return true;
            return false;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
