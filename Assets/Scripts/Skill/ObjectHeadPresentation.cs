using System;
using UnityEngine;

[Serializable]
public sealed class ObjectHeadSkillPresentation
{
    public int skillId;
    public bool explosive;
    public Sprite zoneSprite;
    public Color zoneTint = Color.white;
    public GameObject launchPrefab;
    public GameObject flightPrefab;
    public GameObject impactPrefab;
    public GameObject warningPrefab;
    [Min(.1f)] public float impactScale = 1f;
    [Range(0f, .3f)] public float cameraImpulse;
}

/// <summary>Visual-only assets. Does not apply damage, terrain edits, or turn changes.</summary>
[CreateAssetMenu(menuName="Object Head/Skill Presentation")]
public sealed class ObjectHeadPresentation : ScriptableObject
{
    [Header("Explosion strength: damage / terrain radius / blast radius")]
    public Vector3 impactReference = new Vector3(90,2.5f,3);
    public Vector3 impactWeights = new Vector3(.55f,.3f,.15f);
    public Vector2 explosionImpulse = new Vector2(.045f,.22f);
    public Vector2 explosionEffectScale = new Vector2(.4f,.75f);
    [HideInInspector] public int viewImpactRevision;
    [Range(0,1)] public float smallExplosionThreshold=.3f;
    public string smallExplosionCaption="POP!",largeExplosionCaption="BOOM!";
    [Min(.1f)] public float knockoutCueSeconds=.85f;
    public static event Action<int,Vector2,float,float> ImpactCommitted;
    public static event Action<Vector2,float,float> ImpactPresented;
    public Sprite smokeSprite,cloudTerrainSprite,dirtTerrainSprite,airstrikeBombSprite;
    [Header("Helicopter support (visual-only; one final authoritative damage event)")]
    public Sprite supportHelicopter, supportPilot, supportHeavyHead;
    public Sprite supportLauncherPilot,rainbowCat;
    public Sprite[] supportMachineGunFrames,supportLauncherFrames;
    public Sprite supportDoorMaskSprite;
    [Min(.01f)] public float supportFiringFrameSeconds=.06f;
    public Vector2 supportDoorMaskSize=new Vector2(1.45f,.72f);
    public Vector2 supportDoorMaskOffset=new Vector2(.88f,-.15f);
    public Vector2 supportMuzzleOffset=new Vector2(1.46f,-.32f);
    public Vector2 supportLauncherMuzzleOffset=new Vector2(1.46f,-.13f);
    public Sprite supportTracerSprite;
    public Vector2 supportTracerSize=new Vector2(.35f,.045f);
    public Color supportTracerColor=new Color(1f,.88f,.48f,1f);
    public float supportRocketRotationOffset=90f;
    [Min(.01f)] public float supportRotorThickness=.045f;
    [Range(.01f,.3f)] public float supportRotorPerspective=.08f;
    [Range(0f,1f)] public float supportRotorTrailOpacity=.24f;
    [Header("Rainbow TV sweep")]
    [Min(.2f)] public float rainbowSeconds=3;
    [Min(.1f)] public float rainbowSize=3;
    [Min(.1f)] public float rainbowTerrainStep=.5f;
    public Vector2 supportPilotOffset=new Vector2(.25f,.3f);
    public Vector2 supportRotorOffset=new Vector2(0,.7f);
    public float supportRotorWidth=3.2f,supportRotorRate=32;
    [Min(.1f)] public float supportHelicopterSize=4.5f;
    [Min(.1f)] public float supportPilotSize=1.3f;
    [Min(.1f)] public float supportOpeningSeconds=.7f;
    [Min(0)] public float supportSilenceSeconds=.65f;
    [Min(.1f)] public float supportArrivalSeconds=1.1f;
    [Min(.1f)] public float supportAttackSeconds=1f;
    [Min(1)] public float supportHoverHeight=5f;
    [Min(.1f)] public float teleportSearchRadius=2f;
    [Min(.05f)] public float teleportClearance=.12f;
    [Header("Ground zone artwork")]
    [Min(.05f)] public float groundZoneArtHeight = .3f;
    [Range(.5f,1.5f)] public float groundZoneArtSpacing = .9f;
    [Range(0f,.5f)] public float groundZoneTerrainOverlap = .22f;
    [Min(1)]public float airstrikeDropHeight=8;
    [Min(.1f)]public float airstrikeFallSeconds=.45f;
    [Header("Sky drop artwork (world size, independent of damage radius)")]
    public bool dropsFromSkyEdge=true;
    [Min(0)] public float skyDropMargin=1.5f;
    [Min(.1f)] public float airstrikeBombSize=1.5f;
    [Header("Healing supply drop")]
    public Sprite healingSupplySprite;
    [Min(.1f)] public float healingSupplySize = .8f;
    public ObjectHeadSkillPresentation[] skills;
    [Min(1)] public int maximumEffects = 48;
    private static ObjectHeadPresentation loaded;
    private static int activeEffects;
    private static readonly System.Random CaptionRandom = new System.Random();
    [Header("Eraser (cosmetic only)")]
    [Min(.1f)] public float eraserSweepSeconds=.7f;
    [Min(.1f)] public float eraserVisualSize=1.1f;
    public static ObjectHeadPresentation Load() => loaded != null ? loaded : loaded = Resources.Load<ObjectHeadPresentation>("ObjectHeadPresentation");
    public ObjectHeadSkillPresentation Find(int skillId) => Array.Find(skills ?? Array.Empty<ObjectHeadSkillPresentation>(), s => s.skillId == skillId);

