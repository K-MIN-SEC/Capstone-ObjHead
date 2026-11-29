using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Opt-in runtime regression of ownership, recovery, native earth and impact replay.</summary>
public sealed class ObjectHeadViewImpactSmoke:MonoBehaviour
{
    private bool failed;private int checks;private float deadline;private string folder;
    private float previousBgm, previousSfx;
    private bool hadBgm, hadSfx;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {if(Environment.GetCommandLineArgs().Contains("-objectHeadViewImpactSmoke")){var go=new GameObject("ViewImpactSmoke");DontDestroyOnLoad(go);go.AddComponent<ObjectHeadViewImpactSmoke>();}}
    private void Awake()
    {
        deadline=Time.realtimeSinceStartup+100;var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-objectHeadCapture");folder=i>=0?args[i+1]:null;if(folder!=null)Directory.CreateDirectory(folder);Application.logMessageReceived+=Log;
        previousBgm=ObjectHeadAudio.BgmVolume;previousSfx=ObjectHeadAudio.SfxVolume;
        hadBgm=PlayerPrefs.HasKey("Audio.BGM");hadSfx=PlayerPrefs.HasKey("Audio.SFX");
    }
    private void OnDestroy()
    {
        ObjectHeadAudio.BgmVolume=previousBgm;ObjectHeadAudio.SfxVolume=previousSfx;
        if(!hadBgm)PlayerPrefs.DeleteKey("Audio.BGM");
        if(!hadSfx)PlayerPrefs.DeleteKey("Audio.SFX");
        PlayerPrefs.Save();Application.logMessageReceived-=Log;
    }
    private void Log(string text,string stack,LogType type){if(type==LogType.Error||type==LogType.Exception)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[VIEW_IMPACT_FAIL] timeout");Application.Quit(2);}}
    private void Check(bool ok,string label){checks++;Debug.Log($"[VIEW_IMPACT_DETAIL] {label}={ok}");if(!ok)failed=true;}
    private IEnumerator Capture(string name){if(folder!=null)yield return ObjectHeadReleaseSmoke.Capture(Path.Combine(folder,name+".png"));}
    private IEnumerator End(TurnManager turns){int before=turns.TurnSerial;turns.EndCurrentTurn();float until=Time.time+3;while(turns.TurnSerial==before&&Time.time<until)yield return null;Check(turns.TurnSerial!=before,"legal turn progresses");}
    private IEnumerator ReturnTo(TurnManager turns,TurnCharacterController actor)
    {for(int i=0;i<12&&turns.CurrentCharacter!=actor;i++)yield return End(turns);Check(turns.CurrentCharacter==actor,"returns to victim own turn");}
    private TerrainManager EmptyTerrain(string name)
    {
        var go=new GameObject(name);var t=go.AddComponent<TerrainManager>();var texture=new Texture2D(512,512,TextureFormat.RGBA32,false);
        texture.SetPixels(Enumerable.Repeat(Color.clear,512*512).ToArray());texture.Apply();var chunks=new GameObject("Chunks");chunks.transform.SetParent(go.transform);
        t.Configure(texture,null,go.GetComponent<SpriteRenderer>(),chunks.transform,new Vector2(70,70),32,32,2,1,0);return t;
    }

    private IEnumerator CheckSkillArtwork(TurnManager turns, Camera camera, ObjectHeadContent catalog)
    {
        var terrain=FindAnyObjectByType<TerrainManager>();
        var presentation=ObjectHeadPresentation.Load();
        Check(terrain.FindTerrainSurface(0f,out var ground),"skill artwork fixture has a ground surface");
        var zone=GroundHazardZone.Create(ground,4f,.2f,3,0,1f,Color.white,null,turns);
        var bulb=presentation.Find(11);
        zone.SetArtwork(bulb.zoneSprite,bulb.zoneTint);
        var bulbArtwork=zone.GetComponentsInChildren<SpriteRenderer>().Where(r=>r.name=="ZoneArtwork").ToArray();
        Check(bulbArtwork.Length>0 && bulbArtwork.All(r=>r.color==Color.white),"existing bulb zone keeps its authored colors");
        var thorn=presentation.Find(23);
        zone.SetArtwork(thorn.zoneSprite,thorn.zoneTint);
        var thornArtwork=zone.GetComponentsInChildren<SpriteRenderer>().Where(r=>r.name=="ZoneArtwork").ToArray();
        Check(thornArtwork.Length>0 && thornArtwork.All(r=>r.sprite==thorn.zoneSprite &&
            r.color==thorn.zoneTint && r.color.g>r.color.r && r.color.g>r.color.b),"seed thorns render in green");

        Vector3 cameraPosition=camera.transform.position;
        float zoom=camera.orthographicSize;
        camera.transform.position=new Vector3(ground.x,ground.y+.7f,cameraPosition.z);
        camera.orthographicSize=2.5f;
        Check(ObjectHeadPresentation.PresentConfirmedImpact(106,ground,1f),"helmet effect spawns on confirmed use");
        var helmetEffect=GameObject.Find("HelmetEquip(Clone)");
        Check(helmetEffect!=null && helmetEffect.GetComponentInChildren<SpriteRenderer>().sprite==catalog.Common(CommonHeadType.IronHelmet).sprite &&
            presentation.Find(108).impactPrefab.name=="LockSnap","helmet uses its own sprite and captivity keeps the lock");
        yield return new WaitForSeconds(.12f);
        yield return Capture("helmet-and-seed-thorns");
        camera.transform.position=cameraPosition;
        camera.orthographicSize=zoom;
        Destroy(zone.gameObject);
    }

    private IEnumerator Start()
    {
        yield return null;Screen.SetResolution(1600,900,false);
        var catalog=ObjectHeadContent.Load();
        var fixture=new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId=catalog.maps[0].id,mapSeed=6974,characterSpawnSeed=6974,startingPlayerIndex=1,
            players=new[]{new ObjectHeadPlayerAssignment{userId="host",playerIndex=1,allianceId=1,characters=new[]{ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bulb,ObjectHeadCharacterKind.Bomb}},
                new ObjectHeadPlayerAssignment{userId="peer",playerIndex=2,allianceId=2,characters=new[]{ObjectHeadCharacterKind.Kettle,ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bomb}}}};
        GameStartData.Apply(fixture);SceneManager.LoadScene(catalog.maps[0].sceneName);yield return new WaitForSeconds(.6f);
        var turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);
        Destroy(turns.GetComponent<ObjectHeadRoundEvents>());yield return null;
        foreach(var c in turns.Characters){c.UseNetworkInput=true;c.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;}
        var actor=turns.CurrentCharacter;var status=actor.gameObject.AddComponent<ObjectHeadLiquorStatus>();
        var camera=Camera.main;camera.GetComponent<ObjectHeadCameraController>().enabled=false;var baseRotation=camera.transform.localRotation;
        ObjectHeadAudio.BgmVolume=.4f;ObjectHeadAudio.SfxVolume=.6f;
        var music=FindAnyObjectByType<ObjectHeadAudio>().GetComponent<AudioSource>();
        var rotor=ObjectHeadSpecialAudio.Play("rotor", loop:true);
        status.ApplyTipsy(3);yield return new WaitForSeconds(.75f);
        Check(status.AffectsLocalView(),"active local victim alone qualifies for tipsy view");
        var volume=camera.transform.Find("LocalTipsyVolume")?.GetComponent<Volume>();
        Check(volume!=null&&volume.weight>.5f&&camera.GetComponent<UniversalAdditionalCameraData>().renderPostProcessing,"actual camera effect activates");
        Check(music.pitch>1.02f && music.volume<.38f && rotor!=null && rotor.pitch>1.02f && rotor.volume<.57f,
            "active local victim hears music and a running effect get faster and quieter");
        ObjectHeadCombatAudio.Play("rocket",actor.transform.position);
        Check(FindAnyObjectByType<ObjectHeadCombatAudio>().GetComponents<AudioSource>()
            .Any(source=>source.isPlaying && source.clip.name==ObjectHeadCombatAudio.ClipName("rocket") && source.pitch>1.02f),
            "new combat sound starts at the current playback speed");
        yield return new WaitForSeconds(.7f);
        Check(music.pitch<.98f && rotor!=null && rotor.pitch<.98f,"ongoing music and effect also slow down");
        ObjectHeadAudio.BgmVolume=0f;ObjectHeadAudio.SfxVolume=0f;yield return null;
        Check(music.volume==0f && rotor!=null && rotor.volume==0f,"mute stays silent during the effect");
        ObjectHeadAudio.BgmVolume=.4f;ObjectHeadAudio.SfxVolume=.6f;
        yield return End(turns);yield return null;
        Check(status.TipsyTurns==3&&!status.AffectsLocalView(),"other player turn leaves victim drunk without affecting viewer");
        Check(camera.transform.Find("LocalTipsyVolume")==null&&Quaternion.Angle(camera.transform.localRotation,baseRotation)<.01f,"turn switch removes postprocessing and camera tilt immediately");
        Check(music.pitch==1f && Mathf.Approximately(music.volume,.4f) && rotor!=null && rotor.pitch==1f && Mathf.Approximately(rotor.volume,.6f),
            "turn switch restores normal sound at the player's volume settings");
        if(rotor!=null)Destroy(rotor.gameObject);
        var sober=turns.Characters.First(c=>c!=actor&&c.GetComponent<ObjectHeadTeamMember>().PlayerIndex==1);
        yield return ReturnTo(turns,sober);yield return null;
        Check(!status.AffectsLocalView()&&camera.transform.Find("LocalTipsyVolume")==null,"sober character belonging to same player sees normal camera");
        yield return ReturnTo(turns,actor);yield return new WaitForSeconds(.7f);
        Check(status.AffectsLocalView(),"drunk character resumes its own effect");
        Time.timeScale=0;yield return null;yield return null;
        Check(camera.transform.Find("LocalTipsyVolume")==null,"paused view clears transient camera effect");Time.timeScale=1;
        yield return new WaitForSeconds(.7f);yield return Capture("whisky-owned-character");
        for(int i=0;i<3;i++){yield return End(turns);if(i<2)yield return ReturnTo(turns,actor);}
        yield return null;
        Check(status.TipsyTurns==0&&status.TipsyStacks==0&&status.MovementMultiplier==1,"ordinary whisky expires after three victim own turn endings");
        Check(camera.transform.Find("LocalTipsyVolume")==null,"expiry leaves no tipsy volume");
        yield return ReturnTo(turns,actor);
        fixture.localMatch=false;fixture.players[0].userId=ObjectHeadNetworkManager.Instance.LocalUserId;GameStartData.Apply(fixture);
        ObjectHeadLiquorStatus.ApplyReplica(actor,0,0,3,2);
        Check(status.AffectsLocalView(),"replica status affects its current local owner");
        yield return new WaitForSeconds(.5f);
        Check(music.pitch>1.02f,"intoxicated replica changes audio for its owner");
        fixture.players[0].userId="remote-player";yield return new WaitForSeconds(.2f);
        Check(!status.AffectsLocalView()&&camera.transform.Find("LocalTipsyVolume")==null,"spectating remote intoxicated actor stays normal");
        Check(music.pitch==1f && Mathf.Approximately(music.volume,.4f),"spectating remote intoxicated actor leaves audio normal");
        fixture.players[0].userId=ObjectHeadNetworkManager.Instance.LocalUserId;fixture.players[0].isAi=true;
        Check(!status.AffectsLocalView(),"AI actor cannot claim local view ownership");fixture.players[0].isAi=false;
        ObjectHeadLiquorStatus.ApplyReplica(actor,0,0,0,0);yield return null;
        Check(status.TipsyStacks==0&&camera.transform.Find("LocalTipsyVolume")==null,"recovery snapshot clears local replica view");
        fixture.localMatch=true;GameStartData.Apply(fixture);
        yield return CheckSkillArtwork(turns,camera,catalog);

