// ParomRouteEditor.cs — T-PAROM-01
// Кастомный инспектор: кнопка перестройки тросов + проверки настройки ветки.

#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectC.World.Parom
{
    [CustomEditor(typeof(ParomRoute))]
    public class ParomRouteEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var route = (ParomRoute)target;

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Действия", EditorStyles.boldLabel);

            GUI.backgroundColor = new Color(0.4f, 0.7f, 1f);
            if (GUILayout.Button("⟳ Перестроить тросы", GUILayout.Height(28)))
            {
                route.RebuildCables();
                EditorUtility.SetDirty(route);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Предвизуал кабинки (отладка)", EditorStyles.boldLabel);

            GUI.backgroundColor = new Color(0.55f, 0.9f, 0.55f);
            if (GUILayout.Button("👁 Показать префаб на станциях (пересоздать)", GUILayout.Height(28)))
            {
                ParomRoutePreview.ShowAtStations(route);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = new Color(1f, 0.78f, 0.6f);
            if (GUILayout.Button("Убрать предвизуал", GUILayout.Height(22)))
            {
                ParomRoutePreview.Clear(route);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.HelpBox(
                "Временные объекты '__ParomPreview' под веткой: кабинка стоит ровно там, где паром " +
                "останавливается в игре (якорь + Cabin Hang Depth, yaw вдоль сегмента). В сцену и билд " +
                "НЕ сохраняются (HideFlags.DontSave), ParomTrolley на них не вешается.\n" +
                "Повторное нажатие пересоздаёт превью под текущие якоря — так удобно подгонять высоту " +
                "станций и строить платформы. В Console пишется y якоря, y кабинки и точка посадки " +
                "(верх +0.3 — тот же расчёт, что GetBoardingPoint).",
                MessageType.Info);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Визуалы станций (T-PAROM-28)", EditorStyles.boldLabel);

            SerializedObject soStations = serializedObject;
            soStations.Update();
            List<Transform> stations = ParomRoutePreview.CollectStations(soStations);
            int withComponent = 0;
            int withVisual = 0;
            int previewsOn = 0;
            for (int i = 0; i < stations.Count; i++)
            {
                if (stations[i] == null) continue;
                var station = stations[i].GetComponent<ParomStation>();
                if (station == null) continue;
                withComponent++;
                if (station.HasVisual) withVisual++;
                if (station.PreviewVisibleInEditor) previewsOn++;
            }

            EditorGUILayout.HelpBox(
                $"Станций: {stations.Count}. ParomStation: {withComponent}, с назначенным визуалом: {withVisual} " +
                $"(превью включено у {previewsOn}).\n" +
                "Визуал станции (будка/платформа/навес) назначается на самом якоре: " +
                "Add Component → Parom Station (Local Offset, Yaw Offset, Visual Scale). " +
                "Там же живое превью — по нему удобно выставлять будку под остановившуюся кабинку.",
                MessageType.Info);

            if (withComponent < stations.Count)
            {
                if (GUILayout.Button("Добавить ParomStation на якоря без компонента", GUILayout.Height(24)))
                {
                    int added = ParomRoutePreview.AddStationComponents(route);
                    EditorUtility.SetDirty(route);
                    Debug.Log($"[ParomRoute:{route.name}] ParomStation добавлен на {added} якор(ей). " +
                              "Назначьте префабы визуалов в инспекторе якорей и сохраните сцену.", route);
                    SceneView.RepaintAll();
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.backgroundColor = new Color(0.55f, 0.9f, 0.55f);
                if (GUILayout.Button("👁 Показать превью станций", GUILayout.Height(24)))
                {
                    ParomRoutePreview.SetStationPreviews(route, true);
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = new Color(1f, 0.78f, 0.6f);
                if (GUILayout.Button("Убрать превью станций", GUILayout.Height(24)))
                {
                    ParomRoutePreview.SetStationPreviews(route, false);
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = Color.white;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Проверки", EditorStyles.boldLabel);

            // Корень сцены: FO 🟢 — ветка должна быть под WorldScene_*.
            Transform root = route.transform;
            bool underWorldScene = false;
            Transform p = root.parent;
            while (p != null)
            {
                if (p.name.StartsWith("WorldScene_")) { underWorldScene = true; break; }
                p = p.parent;
            }
            if (!underWorldScene)
                EditorGUILayout.HelpBox(
                    "Ветка НЕ под корнем WorldScene_* — при сдвиге мира (F8) тросы и кабинка НЕ поедут с миром. " +
                    "Перетащите объект под корень сцены (см. docs/world/parom_road/00_PAROM_DESIGN.md §4).",
                    MessageType.Error);

            var so = serializedObject;
            Transform start = so.FindProperty("_startAnchor").objectReferenceValue as Transform;
            Transform end = so.FindProperty("_endAnchor").objectReferenceValue as Transform;
            if (start == null || end == null)
                EditorGUILayout.HelpBox(
                    "Нужны минимум 2 станции: Start Anchor и End Anchor. Без них кабинка и тросы скрыты.",
                    MessageType.Warning);

            Object prefab = so.FindProperty("_trolleyPrefab").objectReferenceValue;
            if (prefab == null)
                EditorGUILayout.HelpBox(
                    "Trolley Prefab пуст — в Play построится примитивная кабинка-заглушка. " +
                    "Назначьте FBX-модель кабинки с полом-коллайдером.",
                    MessageType.Info);
            else
            {
                // T-PAROM-23: запечённая в сцене кабинка перекрывала префаб.
                var baked = route.GetComponentInChildren<ParomTrolley>(true);
                if (baked != null)
                    EditorGUILayout.HelpBox(
                        $"Под веткой уже лежит готовая кабинка '{baked.name}' (ParomTrolley). " +
                        "При назначенном Trolley Prefab она в рантайме отключается и удаляется — " +
                        "используется префаб. Удалите этот объект из сцены.",
                        MessageType.Warning);
            }

            Object mat = so.FindProperty("_cableMaterial").objectReferenceValue;
            if (mat == null)
                EditorGUILayout.HelpBox(
                    "Cable Material пуст — тросы рисуются дефолтным материалом линий.",
                    MessageType.Info);

            var overrides = so.FindProperty("_stationDwellOverrides");
            var intermediates = so.FindProperty("_intermediateAnchors");
            int expected = 2 + (intermediates != null ? intermediates.arraySize : 0);
            if (overrides != null && overrides.arraySize > 0 && overrides.arraySize != expected)
                EditorGUILayout.HelpBox(
                    $"Station Dwell Overrides: {overrides.arraySize} значений, а станций (старт + промежуточные + конец) — {expected}. " +
                    "Пока длины не совпадут, используется общее Dwell Seconds.",
                    MessageType.Warning);

            EditorGUILayout.HelpBox(
                "Пассажир едет стоя (moving-platform carry): слой кабинки должен входить в _platformMask " +
                "префаба игрока/NPC, иначе carry не подхватит.",
                MessageType.Info);
        }
    }
}
#endif
