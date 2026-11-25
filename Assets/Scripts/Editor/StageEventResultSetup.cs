using System;
using System.IO;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    public static class StageEventResultSetup
    {
        [InitializeOnLoadMethod]
        private static void ScheduleOpenSceneRepair()
        {
            EditorApplication.delayCall += RepairOpenScene;
            EditorSceneManager.sceneOpened += (scene,mode) =>
            {
                if(scene.path==StageEventSetup.ScenePath) EditorApplication.delayCall += RepairOpenScene;
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if(state==PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += RepairOpenScene;
            };
        }
        private static void RepairOpenScene()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByPath(StageEventSetup.ScenePath);
            if(!scene.IsValid() || !scene.isLoaded) return;
            bool hadUnsavedEdits=scene.isDirty;
            foreach(var root in scene.GetRootGameObjects())
                foreach(var view in root.GetComponentsInChildren<StageEventView>(true)) RepairView(view);
            // Preserve unsaved user edits in memory; never silently save unrelated changes.
            if(!hadUnsavedEdits && scene.isDirty) EditorSceneManager.SaveScene(scene);
        }
        [MenuItem("Tools/Throwing World/Events/Upgrade Result Layout")]
        public static void Upgrade()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var before=EditorSceneManager.GetSceneManagerSetup();
            var scene=EditorSceneManager.OpenScene(StageEventSetup.ScenePath,Application.isBatchMode?OpenSceneMode.Single:OpenSceneMode.Additive);
            StageEventView view=null;
            foreach(var root in scene.GetRootGameObjects()) if(root.GetComponentInChildren<StageEventView>() is StageEventView found) view=found;
            if(view==null) throw new InvalidDataException("Event view missing.");
            RepairView(view);
            EditorSceneManager.SaveScene(scene);
            if(!Application.isBatchMode) { EditorSceneManager.CloseScene(scene,true); EditorSceneManager.RestoreSceneManagerSetup(before); }
        }
        public static void RepairView(StageEventView view)
        {
            EnsureManager(view);
            var so=new SerializedObject(view);
            RepairChoiceCosts(so);
            var body=(Text)so.FindProperty("body").objectReferenceValue;
            if(body==null) throw new InvalidDataException("Event story Text is missing; automatic layout repair cannot proceed.");
            var panel=body.transform.parent;
            if(panel.name=="ResultContent")
            {
                var existingViewport=panel.parent;
                var storyPanel=existingViewport.parent;
                Bind(so, "resultScroll", existingViewport.GetComponent<ScrollRect>());
                Bind(so, "changes", panel.Find("Changes")?.GetComponent<Text>());
                Bind(so, "weaponRow", panel.Find("Weapon")?.gameObject);
                Bind(so, "weaponImage", panel.Find("Weapon/WeaponImage")?.GetComponent<Image>());
                Bind(so, "weaponName", panel.Find("Weapon/WeaponName")?.GetComponent<Text>());
                Bind(so, "interactionButton", storyPanel.Find("Interact")?.GetComponent<Button>());
                BindCatalogs(so);
                so.ApplyModifiedPropertiesWithoutUndo();
                return;
            }
            var viewport=Rect("DescriptionViewport",panel,new Vector2(.07f,.51f),new Vector2(.93f,.81f));
            viewport.gameObject.AddComponent<Image>().color=new Color(0,0,0,0);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll=viewport.gameObject.AddComponent<ScrollRect>(); scroll.horizontal=false; scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped; scroll.viewport=viewport;
            var content=Rect("ResultContent",viewport,new Vector2(0,1),Vector2.one); content.pivot=new Vector2(.5f,1);
            var layout=content.gameObject.AddComponent<VerticalLayoutGroup>(); layout.spacing=22;
            layout.childControlWidth=true; layout.childControlHeight=true; layout.childForceExpandWidth=true; layout.childForceExpandHeight=false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            scroll.content=content;
            body.transform.SetParent(content,false); body.rectTransform.sizeDelta=Vector2.zero;
            var change=Label("Changes",content,body.font,27); change.gameObject.SetActive(false);
            var row=Rect("Weapon",content,Vector2.zero,Vector2.one);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=125;
            var iconRect=Rect("WeaponImage",row,new Vector2(0,0),new Vector2(.20f,1));
            var icon=iconRect.gameObject.AddComponent<Image>(); icon.preserveAspect=true; icon.raycastTarget=false;
            var name=Label("WeaponName",row,body.font,30); name.alignment=TextAnchor.MiddleLeft;
            name.rectTransform.anchorMin=new Vector2(.25f,0); name.rectTransform.anchorMax=Vector2.one;
            name.rectTransform.offsetMin=name.rectTransform.offsetMax=Vector2.zero;
            row.gameObject.SetActive(false);
            var action=Rect("Interact",panel,new Vector2(.57f,.06f),new Vector2(.93f,.15f));
            action.gameObject.AddComponent<Image>().color=new Color32(70,65,55,255);
            var button=action.gameObject.AddComponent<Button>(); button.targetGraphic=action.GetComponent<Image>();
            button.navigation=new Navigation { mode=Navigation.Mode.None };
            var label=Label("Label",action,body.font,25); label.color=new Color32(250,244,230,255); label.alignment=TextAnchor.MiddleCenter;
            action.gameObject.SetActive(false);
            so.FindProperty("resultScroll").objectReferenceValue=scroll;
            so.FindProperty("changes").objectReferenceValue=change;
            so.FindProperty("weaponRow").objectReferenceValue=row.gameObject;
            so.FindProperty("weaponImage").objectReferenceValue=icon;
            so.FindProperty("weaponName").objectReferenceValue=name;
            so.FindProperty("interactionButton").objectReferenceValue=button;
            BindCatalogs(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        // 이벤트 흐름 담당(EventManager)을 화면과 같은 오브젝트에 한 번만 붙이고 화면 참조를 연결합니다.
        private static void EnsureManager(StageEventView view)
        {
            if(!view.TryGetComponent<EventManager>(out var manager)) manager=view.gameObject.AddComponent<EventManager>();
            var so=new SerializedObject(manager);
            var field=so.FindProperty("view");
            if(field.objectReferenceValue!=view) { field.objectReferenceValue=view; so.ApplyModifiedPropertiesWithoutUndo(); }
        }
        private static void RepairChoiceCosts(SerializedObject target)
        {
            var buttons=target.FindProperty("choiceButtons");
            var costs=target.FindProperty("choiceCosts"); costs.arraySize=buttons.arraySize;
            for(int i=0;i<buttons.arraySize;i++)
            {
                var button=(Button)buttons.GetArrayElementAtIndex(i).objectReferenceValue;
                var cost=button.transform.Find("Cost")?.GetComponent<Text>();
                if(cost==null)
                {
                    var label=button.GetComponentInChildren<Text>(true);
                    label.rectTransform.anchorMax=new Vector2(.70f,1);
                    cost=Label("Cost",button.transform,label.font,22);
                    cost.rectTransform.anchorMin=new Vector2(.72f,0);
                    cost.rectTransform.anchorMax=new Vector2(.96f,1);
                    cost.alignment=TextAnchor.MiddleRight;
                    cost.color=new Color32(255,198,164,255);
                    cost.gameObject.SetActive(false);
                }
                costs.GetArrayElementAtIndex(i).objectReferenceValue=cost;
            }
        }
        private static void Bind(SerializedObject target,string field,UnityEngine.Object value)
        {
            // Retain explicitly configured references and all existing layout settings.
            if(target.FindProperty(field).objectReferenceValue!=null) return;
            if(value==null) throw new InvalidDataException("Missing event UI object for "+field);
            target.FindProperty(field).objectReferenceValue=value;
        }
        private static void BindCatalogs(SerializedObject target)
        {
            Bind(target,"skills",AssetDatabase.LoadAssetAtPath<SkillCatalog>("Assets/Data/Generated/SkillCatalog.asset"));
            Bind(target,"skillResources",AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>("Assets/Data/Generated/SkillResourceCatalog.asset"));
        }
        private static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {
            var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent,false);
            r.anchorMin=min; r.anchorMax=max; r.offsetMin=r.offsetMax=Vector2.zero; return r;
        }
        private static Text Label(string name,Transform parent,Font font,int size)
        {
            var t=Rect(name,parent,Vector2.zero,Vector2.one).gameObject.AddComponent<Text>();
            t.font=font; t.fontSize=size; t.color=new Color32(42,40,35,255); t.alignment=TextAnchor.UpperLeft;
            t.horizontalOverflow=HorizontalWrapMode.Wrap; t.verticalOverflow=VerticalWrapMode.Overflow; t.raycastTarget=false; return t;
        }
    }
}
