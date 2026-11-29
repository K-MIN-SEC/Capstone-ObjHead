using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ObjectHeadAudio : MonoBehaviour
{
    private static ObjectHeadAudio instance;
    private AudioSource music;
    private ObjectHeadAudioLibrary library;
    private TurnManager turns;
    private ObjectHeadLiquorStatus heardStatus;
    private float tipsySeconds;
    private float bgmGain = 1f;
    private float sfxGain = 1f;
    private float sfxPitch = 1f;

    public static float BgmVolume
    {
        get => PlayerPrefs.GetFloat("Audio.BGM", .3f);
        set
        {
            float volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("Audio.BGM", volume);
            if (instance != null && instance.music != null)
                instance.music.volume = Mathf.Clamp01(volume * instance.bgmGain);
        }
    }

    // Shared volume for supplied combat SFX and existing special-weapon loops.
    public static float SfxVolume {get=>PlayerPrefs.GetFloat("Audio.SFX",.65f);set=>PlayerPrefs.SetFloat("Audio.SFX",Mathf.Clamp01(value));}
    public static void ApplySfxMix(AudioSource source, float level)
    {
        source.pitch = instance != null ? instance.sfxPitch : 1f;
        source.volume = Mathf.Clamp01(level * (instance != null ? instance.sfxGain : 1f));
    }

    public static void Save()=>PlayerPrefs.Save();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot(){if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker==true)return;if(instance==null)new GameObject("Audio").AddComponent<ObjectHeadAudio>();}
    private void Awake()
    {
        if(instance!=null){Destroy(gameObject);return;}instance=this;DontDestroyOnLoad(gameObject);
        library=Resources.Load<ObjectHeadAudioLibrary>("ObjectHeadAudioLibrary");
        music=gameObject.AddComponent<AudioSource>();
        music.playOnAwake=false;music.volume=BgmVolume;music.loop=true;
        SceneManager.sceneLoaded+=SceneLoaded;
        RefreshMusic();
    }
    private void SceneLoaded(Scene scene,LoadSceneMode mode)=>RefreshMusic();
    private void RefreshMusic()
    {
        turns = FindAnyObjectByType<TurnManager>();
        UpdateTipsyMix(null);
        AudioClip track = null;
        if (library != null)
        {
            if (FindAnyObjectByType<ObjectHeadTitleScreen>() != null)
                track = library.music;
            else if (turns != null)
                track = library.battleMusic;
        }

        if (music.clip != track)
        {
            music.Stop();
            music.clip = track;
        }

        if (track != null && !music.isPlaying)
            music.Play();
    }

    private void Update()
    {
        ObjectHeadLiquorStatus status = null;
        if (turns != null && !turns.IsMatchOver && Time.timeScale > 0f && turns.CurrentCharacter != null &&
            turns.CurrentCharacter.TryGetComponent(out ObjectHeadLiquorStatus current) && current.AffectsLocalView())
            status = current;

        if (status != null || heardStatus != null || tipsySeconds > 0f)
            UpdateTipsyMix(status);
    }

    private void UpdateTipsyMix(ObjectHeadLiquorStatus status)
    {
        if (heardStatus != status) tipsySeconds = 0f;
        heardStatus = status;
        if (status != null) tipsySeconds += Time.unscaledDeltaTime;
        else tipsySeconds = 0f;

        float intensity = status == null ? 0f :
            Mathf.Clamp01(tipsySeconds / .45f) * Mathf.Lerp(.7f, 1f, (status.TipsyStacks - 1) / 2f);
        float phase = tipsySeconds * 3.1f;
        float speed = Mathf.Sin(phase) * intensity;
        float loudness = Mathf.Cos(phase * .83f + .8f) * intensity;
        music.pitch = 1f + .10f * speed;
        bgmGain = 1f + .18f * loudness;
        music.volume = Mathf.Clamp01(BgmVolume * bgmGain);
        sfxPitch = 1f + .15f * speed;
        sfxGain = 1f + .24f * loudness;
    }

    private void OnDestroy(){SceneManager.sceneLoaded-=SceneLoaded;if(instance==this)instance=null;}
}
