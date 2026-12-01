using System.Collections.Generic;
using ProjectC.World.Wires;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Wires
{
    /// <summary>
    /// Cable Studio: одна сеть = одна «пустышка» на район/корабль, точки правятся кистью
    /// прямо по геометрии в Scene View. Ни spline-ассетов, ни пустышек на каждую точку.
    /// T-WIRE01.
    /// </summary>
    public sealed class CablePainterWindow : EditorWindow
    {
        private enum Mode
        {
            Paint = 0,
            Point = 1,
            Edit = 2,
            Connect = 3
        }

        private static readonly string[] ModeLabels = { "Кисть", "Точки", "Правка", "Связи" };

        private CableNetwork _network;
        private Mode _mode = Mode.Paint;
        private CableKind _kind = CableKind.Cable;

        private float _step = 1.5f;
        private LayerMask _layerMask = ~0;
        private int _bundleOverride = -1;
        private float _thicknessOverride = -1f;
        private float _sagOverride = -1f;
        private float _viewRadius = 90f;
        private float _autoConnectSpan = 15f;
        private bool _autoConnectLos;

        private bool _strokeActive;
        private Vector3 _lastSampleWorld;
        private readonly List<int> _strokeAnchors = new List<int>();
        private int _selectedAnchor = -1;
        private int _pendingAnchor = -1;
        private int _chainAnchor = -1;
        private Vector2 _scroll;

        [MenuItem("ProjectC/Wires/Cable Studio", false, 951)]
        public static void Open()
        {
            var window = GetWindow<CablePainterWindow>("Cable Studio");
            window.Show();
        }

        public void SetNetwork(CableNetwork network)
        {
            _network = network;
            _selectedAnchor = -1;
            _pendingAnchor = -1;
            _chainAnchor = -1;
            _strokeAnchors.Clear();
            _strokeActive = false;
            Repaint();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
            Selection.selectionChanged -= OnSelectionChanged;
            Selection.selectionChanged += OnSelectionChanged;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            Selection.selectionChanged -= OnSelectionChanged;
        }

        private void OnSelectionChanged()
        {
            if (_network != null) return;
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return;
            CableNetwork network = selected.GetComponent<CableNetwork>();
            if (network != null) SetNetwork(network);
        }

        // ============================================================
        // Окно
        // ============================================================

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("Сеть", EditorStyles.boldLabel);
            _network = (CableNetwork)EditorGUILayout.ObjectField(_network, typeof(CableNetwork), true);

            if (_network == null)
            {
                EditorGUILayout.HelpBox("Выберите объект с CableNetwork или создайте сеть под выделенным.", MessageType.Info);
                if (GUILayout.Button("Взять из выделенного")) TakeFromSelection();
                if (GUILayout.Button("Создать сеть под выделенным")) CableMenu.CreateNetworkUnderSelection();
                EditorGUILayout.EndScrollView();
                return;
            }

            if (GUILayout.Button("Выделить объект сети")) Selection.activeGameObject = _network.gameObject;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Инструмент", EditorStyles.boldLabel);
            _mode = (Mode)GUILayout.Toolbar((int)_mode, ModeLabels);
            EditorGUILayout.HelpBox(GetModeHint(_mode), MessageType.None);

            _kind = (CableKind)EditorGUILayout.EnumPopup("Тип троса", _kind);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Параметры", EditorStyles.boldLabel);
            _step = Mathf.Max(0.1f, EditorGUILayout.FloatField("Шаг точек, м", _step));
            _viewRadius = Mathf.Max(5f, EditorGUILayout.FloatField("Радиус отрисовки, м", _viewRadius));
            int maskValue = EditorGUILayout.MaskField("Слои для кисти", _layerMask.value,
                UnityEditorInternal.InternalEditorUtility.layers);
            if (maskValue != _layerMask.value) _layerMask = maskValue;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Переопределения (-1 = из профиля)", EditorStyles.miniBoldLabel);
            _bundleOverride = EditorGUILayout.IntField("Пучок, шт", _bundleOverride);
            _thicknessOverride = EditorGUILayout.FloatField("Толщина, м", _thicknessOverride);
            _sagOverride = EditorGUILayout.FloatField("Провис, м", _sagOverride);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Автосвязь", EditorStyles.boldLabel);
            _autoConnectSpan = Mathf.Max(0.5f, EditorGUILayout.FloatField("Максимальный пролёт, м", _autoConnectSpan));
            _autoConnectLos = EditorGUILayout.Toggle("Проверять перекрытия", _autoConnectLos);
            if (GUILayout.Button("Связать свободные концы")) AutoConnect();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Сборка", EditorStyles.boldLabel);
            CableGeometryBuilder.BuildStats stats = CableGeometryBuilder.GetStats(_network);
            EditorGUILayout.LabelField($"Точек: {_network.AnchorCount}    Пролётов: {_network.RunCount}");
            EditorGUILayout.LabelField($"Чанков: {stats.Chunks}    Тросов: {stats.Cables}");
            EditorGUILayout.LabelField($"Треугольников: {stats.Triangles:N0}");
            if (stats.Skipped > 0)
                EditorGUILayout.HelpBox($"Пропущено пролётов: {stats.Skipped} (нет профиля или материала).", MessageType.Warning);

            if (GUILayout.Button("Пересобрать")) CableGeometryBuilder.RebuildNow(_network);
            if (GUILayout.Button("Профили по умолчанию")) CableDefaults.AssignProfiles(_network);

            EditorGUILayout.EndScrollView();
        }

        private static string GetModeHint(Mode mode)
        {
            switch (mode)
            {
                case Mode.Paint:
                    return "Зажмите ЛКМ и ведите по стене/балке: точки ставятся каждые «шаг» метров, пролёты создаются на отпускании.";
                case Mode.Point:
                    return "Клик — одна точка. Shift+клик — достроить пролёт от предыдущей точки.";
                case Mode.Edit:
                    return "Клик — выбрать точку, ручка — сдвинуть. Delete — удалить точку вместе с её пролётами.";
                case Mode.Connect:
                    return "Клик по точке A, затем по точке B — пролёт между ними (можно через улицу).";
                default:
                    return string.Empty;
            }
        }

        private void TakeFromSelection()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return;
            CableNetwork network = selected.GetComponent<CableNetwork>();
            if (network != null) SetNetwork(network);
        }

        // ============================================================
        // Scene View
        // ============================================================

        private void OnSceneGui(SceneView view)
        {
            if (_network == null) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (SceneView.lastActiveSceneView != view) return;

            Event current = Event.current;
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
                HandleUtility.AddDefaultControl(controlId);

            DrawNetwork();

            switch (_mode)
            {
                case Mode.Paint:
                    HandlePaint(current);
                    break;
                case Mode.Point:
                    HandlePoint(current);
                    break;
                case Mode.Edit:
                    HandleEdit(current);
                    break;
                case Mode.Connect:
                    HandleConnect(current);
                    break;
            }
        }

        private void DrawNetwork()
        {
            CableNetwork network = _network;
            Transform tr = network.transform;
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            float radiusSqr = _viewRadius * _viewRadius;

            int drawnRuns = 0;
            for (int i = 0; i < network.RunCount && drawnRuns < 1500; i++)
            {
                CableRun run = network.Runs[i];
                if (run.From < 0 || run.To < 0 || run.From >= network.AnchorCount || run.To >= network.AnchorCount)
                    continue;

                Vector3 worldA = tr.TransformPoint(network.GetAnchor(run.From).Position);
                Vector3 worldB = tr.TransformPoint(network.GetAnchor(run.To).Position);
                if ((worldA - pivot).sqrMagnitude > radiusSqr && (worldB - pivot).sqrMagnitude > radiusSqr)
                    continue;

                CableProfile profile = network.GetProfile(run.Kind);
                float ratio = profile != null ? profile.SagRatio : 0.05f;
                float sag = run.Sag > 0f ? run.Sag : Vector3.Distance(worldA, worldB) * ratio;
                Vector3 ctrl = (worldA + worldB) * 0.5f + Vector3.down * (2f * sag);

                var points = new Vector3[6];
                for (int s = 0; s < points.Length; s++)
                    points[s] = CableCurve.Evaluate(worldA, ctrl, worldB, s / (float)(points.Length - 1));

                Handles.color = new Color(1f, 1f, 1f, 0.22f);
                Handles.DrawAAPolyLine(1.5f, points);
                drawnRuns++;
            }

            for (int i = 0; i < network.AnchorCount; i++)
            {
                Vector3 world = tr.TransformPoint(network.GetAnchor(i).Position);
                if ((world - pivot).sqrMagnitude > radiusSqr) continue;

                Color color = new Color(0.85f, 0.85f, 0.85f, 0.6f);
                if (i == _selectedAnchor) color = Color.yellow;
                else if (i == _pendingAnchor) color = Color.cyan;

                Handles.color = color;
                Handles.SphereHandleCap(0, world, Quaternion.identity,
                    HandleUtility.GetHandleSize(world) * 0.06f, EventType.Repaint);
            }

            if (_strokeActive && _strokeAnchors.Count > 1)
            {
                var points = new List<Vector3>(_strokeAnchors.Count);
                for (int i = 0; i < _strokeAnchors.Count; i++)
                    points.Add(tr.TransformPoint(network.GetAnchor(_strokeAnchors[i]).Position));

                Handles.color = new Color(1f, 0.75f, 0.2f, 0.95f);
                Handles.DrawAAPolyLine(3f, points.ToArray());
            }
        }

        // ============================================================
        // Режимы
        // ============================================================

        private void HandlePaint(Event current)
        {
            if (current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                if (!TryRaycast(current.mousePosition, out RaycastHit hit)) return;

                Undo.RecordObject(_network, "Кабели: штрих");
                _strokeAnchors.Clear();
                _strokeActive = true;
                AddAnchorAt(hit);
                current.Use();
                Repaint();
                return;
            }

            if (current.type == EventType.MouseDrag && _strokeActive)
            {
                if (TryRaycast(current.mousePosition, out RaycastHit hit) &&
                    Vector3.Distance(hit.point, _lastSampleWorld) >= _step)
                {
                    AddAnchorAt(hit);
                }

                current.Use();
                SceneView.RepaintAll();
                return;
            }

            if (current.type == EventType.MouseUp && _strokeActive && current.button == 0)
            {
                FinishStroke();
                current.Use();
            }
        }

        private void HandlePoint(Event current)
        {
            if (current.type != EventType.MouseDown || current.button != 0 || current.alt) return;
            if (!TryRaycast(current.mousePosition, out RaycastHit hit)) return;

            Undo.RecordObject(_network, "Кабели: точка");
            int index = AddAnchorAt(hit);
            if (current.shift && _chainAnchor >= 0 && _chainAnchor != index)
                _network.AddRun(_chainAnchor, index, _kind, _sagOverride, _thicknessOverride, _bundleOverride);

            _chainAnchor = current.shift ? index : -1;
            CableGeometryBuilder.MarkDirty(_network, 0.2f);
            current.Use();
            Repaint();
        }

        private void HandleEdit(Event current)
        {
            if (current.type == EventType.KeyDown &&
                (current.keyCode == KeyCode.Delete || current.keyCode == KeyCode.Backspace))
            {
                if (_selectedAnchor >= 0 && _selectedAnchor < _network.AnchorCount)
                {
                    Undo.RecordObject(_network, "Кабели: удалить точку");
                    _network.RemoveAnchor(_selectedAnchor);
                    _selectedAnchor = -1;
                    CableGeometryBuilder.MarkDirty(_network, 0.2f);
                    current.Use();
                    Repaint();
                }

                return;
            }

            if (current.type == EventType.MouseDown && current.button == 0 && !current.alt)
            {
                if (TryPickAnchor(current.mousePosition, out int index))
                {
                    _selectedAnchor = index;
                    current.Use();
                    Repaint();
                }

                return;
            }

            if (_selectedAnchor < 0 || _selectedAnchor >= _network.AnchorCount) return;

            Transform tr = _network.transform;
            CableAnchor anchor = _network.GetAnchor(_selectedAnchor);
            Vector3 world = tr.TransformPoint(anchor.Position);

            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(world, Quaternion.identity);
            if (!EditorGUI.EndChangeCheck()) return;

            Undo.RecordObject(_network, "Кабели: сдвиг точки");
            anchor.Position = tr.InverseTransformPoint(moved);
            _network.SetAnchor(_selectedAnchor, anchor);
            EditorUtility.SetDirty(_network);
            CableGeometryBuilder.MarkDirty(_network);
        }

        private void HandleConnect(Event current)
        {
            if (current.type != EventType.MouseDown || current.button != 0 || current.alt) return;
            if (!TryPickAnchor(current.mousePosition, out int index)) return;

            if (_pendingAnchor < 0)
            {
                _pendingAnchor = index;
            }
            else if (_pendingAnchor != index)
            {
                Undo.RecordObject(_network, "Кабели: пролёт");
                _network.AddRun(_pendingAnchor, index, _kind, _sagOverride, _thicknessOverride, _bundleOverride);
                CableGeometryBuilder.MarkDirty(_network, 0.2f);
                _pendingAnchor = -1;
            }
            else
            {
                _pendingAnchor = -1;
            }

            current.Use();
            Repaint();
        }

        // ============================================================
        // Операции
        // ============================================================

        private int AddAnchorAt(RaycastHit hit)
        {
            CableProfile profile = _network.GetProfile(_kind);
            float offset = profile != null ? profile.AnchorOffset : 0.03f;
            Vector3 worldPosition = hit.point + hit.normal * offset;

            int index = _network.AddAnchor(worldPosition, hit.normal);
            _strokeAnchors.Add(index);
            _selectedAnchor = index;
            _lastSampleWorld = hit.point;
            EditorUtility.SetDirty(_network);
            return index;
        }

        private void FinishStroke()
        {
            for (int i = 0; i + 1 < _strokeAnchors.Count; i++)
            {
                _network.AddRun(_strokeAnchors[i], _strokeAnchors[i + 1], _kind,
                    _sagOverride, _thicknessOverride, _bundleOverride);
            }

            _strokeAnchors.Clear();
            _strokeActive = false;
            CableGeometryBuilder.MarkDirty(_network, 0.2f);
            Repaint();
        }

        private void AutoConnect()
        {
            CableNetwork network = _network;
            if (network == null) return;

            Undo.RecordObject(network, "Кабели: автосвязь");

            var ends = new List<int>();
            for (int i = 0; i < network.AnchorCount; i++)
            {
                if (network.Degree(i) <= 1) ends.Add(i);
            }

            var pairs = new List<EndPair>();
            for (int i = 0; i < ends.Count; i++)
            {
                for (int j = i + 1; j < ends.Count; j++)
                {
                    int a = ends[i];
                    int b = ends[j];
                    if (network.HasRun(a, b)) continue;

                    Vector3 pa = network.AnchorWorldPosition(a);
                    Vector3 pb = network.AnchorWorldPosition(b);
                    float distance = Vector3.Distance(pa, pb);
                    if (distance > _autoConnectSpan) continue;
                    if (_autoConnectLos && IsBlocked(pa, pb)) continue;

                    pairs.Add(new EndPair { A = a, B = b, Distance = distance });
                }
            }

            pairs.Sort((x, y) => x.Distance.CompareTo(y.Distance));

            var used = new HashSet<int>();
            int added = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                EndPair pair = pairs[i];
                if (used.Contains(pair.A) || used.Contains(pair.B)) continue;
                if (!network.AddRun(pair.A, pair.B, _kind, _sagOverride, _thicknessOverride, _bundleOverride))
                    continue;

                used.Add(pair.A);
                used.Add(pair.B);
                added++;
            }

            Debug.Log($"[Wires] Автосвязь «{network.name}»: добавлено пролётов {added}.", network);
            CableGeometryBuilder.MarkDirty(network, 0.2f);
            Repaint();
        }

        private bool IsBlocked(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.2f) return false;

            Vector3 direction = delta / length;
            return Physics.Linecast(from + direction * 0.15f, to - direction * 0.15f,
                _layerMask, QueryTriggerInteraction.Ignore);
        }

        // ============================================================
        // Пикинг
        // ============================================================

        private bool TryRaycast(Vector2 mousePosition, out RaycastHit hit)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            return Physics.Raycast(ray, out hit, 3000f, _layerMask, QueryTriggerInteraction.Ignore);
        }

        private bool TryPickAnchor(Vector2 mousePosition, out int index)
        {
            index = -1;

            Transform tr = _network.transform;
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            float bestPixels = 26f;

            for (int i = 0; i < _network.AnchorCount; i++)
            {
                Vector3 world = tr.TransformPoint(_network.GetAnchor(i).Position);
                if ((world - pivot).sqrMagnitude > _viewRadius * _viewRadius) continue;

                Vector2 gui = HandleUtility.WorldToGUIPoint(world);
                float distance = Vector2.Distance(gui, mousePosition);
                if (distance >= bestPixels) continue;

                bestPixels = distance;
                index = i;
            }

            return index >= 0;
        }

        private struct EndPair
        {
            public int A;
            public int B;
            public float Distance;
        }
    }
}
