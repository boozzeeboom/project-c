#if UNITY_EDITOR
namespace ProjectC.EditorTools.Stations
{
    public static class LifeSupportBuildRunner
    {
        public static void Execute()
        {
            LifeSupportPrefabBuilder.BuildAll();
        }

        public static void ExecutePrefabsOnly()
        {
            LifeSupportPrefabBuilder.ImportAndBuild();
        }

        public static void ExecuteValidate()
        {
            LifeSupportPrefabBuilder.ValidateExisting();
        }

        public static void ExecuteAudio()
        {
            UnityEngine.Debug.Log("[LifeSupportAudio] " + LifeSupportAudioBuilder.GenerateAll());
        }
    }
}
#endif