        float weak=ObjectHeadPresentation.ImpactPower(8,.5f,.2f),strong=ObjectHeadPresentation.ImpactPower(90,3,2.5f);
        Check(weak<strong&&strong>.99f,"damage plus destruction size produce ordered impact strength");
        Check(ObjectHeadPresentation.ExplosionCaption(weak)=="POP!"&&ObjectHeadPresentation.ExplosionCaption(strong)=="BOOM!","weak and strong captions stay short");
        var message=JsonUtility.FromJson<ObjectHeadGameplayMessage>(JsonUtility.ToJson(new ObjectHeadGameplayMessage{feedbackStrength=strong}));
        Check(Mathf.Approximately(message.feedbackStrength,strong),"host impact strength survives wire serialization");
        float firstImpulse=0,lastImpulse=0;
        void Feedback(Vector2 p,float radius,float impulse){lastImpulse=impulse;}
        ObjectHeadPresentation.ImpactPresented+=Feedback;
        ObjectHeadPresentation.PresentConfirmedImpact(31,actor.transform.position,1,weak);firstImpulse=lastImpulse;
        yield return new WaitForSeconds(.25f);
        ObjectHeadPresentation.PresentConfirmedImpact(31,actor.transform.position,1,strong);
        Check(firstImpulse>0&&lastImpulse>firstImpulse,"confirmed strong impact shakes harder at identical radius");
        ObjectHeadPresentation.ImpactPresented-=Feedback;yield return new WaitForSeconds(1);