    public static void Launch(int id, Transform projectile)
    {
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker==true)return;
        ObjectHeadCombatAudio.Play(LaunchCue(id), projectile.position);
        if (id == 42 || id == 43)
            ObjectHeadComicCaption.Show(projectile.position, "피융!", "FWIP!",
                id == 42 ? new Color(.4f, 1f, .5f) : new Color(1f, .4f, .25f));
        var library=Load(); var profile=library != null ? library.Find(id) : null;
        if(profile==null)return;
        Spawn(profile.launchPrefab,projectile.position,1);
        if(profile.flightPrefab!=null)
        {
            var flight=Instantiate(profile.flightPrefab,projectile.position,Quaternion.identity);
            // Keep the prefab's authored world scale; projectile sprite sizing must not resize effects.
            flight.transform.SetParent(projectile,true);
        }
    }

    public static bool Impact(int id, Vector2 point, float radius,float strength=-1)
    {
        if(ObjectHeadCommonAuthority.Online)
        {
            if(ObjectHeadCommonAuthority.CanWrite)ImpactCommitted?.Invoke(id,point,radius,strength);
            if (!ObjectHeadCommonAuthority.CanWrite || ObjectHeadCommonAuthority.IsDedicatedMatch) return true;
        }
        return PresentConfirmedImpact(id,point,radius,strength);
    }
    public static bool PresentConfirmedImpact(int id,Vector2 point,float radius,float strength=-1)
    {
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker==true)return true;
        var library=Load(); var profile=library != null ? library.Find(id) : null;
        if(profile==null)return false;
        bool explosion=IsExplosion(id);
        strength=!float.IsNaN(strength) && !float.IsInfinity(strength) && strength>=0?Mathf.Clamp01(strength):ResolveImpactStrength(id,radius);
        ObjectHeadCombatAudio.Play(ObjectHeadCombatAudio.ImpactCue(id),point,explosion?Mathf.Lerp(.65f,1f,strength):1f);
        if (id >= 61 && id <= 63)
            ObjectHeadMicroParticles.Emit(id == 61 ? ObjectHeadMicroCue.BottleGreen : ObjectHeadMicroCue.BottleAmber,point,Vector2.up);
        string caption=explosion?ExplosionCaption(strength):ImpactCaption(id,PlayerPrefs.GetInt("ObjectHead.Language",0)==0);
        if(!string.IsNullOrEmpty(caption))ObjectHeadComicCaption.Show(point,caption,caption,
            id==23 || id==42 || id==62 ? new Color(.6f,1f,.5f) : id==112 ? new Color(.4f,.95f,1f) : new Color(1f,.85f,.4f),explosion?strength:-1);
        if(id==42 || id==62)ObjectHeadCombatAudio.Play("heal_chime",point,.55f);
        if(id==63)ObjectHeadCombatAudio.Play("wobble",point,.65f);
        if(id==114)ObjectHeadActionCues.Show(ObjectHeadActionCues.Load()?.refillPrefab,point);
        if(profile.impactPrefab!=null)
            Spawn(profile.impactPrefab,point,Mathf.Max(.3f,radius)*profile.impactScale*(explosion?Mathf.Lerp(library.explosionEffectScale.x,library.explosionEffectScale.y,strength):1f));
        // Reuse the game's hand-drawn hit fragments for weightier impacts.
        // This remains cosmetic and is emitted only after a confirmed collision.
        float impulse = explosion?Mathf.Lerp(library.explosionImpulse.x,library.explosionImpulse.y,strength):FeedbackImpulse(id, radius, profile.cameraImpulse);
        if(impulse>=.05f) ObjectHeadImpactAccent.Show(point,impulse);
        if(impulse>=.1f)
            ObjectHeadMicroParticles.Emit(ObjectHeadMicroCue.Hit,point,Vector2.up,
                Mathf.Lerp(1f,2f,Mathf.Clamp01(impulse/.3f)));
        ImpactPresented?.Invoke(point,radius,impulse);
        return profile.impactPrefab!=null;
    }

    public static float FeedbackImpulse(int id, float radius, float authored)
    {
        // Tiny terrain-growth stamps must not shake the camera every frame.
        if (id >= 21 && id <= 23 && radius <= .3f) return 0;
        if (id >= 11 && id <= 13) return Mathf.Max(authored, .055f);
        if (id == 41) return Mathf.Max(authored, .075f);
        return authored;
    }

    public static bool IsExplosion(int id)=>Load()?.Find(id)?.explosive==true;
    public static float ImpactPower(int damage,float radius,float terrainRadiusWorld)
    {
        var art=Load();if(art==null)return 0;
        var reference=art.impactReference;var weights=art.impactWeights;
        float total=Mathf.Max(.001f,weights.x+weights.y+weights.z);
        return Mathf.Clamp01((weights.x*Mathf.Clamp01(damage/Mathf.Max(.001f,reference.x))+
            weights.y*Mathf.Clamp01(terrainRadiusWorld/Mathf.Max(.001f,reference.y))+
            weights.z*Mathf.Clamp01(radius/Mathf.Max(.001f,reference.z)))/total);
    }
    public static float ImpactPower(ObjectHeadSkillSettings skill,int pixelsPerUnit)=>ImpactPower(skill.maxDamage,skill.explosionRadiusWorld,skill.terrainRadiusPx/(float)Mathf.Max(1,pixelsPerUnit));
    public static string ExplosionCaption(float strength)
    {var art=Load();return art==null?string.Empty:strength<art.smallExplosionThreshold?art.smallExplosionCaption:art.largeExplosionCaption;}
    private static float ResolveImpactStrength(int id,float radius)
    {
        var catalog=ObjectHeadContent.Load();int ppu=UnityEngine.Object.FindAnyObjectByType<TerrainManager>()?.PixelsPerUnit??32;
        if(catalog!=null)
        {
            foreach(var character in catalog.characters)
            {
                var selector=character.prefab!=null?character.prefab.GetComponent<DemoSkillSelector>():null;
                if(selector==null)continue;
                for(int i=0;i<3;i++){var settings=selector.GetSkillSettings(i);if(settings.skillId==id)return ImpactPower(settings,ppu);}
            }
            foreach(var common in catalog.commonHeads)
                if(common.skill!=null && common.skill.settings.skillId==id)return ImpactPower(common.skill.Resolve(null),ppu);
        }
        return ImpactPower(0,radius,0);
    }

    public static string LaunchCue(int id)=>id==41?"shot":id==42 || id==43?"flare":"throw";
    public static string ImpactCaption(int id,bool korean)
    {
        switch(id)
        {
            case 11: case 61: return korean?"쨍그랑!":"CRASH!";
            case 12: case 23: return korean?"파지직!":"BZZT!";
            case 13: return korean?"번쩍!":"FLASH!";
            case 21: case 22: return korean ? "흙흙~" : "RUMBLE!";
            case 102: return korean ? "뭉게뭉게~" : "POOF!";
            case 105: return korean ? "미끌미끌~" : "CRACK!";
            case 31: case 101: return "BOOM!";
            case 32: case 43: case 111: return "BOOM!";
            case 33: return "BOOM!";
            case 41: return korean?"탕!":"BANG!";
            case 42: return korean ? "치유!" : "PING!";
            case 62:
            case 104:
                if (!korean) return "PING!";
                // Presentation randomness is independent of Unity's gameplay RNG.
                return CaptionRandom.Next(2) == 0 ? "꿀꺽꿀꺽.." : "캬아~";
            case 51: case 52: case 107: return korean ? "위이이잉!" : "FWOOSH!";
            case 63: return korean ? "헤롱헤롱~" : "WOOZY!";
            case 106: case 108: return korean?"철컥!":"CLANK!";
            case 110: return korean ? "짠!" : "ZIP!";
            case 112: return korean?"지이잉!":"ZAAAP!";
            case 113: return korean ? "우웨에엑..." : "OUCH!";
            case 114: return korean?"띵동!":"DING DONG!";
            default: return null;
        }
    }

    public static GameObject Warning(int id, Vector2 point, float radius)
    {
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker==true)return null;
        var profile=Load()?.Find(id);
        if(profile?.warningPrefab==null)return null;
        var marker=Instantiate(profile.warningPrefab,point,Quaternion.identity);
        marker.transform.localScale*=Mathf.Max(.5f,radius*2f);
        return marker;
    }

    private static void Spawn(GameObject prefab,Vector3 point,float scale)
    {
        if(prefab==null || activeEffects>=Load().maximumEffects)return;
        var effect=Instantiate(prefab,point,Quaternion.identity);
        effect.transform.localScale*=scale;
        activeEffects++;
        effect.AddComponent<ObjectHeadEffectLifetime>();
    }
    internal static void Release()=>activeEffects=Mathf.Max(0,activeEffects-1);
}
