using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadFeedbackAuthoring
{
    public static void ApplyData()
    {
        var table=ObjectHeadLocalizationTable.Load();if(table==null)return;
        var rows=table.Entries.ToList();
        void Set(string key,string ko,string en)
        {var row=rows.FirstOrDefault(r=>r.key==key);if(row==null){row=new ObjectHeadLocalizedEntry{key=key};rows.Add(row);}row.korean=ko;row.english=en;}
        Set("confirm_team","준비","Ready");Set("cancel_ready","준비 취소","Cancel ready");
        Set("liquor_skill_3_description","취한 대상은 이동 속도가 들쭉날쭉해지고 조준이 흔들립니다. 대상 플레이어의 화면이 일렁이며 다음 자기 턴 종료 후 풀립니다.","The victim's movement speed fluctuates and aim sways. Their view distorts until their next own turn ends.");
        Set("common_tv_description","경고선이 뜬 뒤 수평 레이저가 한 번 관통합니다. 같은 높이의 지형과 캐릭터를 동시에 타격합니다.","After a warning line, one horizontal laser pulse cuts terrain and strikes characters at its height.");
        table.ConfigureForEditor(table.DefaultLanguage,rows.ToArray());EditorUtility.SetDirty(table);
        var content=ObjectHeadContent.Load();
        ObjectHeadIceCloudAuthoring.ApplyData();
        var bullet=AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>("Assets/GameData/Skills/revolver_1.asset");
        for(int slot=2;slot<=3;slot++)
        {
            var flare=AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>($"Assets/GameData/Skills/revolver_{slot}.asset");
            flare.settings.projectileSprite=bullet.settings.projectileSprite;
            flare.settings.projectileColor=slot==2?new Color(.3f,1f,.4f):new Color(1f,.25f,.15f);
            flare.settings.projectileVisualDiameter=.35f;EditorUtility.SetDirty(flare);
        }
        var smoke=ObjectHeadPresentation.Load()?.Find(107);
        if(smoke!=null){smoke.impactPrefab=null;smoke.zoneSprite=null;EditorUtility.SetDirty(ObjectHeadPresentation.Load());}
        ObjectHeadCartoonAuthoring.ApplyData();
    }
    public static void ApplyAndBuild()
    {
        ObjectHeadComicAuthoring.Apply();ApplyData();AssetDatabase.SaveAssets();
        Debug.Log("[FEEDBACK_AUTHORING_PASS] flares, ready labels, ice removal, smoke fill, readable HUD, intoxication profile");
        ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
