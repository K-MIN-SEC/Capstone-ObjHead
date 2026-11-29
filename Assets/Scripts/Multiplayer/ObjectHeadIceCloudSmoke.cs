using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ObjectHeadIceCloudSmoke:MonoBehaviour
{
    private bool failed;private int checks;private float deadline;private string folder;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot(){if(Environment.GetCommandLineArgs().Contains("-objectHeadIceCloudSmoke")){var go=new GameObject("IceCloudSmoke");DontDestroyOnLoad(go);go.AddComponent<ObjectHeadIceCloudSmoke>();}}
    private void Awake(){deadline=Time.realtimeSinceStartup+100;var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-objectHeadCapture");folder=i>=0?args[i+1]:null;if(folder!=null)Directory.CreateDirectory(folder);Application.logMessageReceived+=Log;}
    private void OnDestroy(){Application.logMessageReceived-=Log;}
    private void Log(string m,string s,LogType type){if(type==LogType.Exception || type==LogType.Error)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[ICE_CLOUD_FAIL] timeout");Application.Quit(2);}}
    private void Check(bool ok,string label){checks++;Debug.Log($"[ICE_CLOUD_DETAIL] {label}={ok}");if(!ok)failed=true;}
    private IEnumerator Capture(string name){if(folder!=null)yield return ObjectHeadReleaseSmoke.Capture(Path.Combine(folder,name+".png"));}
    private void Impact(ObjectHeadSkillSettings settings,Vector2 point,CharacterCombat owner)
    {
        var go=new GameObject("MaterialImpactTest");go.transform.position=point;var p=go.AddComponent<SkillProjectile>();
        p.Initialize(Vector2.zero,.15f,0,4,Color.white,owner,null,0,1,.2f,Color.white,0,settings);
        p.SendMessage("ResolveImpact",point);
    }
    private TerrainManager EmptyTerrain(string name)
    {
        var go=new GameObject(name);var t=go.AddComponent<TerrainManager>();var texture=new Texture2D(128,128,TextureFormat.RGBA32,false);
        texture.SetPixels(Enumerable.Repeat(Color.clear,128*128).ToArray());texture.Apply();
        var chunks=new GameObject("Chunks");chunks.transform.SetParent(go.transform);
        t.Configure(texture,null,go.GetComponent<SpriteRenderer>(),chunks.transform,new Vector2(70,70),8,32,2,1,0);return t;
    }
    private IEnumerator Start()
    {
        yield return null;var catalog=ObjectHeadContent.Load();var ice=catalog.Common(CommonHeadType.Ice);
        Check(ice!=null && ice.spawnCount>0 && ice.skill.settings.effectType==SkillEffectType.CreateTerrainCircle,"ice restored to spawn and head catalogues as construction");
        GameStartData.Apply(new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId=catalog.maps[0].id,mapSeed=6974,characterSpawnSeed=6974,startingPlayerIndex=1,
            players=new[]{new ObjectHeadPlayerAssignment{playerIndex=1,allianceId=1,characters=catalog.DefaultSelection(2)},new ObjectHeadPlayerAssignment{playerIndex=2,allianceId=2,characters=catalog.DefaultSelection(2)}}});
        SceneManager.LoadScene(catalog.maps[0].sceneName);yield return new WaitForSeconds(.5f);
        var turns=FindAnyObjectByType<TurnManager>();turns.SetTrainingTimerPaused(true);var actor=turns.CurrentCharacter;
        foreach(var c in turns.Characters){c.UseNetworkInput=true;c.GetComponent<Rigidbody2D>().constraints=RigidbodyConstraints2D.FreezeAll;c.transform.position=new Vector3(18,32,0);}
        Physics2D.SyncTransforms();
        var terrain=FindAnyObjectByType<TerrainManager>();terrain.DestroyCircle(new Vector2(0,23),260);
        terrain.CreateEllipseDeferred(new Vector2(0,20),180,18,TerrainType.Ice,null);terrain.FlushDeferredTerrainChanges();
        var collider=actor.GetComponent<Collider2D>();var body=actor.GetComponent<Rigidbody2D>();Vector2 offset=(Vector2)collider.bounds.center-(Vector2)actor.transform.position;
        Vector2 position=new Vector2(-3,20+18f/terrain.PixelsPerUnit+collider.bounds.extents.y+.05f)-offset;
        actor.transform.position=position;body.position=position;body.constraints=RigidbodyConstraints2D.FreezeRotation;body.linearVelocity=Vector2.zero;actor.SetControlEnabled(true);Physics2D.SyncTransforms();
        float until=Time.time+.8f;while(Time.time<until){actor.SetNetworkInput(1,false);yield return null;}
        Check(actor.IsOnIce && actor.IsGrounded,"feet detect the generated ice surface");
        float speed=body.linearVelocity.x;float start=body.position.x;
        until=Time.time+.2f;while(Time.time<until){actor.SetNetworkInput(0,false);yield return null;}
        Check(body.linearVelocity.x>.5f && body.position.x>start+.15f && body.linearVelocity.x<speed,"releasing move coasts then brakes instead of stopping instantly");
        until=Time.time+.08f;while(Time.time<until){actor.SetNetworkInput(-1,false);yield return null;}
        Check(body.linearVelocity.x>0,"reversing direction retains short visible inertia");
        until=Time.time+.65f;while(Time.time<until){actor.SetNetworkInput(-1,false);yield return null;}
        Check(body.linearVelocity.x<-.3f,"reverse input regains control within bounded time");
        actor.SetNetworkInput(0,false);body.constraints=RigidbodyConstraints2D.FreezeAll;
        var iceSettings=ice.skill.Resolve(null);Impact(iceSettings,new Vector2(-3,23),actor.GetComponent<CharacterCombat>());
        yield return new WaitForSeconds(.55f);
        Check(terrain.GetTerrainTypeWorld(new Vector2(-3,23))==TerrainType.Ice,"actual ice projectile impact creates ice rather than dirt or slow zone");
        var pixel=terrain.WorldToPixel(new Vector2(-3,23));var color=terrain.RuntimeVisualTexture.GetPixel(pixel.x,pixel.y);
        Check(color.b>color.r && color.g>color.r && color.a>.99f,"ice body is opaque cyan rather than brown dirt");
        Check(FindObjectsByType<GroundHazardZone>(FindObjectsSortMode.None).Length==0,"ice creates no invisible timed slow zone");
        var common=actor.GetComponent<CommonHeadUseController>();common.TryGetAIProjectileSettings(CommonHeadType.TerrainCreation,out var cloudSettings);
        Impact(cloudSettings,new Vector2(2,23),actor.GetComponent<CharacterCombat>());yield return new WaitForSeconds(.8f);
        Check(terrain.GetTerrainTypeWorld(new Vector2(2,23.8f))==TerrainType.Cloud,"cloud impact creates coherent collidable puff cluster");
        Camera.main.GetComponent<ObjectHeadCameraController>().enabled=false;Camera.main.transform.position=new Vector3(0,22.8f,-10);Camera.main.orthographicSize=4.7f;
        yield return Capture("ice-and-cloud");

        var host=EmptyTerrain("MaterialHost");var peer=EmptyTerrain("MaterialPeer");var edits=new List<TerrainEditOperation>();host.OperationApplied+=e=>edits.Add(e);
        host.CreateCircle(new Vector2(75,78),14,TerrainType.Cloud,null);host.CreateCircle(new Vector2(77,78),14,TerrainType.Cloud,null);
        host.CreateEllipseDeferred(new Vector2(80,74),22,6,TerrainType.Ice,null);host.FlushDeferredTerrainChanges();
        foreach(var e in edits)peer.ApplyOperation(JsonUtility.FromJson<TerrainEditOperation>(JsonUtility.ToJson(e)));
        Check(host.RuntimeVisualTexture.GetPixels32().SequenceEqual(peer.RuntimeVisualTexture.GetPixels32()),"deferred host and immediate peer render identical cloud and ice pixels");
        Check(host.RuntimeCollisionTexture.GetPixels32().SequenceEqual(peer.RuntimeCollisionTexture.GetPixels32()),"cloud and ice collision pixels match on peer");
        pixel=host.WorldToPixel(new Vector2(76,78));color=host.RuntimeVisualTexture.GetPixel(pixel.x,pixel.y);
        Check(color.r>.9f && color.g>.9f,"overlapping cloud interior has no stamped black seam");
        Check(peer.GetTerrainTypeWorld(new Vector2(80,74))==TerrainType.Ice,"replicated operations retain slippery ice material type");
        for(int i=0;i<host.NetworkTileCount;i++)Check(peer.ApplyNetworkTile(i,host.CaptureNetworkTile(i)),"repair tile accepts ice material "+i);
        Check(peer.RuntimeVisualTexture.GetPixels32().SequenceEqual(host.RuntimeVisualTexture.GetPixels32()),"tile repair keeps material appearance identical");
        host.DestroyCircle(new Vector2(80,74),10);Check(host.GetTerrainTypeWorld(new Vector2(80,74))==TerrainType.Empty,"ice remains destructible");
        host.DestroyCircle(new Vector2(76,78),8);Check(host.GetTerrainTypeWorld(new Vector2(76,78))==TerrainType.Empty,"cloud remains destructible");
        Destroy(host.gameObject);Destroy(peer.gameObject);
        // Replace the current contact with ordinary ground and ensure the special motion ends.
        var foot=new Vector2(collider.bounds.center.x,collider.bounds.min.y-.06f);terrain.DestroyCircle(foot,22);
        terrain.CreateEllipseDeferred(foot-Vector2.up*.18f,30,8,TerrainType.Created,null);terrain.FlushDeferredTerrainChanges();
        body.constraints=RigidbodyConstraints2D.FreezeRotation;body.linearVelocity=Vector2.zero;actor.SetNetworkInput(0,false);yield return new WaitForSeconds(.25f);
        Check(!actor.IsOnIce,"leaving ice restores ordinary ground movement");
        Debug.Log(failed?$"[ICE_CLOUD_FAIL] checks={checks}":$"[ICE_CLOUD_PASS] checks={checks}");Application.Quit(failed?2:0);
    }
}
