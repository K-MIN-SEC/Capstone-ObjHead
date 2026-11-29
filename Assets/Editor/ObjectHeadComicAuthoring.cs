using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ObjectHeadComicAuthoring
{
    [MenuItem("Object Head/Comic/Apply Liquor, Laser and Events")]
    public static void Apply()
    {
        var content = ObjectHeadContent.Load();
        var heads = ObjectHeadExpansionAuthoring.Slice("KettleHeads", 3, 1);
        var entry = content.Character(ObjectHeadCharacterKind.Kettle);
        entry.nameKey = "liquor_name"; entry.descriptionKey = "liquor_description"; entry.portrait = heads[0];
        var prefabPath = AssetDatabase.GetAssetPath(entry.prefab);
        var root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            root.name = "Liquor";
            var visual = new SerializedObject(root.GetComponent<CharacterVisual>());
            var images = visual.FindProperty("authoredSkillHeads"); images.arraySize = 3;
            for (int i = 0; i < 3; i++) images.GetArrayElementAtIndex(i).objectReferenceValue = heads[i];
            var renderer = (SpriteRenderer)visual.FindProperty("headRenderer").objectReferenceValue;
            renderer.sprite = heads[0];
            renderer.transform.localScale = Vector3.one * content.characterHeadVisualSize / Mathf.Max(heads[0].bounds.size.x,heads[0].bounds.size.y);
            visual.ApplyModifiedPropertiesWithoutUndo();
            var selector = new SerializedObject(root.GetComponent<DemoSkillSelector>());
            var slots = selector.FindProperty("authoredSkills"); slots.arraySize = 3;
            for (int i = 0; i < 3; i++)
            {
                var skill = AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>($"Assets/GameData/Skills/kettle_{i+1}.asset");
                skill.balancePrefix = $"skill.liquor.{i+1}"; skill.nameKey = $"liquor_skill_{i+1}";
                skill.descriptionKey = skill.nameKey + "_description"; skill.cooldown = i == 0 ? 0 : 2;
                var settings = ObjectHeadSkillSettings.CreateDefault(heads[i],Color.white,
                    i == 0 ? new Color(.55f,.85f,.2f) : new Color(1f,.7f,.2f),0,1.25f,0);
                settings.effectType = i == 0 ? SkillEffectType.SojuBurst : i == 1 ? SkillEffectType.HealBurst : SkillEffectType.WhiskyBurst;
                settings.healing = i == 1 ? 12 : 0; settings.statusDamage = i == 0 ? 4 : 0;
                settings.statusOwnTurns = i == 0 ? 2 : i == 2 ? 1 : 0;
                settings.skillId = 61+i; settings.projectileVisualDiameter = .7f;
                skill.settings = settings; EditorUtility.SetDirty(skill);
                slots.GetArrayElementAtIndex(i).objectReferenceValue = skill;
            }
            selector.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.SaveAsPrefabAsset(root,prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        var art = ObjectHeadPresentation.Load(); art.rainbowCat = null; art.rainbowSeconds = 1.1f;
        var audio = Resources.Load<ObjectHeadAudioLibrary>("ObjectHeadAudioLibrary");
        if (audio != null) { audio.rainbowLoop = null; EditorUtility.SetDirty(audio); }
        foreach (int id in new[]{61,62,63,113,114,115,116,117})
        {
            var list = art.skills.ToList(); var presentation = list.FirstOrDefault(p=>p.skillId==id);
            if (presentation == null) { presentation = new ObjectHeadSkillPresentation {skillId=id}; list.Add(presentation); art.skills=list.ToArray(); }
            presentation.flightPrefab = null; presentation.launchPrefab = null; presentation.warningPrefab = null;
            presentation.impactPrefab = null; presentation.zoneSprite = null;
            presentation.cameraImpulse = id==61 || id==63 ? .04f : 0;
        }
        ApplyData(); BuildHUD(content.uiFont);
        BuildTipsyProfile();
        var micro = ObjectHeadMicroFeedback.Load(); var profiles = micro.profiles.ToList();
        foreach(var cue in new[]{ObjectHeadMicroCue.BottleGreen,ObjectHeadMicroCue.BottleAmber})
        {
            profiles.RemoveAll(p=>p.cue==cue);
            profiles.Add(new ObjectHeadMicroProfile { cue=cue,sprite=micro.Find(ObjectHeadMicroCue.Hit)?.sprite,
                tint=cue==ObjectHeadMicroCue.BottleGreen?new Color(.45f,.85f,.25f):new Color(1f,.7f,.25f),
                count=10,size=new Vector2(.06f,.16f),lifetime=new Vector2(.25f,.55f),speed=new Vector2(1f,3f),spread=100,gravity=5,spin=240 });
        }
        micro.profiles=profiles.ToArray();EditorUtility.SetDirty(micro);
        EditorUtility.SetDirty(art);EditorUtility.SetDirty(content);AssetDatabase.SaveAssets();
        Debug.Log("[COMIC_AUTHORING] Liquor heads, laser, two round events and comic feedback applied.");
    }

    // Reapply the release additions after the legacy workbook import as well.
    public static void ApplyData()
    {
        var table=ObjectHeadLocalizationTable.Load();if(table==null)return;
        var entries=table.Entries.ToList();
        void Set(string key,string ko,string en)
        {var row=entries.FirstOrDefault(e=>e.key==key);if(row==null){row=new ObjectHeadLocalizedEntry{key=key};entries.Add(row);}row.korean=ko;row.english=en;}
        Set("liquor_name","술병","Bottles");
        Set("liquor_description","소주의 속쓰림, 맥주의 회복, 위스키의 취기로 전장을 흔듭니다.","Soju stings, beer heals, and whisky makes the victim's view wobble.");
        Set("liquor_skill_1","소주병","Soju bottle");
        Set("liquor_skill_1_description","피격된 캐릭터의 다음 두 번의 턴 종료마다 4 피해. 중복 피격은 지속시간을 갱신합니다.","4 damage at each of the victim's next two turn endings. Repeated hits refresh duration.");
        Set("liquor_skill_2","맥주병","Beer bottle");
        Set("liquor_skill_2_description","작은 범위 안의 대상 체력을 12 회복합니다. 적도 회복할 수 있습니다.","Restores 12 HP in a small area, including enemies.");
        Set("liquor_skill_3","위스키병","Whisky bottle");
        Set("liquor_skill_3_description","피격된 플레이어의 화면만 일렁입니다. 대상 자신의 다음 턴 종료 후 취기가 풀립니다.","Only the victim's player's view wobbles, until the end of the victim's next own turn.");
        Set("common_tv_description","충전 후 착탄 높이로 수평 레이저 발사. 지형을 파괴하고 경로의 모두에게 한 번씩 피해를 줍니다.","Charges a horizontal laser at impact height, cutting terrain and hitting each target once.");
        Set("help_body",
            "상대의 캐릭터를 모두 쓰러뜨리고 마지막까지 살아남으면 승리!\n\nA / D : 이동   W : 점프\n← / → : 방향   ↑ / ↓ : 조준   Space 누르기 : 힘 모으기 / 떼기 : 발사\nC : 차징 취소   1 / 2 / 3 : 캐릭터 스킬\n6 / 7 / 8 / 9 / 0 / [ : 공용머리 선택\nEsc : 공용머리 선택 취소   Tab : 턴 종료\n휠 : 카메라 확대 / 축소\n\n공격 후에도 남은 이동 시간 동안 피할 수 있습니다.\n공용머리는 맵에서 주워 사용하며 같은 팀이 공유합니다.",
            "Defeat every opposing character and be the last team standing!\n\nA / D: move   W: jump\nLeft / Right: face   Up / Down: aim   Hold Space: charge / release: fire\nC: cancel charge   1 / 2 / 3: character skills\n6 / 7 / 8 / 9 / 0 / [: select a shared head\nEsc: cancel shared head   Tab: end turn\nMouse wheel: zoom\n\nYou can still move briefly after attacking.\nPick up shared heads on the map. Teammates share the inventory.");
        table.ConfigureForEditor(table.DefaultLanguage,entries.ToArray());EditorUtility.SetDirty(table);
        ObjectHeadFeedbackAuthoring.ApplyData();
    }

    private static void BuildHUD(Font font)
    {
        var root=new GameObject("ComicHUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        try
        {
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=50;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=.5f;
            var hud=root.AddComponent<ObjectHeadComicHUD>();
            var backing=new GameObject("EventBacking",typeof(RectTransform),typeof(Image));backing.transform.SetParent(root.transform,false);
            var backingRect=backing.GetComponent<RectTransform>();backingRect.anchorMin=backingRect.anchorMax=new Vector2(.5f,1);
            backingRect.pivot=new Vector2(.5f,1);backingRect.anchoredPosition=new Vector2(0,-126);backingRect.sizeDelta=new Vector2(850,122);
            backing.GetComponent<Image>().color=new Color(.025f,.09f,.12f,.94f);backing.GetComponent<Image>().raycastTarget=false;hud.eventBacking=backing;
            Text Label(string name,Vector2 anchor,Vector2 pos,Vector2 size,int pixels,Color tint)
            {
                var go=new GameObject(name,typeof(RectTransform),typeof(Text),typeof(Outline));go.transform.SetParent(root.transform,false);
                var rect=go.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=anchor;rect.pivot=new Vector2(.5f,1);rect.anchoredPosition=pos;rect.sizeDelta=size;
                var text=go.GetComponent<Text>();text.font=font;text.fontSize=pixels;text.alignment=TextAnchor.UpperCenter;text.color=tint;text.raycastTarget=false;
                go.GetComponent<Outline>().enabled=false;text.fontStyle=FontStyle.Bold;return text;
            }
            hud.eventTitle=Label("EventTitle",new Vector2(.5f,1),new Vector2(0,-132),new Vector2(810,60),32,new Color(1f,.85f,.35f));
            hud.eventDetail=Label("EventDetail",new Vector2(.5f,1),new Vector2(0,-194),new Vector2(810,42),22,new Color(1f,.97f,.86f));
            hud.statusText=Label("LiquorStatus",new Vector2(.5f,0),new Vector2(0,167),new Vector2(1000,64),21,new Color(.9f,1f,.65f));
            PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/ComicHUD.prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void BuildTipsyProfile()
    {
        const string path="Assets/Resources/ComicTipsyProfile.asset";
        var profile=AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(path);
        if(profile==null){profile=ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();AssetDatabase.CreateAsset(profile,path);}
        if(!profile.TryGet<UnityEngine.Rendering.Universal.LensDistortion>(out var lens))
        {lens=profile.Add<UnityEngine.Rendering.Universal.LensDistortion>(true);AssetDatabase.AddObjectToAsset(lens,profile);}
        lens.intensity.Override(-.12f);lens.scale.Override(1.03f);EditorUtility.SetDirty(lens);EditorUtility.SetDirty(profile);
        if(!profile.TryGet<UnityEngine.Rendering.Universal.ChromaticAberration>(out var chromatic))
        {chromatic=profile.Add<UnityEngine.Rendering.Universal.ChromaticAberration>(true);AssetDatabase.AddObjectToAsset(chromatic,profile);}
        chromatic.intensity.Override(.5f);EditorUtility.SetDirty(chromatic);
        if(!profile.TryGet<UnityEngine.Rendering.Universal.Vignette>(out var vignette))
        {vignette=profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);AssetDatabase.AddObjectToAsset(vignette,profile);}
        vignette.intensity.Override(.2f);EditorUtility.SetDirty(vignette);
    }

    public static void ApplyAndBuild()
    {
        Apply(); ObjectHeadComicAudit.Run(); ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
