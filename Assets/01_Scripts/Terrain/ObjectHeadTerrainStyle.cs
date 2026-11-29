using UnityEngine;

/// <summary>Editable generated-earth silhouette, shared by terrain editing and replay.</summary>
[CreateAssetMenu(menuName="Object Head/Generated Terrain Style")]
public sealed class ObjectHeadTerrainStyle : ScriptableObject
{
    [Header("Earth mound (half width / height in world units)")]
    public Vector2 earthMoundSize = new Vector2(1.9f,1.65f);
    [Range(0,1)] public float earthMoundDepth = .18f;
    public AnimationCurve earthMoundProfile = new AnimationCurve(
        new Keyframe(-1,-.1f),new Keyframe(-.85f,.25f),new Keyframe(-.56f,.45f),
        new Keyframe(-.34f,.78f),new Keyframe(-.08f,.9f),new Keyframe(.15f,.82f),
        new Keyframe(.3f,.9f),new Keyframe(.55f,.55f),new Keyframe(.82f,.33f),new Keyframe(1,-.1f));
    private static ObjectHeadTerrainStyle cached;
    public static ObjectHeadTerrainStyle Load()=>cached!=null?cached:cached=Resources.Load<ObjectHeadTerrainStyle>("ObjectHeadTerrainStyle");
}
