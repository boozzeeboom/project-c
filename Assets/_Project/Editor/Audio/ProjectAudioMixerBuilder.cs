// Project C: Project Audio Mixer Builder (T-SOUND08)
// Создаёт Assets/_Project/Resources/Audio/ProjectMixer.mixer через внутренний
// редакторский API Unity (AudioMixerController). Руками YAML микшера не пишем.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.Editor.Audio
{
    /// <summary>
    /// Строитель общего микшера проекта: Master → Music / SFX / Voice / UI.
    /// Параметры наружу: MusicVolume, SfxVolume, VoiceVolume, UiVolume.
    /// </summary>
    public static class ProjectAudioMixerBuilder
    {
        public const string MixerFolder = "Assets/_Project/Resources/Audio";
        public const string MixerAssetPath = MixerFolder + "/ProjectMixer.mixer";

        private const string ControllerTypeName = "UnityEditor.Audio.AudioMixerController";
        private const string GroupTypeName = "UnityEditor.Audio.AudioMixerGroupController";
        private const string ParameterPathTypeName = "UnityEditor.Audio.AudioGroupParameterPath";

        private const string MasterGroupName = "Master";

        private static readonly string[] ChannelNames = { "Music", "SFX", "Voice", "UI" };
        private static readonly string[] ExposedNames = { "MusicVolume", "SfxVolume", "VoiceVolume", "UiVolume" };

        [MenuItem("ProjectC/Audio/Rebuild Project Mixer")]
        public static void RebuildMenu()
        {
            Build(overwrite: true);
        }

        [MenuItem("ProjectC/Audio/Ensure Project Mixer")]
        public static void EnsureMenu()
        {
            Build(overwrite: false);
        }

        public static void Build(bool overwrite)
        {
            AudioMixer existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            if (existing != null && !overwrite)
            {
                Debug.Log("[AudioMix] ProjectMixer уже существует: " + MixerAssetPath);
                return;
            }

            EnsureFolder(MixerFolder);

            if (existing != null)
            {
                AssetDatabase.DeleteAsset(MixerAssetPath);
                existing = null;
            }

            Assembly editorAssembly = typeof(EditorWindow).Assembly;
            Type controllerType = editorAssembly.GetType(ControllerTypeName);
            Type groupType = editorAssembly.GetType(GroupTypeName);
            Type parameterPathType = editorAssembly.GetType(ParameterPathTypeName);
            if (controllerType == null || groupType == null || parameterPathType == null)
            {
                throw new InvalidOperationException("[AudioMix] Внутренний API AudioMixerController недоступен.");
            }

            MethodInfo createAtPath = controllerType.GetMethod(
                "CreateMixerControllerAtPath", BindingFlags.Public | BindingFlags.Static);
            if (createAtPath == null)
            {
                throw new MissingMethodException(ControllerTypeName, "CreateMixerControllerAtPath");
            }

            object controller = createAtPath.Invoke(null, new object[] { MixerAssetPath });
            if (controller == null)
            {
                throw new InvalidOperationException("[AudioMix] CreateMixerControllerAtPath вернул null.");
            }

            PropertyInfo masterProperty = controllerType.GetProperty("masterGroup");
            object master = masterProperty.GetValue(controller);
            if (master == null)
            {
                master = CreateGroup(controllerType, controller, groupType, MasterGroupName);
                masterProperty.SetValue(controller, master);
            }
            SetName(master, MasterGroupName);

            MethodInfo createGroup = controllerType.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo addChild = controllerType.GetMethod("AddChildToParent", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getVolumeGuid = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo addExposed = controllerType.GetMethod("AddExposedParameter", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo setValueForVolume = groupType.GetMethod("SetValueForVolume", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo targetSnapshotProperty = controllerType.GetProperty("TargetSnapshot");
            object targetSnapshot = targetSnapshotProperty.GetValue(controller);

            FieldInfo parameterField = parameterPathType.GetField("parameter", BindingFlags.Public | BindingFlags.Instance);
            ConstructorInfo parameterPathCtor = parameterPathType.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { groupType, parameterField.FieldType },
                null);
            if (parameterPathCtor == null)
            {
                throw new MissingMethodException(ParameterPathTypeName, ".ctor");
            }
            PropertyInfo exposedProperty = controllerType.GetProperty("exposedParameters");

            for (int i = 0; i < ChannelNames.Length; i++)
            {
                object group = createGroup.Invoke(controller, new object[] { ChannelNames[i], true });
                addChild.Invoke(controller, new object[] { group, master });
                SetName(group, ChannelNames[i]);

                object volumeGuid = getVolumeGuid.Invoke(group, null);
                object parameterPath = parameterPathCtor.Invoke(new[] { group, volumeGuid });
                addExposed.Invoke(controller, new object[] { parameterPath });

                // Без значения в снапшоте SetFloat(name) возвращает false, хотя параметр виден.
                if (targetSnapshot != null)
                {
                    setValueForVolume.Invoke(group, new[] { controller, targetSnapshot, (object)0f });
                }
            }

            if (targetSnapshot != null)
            {
                setValueForVolume.Invoke(master, new[] { controller, targetSnapshot, (object)0f });
            }

            RenameExposedParameters(controllerType, groupType, controller, exposedProperty, getVolumeGuid);

            EditorUtility.SetDirty((UnityEngine.Object)controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[AudioMix] ProjectMixer создан: " + MixerAssetPath);
        }

        private static object CreateGroup(Type controllerType, object controller, Type groupType, string name)
        {
            MethodInfo createGroup = controllerType.GetMethod("CreateNewGroup", BindingFlags.Public | BindingFlags.Instance);
            return createGroup.Invoke(controller, new object[] { name, true });
        }

        private static void RenameExposedParameters(
            Type controllerType, Type groupType, object controller, PropertyInfo exposedProperty, MethodInfo getVolumeGuid)
        {
            Array exposed = (Array)exposedProperty.GetValue(controller);
            if (exposed == null) return;

            FieldInfo guidField = exposed.GetType().GetElementType().GetField("guid");
            FieldInfo nameField = exposed.GetType().GetElementType().GetField("name");
            if (guidField == null || nameField == null) return;

            MethodInfo getAllGroups = controllerType.GetMethod("GetAllAudioGroupsSlow", BindingFlags.Public | BindingFlags.Instance);
            var groups = (System.Collections.IList)getAllGroups.Invoke(controller, null);
            if (groups == null) return;

            for (int i = 0; i < exposed.Length; i++)
            {
                object element = exposed.GetValue(i);
                object guid = guidField.GetValue(element);

                for (int c = 0; c < ChannelNames.Length; c++)
                {
                    object target = null;
                    for (int g = 0; g < groups.Count; g++)
                    {
                        object candidate = groups[g];
                        if (candidate == null) continue;
                        if (GetName(candidate) == ChannelNames[c])
                        {
                            target = candidate;
                            break;
                        }
                    }
                    if (target == null) continue;

                    object groupGuid = getVolumeGuid.Invoke(target, null);
                    if (Equals(groupGuid, guid))
                    {
                        nameField.SetValue(element, ExposedNames[c]);
                        exposed.SetValue(element, i);
                        break;
                    }
                }
            }

            exposedProperty.SetValue(controller, exposed);
        }

        private static string GetName(object group)
        {
            var unityObject = group as UnityEngine.Object;
            return unityObject != null ? unityObject.name : null;
        }

        private static void SetName(object group, string name)
        {
            var unityObject = group as UnityEngine.Object;
            if (unityObject != null) unityObject.name = name;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(folder);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
