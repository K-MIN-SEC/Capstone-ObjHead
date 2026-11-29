using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadIceCloudAuthoring
{
    public static void ApplyData()
    {
        var catalog=ObjectHeadContent.Load();if(catalog==null)return;
        var skill=AssetDatabase.LoadAssetAtPath<ObjectHeadSkillDefinition>("Assets/GameData/Skills/common_ice.asset");
        var icon=skill.settings.headSprite;
        var settings=ObjectHeadSkillSettings.CreateDefault(icon,Color.white,new Color(.45f,.9f,1),0,1.8f,0);
        settings.effectType=SkillEffectType.CreateTerrainCircle;settings.skillId=105;settings.commonHeadTypeId=(int)CommonHeadType.Ice;
        settings.projectileVisualDiameter=.65f;settings.terrainBurstCount=3;
        skill.settings=settings;skill.balancePrefix="common.ice_platform";skill.descriptionKey="common_ice_description";EditorUtility.SetDirty(skill);
        var entries=catalog.commonHeads.ToList();var entry=entries.FirstOrDefault(c=>c.type==CommonHeadType.Ice);
        if(entry==null){entry=new ObjectHeadCommonDefinition{type=CommonHeadType.Ice};entries.Add(entry);}
        entry.nameKey="common_ice";entry.sprite=icon;entry.skill=skill;entry.use=ObjectHeadCommonUse.Projectile;entry.spawnCount=1;
        catalog.commonHeads=entries.OrderBy(c=>(int)c.type).ToArray();EditorUtility.SetDirty(catalog);
        var art=ObjectHeadPresentation.Load();
        foreach(int id in new[]{102,105})
        {var presentation=art.Find(id);if(presentation!=null){presentation.zoneSprite=null;presentation.impactPrefab=null;presentation.cameraImpulse=0;}}
        EditorUtility.SetDirty(art);
        var micro=ObjectHeadMicroFeedback.Load();var profiles=micro.profiles.ToList();
        profiles.RemoveAll(p=>p.cue==ObjectHeadMicroCue.IceShard || p.cue==ObjectHeadMicroCue.CloudPuff);
        profiles.Add(new ObjectHeadMicroProfile{cue=ObjectHeadMicroCue.IceShard,sprite=micro.Find(ObjectHeadMicroCue.Hit)?.sprite,tint=new Color(.55f,.92f,1f),count=9,size=new Vector2(.06f,.15f),lifetime=new Vector2(.3f,.6f),speed=new Vector2(1,3),gravity=5,spread=100,spin=180});
        profiles.Add(new ObjectHeadMicroProfile{cue=ObjectHeadMicroCue.CloudPuff,sprite=micro.Find(ObjectHeadMicroCue.Dust)?.sprite,tint=new Color(.95f,.98f,1f),count=5,size=new Vector2(.12f,.3f),lifetime=new Vector2(.3f,.6f),speed=new Vector2(.3f,1),gravity=0,spread=120,endScale=1.4f});
        micro.profiles=profiles.ToArray();EditorUtility.SetDirty(micro);
        var table=ObjectHeadLocalizationTable.Load();var rows=table.Entries.ToList();
        void Set(string key,string ko,string en)
        {var row=rows.FirstOrDefault(r=>r.key==key);if(row==null){row=new ObjectHeadLocalizedEntry{key=key};rows.Add(row);}row.korean=ko;row.english=en;}
        Set("common_ice","얼음","Ice");
        Set("common_ice_description","착탄 지점에 얼음 발판을 만듭니다. 얼음 위에서는 출발·정지·방향 전환 때 미끄러집니다. 파괴할 수 있습니다.","Builds a destructible ice platform. Starting, stopping and reversing on it causes sliding.");
        table.ConfigureForEditor(table.DefaultLanguage,rows.ToArray());EditorUtility.SetDirty(table);
    }
    public static void ApplyAndBuild()
    {
        ObjectHeadComicAuthoring.Apply();ApplyData();AssetDatabase.SaveAssets();
        Debug.Log("[ICE_CLOUD_AUTHORING_PASS] real ice terrain, sliding, unified cloud silhouette, protocol 10");
        ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
