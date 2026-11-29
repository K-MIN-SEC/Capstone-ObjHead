using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ObjectHeadComicAudit
{
    private static int checks;
    private static void Check(bool condition,string label)
    {checks++;if(!condition)throw new Exception("[COMIC_AUDIT_FAIL] "+label);}
    public static void Run()
    {
        checks=0;
        var content=ObjectHeadContent.Load();var entry=content.Character(ObjectHeadCharacterKind.Kettle);
        Check(content.characters.Length==7,"replacement preserves roster size");
        Check(entry.nameKey=="liquor_name"&&entry.portrait!=null,"liquor catalog entry");
        var root=PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(entry.prefab));
        try
        {
            var visual=root.GetComponent<CharacterVisual>();var selector=root.GetComponent<DemoSkillSelector>();
            var soju=selector.GetSkillSettings(0);var beer=selector.GetSkillSettings(1);var whisky=selector.GetSkillSettings(2);
            Check(soju.effectType==SkillEffectType.SojuBurst&&soju.statusDamage==4&&soju.statusOwnTurns==2,"soju 4 damage for two own turns");
            Check(soju.maxDamage==0&&soju.terrainRadiusPx==0,"soju adds no hidden blast damage");
            Check(beer.effectType==SkillEffectType.HealBurst&&beer.healing==12&&beer.maxDamage==0,"beer small heal");
            Check(whisky.effectType==SkillEffectType.WhiskyBurst&&whisky.statusOwnTurns==3&&whisky.maxDamage==0,"whisky three own turns, no explosion");
            Check(Enumerable.Range(0,3).All(i=>visual.GetSkillHeadSprite(i)!=null),"three bottle sprites bound");
            Check(visual.GetSkillHeadSprite(0)!=visual.GetSkillHeadSprite(1)&&visual.GetSkillHeadSprite(1)!=visual.GetSkillHeadSprite(2),"distinct bottle icons");
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
        Check(ObjectHeadPresentation.Load().rainbowCat==null&&Resources.Load<ObjectHeadAudioLibrary>("ObjectHeadAudioLibrary").rainbowLoop==null,"cat artwork and cat audio detached");
        Check(Resources.Load<GameObject>("ComicHUD")!=null,"editable event and status HUD exists");
        Check(Resources.Load<UnityEngine.Rendering.VolumeProfile>("ComicTipsyProfile")!=null,"drunken view shader profile included in build");
        foreach(int seed in new[]{int.MinValue,-1,0,1,6974,int.MaxValue})
        {
            for(int round=1;round<=12;round++)
            {
                var actual=ObjectHeadRoundEvents.Choose(seed,round);
                Check(actual==ObjectHeadRoundEvents.Choose(seed,round),"stable event choice");
                Check((actual!=ObjectHeadRoundEventKind.None)==(round>=2&&(round-2)%3==0),"events spaced by normal rounds");
            }
            Check(ObjectHeadRoundEvents.Choose(seed,2)!=ObjectHeadRoundEvents.Choose(seed,5),"event types alternate");
        }
        var message=new ObjectHeadGameplayMessage{eventRound=5,roundEvent=2,combatStates=new[]{new ObjectHeadCombatState{characterId="p2-s0",sojuTurns=2,sojuDamage=4,tipsyTurns=1}}};
        var copy=JsonUtility.FromJson<ObjectHeadGameplayMessage>(JsonUtility.ToJson(message));
        Check(copy.eventRound==5&&copy.roundEvent==2&&copy.combatStates[0].sojuTurns==2&&copy.combatStates[0].sojuDamage==4&&copy.combatStates[0].tipsyTurns==1,"event and liquor network round trip");
        Check(ObjectHeadNetworkProtocol.ProtocolVersion==8,"incompatible old clients excluded");
        Debug.Log($"[COMIC_AUDIT_PASS] {checks} checks");
    }
}
