#if UNITY_EDITOR
using UnityEditor;

namespace Velo.StumbleHome.Editor
{
    /// <summary>
    /// Resources/Characters 아래의 Meshy FBX 파일을 자동으로 Humanoid 리그로 임포트한다.
    /// 수동으로 Rig -> Humanoid -> Apply를 누르지 않아도 바로 뼈대가 잡힌다.
    /// </summary>
    public sealed class CharacterModelImporter : AssetPostprocessor
    {
        private const string CharactersRoot = "Assets/_Project/Resources/Characters/";

        private void OnPreprocessModel()
        {
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith(CharactersRoot)) return;
            if (!assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) return;

            ModelImporter importer = assetImporter as ModelImporter;
            if (importer == null) return;

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.isReadable = false;
        }
    }
}
#endif
