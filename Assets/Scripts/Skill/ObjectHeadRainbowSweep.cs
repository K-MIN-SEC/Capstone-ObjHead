using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Preserve existing asset IDs; the television presentation is now a laser.
public static class ObjectHeadRainbowSweep
{
    public static Transform Focus {get;private set;}
    public static int LastHitCount {get;private set;}
    public static IEnumerator Play(Vector2 impact,CharacterCombat owner,TerrainManager terrain,ObjectHeadSkillSettings skill)
    {
        if(terrain==null)yield break;
        var art=ObjectHeadPresentation.Load();var bounds=terrain.GetTerrainBounds();
        float start=bounds.min.x-2,end=bounds.max.x+2;
        LastHitCount=0;
        var cues=ObjectHeadActionCues.Load();
        ObjectHeadActionCues.Show(cues?.televisionPrefab,impact,ObjectHeadContent.Load().Common(CommonHeadType.RetroTV).sprite);
        GameObject beam=null;Material material=null;Transform tip=null;
        LineRenderer ink=null,color=null,core=null,band=null;
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker!=true)
        {
            beam=new GameObject("TVLaserBeam");var shader=Shader.Find("Sprites/Default");
            if(shader!=null)
            {
                material=new Material(shader);
                band=Line(beam,material,"HitBand",new Color(.2f,.86f,1f,.14f),42);
                ink=Line(beam,material,"Ink",new Color(.04f,.06f,.08f),43);
                color=Line(beam,material,"Beam",new Color(.2f,.86f,1f),44);
                core=Line(beam,material,"Core",new Color(.95f,1f,.8f),45);
            }
            tip=new GameObject("LaserTip").transform;tip.SetParent(beam.transform);
            tip.position=impact;Focus=tip;
            ObjectHeadCombatAudio.Play("charge_full",impact,.55f);
        }
        
        try
        {
            // Display the firing height before damage starts.
            for(float t=0;t<.45f;t+=Time.deltaTime)
            {Draw(band,start,end,impact.y,skill.explosionRadiusWorld*2);Draw(ink,start,end,impact.y,.025f);if(color!=null)color.enabled=false;if(core!=null)core.enabled=false;yield return null;}
            if(beam!=null)ObjectHeadCombatAudio.Play("rocket",new Vector2(start,impact.y),.65f);
            // A single full-width pulse: one target pass and one terrain edit.
            var resolveWatch=System.Diagnostics.Stopwatch.StartNew();
            if(ObjectHeadCommonAuthority.CanWrite)
            {
                foreach(var target in Object.FindObjectsByType<CharacterCombat>(FindObjectsSortMode.None))
                {
                    if(!DamageSystem.CanDamage(owner,target) || Mathf.Abs(target.KnockbackCenter.y-impact.y)>skill.explosionRadiusWorld)continue;
                    target.TakeDamage(skill.maxDamage);target.ApplyKnockback(new Vector2(skill.knockbackForce,skill.knockbackForce*.3f));LastHitCount++;
                }
                terrain.DestroyHorizontalBand(impact.y,skill.terrainRadiusPx);
            }
            resolveWatch.Stop();Debug.Log($"[LASER_RESOLVE] milliseconds={resolveWatch.Elapsed.TotalMilliseconds:F2} hits={LastHitCount}");
            ObjectHeadPresentation.Impact(112,impact,.5f);
            if(tip!=null)tip.position=impact;
            Draw(band,start,end,impact.y,skill.explosionRadiusWorld*2);
            Draw(ink,start,end,impact.y,.34f);Draw(color,start,end,impact.y,.24f);Draw(core,start,end,impact.y,.09f);
            yield return new WaitForSeconds(.12f);
            for(float t=0;t<.15f;t+=Time.deltaTime)
            {float fade=1-t/.15f;Draw(band,start,end,impact.y,skill.explosionRadiusWorld*2*fade);Draw(ink,start,end,impact.y,.26f*fade);Draw(color,start,end,impact.y,.18f*fade);Draw(core,start,end,impact.y,.065f*fade);yield return null;}
        }
        finally{Focus=null;if(beam!=null)Object.Destroy(beam);if(material!=null)Object.Destroy(material);}
    }
    private static LineRenderer Line(GameObject root,Material material,string label,Color tint,int order)
    {
        var line=new GameObject(label).AddComponent<LineRenderer>();line.transform.SetParent(root.transform,false);
        line.sharedMaterial=material;line.positionCount=2;line.useWorldSpace=true;line.startColor=line.endColor=tint;line.sortingOrder=order;return line;
    }
    private static void Draw(LineRenderer line,float from,float to,float y,float width)
    {
        if(line==null)return;line.enabled=true;
        float pixel=Camera.main!=null?Camera.main.orthographicSize*2/Mathf.Max(1,Screen.height):.01f;
        line.widthMultiplier=Mathf.Max(pixel*2,width);line.SetPosition(0,new Vector3(from,y));line.SetPosition(1,new Vector3(to,y));
    }
}