        var sceneTerrain=FindAnyObjectByType<TerrainManager>();
        var host=EmptyTerrain("MoundHost");var peer=EmptyTerrain("MoundPeer");actor.transform.position=new Vector3(76.9f,75);Physics2D.SyncTransforms();
        var edits=new List<TerrainEditOperation>();host.OperationApplied+=e=>edits.Add(e);
        Check(host.CreateEarthMound(new Vector2(76,75),new[]{actor.GetComponent<Collider2D>()}),"new native earth mound is created");
        Check(edits.Count==1&&edits[0].kind==TerrainEditOperationKind.CreateEarthMound,"earth mound sends its own single operation");
        foreach(var op in edits)peer.ApplyOperation(JsonUtility.FromJson<TerrainEditOperation>(JsonUtility.ToJson(op)));
        Check(host.RuntimeVisualTexture.GetPixels32().SequenceEqual(peer.RuntimeVisualTexture.GetPixels32()),"earth drawing matches host and peer");
        Check(host.RuntimeCollisionTexture.GetPixels32().SequenceEqual(peer.RuntimeCollisionTexture.GetPixels32()),"earth collision matches host and peer");
        Check(host.GetTerrainTypeWorld(new Vector2(76.9f,75))==TerrainType.Empty,"earth preserves authoritative body exclusion");
        Check(host.GetTerrainTypeWorld(new Vector2(76,76.2f))==TerrainType.Created&&host.GetTerrainTypeWorld(new Vector2(74.4f,75.8f))==TerrainType.Empty,"earth contour has high bank and low angular shoulder");
        Check(host.RuntimeVisualTexture.GetPixels32().Distinct().Count()>5,"soil includes stones layers outline and top colors");
        var destruction=TerrainEditOperation.Circle(TerrainEditOperationKind.DestroyCircle,host.WorldToPixel(new Vector2(76,76)),4,TerrainType.Empty);
        host.ApplyOperation(destruction);peer.ApplyOperation(destruction);
        Check(host.RuntimeVisualTexture.GetPixels32().SequenceEqual(peer.RuntimeVisualTexture.GetPixels32())&&host.GetTerrainTypeWorld(new Vector2(76,76))==TerrainType.Empty,"mound remains destructible with identical peer rendering");
        Destroy(host.gameObject);Destroy(peer.gameObject);
        foreach(var c in turns.Characters)c.transform.position=new Vector3(18,32);
        var terrain=sceneTerrain;terrain.DestroyCircle(new Vector2(0,25),320);
        terrain.CreateEarthMound(new Vector2(-5,24.5f),null);terrain.CreateRibbon(new Vector2(0,25),new Vector2(1,.18f).normalized,8,12,null);
        camera.transform.position=new Vector3(0,25,-10);camera.orthographicSize=5;
        yield return Capture("earth-bank-and-path");
        ObjectHeadPresentation.PresentConfirmedImpact(31,new Vector2(-4,26.2f),.6f,weak);yield return new WaitForSeconds(.2f);
        ObjectHeadPresentation.PresentConfirmedImpact(32,new Vector2(3,26.2f),2,strong);yield return new WaitForSeconds(.08f);
        yield return Capture("impact-strength");
        Debug.Log(failed?$"[VIEW_IMPACT_FAIL] checks={checks}":$"[VIEW_IMPACT_PASS] checks={checks}");Application.Quit(failed?2:0);
    }
}
