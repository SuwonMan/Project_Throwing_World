using System;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    // 오른쪽 위 X에 쓰는 정사각형 버튼 그림의 가져오기 설정을 맞추고 RewardCatalog에 연결합니다.
    // 여러 번 실행해도 기존 에셋을 지우지 않고 내용만 갱신합니다.
    public static class ExitIconSetup
    {
        private const string IconPath = "Assets/Art/RewardUI/Exit_Button_S.Png";

        [MenuItem("Tools/Throwing World/Setup Exit Icon")]
        public static void Apply()
        {
            var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("닫기 버튼 그림이 없습니다: " + IconPath);
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogImporter.AssetPath);
            if (catalog == null) throw new InvalidOperationException("RewardCatalog 에셋이 없습니다.");

            // 원본은 1254px이지만 화면에는 130px로 그리므로 256px로 줄여 부드럽게 표시합니다.
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            ClearSlices(importer);
            importer.SaveAndReimport();

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
            if (sprite == null) throw new InvalidOperationException("스프라이트를 불러오지 못했습니다: " + IconPath);
            catalog.closeButton = sprite;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            Debug.Log("닫기 버튼 그림을 연결했습니다: " + IconPath);
        }

        // Multiple로 처음 가져올 때 생긴 자동 슬라이스는 Single로 바꿔도 .meta에 남으므로 지웁니다.
        private static void ClearSlices(TextureImporter importer)
        {
            var serialized = new SerializedObject(importer);
            foreach (var name in new[] { "m_SpriteSheet.m_Sprites", "m_SpriteSheet.m_NameFileIdTable", "m_InternalIDToNameTable" })
            {
                var list = serialized.FindProperty(name)
                    ?? throw new InvalidOperationException("가져오기 설정에 없는 항목입니다: " + name);
                list.ClearArray();
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
