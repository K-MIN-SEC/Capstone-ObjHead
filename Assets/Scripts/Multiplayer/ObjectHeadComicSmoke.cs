using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ObjectHeadComicSmoke : MonoBehaviour
{
    private bool failed;
    private float deadline;
    private string folder;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if(!Environment.GetCommandLineArgs().Contains("-objectHeadComicSmoke"))return;
        var root=new GameObject("ComicSmoke");DontDestroyOnLoad(root);root.AddComponent<ObjectHeadComicSmoke>();
    }
    private void Awake()
    {
        deadline=Time.realtimeSinceStartup+140;
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-objectHeadCapture");
        folder=at>=0?args[at+1]:null;if(folder!=null)Directory.CreateDirectory(folder);
    }
    private void OnEnable()=>Application.logMessageReceived+=Log;
    private void OnDisable()=>Application.logMessageReceived-=Log;
    private void Log(string text,string stack,LogType type){if(type==LogType.Exception||type==LogType.Error)failed=true;}
    private void Check(bool ok,string label){Debug.Log("[COMIC_DETAIL] "+label+"="+ok);if(!ok)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[COMIC_FAIL] timeout");Application.Quit(2);}}
    private static GameStartData Fixture()=>new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId="twin_citadels",mapSeed=6974,characterSpawnSeed=6974,startingPlayerIndex=1,
        players=new[]{new ObjectHeadPlayerAssignment{userId="host",playerIndex=1,allianceId=1,characters=new[]{ObjectHeadCharacterKind.Kettle,ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bomb}},
            new ObjectHeadPlayerAssignment{userId="peer",playerIndex=2,allianceId=2,characters=new[]{ObjectHeadCharacterKind.Bulb,ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bomb}}}};
    private IEnumerator End(TurnManager turns)
    {int before=turns.TurnSerial;turns.EndCurrentTurn();float until=Time.time+4;while(turns.TurnSerial==before&&Time.time<until)yield return null;Check(turns.TurnSerial!=before,"legal turn advances");}
    private IEnumerator ReturnTo(TurnManager turns,TurnCharacterController actor)
    {for(int i=0;i<16&&turns.CurrentCharacter!=actor;i++)yield return End(turns);Check(turns.CurrentCharacter==actor,"victim receives its own next turn");}
    private static void Freeze(TurnManager turns)
    {foreach(var actor in turns.Characters){actor.UseNetworkInput=true;actor.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;}}
    private IEnumerator Capture(string name)
    {if(folder!=null)yield return ObjectHeadReleaseSmoke.Capture(Path.Combine(folder,name+".png"));}
    private IEnumerator Start()
    {
        yield return null;Screen.SetResolution(1600,900,false);
        var fixture=Fixture();GameStartData.Apply(fixture);SceneManager.LoadScene("TwinCitadels");yield return new WaitForSeconds(.8f);
        var turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);Freeze(turns);
        var actor=turns.CurrentCharacter;var combat=actor.GetComponent<CharacterCombat>();
        var status=actor.gameObject.AddComponent<ObjectHeadLiquorStatus>();int hp=combat.CurrentHp;
        status.ApplySoju(4,2);status.ApplySoju(4,2);
        Check(status.SojuTurns==2&&status.SojuDamage==4,"repeated soju refreshes without damage stacking");
        yield return End(turns);
        Check(combat.CurrentHp==hp&&status.SojuTurns==2,"hit on current turn does not consume a future tick");
        yield return ReturnTo(turns,actor);yield return Capture("soju-status");yield return End(turns);
        Check(combat.CurrentHp==hp-4&&status.SojuTurns==1,"first own-turn ending takes exactly 4");
        yield return ReturnTo(turns,actor);yield return End(turns);
        Check(combat.CurrentHp==hp-8&&status.SojuTurns==0,"second own-turn ending takes exactly 4 and clears");
        yield return ReturnTo(turns,actor);yield return End(turns);
        Check(combat.CurrentHp==hp-8,"no third poison tick");
        combat.ApplyStatusDamage(20);int beforeHeal=combat.CurrentHp;
        ObjectHeadAreaHealing.Apply(combat.KnockbackCenter,1.25f,12);
        Check(combat.CurrentHp==beforeHeal+12,"beer restores 12 HP without revival or blast");
        yield return ReturnTo(turns,actor);status.ApplyTipsy(3);yield return End(turns);
        Check(status.TipsyTurns==3,"whisky survives its impact turn with three own turns remaining");
        yield return ReturnTo(turns,actor);yield return new WaitForSeconds(.7f);
        Check(status.AffectsLocalView(),"local victim receives drunken screen");
        var tipsyVolume=Camera.main.transform.Find("LocalTipsyVolume")?.GetComponent<UnityEngine.Rendering.Volume>();
        Check(tipsyVolume!=null&&tipsyVolume.weight>.5f&&Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing,"drunken lens effect is active on actual camera");
        yield return Capture("whisky-local-view");
        yield return End(turns);Check(status.TipsyTurns==2,"first own turn reduces whisky duration once");
        for(int i=0;i<2;i++){yield return ReturnTo(turns,actor);yield return End(turns);}
        Check(status.TipsyTurns==0 && status.TipsyStacks==0,"whisky clears after three own turn endings");

        yield return ReturnTo(turns,actor);
        // A client accepts status snapshots but never applies combat effects a second time.
        var replica=Fixture();replica.localMatch=false;replica.players[0].userId=ObjectHeadNetworkManager.Instance.LocalUserId;
        GameStartData.Apply(replica);
        ObjectHeadLiquorStatus.ApplyReplica(actor,2,4,1);
        Check(status.SojuTurns==2&&status.TipsyTurns==1,"client status snapshot applies");
        Check(ObjectHeadLiquorStatus.ApplyArea(combat.KnockbackCenter,1,true)==0,"client cannot author a second effect");
        Check(status.AffectsLocalView(),"victim peer sees intoxication");
        replica.players[0].userId="someone-else";
        Check(!status.AffectsLocalView(),"other peer does not see victim camera distortion");
        GameStartData.Apply(fixture);

        SceneManager.LoadScene("TwinCitadels");yield return new WaitForSeconds(.7f);
        turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);Freeze(turns);
        foreach(var item in FindObjectsByType<CommonHeadItem>(FindObjectsSortMode.None))item.Retire();
        yield return null;
        var events=turns.GetComponent<ObjectHeadRoundEvents>();int count=CommonHeadItem.ActiveCount;
        var eventHud = events.GetComponentInChildren<ObjectHeadComicHUD>();
        events.BeginRound(2);yield return null;
        Check(events.Kind==ObjectHeadRoundEventKind.HeadDelivery&&events.Delivered>0&&events.Delivered<=3,"delivery event creates at most three safe heads");
        Check(CommonHeadItem.ActiveCount==count+events.Delivered,"delivery items enter world registry for synchronization");
        Check(eventHud != null && eventHud.eventTitle.gameObject.activeSelf,
            "round event announcement is visible when it starts");
        yield return Capture("delivery-event");int delivered=CommonHeadItem.ActiveCount;events.BeginRound(2);
        Check(CommonHeadItem.ActiveCount==delivered,"duplicate round does not duplicate delivery");
        events.BeginRound(3);Check(ObjectHeadRoundEvents.KnockbackMultiplier==1,"normal round restores force");
        events.BeginRound(5);Check(ObjectHeadRoundEvents.KnockbackMultiplier==1.2f,"springy round applies 20 percent force");
        yield return Capture("springy-event");
        yield return new WaitForSecondsRealtime(3f);
        Check(eventHud != null && !eventHud.eventTitle.gameObject.activeSelf &&
            !eventHud.eventDetail.gameObject.activeSelf && !eventHud.eventBacking.activeSelf &&
            ObjectHeadRoundEvents.KnockbackMultiplier == 1.2f,
            "event announcement disappears while the round effect continues");
        float announcedAt = events.AnnouncedAt;
        events.BeginRound(5);
        yield return null;
        Check(events.AnnouncedAt == announcedAt && eventHud != null && !eventHud.eventTitle.gameObject.activeSelf,
            "repeat round state does not reopen the event announcement");
        events.BeginRound(6);Check(ObjectHeadRoundEvents.KnockbackMultiplier==1,"event ends after one round");
        yield return null;
        Check(eventHud != null && !eventHud.eventTitle.gameObject.activeSelf,
            "ending a round does not show another event banner");
        Destroy(FindAnyObjectByType<CommonHeadItemSpawner>());yield return null;
        events.BeginRound(8);Check(events.Kind==ObjectHeadRoundEventKind.Springy&&events.Delivered==0,"delivery with no spawn space falls back to a real event");
        events.BeginRound(9);

        var chars=turns.Characters;
        foreach(var c in chars)c.transform.position=new Vector3(-18,22);
        chars[0].transform.position=new Vector3(-9,16);chars[1].transform.position=new Vector3(0,16);chars[3].transform.position=new Vector3(9,16);Physics2D.SyncTransforms();
        var terrain=FindAnyObjectByType<TerrainManager>();terrain.CreateCircle(new Vector2(0,16),48,TerrainType.Created,null);
        var skill=ObjectHeadContent.Load().Common(CommonHeadType.RetroTV).skill.Resolve(null);
        Check(turns.TryBeginAction(turns.CurrentCharacter),"laser starts legal action");
        bool finished=false;
        IEnumerator Laser(){yield return ObjectHeadRainbowSweep.Play(new Vector2(0,16),chars[0].GetComponent<CharacterCombat>(),terrain,skill);finished=true;}
        StartCoroutine(Laser());yield return new WaitForSeconds(.85f);yield return Capture("tv-laser");
        while(!finished)yield return null;
        Check(ObjectHeadRainbowSweep.LastHitCount==3,"laser hits owner ally and enemy once");
        Check(!terrain.IsSolidWorld(new Vector2(0,16)),"laser destroys authoritative terrain strip");
        Check(GameObject.Find("RainbowCat")==null,"cat never spawns");
        yield return null;Check(ObjectHeadRainbowSweep.Focus==null&&GameObject.Find("TVLaserBeam")==null,"laser visuals clean up");
        Debug.Log(failed?"[COMIC_FAIL]":"[COMIC_PASS] liquor, own-turn timing, local drunken view, events and laser");Application.Quit(failed?2:0);
    }
}
