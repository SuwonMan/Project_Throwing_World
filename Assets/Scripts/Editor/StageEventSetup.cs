using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    public static class StageEventSetup
    {
        public const string CatalogPath = "Assets/Data/CommonEvents/StageEventCatalog.asset";
        public const string ScenePath = "Assets/Scenes/CommonEvent.unity";
        private const string Art = "Assets/Art/CommonEvents/";

        [MenuItem("Tools/Throwing World/Events/Import Common Event Data")]
        public static void Import()
        {
            var eventRows = CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/Events.csv"));
            var resultRows = CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/Results.csv"));
            if (string.Join(",",eventRows[0].Fields) != "event_id,saved_event_id,title,introduction" ||
                string.Join(",",resultRows[0].Fields) != "event_id,choice_number,choice_text,script_id,probability,sequence_type,result_text,portrait")
                throw new InvalidDataException("Unexpected common event CSV header.");
            var goldDrops = ReadGoldDrops();
            var entries = new List<StageEventCatalog.Entry>();
            var eventIds = new HashSet<string>();
            var usedResults = new HashSet<string>();
            foreach (var row in eventRows.Skip(1))
            {
                var f = row.Fields;
                if (f.Count != 4 || !eventIds.Add(f[0])) throw new InvalidDataException("Duplicate or malformed event.");
                var choices = new List<EventChoice>();
                foreach (var group in resultRows.Skip(1).Where(r => r.Fields[0] == f[0]).GroupBy(r => r.Fields[1]).OrderBy(g => int.Parse(g.Key)))
                {
                    var first = group.First().Fields;
                    var results = new List<EventResult>();
                    foreach (var item in group)
                    {
                        var r = item.Fields;
                        if (r.Count != 8 || !usedResults.Add(r[3]) || r[2] != first[2]) throw new InvalidDataException("Invalid result or inconsistent choice text.");
                        results.Add(new EventResult { scriptId=r[3], probability=double.Parse(r[4],CultureInfo.InvariantCulture),
                            sequenceType=r[5], text=r[6], portrait=r[7],
                            goldDrop=goldDrops.TryGetValue(r[3], out var gold) ? gold.kind : throw new InvalidDataException("Missing gold_drop row for "+r[3]),
                            hpCost=gold.hpCost, statLevelUp=gold.stat });
                    }
                    choices.Add(new EventChoice { number=int.Parse(group.Key), text=first[2], results=results.ToArray() });
                }
                var data = new EventData { eventId=f[0], savedEventId=f[1], title=f[2], introduction=f[3], choices=choices.ToArray() };
                data.Validate();
                string name = f[0] == "M_EV_01" ? "이벤트 상인 " : f[0] == "M_EV_02" ? "이벤트 도박꾼 " : null;
                var entry = new StageEventCatalog.Entry { data=data, normal=LoadSprite(name == null ? "이벤트 유물.png" : name+"기본값.png") };
                if (name != null) { entry.happy=LoadSprite(name+"기쁨.png"); entry.surprised=LoadSprite(name+"당황.png"); }
                if (f[0] == "M_EV_01") entry.hostile=LoadSprite(name+"적대.png");
                foreach (var c in data.choices) foreach (var r in c.results)
                    if (entry.Portrait(r.portrait) == null) throw new InvalidDataException("Missing portrait for "+r.scriptId);
                entries.Add(entry);
            }
            if (entries.Count != 3 || usedResults.Count != 13 || resultRows.Count != 14)
                throw new InvalidDataException("Expected three common events and thirteen results.");
            var existing = AssetDatabase.LoadAssetAtPath<StageEventCatalog>(CatalogPath);
            if (existing == null) { existing=ScriptableObject.CreateInstance<StageEventCatalog>(); AssetDatabase.CreateAsset(existing,CatalogPath); }
            existing.events=entries.ToArray(); EditorUtility.SetDirty(existing); AssetDatabase.SaveAssets();
        }
        // 결과별 골드 종류(gold_drop), 선택 체력 비용(choice_cost), 능력치 레벨 상승(stat_level_up)을 PreviewChanges.csv에서 읽습니다.
        // 통합 런이 선택지 비용을 판정하고 결과를 반영할 때 씁니다.
        private static Dictionary<string, (string kind, int hpCost, string stat)> ReadGoldDrops()
        {
            var rows = CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/PreviewChanges.csv"));
            int column = rows[0].Fields.IndexOf("gold_drop"), costColumn = rows[0].Fields.IndexOf("choice_cost"),
                statColumn = rows[0].Fields.IndexOf("stat_level_up");
            if (rows[0].Fields.Count == 0 || rows[0].Fields[0] != "script_id" || column < 0 || costColumn < 0 || statColumn < 0)
                throw new InvalidDataException("PreviewChanges.csv needs script_id, choice_cost, gold_drop and stat_level_up columns.");
            var result = new Dictionary<string, (string, int, string)>();
            foreach (var row in rows.Skip(1))
            {
                var f = row.Fields;
                string kind = f.Count > column ? f[column].Trim() : "";
                if (kind is not ("" or EventResult.EarnGold or EventResult.SpentGold or "ELITE"))
                    throw new InvalidDataException($"Unknown gold_drop '{kind}' for {f[0]}.");
                string stat = f.Count > statColumn ? f[statColumn].Trim() : "";
                try { EventResult.ParseStat(stat); }
                catch (ArgumentException) { throw new InvalidDataException($"Unknown stat_level_up '{stat}' for {f[0]}."); }
                if (!result.TryAdd(f[0], (kind, HpCost(f.Count > costColumn ? f[costColumn] : "", f[0]), stat)))
                    throw new InvalidDataException("Duplicate gold_drop row for "+f[0]);
            }
            return result;
        }
        // choice_cost는 현재 "현재 체력 -N" 형식만 씁니다. 다른 문구는 런에 반영할 수 없으므로 오류로 알립니다.
        private static int HpCost(string text, string scriptId)
        {
            text = text.Trim();
            if (text.Length == 0) return 0;
            var match = System.Text.RegularExpressions.Regex.Match(text, @"^현재 체력 -(\d+)$");
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int cost) || cost <= 0)
                throw new InvalidDataException($"Unsupported choice_cost '{text}' for {scriptId}.");
            return cost;
        }
        private static Sprite LoadSprite(string file)
        {
            string path=Art+file;
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException(path);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType=TextureImporterType.Sprite; importer.spriteImportMode=SpriteImportMode.Single;
                importer.alphaIsTransparency=true; importer.mipmapEnabled=false; importer.filterMode=FilterMode.Bilinear;
                importer.textureCompression=TextureImporterCompression.Uncompressed; importer.maxTextureSize=2048;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        [MenuItem("Tools/Throwing World/Events/Create Presentation Scene")]
        public static void CreateScene()
        {
            Import();
            // Never overwrite a scene that the user may have adjusted.
            if (File.Exists(ScenePath)) { Debug.Log("CommonEvent scene already exists; preserved."); return; }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var previous=SceneManagerSetup();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            var camera=new GameObject("EventCamera").AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color32(22,25,25,255);
            camera.orthographic=true; camera.transform.position=new Vector3(0,0,-10);
            var canvas=new GameObject("EventCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera; canvas.planeDistance=1;
            var scaler=canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080); scaler.matchWidthOrHeight=0.5f;
            var safe=Rect("SafeArea",canvas.transform,Vector2.zero,Vector2.one);
            var portraitRect=Rect("Portrait",safe,new Vector2(.04f,.05f),new Vector2(.47f,.95f));
            var portrait=portraitRect.gameObject.AddComponent<Image>(); portrait.preserveAspect=true; portrait.raycastTarget=false;
            var panel=Rect("StoryPanel",safe,new Vector2(.50f,.10f),new Vector2(.95f,.90f));
            panel.gameObject.AddComponent<Image>().color=new Color32(235,224,200,255);
            var font=AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/NotoSansKR-Battle.ttf");
            if (font == null) throw new InvalidDataException("Existing Korean font is required.");
            var heading=Text("Heading",panel,new Vector2(.07f,.83f),new Vector2(.93f,.95f),font,38);
            heading.fontStyle=FontStyle.Bold;
            var body=Text("Story",panel,new Vector2(.07f,.51f),new Vector2(.93f,.81f),font,27);
            var buttons=new Button[4];
            for(int i=0;i<4;i++)
            {
                float top=.46f-i*.105f;
                var rect=Rect("Choice"+(i+1),panel,new Vector2(.07f,top-.085f),new Vector2(.93f,top));
                var image=rect.gameObject.AddComponent<Image>(); image.color=new Color32(70,65,55,255);
                var button=rect.gameObject.AddComponent<Button>(); button.targetGraphic=image;
                button.navigation=new Navigation { mode=Navigation.Mode.None };
                var label=Text("Label",rect,new Vector2(.04f,0),new Vector2(.96f,1),font,23);
                label.color=new Color32(250,244,230,255); label.alignment=TextAnchor.MiddleLeft;
                buttons[i]=button;
            }
            var view=canvas.gameObject.AddComponent<StageEventView>();
            var serialized=new SerializedObject(view);
            serialized.FindProperty("catalog").objectReferenceValue=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(CatalogPath);
            serialized.FindProperty("safeArea").objectReferenceValue=safe;
            serialized.FindProperty("portrait").objectReferenceValue=portrait;
            serialized.FindProperty("heading").objectReferenceValue=heading;
            serialized.FindProperty("body").objectReferenceValue=body;
            var array=serialized.FindProperty("choiceButtons"); array.arraySize=4;
            for(int i=0;i<4;i++) array.GetArrayElementAtIndex(i).objectReferenceValue=buttons[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            view.ShowEvent("M_EV_01");
            EditorSceneManager.SaveScene(scene,ScenePath);
            if (!Application.isBatchMode) { EditorSceneManager.CloseScene(scene,true); EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }
        public const string EquipmentArtPath = "Assets/Data/Generated/EquipmentUIArt.asset";
        // 이벤트 출력 패널(StoryPanel)의 바탕을 장착 창 무기 스탯 패널 그림(infoPanel)으로 바꿉니다(2026-12-03 사용자 결정).
        // 선택지 버튼(Choice1~4)에는 사용자 선택지 그림(EventPannel_Choose_Icon)을 입힙니다.
        // 패널 위치·크기·자식은 그대로 두고 Image의 그림·9분할·색만 맞춥니다. 이미 같으면 씬을 저장하지 않습니다.
        [MenuItem("Tools/Throwing World/Events/Apply Story Panel Art")]
        public static void ApplyStoryPanelArt()
        {
            var art=AssetDatabase.LoadAssetAtPath<EquipmentUIArt>(EquipmentArtPath);
            if (art == null || art.infoPanel == null) throw new FileNotFoundException("Equipment info panel art is missing: "+EquipmentArtPath);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            try
            {
                Image panel=null;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var image in root.GetComponentsInChildren<Image>(true))
                        if (image.name == "StoryPanel") panel=image;
                if (panel == null) throw new InvalidDataException("StoryPanel not found in "+ScenePath);
                bool changed=ApplyChoiceArt(panel);
                changed|=ApplyInteractArt(panel);
                // 기준 해상도(1920×1080)에서 패널이 차지하는 크기로 테두리 축소 비율을 정합니다(장착 창 정보 패널과 같은 방식).
                var rect=panel.rectTransform;
                var size=ReferenceSize(rect);
                var sprite=art.infoPanel;
                float multiplier=Mathf.Max(sprite.rect.width/size.x,sprite.rect.height/size.y);
                changed|=ApplySliced(panel,sprite,multiplier);
                if (changed) EditorSceneManager.SaveScene(scene);
            }
            finally { if (UnityEngine.SceneManagement.SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene,true); }
        }
        public const string ChoiceArtPath = "Assets/Resources/StageMap/EventPannel_Choose_Icon.png";
        // 선택지 버튼(Choice1~4)에 사용자 선택지 그림을 9분할로 입힙니다. 그림이 없으면 기존 단색을 그대로 둡니다.
        // 버튼 색 전환(누름·선택 불가)은 Button의 색 틴트가 흰 그림 위에 그대로 적용됩니다.
        private static bool ApplyChoiceArt(Image panel)
        {
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(ChoiceArtPath);
            if (sprite == null) { Debug.LogWarning("Choice art is missing; choice buttons keep their color: "+ChoiceArtPath); return false; }
            var panelSize=ReferenceSize(panel.rectTransform);
            bool changed=false;
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                if (!button.name.StartsWith("Choice")) continue;
                var rect=button.GetComponent<RectTransform>();
                var size=new Vector2(panelSize.x*(rect.anchorMax.x-rect.anchorMin.x),panelSize.y*(rect.anchorMax.y-rect.anchorMin.y))+rect.sizeDelta;
                changed|=ApplySliced(button.GetComponent<Image>(),sprite,Mathf.Max(sprite.rect.width/size.x,sprite.rect.height/size.y));
            }
            return changed;
        }
        public const string InteractArtPath = "Assets/Resources/StageMap/Panel_Gray.png";
        // 결과 화면의 "확인"(Interact) 버튼에 회색 버튼 판(2026-12-04 사용자 제작)을 9분할로 입힙니다. 그림은 StageMapHudIconImporter가 잘라 둔 스프라이트입니다.
        private static bool ApplyInteractArt(Image panel)
        {
            Sprite sprite=null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(InteractArtPath)) if (asset is Sprite found) { sprite=found; break; }
            if (sprite == null) { Debug.LogWarning("Interact art is missing; the button keeps its color: "+InteractArtPath); return false; }
            var interact=panel.transform.Find("Interact");
            if (interact == null) return false;
            var panelSize=ReferenceSize(panel.rectTransform);
            var rect=interact.GetComponent<RectTransform>();
            var size=new Vector2(panelSize.x*(rect.anchorMax.x-rect.anchorMin.x),panelSize.y*(rect.anchorMax.y-rect.anchorMin.y))+rect.sizeDelta;
            return ApplySliced(interact.GetComponent<Image>(),sprite,Mathf.Max(sprite.rect.width/size.x,sprite.rect.height/size.y));
        }
        private static Vector2 ReferenceSize(RectTransform rect) =>
            new Vector2(1920f*(rect.anchorMax.x-rect.anchorMin.x),1080f*(rect.anchorMax.y-rect.anchorMin.y))+rect.sizeDelta;
        private static bool ApplySliced(Image image,Sprite sprite,float multiplier)
        {
            if (image.sprite == sprite && image.type == Image.Type.Sliced && image.color == Color.white &&
                Mathf.Approximately(image.pixelsPerUnitMultiplier,multiplier)) return false;
            Undo.RecordObject(image,"Apply Event Art");
            image.sprite=sprite; image.type=Image.Type.Sliced; image.color=Color.white; image.pixelsPerUnitMultiplier=multiplier;
            EditorUtility.SetDirty(image);
            return true;
        }
        private static SceneSetup[] SceneManagerSetup() => EditorSceneManager.GetSceneManagerSetup();
        private static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); rect.anchorMin=min; rect.anchorMax=max; rect.offsetMin=rect.offsetMax=Vector2.zero;
            return rect;
        }
        private static Text Text(string name,Transform parent,Vector2 min,Vector2 max,Font font,int size)
        {
            var label=Rect(name,parent,min,max).gameObject.AddComponent<Text>(); label.font=font; label.fontSize=size;
            label.color=new Color32(42,40,35,255); label.alignment=TextAnchor.UpperLeft;
            label.horizontalOverflow=HorizontalWrapMode.Wrap; label.verticalOverflow=VerticalWrapMode.Overflow;
            label.raycastTarget=false; return label;
        }
        public static void Capture()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Capture runs only in the isolated batch project.");
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var view=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            StageEventResultPreview.Attach();
            view.InteractionRequested += (id,result) => { };
            var camera=UnityEngine.Object.FindFirstObjectByType<Camera>();
            var rt=new RenderTexture(1920,1080,24); camera.targetTexture=rt;
            Directory.CreateDirectory("EventCaptures");
            var catalog=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(CatalogPath);
            foreach(var e in catalog.events)
            {
                view.ShowEvent(e.data.eventId); Render(e.data.eventId,camera,rt);
                foreach(var c in e.data.choices) foreach(var r in c.results)
                {
                    view.ShowResult(r.scriptId);
                    // 골드는 보상 표(GoldDrop)에서 뽑으므로 캡처에는 고정 금액을 넣지 않습니다.
                    string changes=r.scriptId=="M_EV_S_08" || r.scriptId=="M_EV_S_12" ? "현재 체력 -10" : r.scriptId=="M_EV_S_10" ? "최대 체력 +10" : "";
                    view.SetOutcomeDetails(r.scriptId,changes,r.IsWeapon ? "SK_CARROT" : null);
                    Render(r.scriptId,camera,rt);
                }
            }
            camera.targetTexture=null; rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
        private static void Render(string id,Camera camera,RenderTexture target)
        {
            Canvas.ForceUpdateCanvases(); camera.Render(); var before=RenderTexture.active; RenderTexture.active=target;
            var texture=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0); texture.Apply();
            File.WriteAllBytes("EventCaptures/"+id+".png",texture.EncodeToPNG());
            RenderTexture.active=before; UnityEngine.Object.DestroyImmediate(texture);
        }
    }
    [CustomEditor(typeof(StageEventView))]
    public sealed class StageEventViewInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("화면 확인 전용입니다. 지급·전투·지도 진행은 실행하지 않습니다.",MessageType.Info);
            if(!Application.isPlaying) return;
            StageEventResultPreview.Attach();
            EditorGUILayout.LabelField("결과/전환 테스트 입력 · 실제 지급 없음");
            EditorGUI.BeginChangeCheck();
            StageEventResultPreview.Floor=EditorGUILayout.IntSlider("테스트 층",StageEventResultPreview.Floor,1,3);
            StageEventResultPreview.Gold=Mathf.Max(0,EditorGUILayout.IntField("테스트 입장 골드",StageEventResultPreview.Gold));
            // 표시 중인 선택지의 비용 판정을 바로 갱신합니다.
            if(EditorGUI.EndChangeCheck()) StageEventResultPreview.RefreshChoices();
            StageEventResultPreview.WeaponId=EditorGUILayout.TextField("테스트 무기 ID",StageEventResultPreview.WeaponId);
            StageEventResultPreview.UseTableChanges=EditorGUILayout.Toggle("보상 표 추첨 사용 (끄면 아래 수동 입력)",StageEventResultPreview.UseTableChanges);
            StageEventResultPreview.ChangeText=EditorGUILayout.TextField("변화 표시 문구",StageEventResultPreview.ChangeText);
            if(GUILayout.Button("현재 결과에 테스트 입력 표시")) StageEventResultPreview.ApplyDetails();
            if(GUILayout.Button("이벤트 화면으로 돌아오기")) StageEventResultPreview.Reset();
            EditorGUILayout.LabelField(StageEventResultPreview.LastAction);
            if(!string.IsNullOrEmpty(StageEventResultPreview.Unresolved)) EditorGUILayout.HelpBox(StageEventResultPreview.Unresolved,MessageType.Warning);
            var view=(StageEventView)target;
            // 화면에 연결된 카탈로그를 그대로 씁니다(별도로 에셋을 다시 불러오지 않음).
            var catalog=view.Catalog;
            foreach(var e in catalog.events)
                if(GUILayout.Button(e.data.eventId+" 진입 화면")) view.ShowEvent(e.data.eventId);
            if(view.CurrentEventId == null) return;
            foreach(var c in catalog.Find(view.CurrentEventId).data.choices) foreach(var r in c.results)
                if(GUILayout.Button(r.scriptId+" 결과 확인")) view.ShowResult(r.scriptId);
        }
    }
}
