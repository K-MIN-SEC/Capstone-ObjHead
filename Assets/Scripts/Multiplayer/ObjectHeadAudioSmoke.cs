using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Opt-in QA only. Restores the user's volume preference when finished.
public sealed class ObjectHeadAudioSmoke : MonoBehaviour
{
    private bool failed;
    private bool hadPreference;
    private float previousVolume;
    private float deadline;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if(!Environment.GetCommandLineArgs().Contains("-objectHeadAudioSmoke"))return;
        var root=new GameObject("AudioSmoke");DontDestroyOnLoad(root);root.AddComponent<ObjectHeadAudioSmoke>();
    }
    private void Awake()
    {
        hadPreference=PlayerPrefs.HasKey("Audio.BGM");previousVolume=ObjectHeadAudio.BgmVolume;
        deadline=Time.realtimeSinceStartup+45;Application.logMessageReceived+=OnLog;
    }
    private void OnDestroy()
    {
        ObjectHeadAudio.BgmVolume=previousVolume;
        if(!hadPreference)PlayerPrefs.DeleteKey("Audio.BGM");PlayerPrefs.Save();
        Application.logMessageReceived-=OnLog;
    }
    private void OnLog(string message,string stack,LogType type){if(type==LogType.Exception||type==LogType.Error)failed=true;}
    private void Update(){if(Time.realtimeSinceStartup>deadline){Debug.LogError("[AUDIO_FAIL] Timeout");Application.Quit(2);}}
    private void Check(bool condition,string message)
    {
        if(!condition){failed=true;Debug.LogError("[AUDIO_FAIL] "+message);}else Debug.Log("[AUDIO_CHECK] "+message);
    }
    private IEnumerator Start()
    {
        Application.runInBackground=true;
        yield return new WaitForSeconds(.5f);
        string titleScene=SceneManager.GetActiveScene().name;
        var audio=FindAnyObjectByType<ObjectHeadAudio>();
        if(audio==null){Check(false,"audio service exists");Application.Quit(2);yield break;}
        var source=audio.GetComponent<AudioSource>();
        Check(source.clip!=null && source.clip.name=="인게임 음악" && source.clip.length>1f,
            "title uses the supplied title track");
        Check(source.isPlaying && source.loop,"title BGM is playing and loops");
        var settings=FindAnyObjectByType<ObjectHeadSettingsPanel>();
        if(settings==null){Check(false,"settings panel exists");Application.Quit(2);yield break;}
        settings.bgm.value=.37f;yield return null;
        Check(Mathf.Abs(source.volume-.37f)<.001f,"settings slider changes actual volume");
        settings.bgm.value=0;yield return null;
        Check(source.volume==0,"zero slider mutes actual source");
        settings.bgm.value=.37f;
        var catalog=ObjectHeadContent.Load();
        GameStartData.Apply(new GameStartData{localMatch=true,mode=ObjectHeadMatchMode.Duel,playerCount=2,mapId=catalog.maps[0].id,mapSeed=916,characterSpawnSeed=916,startingPlayerIndex=1,
            players=Enumerable.Range(1,2).Select(p=>new ObjectHeadPlayerAssignment{playerIndex=p,allianceId=p,characters=catalog.DefaultSelection(2)}).ToArray()});
        SceneManager.LoadScene(catalog.maps[0].sceneName);yield return new WaitForSeconds(.4f);
        Check(source.isPlaying && source.loop && source.clip!=null && source.clip.name=="배경음악",
            "battle plays the supplied battle track on the same source");
        Check(Mathf.Abs(source.volume-.37f)<.001f,"battle track respects the BGM slider");
        yield return CheckChargeAndLanding();
        SceneManager.LoadScene(titleScene);yield return new WaitForSeconds(.4f);
        Check(source.isPlaying && source.clip!=null && source.clip.name=="인게임 음악",
            "title track returns after battle");
        Check(Mathf.Abs(source.volume-.37f)<.001f,"volume preserved across scenes");
        Check(FindObjectsByType<ObjectHeadAudio>(FindObjectsSortMode.None).Length==1,"no duplicate music source");
        Debug.Log(failed?"[AUDIO_FAIL] checks failed":"[AUDIO_PASS] music routing, charge lifecycle, and landing clip");
        Application.Quit(failed?2:0);
    }

    private IEnumerator CheckChargeAndLanding()
    {
        var actor = FindAnyObjectByType<TurnManager>()?.CurrentCharacter;
        var controller = actor != null ? actor.GetComponent<PowerChargeController>() : null;
        Check(controller != null, "battle actor has a charge controller");
        if (controller == null) yield break;

        // Exercise the same transitions as input in a headless player without a focused window.
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var begin = typeof(PowerChargeController).GetMethod("BeginCharge", flags);
        var release = typeof(PowerChargeController).GetMethod("ReleasePower", flags);
        controller.enabled = false;
        begin.Invoke(controller, null);
        var voice = controller.GetComponents<AudioSource>()
            .FirstOrDefault(candidate => candidate.clip != null && candidate.clip.name == "차징 효과음");
        Check(voice != null && voice.loop && voice.isPlaying, "the supplied charge clip starts and loops");
        if (voice != null)
        {
            yield return new WaitForSecondsRealtime(Mathf.Min(.12f, voice.clip.length / 4f));
            Check(voice.isPlaying && voice.time < voice.clip.length, "charge sound plays during a short hold");
        }
        release.Invoke(controller, new object[] { .2f });
        Check(voice != null && !voice.isPlaying && !controller.IsCharging &&
            controller.ConsumeReleasedPower(out float power) && Mathf.Approximately(power, .2f),
            "early release stops the clip immediately and preserves the shot");

        begin.Invoke(controller, null);
        if (voice != null)
            yield return new WaitForSecondsRealtime(voice.clip.length + .1f);
        Check(voice != null && voice.isPlaying, "a hold longer than the clip keeps playing");
        controller.CancelCharge();
        Check(voice != null && !voice.isPlaying && !controller.ConsumeReleasedPower(out _),
            "cancelling stops the clip without firing");
        controller.enabled = true;
        begin.Invoke(controller, null);
        controller.enabled = false;
        Check(voice != null && !voice.isPlaying, "disabling the charge controller stops the clip");

        ObjectHeadCombatAudio.Play("land", actor.transform.position);
        var combatAudio = FindAnyObjectByType<ObjectHeadCombatAudio>();
        Check(combatAudio != null && combatAudio.GetComponents<AudioSource>()
            .Any(candidate => candidate.isPlaying && candidate.clip.name == "착지 사운드"),
            "landing plays the supplied landing clip");
    }
}
