using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    // 트레일 이펙트 시트를 충돌 이펙트와 같은 Resources/VFX 폴더에 두고, 가져오기 설정과 LaneTrailArt 에셋을 맞춥니다.
    // 이전 방식의 파일(Art/Trails의 시트·재질, TrailPuff.cs)이 남아 있으면 옮기거나 정리합니다.
    // 여러 번 실행해도 기존 에셋을 지우지 않고 내용만 갱신합니다.
    public static class LaneTrailSetup
    {
        private const string OldFolder = "Assets/Art/Trails";
        private const string OldTexturePath = OldFolder + "/Trail_Sparkle.png";
        private const string OldMaterialPath = OldFolder + "/Trail_Sparkle.mat";
        private const string OldScriptPath = "Assets/Scripts/Unity/TrailPuff.cs";
        private const string TexturePath = "Assets/Resources/VFX/" + LaneTrailArt.EffectId + ".png";
        private const string ArtPath = "Assets/Resources/LaneTrailArt.asset";

        [MenuItem("Tools/Throwing World/Setup Lane Trails")]
        public static void Apply()
        {
            if (!File.Exists(TexturePath) && File.Exists(OldTexturePath))
            {
                var error = AssetDatabase.MoveAsset(OldTexturePath, TexturePath);
                if (!string.IsNullOrEmpty(error))
                {
                    EditorUtility.DisplayDialog("라인 트레일", "시트를 옮기지 못했습니다: " + error, "확인");
                    return;
                }
            }
            if (!File.Exists(TexturePath))
            {
                EditorUtility.DisplayDialog("라인 트레일", $"{TexturePath} 파일이 없습니다.", "확인");
                return;
            }
            // 픽셀 아트 시트라 번지지 않게(Point) 하고, 칸 사이가 섞이지 않게 Clamp로 둡니다.
            var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            if (AssetDatabase.LoadAssetAtPath<LaneTrailArt>(ArtPath) == null)
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<LaneTrailArt>(), ArtPath);

            // 이전 방식에서 쓰던 재질·빈 폴더·스크립트를 정리합니다.
            AssetDatabase.DeleteAsset(OldMaterialPath);
            if (AssetDatabase.IsValidFolder(OldFolder) && AssetDatabase.FindAssets("", new[] { OldFolder }).Length == 0)
                AssetDatabase.DeleteAsset(OldFolder);
            AssetDatabase.DeleteAsset(OldScriptPath);
            AssetDatabase.SaveAssets();
            Debug.Log("라인 트레일 설정을 마쳤습니다: " + TexturePath);
        }
    }
}
