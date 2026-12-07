using ProjectC.World.Wires;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Wires
{
    [CustomEditor(typeof(CableNetwork))]
    public sealed class CableNetworkEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var network = (CableNetwork)target;

            DrawDefaultInspector();

            if (!network.IsTransformValid(out string transformError))
                EditorGUILayout.HelpBox(transformError, MessageType.Warning);

            bool profilesMissing = false;
            for (int i = 0; i < CableNetwork.KindCount; i++)
            {
                if (network.Profiles == null || i >= network.Profiles.Length || network.Profiles[i] == null)
                {
                    profilesMissing = true;
                    break;
                }
            }

            if (profilesMissing)
                EditorGUILayout.HelpBox("Не все профили назначены — часть пролётов не соберётся.", MessageType.Warning);

            CableGeometryBuilder.BuildStats stats = CableGeometryBuilder.GetStats(network);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Статистика", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Точек: {network.AnchorCount}    Пролётов: {network.RunCount}");
            EditorGUILayout.LabelField($"Чанков: {stats.Chunks}    Тросов: {stats.Cables}");
            EditorGUILayout.LabelField($"Треугольников: {stats.Triangles:N0}    Вершин: {stats.Vertices:N0}");

            if (stats.Skipped > 0)
                EditorGUILayout.HelpBox($"Пропущено пролётов: {stats.Skipped}.", MessageType.Warning);

            EditorGUILayout.Space();

            int sparkRuns = CountSparkRuns(network);
            CableWireSparks sparks = network.GetComponent<CableWireSparks>();
            EditorGUILayout.LabelField("Искры на проводах", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Компонент: {(sparks != null ? "есть" : "нет")}    " +
                                       $"Пролётов со Sparks: {sparkRuns}");
            if (GUILayout.Button("Добавить/обновить искры"))
                CableGeometryBuilder.EnsureSparkEffects(network);

            EditorGUILayout.Space();

            if (GUILayout.Button("Открыть Cable Studio"))
            {
                var window = EditorWindow.GetWindow<CablePainterWindow>("Cable Studio");
                window.SetNetwork(network);
                window.Show();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Пересобрать"))
                    CableGeometryBuilder.RebuildNow(network);

                if (GUILayout.Button("Профили по умолчанию"))
                    CableDefaults.AssignProfiles(network);
            }

            if (GUILayout.Button("Очистить сеть"))
            {
                bool confirmed = EditorUtility.DisplayDialog("Кабели",
                    "Удалить все точки и пролёты этой сети?", "Удалить", "Отмена");
                if (!confirmed) return;

                Undo.RecordObject(network, "Кабели: очистка");
                network.ClearAll();
                EditorUtility.SetDirty(network);
                CableGeometryBuilder.RebuildNow(network);
            }
        }

        private static int CountSparkRuns(CableNetwork network)
        {
            int count = 0;
            for (int i = 0; i < network.RunCount; i++)
            {
                CableProfile profile = network.GetProfile(network.GetRun(i).Kind);
                if (profile != null && profile.Sparks) count++;
            }

            return count;
        }
    }
}
