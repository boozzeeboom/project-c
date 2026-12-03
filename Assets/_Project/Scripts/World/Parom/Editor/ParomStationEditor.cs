// ParomStationEditor.cs — T-PAROM-28
// Инспектор визуала станции: проверки + кнопки управления превью.

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace ProjectC.World.Parom
{
    [CustomEditor(typeof(ParomStation))]
    public class ParomStationEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var station = (ParomStation)target;

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Превью (редактор)", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.backgroundColor = new Color(0.55f, 0.9f, 0.55f);
                if (GUILayout.Button("👁 Пересоздать превью", GUILayout.Height(26)))
                {
                    station.RebuildPreview();
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = new Color(1f, 0.78f, 0.6f);
                if (GUILayout.Button("Убрать превью", GUILayout.Height(26)))
                {
                    station.ClearPreview();
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = Color.white;
            }

            EditorGUILayout.HelpBox(
                "Превью — временный объект '__PREVIEW_StationVisual' ребёнком якоря:\n" +
                "• в сцену и билд НЕ сохраняется (HideFlags.DontSave), коллайдеры выключены;\n" +
                "• повторяет позу рантайм-визуала — двигайте/вращайте якорь (его forward — куда\n" +
                "  смотрит будка) или меняйте Local Offset / Yaw Offset / Visual Scale, и превью\n" +
                "  сразу встанет так, как будет в игре;\n" +
                "• сочетается с предвизуалом ParomRoute («Показать префаб на станциях»):\n" +
                "  кабинка и будка видны вместе — удобно подгонять платформу и точку посадки.\n" +
                "В Play визуал создаётся из префаба один раз, ребёнком якоря (FO 🟢).",
                MessageType.Info);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Проверки", EditorStyles.boldLabel);

            if (station.VisualPrefab == null)
                EditorGUILayout.HelpBox(
                    "Visual Prefab пуст — станция останется пустой точкой. Назначьте префаб будки/платформы.",
                    MessageType.Info);
            else if (station.VisualPrefab.GetComponentInChildren<Renderer>(true) == null)
                EditorGUILayout.HelpBox(
                    $"В префабе '{station.VisualPrefab.name}' нет ни одного Renderer — визуал будет невидим.",
                    MessageType.Warning);

            if (station.VisualPrefab != null
                && station.VisualPrefab.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) != null)
                EditorGUILayout.HelpBox(
                    $"В префабе '{station.VisualPrefab.name}' есть NetworkObject. Станция — чистый визуал: " +
                    "рантайм такой префаб не создаст (ошибка в Console). Уберите NetworkObject из префаба.",
                    MessageType.Error);

            // Floating Origin: якорь должен ехать с корнем сцены.
            bool underWorldScene = false;
            Transform p = station.transform.parent;
            while (p != null)
            {
                if (p.name.StartsWith("WorldScene_")) { underWorldScene = true; break; }
                p = p.parent;
            }
            if (!underWorldScene)
                EditorGUILayout.HelpBox(
                    "Якорь НЕ под корнем WorldScene_* — при сдвиге мира (F8) визуал станции " +
                    "НЕ поедет с миром. Перенесите якорь под корень сцены " +
                    "(см. docs/world/parom_road/00_PAROM_DESIGN.md §4).",
                    MessageType.Error);

            if (station.transform.GetComponent<Unity.Netcode.NetworkObject>() != null)
                EditorGUILayout.HelpBox(
                    "На якоре висит NetworkObject — станции не должны быть сетевыми объектами " +
                    "(это чистый визуал). Ветка ParomRoute спавнит всё сама.",
                    MessageType.Warning);

            // Готовая копия префаба в сцене даст дубль рядом с рантайм-визуалом.
            if (station.VisualPrefab != null)
            {
                for (int i = 0; i < station.transform.childCount; i++)
                {
                    Transform child = station.transform.GetChild(i);
                    if (child.name == ParomStation.PreviewObjectName) continue;
                    if (PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) == station.VisualPrefab)
                    {
                        EditorGUILayout.HelpBox(
                            $"Под якорем уже лежит копия '{child.name}' этого префаба. В Play появится " +
                            "ещё один экземпляр (дубль). Удалите копию из сцены — визуал создаётся из префаба.",
                            MessageType.Warning);
                        break;
                    }
                }
            }
        }
    }
}
#endif
