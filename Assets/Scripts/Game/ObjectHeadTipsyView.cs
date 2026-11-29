using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Local camera post-processing only. Never changes simulation, damage or input ownership.</summary>
[DefaultExecutionOrder(100)]
public sealed class ObjectHeadTipsyView : MonoBehaviour
{
    private Volume volume;
    private VolumeProfile profile;
    private LensDistortion lens;
    private ChromaticAberration chromatic;
    private Vignette vignette;
    private Quaternion baseRotation;
    private UniversalAdditionalCameraData cameraData;
    private bool previousPostProcessing, activated;
    private float strength, scanAt;
    private ObjectHeadLiquorStatus[] targets = System.Array.Empty<ObjectHeadLiquorStatus>();

    private void LateUpdate()
    {
        if (Time.unscaledTime >= scanAt)
        {
            targets = FindObjectsByType<ObjectHeadLiquorStatus>(FindObjectsSortMode.None);
            scanAt = Time.unscaledTime + .15f;
        }
        bool affected = false;
        foreach (var status in targets) if (status != null && status.AffectsLocalView()) { affected = true; break; }
        var turns = FindAnyObjectByType<TurnManager>();
        affected &= turns != null && !turns.IsMatchOver && Time.timeScale > 0;
        if(!affected){strength=0;Release();return;}
        strength = Mathf.MoveTowards(strength,1,Time.unscaledDeltaTime*1.8f);
        if (strength <= 0) { Release(); return; }
        EnsureVolume();
        float phase = Time.time * 1.5f;
        volume.weight = strength;
        lens.intensity.value = -.24f + Mathf.Sin(phase) * .18f;
        lens.center.value = new Vector2(.5f + Mathf.Sin(phase * .7f) * .055f, .5f + Mathf.Cos(phase * .9f) * .04f);
        lens.xMultiplier.value = .65f + Mathf.Sin(phase * 1.1f) * .15f;
        lens.yMultiplier.value = .65f + Mathf.Cos(phase) * .15f;
        chromatic.intensity.value=.45f+.2f*Mathf.Sin(phase*.8f);
        vignette.intensity.value=.2f;
        transform.localRotation=baseRotation*Quaternion.Euler(0,0,Mathf.Sin(phase*.8f)*1.5f*strength);
    }

    private void EnsureVolume()
    {
        if (activated) return;
        cameraData = GetComponent<UniversalAdditionalCameraData>() ?? gameObject.AddComponent<UniversalAdditionalCameraData>();
        previousPostProcessing = cameraData.renderPostProcessing;
        cameraData.renderPostProcessing = true;
        var overlay = new GameObject("LocalTipsyVolume"); overlay.transform.SetParent(transform, false);
        volume = overlay.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100;
        var authored = Resources.Load<VolumeProfile>("ComicTipsyProfile");
        volume.sharedProfile = authored;
        // Volume.profile clones the individual override components as well as the list.
        profile = volume.profile;
        if (!profile.TryGet<LensDistortion>(out lens)) lens = profile.Add<LensDistortion>(true);
        lens.scale.Override(1.03f);
        if(!profile.TryGet<ChromaticAberration>(out chromatic))chromatic=profile.Add<ChromaticAberration>(true);
        chromatic.intensity.Override(.5f);
        if(!profile.TryGet<Vignette>(out vignette))vignette=profile.Add<Vignette>(true);
        vignette.intensity.Override(.2f);
        baseRotation=transform.localRotation;
        activated = true;
    }

    private void Release()
    {
        if (!activated) return;
        transform.localRotation=baseRotation;
        if (cameraData != null) cameraData.renderPostProcessing = previousPostProcessing;
        if (volume != null){volume.weight=0;volume.enabled=false;Destroy(volume.gameObject);}
        if (profile != null) Destroy(profile);
        activated = false;
    }
    private void OnDisable() { strength = 0; Release(); }
}
