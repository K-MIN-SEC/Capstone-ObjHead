using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadViewImpactAuthoring
{
    public static void ApplyAndBuild()
    {
        // Preserve the existing skills and art. Migrate only the new editable settings.
        var art=ObjectHeadPresentation.Load();
        if(art.viewImpactRevision<1)
        {
            foreach(var skill in art.skills)skill.explosive=new[]{31,32,33,43,101,111}.Contains(skill.skillId);
            art.explosionEffectScale=new Vector2(.4f,.75f);art.viewImpactRevision=1;
        }
        EditorUtility.SetDirty(art);
        const string path="Assets/Resources/ObjectHeadTerrainStyle.asset";
        var earth=AssetDatabase.LoadAssetAtPath<ObjectHeadTerrainStyle>(path);
        if(earth==null)
        {
            earth=ScriptableObject.CreateInstance<ObjectHeadTerrainStyle>();
            // Piecewise slopes make an angular earth bank, rather than round cloud lobes.
            for(int i=0;i<earth.earthMoundProfile.length;i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(earth.earthMoundProfile,i,AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(earth.earthMoundProfile,i,AnimationUtility.TangentMode.Linear);
            }
            AssetDatabase.CreateAsset(earth,path);
        }
        var table=ObjectHeadLocalizationTable.Load();var rows=table.Entries.ToList();
        var row=rows.First(r=>r.key=="seed_skill_1_description");
        row.korean="착탄 지점에 돌과 흙층이 드러난 흙더미를 만듭니다.";
        row.english="Builds an earth mound with exposed stones and soil layers.";
        table.ConfigureForEditor(table.DefaultLanguage,rows.ToArray());EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();
        Debug.Log("[VIEW_IMPACT_AUTHORING_PASS] editable earth contour and explosion profiles; per-character intoxication; protocol 12");
        ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
