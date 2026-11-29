using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ObjectHeadFeedbackSmoke : MonoBehaviour
{
    private bool failed;private int checks;private string folder;private float deadline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {if(Environment.GetCommandLineArgs().Contains("-objectHeadFeedbackSmoke")){var root=new GameObject("FeedbackSmoke");DontDestroyOnLoad(root);root.AddComponent<ObjectHeadFeedbackSmoke>();}}
    private void Awake()
    {
        deadline=Time.realtimeSinceStartup+120;var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-objectHeadCapture");
        folder=i>=0?args[i+1]:null;if(folder!=null)Directory.CreateDirectory(folder);
        Application.logMessageReceived+=Log;
    }
    private void OnDestroy(){Application.logMessageReceived-=Log;}
    private void Log(string message,string stack,LogType type){if(type==LogType.Exception || type==LogType.Error)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[FEEDBACK_FAIL] timeout");Application.Quit(2);}}
    private void Check(bool ok,string label){checks++;Debug.Log($"[FEEDBACK_DETAIL] {label}={ok}");if(!ok)failed=true;}
    private IEnumerator Capture(string name){if(folder!=null)yield return ObjectHeadReleaseSmoke.Capture(Path.Combine(folder,name+".png"));}
    private TerrainManager SmallTerrain(string name,Texture2D texture)
    {
        var root=new GameObject(name);var terrain=root.AddComponent<TerrainManager>();var chunks=new GameObject("Chunks");chunks.transform.SetParent(root.transform);
        terrain.Configure(texture,null,root.GetComponent<SpriteRenderer>(),chunks.transform,new Vector2(70,70),4,32,2,1,0);return terrain;
    }
    private IEnumerator Start()
    {
        yield return new WaitForSeconds(.5f);Screen.SetResolution(1600,900,false);
        var title=FindAnyObjectByType<ObjectHeadTitleScreen>();
        Check(title!=null,"title exists");if(title==null){Application.Quit(2);yield break;}
        title.leaveRoomButton.interactable=false;title.localPlayButton.onClick.Invoke();yield return null;
        Check(title.InLobby && title.leaveRoomButton.interactable,"AI lobby restores leave button from disabled state");
        Canvas.ForceUpdateCanvases();
        var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
        pointer.position=RectTransformUtility.WorldToScreenPoint(null,((RectTransform)title.leaveRoomButton.transform).TransformPoint(((RectTransform)title.leaveRoomButton.transform).rect.center));
        var raycasts=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        UnityEngine.EventSystems.EventSystem.current.RaycastAll(pointer,raycasts);
        Check(raycasts.Count>0 && raycasts[0].gameObject.transform.IsChildOf(title.leaveRoomButton.transform),"leave button is actually unobstructed by other UI");
        var kind=title.content.characters[3].kind;title.readyButton.onClick.Invoke();
        Check(title.SelectionLocked && title.readyButtonText.text==title.Translate("cancel_ready"),"ready locks editing and offers cancel");
        var old=title.slotLabels[0].text;title.SelectCharacter(kind);
        Check(title.slotLabels[0].text==old && !title.slotButtons[0].interactable,"ready rejects character change through API and UI");
        yield return Capture("ready-locked");
        title.readyButton.onClick.Invoke();title.SelectCharacter(kind);
        Check(!title.SelectionLocked && title.slotLabels[0].text==title.Translate(title.content.Character(kind).nameKey),"cancel ready re-enables actual character editing");
        title.leaveRoomButton.onClick.Invoke();yield return null;
        Check(!title.InLobby && title.frontEnd.home.activeInHierarchy,"leave returns to home");
        title.StartTraining();yield return null;title.leaveRoomButton.onClick.Invoke();yield return null;
        Check(!title.InLobby && !ObjectHeadTraining.Pending,"training leave clears training state");
        var catalog=ObjectHeadContent.Load();
        Check(catalog.Common(CommonHeadType.Ice)?.skill.settings.effectType==SkillEffectType.CreateTerrainCircle,"Ice restored as terrain creation");

        GameStartData.Apply(new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId=catalog.maps[0].id,
            mapSeed=6974,characterSpawnSeed=6974,startingPlayerIndex=1,players=new[]{
                new ObjectHeadPlayerAssignment{playerIndex=1,allianceId=1,characters=new[]{ObjectHeadCharacterKind.Revolver,ObjectHeadCharacterKind.Kettle,ObjectHeadCharacterKind.Gourd}},
                new ObjectHeadPlayerAssignment{playerIndex=2,allianceId=2,characters=new[]{ObjectHeadCharacterKind.Bulb,ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bomb}}}});
        SceneManager.LoadScene(catalog.maps[0].sceneName);yield return new WaitForSeconds(.6f);
        var turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);
        foreach(var c in turns.Characters){c.UseNetworkInput=true;c.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;}
        var actor=turns.CurrentCharacter;var selector=actor.GetComponent<DemoSkillSelector>();
        for(int slot=1;slot<3;slot++)
        {
            var skill=selector.GetSkillSettings(slot);var head=actor.GetComponent<CharacterVisual>().GetSkillHeadSprite(slot);
            Check(skill.projectileSprite!=null && skill.headSprite==skill.projectileSprite && skill.headSprite!=head,"flare "+(slot+1)+" uses projectile rather than gun head");
            var root=new GameObject("FlareTest");root.transform.position=actor.transform.position+Vector3.up*3;
            var shot=root.AddComponent<SkillProjectile>();shot.Initialize(Vector2.right*8,.18f,1,4,skill.projectileColor,actor.GetComponent<CharacterCombat>(),turns,0,1,.2f,Color.white,0,skill);
            Check(root.GetComponent<TrailRenderer>()!=null && root.GetComponent<Rigidbody2D>().angularVelocity==0,"flare "+(slot+1)+" has colored trail and no thrown-gun spin");
            Check(root.GetComponent<SpriteRenderer>().color==skill.projectileColor,"flare "+(slot+1)+" retains authored color");Destroy(root);
        }
        Check(selector.GetSkillSettings(1).projectileColor.g>selector.GetSkillSettings(1).projectileColor.r && selector.GetSkillSettings(2).projectileColor.r>selector.GetSkillSettings(2).projectileColor.g,"green healing flare and red airstrike flare distinct");
        Check(!string.IsNullOrEmpty(ObjectHeadPresentation.ImpactCaption(42,true)) && ObjectHeadPresentation.ImpactCaption(116,true)==null,"healing flare has caption and generic miss joke removed");
        var use=actor.GetComponent<CommonHeadUseController>();
        Check(use.TryGetAIProjectileSettings(CommonHeadType.Attack,out var attack) && attack.maxDamage>0,"AI can evaluate classic cluster attack head");
        Check(use.TryGetAIProjectileSettings(CommonHeadType.TerrainCreation,out var creation) && creation.effectType==SkillEffectType.CreateTerrainCircle,"AI can evaluate classic construction head");
        var inventory=FindAnyObjectByType<PlayerInventoryManager>().GetInventoryFor(actor.gameObject);
        for(int i=0;i<CommonHeadInventory.SlotCount;i++)inventory.TryConsume(i,out _);
        inventory.TryAdd(CommonHeadType.IronHelmet,out _);
        var terrain=FindAnyObjectByType<TerrainManager>();
        foreach(var c in turns.Characters)c.transform.position=new Vector3(-18,30,0);
        actor.transform.position=new Vector3(-4,20,0);turns.Characters[3].transform.position=new Vector3(4,20,0);
        terrain.DestroyCircle(new Vector2(0,20),200);Physics2D.SyncTransforms();
        Check(ObjectHeadAIUtility.TryBest(actor,turns.Characters,terrain,inventory,use,out var defence) && defence.commonType==CommonHeadType.IronHelmet,"AI chooses protection with actual exposed enemy");
        actor.GetComponent<CharacterCombat>().GrantShield(25);
        Check(!ObjectHeadAIUtility.TryBest(actor,turns.Characters,terrain,inventory,use,out _),"AI does not waste a duplicate shield");
        GameStartData.Instance.players[1].isAi=true;
        var whisky=catalog.Character(ObjectHeadCharacterKind.Kettle).prefab.GetComponent<DemoSkillSelector>().GetSkillSettings(2);
        Check(new ObjectHeadAIPlanner(actor,turns.Characters,terrain).Score(whisky,turns.Characters[3].GetComponent<CharacterCombat>().KnockbackCenter)>0,"AI values whisky impairment against an AI opponent too");
        GameStartData.Instance.players[1].isAi=false;
        var smokeSkill=catalog.Common(CommonHeadType.Smoke).skill.Resolve(null);var smokePlanner=new ObjectHeadAIPlanner(actor,turns.Characters,terrain);
        Check(smokePlanner.Score(smokeSkill,turns.Characters[3].GetComponent<CharacterCombat>().KnockbackCenter)>0 && smokePlanner.Score(smokeSkill,actor.GetComponent<CharacterCombat>().KnockbackCenter)<0,"AI uses aim-obscuring smoke against opponents rather than its own team");
        var gourd=turns.Characters.First(c=>c.GetComponent<DemoSkillSelector>().CharacterKind==ObjectHeadCharacterKind.Gourd).GetComponent<ObjectHeadGourd>();
        Check(gourd.Choices.Any(c=>c.common==CommonHeadType.Ice),"gourd catalogue includes ice platform");
        var panel=FindObjectsByType<ObjectHeadHeadInventoryPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault();
        Check(panel!=null,"inventory panel exists");
        if(panel!=null)
        {
            var choices=gourd.Choices.Take(8).ToList();string chosen=null;
            panel.Open(choices,c=>chosen=c.id,c=>c.id==choices[0].id?0:1);
            panel.NavigateGrid(1,0);panel.ConfirmFocused();
            Check(chosen==choices[2].id && !ObjectHeadHeadInventoryPanel.AnyOpen,"arrow navigation skips used head and Enter confirms focused head");
        }
        ObjectHeadSmokeZone.Create(new Vector2(0,20),2.2f,2,turns);
        var smoke=FindAnyObjectByType<ObjectHeadSmokeZone>();var sprite=smoke.GetComponent<SpriteRenderer>();
        Check(Mathf.Abs(sprite.bounds.size.x-4.4f)<.03f && Mathf.Abs(sprite.bounds.size.y-4.4f)<.03f,"smoke art fills same circular diameter as gameplay region");
        Check(ObjectHeadSmokeZone.Contains(new Vector2(0,22.1f)) && !ObjectHeadSmokeZone.Contains(new Vector2(0,22.3f)),"smoke coverage uses real circular boundary");
        Camera.main.GetComponent<ObjectHeadCameraController>().enabled=false;Camera.main.transform.position=new Vector3(0,20,-10);Camera.main.orthographicSize=5;
        yield return Capture("smoke-radius");
        var status=actor.GetComponent<ObjectHeadLiquorStatus>()??actor.gameObject.AddComponent<ObjectHeadLiquorStatus>();status.ApplyTipsy(1);
        turns.Characters[3].gameObject.AddComponent<ObjectHeadLiquorStatus>().ApplyTipsy(1);yield return new WaitForSeconds(.7f);
        Check(GameObject.FindObjectsByType<ObjectHeadLiquorStatus>(FindObjectsSortMode.None).Count(c=>c.transform.Find("TipsyStars")!=null)==2,"every drunk victim gets a world-visible indicator");
        Check(Mathf.Abs(ObjectHeadLiquorStatus.MoveSpeedScale(0)-ObjectHeadLiquorStatus.MoveSpeedScale(.6f))>.15f && ObjectHeadLiquorStatus.MoveSpeedScale(2)>.5f,"drunk speed fluctuates without reversing controls");
        Check(Mathf.Abs(ObjectHeadLiquorStatus.AimSwayDegrees(.6f))>3,"drunk aim sway is perceptible");
        yield return Capture("tipsy-world");
        var events=turns.GetComponent<ObjectHeadRoundEvents>();events.BeginRound(5);yield return null;
        var hud=FindAnyObjectByType<ObjectHeadComicHUD>();
        Check(hud.eventBacking!=null && hud.eventBacking.activeSelf && hud.eventDetail.fontSize>=22,"event uses opaque backing and readable text");
        Canvas.ForceUpdateCanvases();Check(hud.eventTitle.preferredHeight<=hud.eventTitle.rectTransform.rect.height && hud.eventDetail.preferredHeight<=hud.eventDetail.rectTransform.rect.height,"event title and description fit their text boxes");
        yield return Capture("event-readable");

        var texture=new Texture2D(64,64,TextureFormat.RGBA32,false);texture.SetPixels(Enumerable.Repeat(Color.white,4096).ToArray());texture.Apply();
        var host=SmallTerrain("BandHost",texture);var peer=SmallTerrain("BandPeer",texture);int operations=0,uploads=0;TerrainEditOperation operation=default;
        host.OperationApplied+=edit=>{operations++;operation=edit;};host.TerrainChanged+=()=>uploads++;
        var watch=System.Diagnostics.Stopwatch.StartNew();host.DestroyHorizontalBand(78,2);watch.Stop();
        var decoded=JsonUtility.FromJson<TerrainEditOperation>(JsonUtility.ToJson(operation));peer.ApplyOperation(decoded);
        Check(operations==1 && uploads==1 && operation.kind==TerrainEditOperationKind.DestroyHorizontalBand,"laser band emits one operation and one collider upload");
        Check(host.RuntimeCollisionTexture.GetPixels32().SequenceEqual(peer.RuntimeCollisionTexture.GetPixels32()),"serialized band reproduces exact collision pixels on peer");
        Check(host.RuntimeVisualTexture.GetPixels32().SequenceEqual(peer.RuntimeVisualTexture.GetPixels32()),"serialized band reproduces exact visible pixels on peer");
        Check(!peer.ApplyOperation(decoded),"duplicate band is idempotent");
        Debug.Log($"[FEEDBACK_PERF] small-band-ms={watch.Elapsed.TotalMilliseconds:F2}");
        Destroy(host.gameObject);Destroy(peer.gameObject);Destroy(texture);
        Debug.Log(failed?$"[FEEDBACK_FAIL] checks={checks}":$"[FEEDBACK_PASS] checks={checks}");Application.Quit(failed?2:0);
    }
}
