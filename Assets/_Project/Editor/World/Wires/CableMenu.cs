using ProjectC.World.Wires;
using UnityEditor;
using UnityEngine;

namespace ProjectC.EditorTools.Wires
{
    /// <summary>Меню создания сети кабелей и профилей (T-WIRE01).</summary>
    public static class CableMenu
    {
        [MenuItem("ProjectC/Wires/1. Создать профили и материалы", false, 940)]
        public static void CreateDefaults()
        {
            CableProfile[] profiles = CableDefaults.EnsureProfiles();
            if (profiles == null) return;

            CableDefaults.EnsureSparkMaterials(out Material core, out Material glow);
            string sparks = core != null && glow != null ? "материалы искр готовы" : "материалы искр не созданы";
            Debug.Log($"[Wires] Профили готовы: {CableDefaults.ProfileFolder}; {sparks}.");
        }

        [MenuItem("ProjectC/Wires/2. Создать сеть кабелей под выделенным", false, 941)]
        public static void CreateNetworkUnderSelection()
        {
            Transform parent = Selection.activeTransform;

            var go = new GameObject("Кабели");
            Undo.RegisterCreatedObjectUndo(go, "Создать сеть кабелей");

            if (parent != null)
                Undo.SetTransformParent(go.transform, parent, "Создать сеть кабелей");

            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var network = Undo.AddComponent<CableNetwork>(go);
            CableDefaults.AssignProfiles(network);

            Selection.activeGameObject = go;

            var window = EditorWindow.GetWindow<CablePainterWindow>("Cable Studio");
            window.SetNetwork(network);
            window.Show();

            SceneView.RepaintAll();
        }
    }
}
