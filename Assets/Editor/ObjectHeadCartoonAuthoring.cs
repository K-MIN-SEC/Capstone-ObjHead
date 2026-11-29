using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadCartoonAuthoring
{
    public const float SmokeRadius=2.2f*1.2f;
    public static void ApplyData()
    {
        var smoke=AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>("Assets/GameData/Skills/common_smoke.asset");
        smoke.balancePrefix="common.smoke_cartoon";smoke.settings.explosionRadiusWorld=SmokeRadius;EditorUtility.SetDirty(smoke);
        var whisky=AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>("Assets/GameData/Skills/kettle_3.asset");
        whisky.settings.statusOwnTurns=3;EditorUtility.SetDirty(whisky);
        var art=ObjectHeadPresentation.Load();foreach(int id in new[]{21,22})
        {var effect=art.Find(id);if(effect!=null){effect.impactPrefab=null;effect.cameraImpulse=0;}}
        EditorUtility.SetDirty(art);
        var table=ObjectHeadLocalizationTable.Load();var rows=table.Entries.ToList();
        void Set(string key,string ko,string en)
        {var row=rows.FirstOrDefault(r=>r.key==key);if(row==null){row=new ObjectHeadLocalizedEntry{key=key};rows.Add(row);}row.korean=ko;row.english=en;}
        Set("liquor_skill_3_description","취기가 맞을 때마다 1중첩. 자기 턴 3회 동안 유지되며 재피격 시 갱신됩니다. 3중첩이면 만취로 다음 행동 1회를 건너뛰고 풀립니다.","Adds one tipsy stack, lasting 3 own turns and refreshing on hit. At 3 stacks, pass out and skip one own action, then recover.");
        Set("common_smoke_description","기존보다 반경이 20% 넓어진 원형 연막을 펼쳐 안쪽의 조준 표시를 가립니다.","Spreads circular smoke with 20% greater radius, obscuring aiming markers inside.");
        Set("seed_skill_1_description","착탄 지점에 매끈하게 이어진 흙더미를 만듭니다.","Builds one clean, connected earth mound at impact.");
        Set("seed_skill_2_description","조준 방향으로 흙 길을 한 번에 뻗습니다. 차징할수록 길어지며 두께는 같습니다.","Extends one straight earth path. Charge changes its length, while thickness stays the same.");
        table.ConfigureForEditor(table.DefaultLanguage,rows.ToArray());EditorUtility.SetDirty(table);
    }
    public static void ApplyAndBuild()
    {
        ObjectHeadComicAuthoring.Apply();ApplyData();AssetDatabase.SaveAssets();
        Debug.Log("[CARTOON_AUTHORING_PASS] whisky stacks, flare sweep, cartoon captions, clean seed forms, smoke radius 1.2x");
        ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
