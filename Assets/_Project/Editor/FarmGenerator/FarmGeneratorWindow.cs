// T-FARMGEN01: окно настройки генератора фермы.

using UnityEditor;
using UnityEngine;

namespace ProjectC.Editor.FarmGenerator
{
    public sealed class FarmGeneratorWindow : EditorWindow
    {
        private readonly FarmGenerationSettings _s = new FarmGenerationSettings();
        private Vector2 _scroll;
        private string _lastResult;

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            GUILayout.Label("Генератор фермы из Farm_parts", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Собирает префаб фермы: площадки (круг + прямоугольные), мостики, " +
                "стыковочные пады (только к прямоугольным пром-площадкам, забором к кромке), " +
                "жилые дома, склад/производство, пропсы, менеджера маркета и ремонтного менеджера. " +
                "Опор в префабе нет — адаптивные башни печёт Farm Supports в сцене.",
                MessageType.Info);
            EditorGUILayout.Space();

            _s.seed = EditorGUILayout.IntField("Seed", _s.seed);
            _s.namespaceId = EditorGUILayout.TextField("Namespace ID", _s.namespaceId);
            _s.displayName = EditorGUILayout.TextField("Display Name", _s.displayName);
            _s.randomTheme = EditorGUILayout.Toggle("Случайная тема", _s.randomTheme);
            using (new EditorGUI.DisabledScope(_s.randomTheme))
                _s.theme = (FarmMarketTheme)EditorGUILayout.EnumPopup("Тема рынка", _s.theme);

            EditorGUILayout.Space();
            _s.houses = EditorGUILayout.IntSlider("Домов (3–10)", _s.houses, 3, 10);
            _s.industrial = EditorGUILayout.IntSlider("Склад/производство (2–10)", _s.industrial, 2, 10);
            _s.dockPads = EditorGUILayout.IntSlider("Стыковочных падов", _s.dockPads, 1, 4);
            _s.propsPerPlatform = EditorGUILayout.IntSlider("Пропсов на площадку", _s.propsPerPlatform, 0, 24);
            _s.outputFolder = EditorGUILayout.TextField("Папка префабов", _s.outputFolder);

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "Пром-площадка = 1 склад/производство. Жилая площадка вмещает до 4 домов. " +
                "Число площадок подбирается автоматически под запрошенные дома и производство.",
                MessageType.None);

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Preview (лог)", GUILayout.Height(28)))
                {
                    _lastResult = FarmGenerator.PreviewToLog(_s);
                    Debug.Log(_lastResult);
                }
                if (GUILayout.Button("Сгенерировать префаб", GUILayout.Height(28)))
                {
                    var report = FarmGenerator.Generate(_s);
                    FarmGenerator.LogReport(report);
                    _lastResult = report.prefabPath + "\nдомов " + report.houses +
                                  ", пром " + report.industrial + ", падов " + report.pads +
                                  ", проблем " + report.problems.Count;
                }
            }

            if (!string.IsNullOrEmpty(_lastResult))
            {
                EditorGUILayout.Space();
                EditorGUILayout.TextArea(_lastResult, GUILayout.MinHeight(80));
            }

            EditorGUILayout.EndScrollView();
        }
    }
}
