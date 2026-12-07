using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    // 장비 장착 UI 스프라이트의 가져오기 설정을 맞추고, EquipmentUIArt 에셋을 만들어 RewardCatalog에 연결합니다.
    // 여러 번 실행해도 기존 에셋을 지우지 않고 내용만 갱신합니다.
    public static class EquipmentUISetup
    {
        private const string Folder = "Assets/Art/EquipUI";
        private const string ArtPath = "Assets/Data/Generated/EquipmentUIArt.asset";

        // 이름, 9-slice 테두리(픽셀). 0이면 늘리지 않는 일반 스프라이트입니다.
        private static readonly (string name, int border)[] Files =
        {
            ("Slot_Panel", 0), ("Main_Slot_Panel", 105), ("Sub_Slot_Panel", 90), ("Slot_Panel_Info", 40),
            ("Slot_Panel_Title", 0), ("Yes_Button", 45),
            ("Attack_Icon", 0), ("Durability_Icon", 0), ("Skill_Cooldown_Icon", 0),
            ("Stamina_Icon", 0), ("Projectile_Speed_Icon", 0),
            ("Line1_Up", 0), ("Line2_Mid", 0), ("Line3_Down", 0),
            ("Rarity_1", 0), ("Rarity_2", 0), ("Rarity_3", 0),
            ("Rarity_1_Round", 0), ("Rarity_2_Round", 0), ("Rarity_3_Round", 0),
            ("Reward_Card_1", 0), ("Reward_Card_2", 0), ("Reward_Card_3", 0)
        };

        [MenuItem("Tools/Throwing World/Setup Equipment UI")]
        public static void Apply()
        {
            // 하나라도 없으면 아무것도 건드리지 않고 알려 줍니다.
            var missing = Files.Where(f => !File.Exists($"{Folder}/{f.name}.png")).Select(f => f.name + ".png").ToArray();
            if (missing.Length > 0)
            {
                EditorUtility.DisplayDialog("장비 UI", $"{Folder} 폴더에 없는 파일:\n" + string.Join("\n", missing), "확인");
                return;
            }
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogImporter.AssetPath);
            if (catalog == null)
            {
                EditorUtility.DisplayDialog("장비 UI", "RewardCatalog 에셋이 없습니다. Tools > Throwing World > Import Reward Tables를 먼저 실행하세요.", "확인");
                return;
            }

            var sprites = new Dictionary<string, Sprite>();
            foreach (var file in Files) sprites[file.name] = ConfigureSprite($"{Folder}/{file.name}.png", file.border);

            var art = AssetDatabase.LoadAssetAtPath<EquipmentUIArt>(ArtPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<EquipmentUIArt>();
                AssetDatabase.CreateAsset(art, ArtPath);
            }
            var serialized = new SerializedObject(art);
            void Set(string field, string spriteName) =>
                serialized.FindProperty(field).objectReferenceValue = sprites[spriteName];
            Set("windowPanel", "Slot_Panel");
            Set("windowTitle", "Slot_Panel_Title");
            Set("mainSlot", "Main_Slot_Panel");
            Set("subSlot", "Sub_Slot_Panel");
            Set("infoPanel", "Slot_Panel_Info");
            Set("confirmButton", "Yes_Button");
            Set("attackIcon", "Attack_Icon");
            Set("durabilityIcon", "Durability_Icon");
            Set("cooldownIcon", "Skill_Cooldown_Icon");
            Set("staminaIcon", "Stamina_Icon");
            Set("speedIcon", "Projectile_Speed_Icon");
            Set("laneUp", "Line1_Up");
            Set("laneMid", "Line2_Mid");
            Set("laneDown", "Line3_Down");
            Set("rarityNormal", "Rarity_1");
            Set("rarityRare", "Rarity_2");
            Set("rarityLegendary", "Rarity_3");
            Set("rarityNormalRound", "Rarity_1_Round");
            Set("rarityRareRound", "Rarity_2_Round");
            Set("rarityLegendaryRound", "Rarity_3_Round");
            Set("rewardCardNormal", "Reward_Card_1");
            Set("rewardCardRare", "Reward_Card_2");
            Set("rewardCardLegendary", "Reward_Card_3");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(art);

            var catalogObject = new SerializedObject(catalog);
            catalogObject.FindProperty("equipmentArt").objectReferenceValue = art;
            catalogObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            Debug.Log("Equipment UI 설정을 마쳤습니다: " + ArtPath);
        }

        private static Sprite ConfigureSprite(string path, int border)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var wantedBorder = new Vector4(border, border, border, border);
            if (importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Single || importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.spriteBorder != wantedBorder)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.spriteBorder = wantedBorder;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
