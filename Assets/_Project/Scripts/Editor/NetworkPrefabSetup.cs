#if UNITY_EDITOR
using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using Velo.StumbleHome.Network;

namespace Velo.StumbleHome.Editor
{
    /// <summary>
    /// 에디터 컴파일 시 Resources/NetworkPlayer.prefab을 Unity 공식 API로 자동 생성한다.
    /// NGO가 유효한 GlobalObjectIdHash로 네트워크 플레이어를 스폰하도록 하기 위함이다.
    /// </summary>
    [InitializeOnLoad]
    public static class NetworkPrefabSetup
    {
        private const string PrefabPath = "Assets/_Project/Resources/NetworkPlayer.prefab";

        static NetworkPrefabSetup()
        {
            EditorApplication.delayCall += EnsurePrefab;
        }

        [MenuItem("VELO/Rebuild Network Prefab")]
        public static void EnsurePrefab()
        {
            if (Application.isPlaying) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;

            string dir = Path.GetDirectoryName(PrefabPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
                AssetDatabase.Refresh();
            }

            GameObject temp = new GameObject("NetworkPlayer");
            temp.AddComponent<NetworkObject>();
            temp.AddComponent<NetworkPlayer>();

            PrefabUtility.SaveAsPrefabAsset(temp, PrefabPath);
            Object.DestroyImmediate(temp);
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
