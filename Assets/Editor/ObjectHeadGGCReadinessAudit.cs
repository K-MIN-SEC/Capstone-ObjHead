using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadGGCReadinessAudit
{
    public static void ApplyAndBuild()
    {
        ObjectHeadComicAuthoring.ApplyData();AssetDatabase.SaveAssets();
        var help=ObjectHeadLocalizationTable.Load();
        foreach(var language in new[]{ObjectHeadLanguage.Korean,ObjectHeadLanguage.English})
        {
            string value=help.Get("help_body",language);
            foreach(var key in new[]{"Space","6 / 7 / 8 / 9 / 0 / [","Tab","C"})
                if(!value.Contains(key))throw new Exception("Missing help control: "+key);
        }
        string source=File.ReadAllText("Assets/Scripts/Skill/DemoSkillSelector.cs");
        if(source.Contains("keyboard.f1Key")||source.Contains("KeyCode.F1")||source.Contains("keyboard.f2Key")||source.Contains("KeyCode.F2")||source.Contains("keyboard.f3Key")||source.Contains("KeyCode.F3"))
            throw new Exception("Release character-switch debug keys must not be enabled");
        ObjectHeadComicAudit.Run();
        Debug.Log("[GGC_READINESS_PASS] complete controls, no character-switch debug keys, comic asset and rules checks");
        ObjectHeadTitleSceneBuilder.BuildWindowsPlaytest();
    }
}
