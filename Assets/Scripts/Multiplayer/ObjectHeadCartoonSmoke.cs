using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ObjectHeadCartoonSmoke:MonoBehaviour
{
    private bool failed;private int checks;private float deadline;private string folder;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot(){if(Environment.GetCommandLineArgs().Contains("-objectHeadCartoonSmoke")){var go=new GameObject("CartoonSmoke");DontDestroyOnLoad(go);go.AddComponent<ObjectHeadCartoonSmoke>();}}
    private void Awake(){deadline=Time.realtimeSinceStartup+120;var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-objectHeadCapture");folder=i>=0?args[i+1]:null;if(folder!=null)Directory.CreateDirectory(folder);Application.logMessageReceived+=Log;}
    private void OnDestroy(){Application.logMessageReceived-=Log;}
    private void Log(string m,string s,LogType t){if(t==LogType.Error||t==LogType.Exception)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[CARTOON_FAIL] timeout");Application.Quit(2);}}
    private void Check(bool ok,string label){checks++;Debug.Log($"[CARTOON_DETAIL] {label}={ok}");if(!ok)failed=true;}
    private IEnumerator Capture(string name){if(folder!=null)yield return ObjectHeadReleaseSmoke.Capture(Path.Combine(folder,name+".png"));}
    private TerrainManager EmptyTerrain(string name)
    {
        var go=new GameObject(name);var t=go.AddComponent<TerrainManager>();var texture=new Texture2D(128,128,TextureFormat.RGBA32,false);
        texture.SetPixels(Enumerable.Repeat(Color.clear,128*128).ToArray());texture.Apply();var chunks=new GameObject("Chunks");chunks.transform.SetParent(go.transform);
        t.Configure(texture,null,go.GetComponent<SpriteRenderer>(),chunks.transform,new Vector2(70,70),8,32,2,1,0);return t;
    }
    private void ExportAudio(AudioClip clip)
    {
        if(folder==null||clip==null)return;var samples=new float[clip.samples*clip.channels];clip.GetData(samples,0);
        using var file=new BinaryWriter(File.Create(Path.Combine(folder,"flare-preview.wav")));
        file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));file.Write(36+samples.Length*2);file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
        file.Write(16);file.Write((short)1);file.Write((short)clip.channels);file.Write(clip.frequency);file.Write(clip.frequency*clip.channels*2);file.Write((short)(clip.channels*2));file.Write((short)16);
        file.Write(System.Text.Encoding.ASCII.GetBytes("data"));file.Write(samples.Length*2);foreach(float value in samples)file.Write((short)(Mathf.Clamp(value,-1,1)*32767));
    }
    private IEnumerator Start()
    {
        yield return null;var catalog=ObjectHeadContent.Load();
        var fixture=new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId=catalog.maps[0].id,mapSeed=6974,characterSpawnSeed=6974,startingPlayerIndex=1,
            players=new[]{new ObjectHeadPlayerAssignment{playerIndex=1,allianceId=1,characters=new[]{ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bulb,ObjectHeadCharacterKind.Bomb}},
            new ObjectHeadPlayerAssignment{playerIndex=2,allianceId=2,characters=new[]{ObjectHeadCharacterKind.Kettle,ObjectHeadCharacterKind.Seed,ObjectHeadCharacterKind.Bomb}}}};
        GameStartData.Apply(fixture);SceneManager.LoadScene(catalog.maps[0].sceneName);yield return new WaitForSeconds(.5f);
        var turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);
        foreach(var c in turns.Characters){c.UseNetworkInput=true;c.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;}
        var seed=turns.CurrentCharacter;var victim=turns.Characters.First(c=>c.GetComponent<ObjectHeadTeamMember>().PlayerIndex==2);
        var status=victim.gameObject.AddComponent<ObjectHeadLiquorStatus>();int hp=victim.GetComponent<CharacterCombat>().CurrentHp;
        status.ApplyTipsy(3);Check(status.TipsyStacks==1 && status.TipsyTurns==3 && !status.IsPassedOut,"first whisky adds one stack with refreshable duration");
        status.ApplyTipsy(3);Check(status.TipsyStacks==2 && !status.IsPassedOut,"second whisky stacks without premature knockout");
        status.ApplyTipsy(3);Check(status.TipsyStacks==3 && status.IsPassedOut,"third whisky triggers passed-out state");
        var state=new ObjectHeadGameplayMessage{combatStates=new[]{new ObjectHeadCombatState{tipsyTurns=3,tipsyStacks=3}}};
        var decoded=JsonUtility.FromJson<ObjectHeadGameplayMessage>(JsonUtility.ToJson(state));
        Check(decoded.combatStates[0].tipsyStacks==3,"stack count survives network serialization");
        turns.EndCurrentTurn();yield return null;int serial=turns.TurnSerial;
        Check(turns.CurrentCharacter==victim && !turns.CanCharacterMove(victim) && !turns.CanCharacterFire(victim),"knocked-out own turn blocks movement and firing");
        turns.EndCurrentTurn();Check(turns.TurnSerial==serial,"manual end cannot double-skip the knockout presentation");
        yield return new WaitForSeconds(1);
        Check(turns.TurnSerial==serial+1 && !status.IsPassedOut && status.TipsyStacks==0 && status.TipsyTurns==0,"knockout skips exactly one own action and clears intoxication");
        Check(victim.GetComponent<CharacterCombat>().CurrentHp==hp,"knockout adds no captivity damage");
        fixture.localMatch=false;GameStartData.Apply(fixture);
        ObjectHeadLiquorStatus.ApplyReplica(victim,0,0,3,3);ObjectHeadLiquorStatus.ApplyReplica(victim,0,0,3,3);
        Check(status.TipsyStacks==3 && status.IsPassedOut,"repeated snapshots do not add extra stacks");
        ObjectHeadLiquorStatus.ApplyReplica(victim,0,0,0,0);Check(status.TipsyStacks==0 && !status.IsPassedOut,"recovery snapshot clears peer knockout");
        fixture.localMatch=true;GameStartData.Apply(fixture);

        Check(ObjectHeadPresentation.LaunchCue(42)=="flare" && ObjectHeadPresentation.LaunchCue(43)=="flare" && ObjectHeadPresentation.LaunchCue(41)=="shot","only the two flare modes use the descending pew cue");
        ObjectHeadCombatAudio.Play("flare",Vector2.zero);
        var audio=FindAnyObjectByType<ObjectHeadCombatAudio>();var clips=(Dictionary<string,AudioClip>)typeof(ObjectHeadCombatAudio).GetField("clips",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(audio);
        Check(clips.TryGetValue("feedback_flare",out var clip) && clip.length>.4f && clip.length<.6f,"real generated flare clip is loaded at runtime");ExportAudio(clip);
        Check(ObjectHeadPresentation.ExplosionCaption(1)=="BOOM!" && ObjectHeadPresentation.ExplosionCaption(0)=="POP!","explosion captions stay short and distinguish weak impacts");

        var terrain=FindAnyObjectByType<TerrainManager>();foreach(var c in turns.Characters)c.transform.position=new Vector3(18,32,0);Physics2D.SyncTransforms();
        terrain.DestroyCircle(new Vector2(0,25),270);
        var skill=seed.GetComponent<DemoSkillSelector>().GetSkillSettings(0);var go=new GameObject("SeedMoundImpact");go.transform.position=new Vector3(-4,25);
        var projectile=go.AddComponent<SkillProjectile>();projectile.Initialize(Vector2.zero,.15f,0,4,Color.white,seed.GetComponent<CharacterCombat>(),null,0,1,.2f,Color.white,0,skill);
        projectile.SendMessage("ResolveImpact",new Vector2(-4,25));yield return new WaitForSeconds(.6f);
        Check(terrain.GetTerrainTypeWorld(new Vector2(-4,25))==TerrainType.Created && terrain.GetTerrainTypeWorld(new Vector2(-3,25))==TerrainType.Created,"seed one impact creates a connected earth mound");
        var fire=seed.GetComponent<SkillFireController>();float shortLength=fire.SeedVineLength(0),middleLength=fire.SeedVineLength(.5f),longLength=fire.SeedVineLength(1);
        Check(shortLength<middleLength && middleLength<longLength && longLength-shortLength>3,"seed two charge changes length monotonically");
        terrain.CreateRibbon(new Vector2(-1,25),Vector2.right,shortLength,9,null);
        terrain.CreateRibbon(new Vector2(-1,27),Vector2.right,longLength,9,null);
        Camera.main.GetComponent<ObjectHeadCameraController>().enabled=false;Camera.main.transform.position=new Vector3(0,25.8f,-10);Camera.main.orthographicSize=5.1f;
        ObjectHeadPresentation.Impact(32,new Vector2(1,28),1);yield return new WaitForSeconds(.15f);yield return Capture("seed-and-cartoon");

        var host=EmptyTerrain("RibbonHost");var peer=EmptyTerrain("RibbonPeer");seed.transform.position=new Vector3(76,75);Physics2D.SyncTransforms();
        var edits=new List<TerrainEditOperation>();host.OperationApplied+=e=>edits.Add(e);
        host.CreateRibbon(new Vector2(72,75),Vector2.right,8,3,new[]{seed.GetComponent<Collider2D>()});
        Check(edits.Count==1 && edits[0].kind==TerrainEditOperationKind.CreateRibbon,"long seed path sends one coherent terrain operation");
        foreach(var e in edits)peer.ApplyOperation(JsonUtility.FromJson<TerrainEditOperation>(JsonUtility.ToJson(e)));
        Check(host.RuntimeVisualTexture.GetPixels32().SequenceEqual(peer.RuntimeVisualTexture.GetPixels32()),"seed path appearance matches replicated operation");
        Check(host.RuntimeCollisionTexture.GetPixels32().SequenceEqual(peer.RuntimeCollisionTexture.GetPixels32()),"seed path collision matches replicated operation");
        Check(host.GetTerrainTypeWorld(new Vector2(76,75))==TerrainType.Empty,"seed path excludes character body instead of burying it");
        Destroy(host.gameObject);Destroy(peer.gameObject);
        var smoke=catalog.Common(CommonHeadType.Smoke).skill.Resolve(null);
        Check(Mathf.Abs(smoke.explosionRadiusWorld-2.64f)<.001f,"smoke skill radius is exactly 1.2 times the previous radius");
        ObjectHeadSmokeZone.Create(new Vector2(4,25),smoke.explosionRadiusWorld,2,turns);
        var fog=FindAnyObjectByType<ObjectHeadSmokeZone>().GetComponent<SpriteRenderer>();
        Check(Mathf.Abs(fog.bounds.size.x-5.28f)<.02f && ObjectHeadSmokeZone.Contains(new Vector2(6.5f,25)) && !ObjectHeadSmokeZone.Contains(new Vector2(6.8f,25)),"larger smoke art and actual circular coverage agree");
        yield return Capture("smoke-larger");
        Debug.Log(failed?$"[CARTOON_FAIL] checks={checks}":$"[CARTOON_PASS] checks={checks}");Application.Quit(failed?2:0);
    }
}
