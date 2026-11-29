using System.Collections.Generic;
using UnityEngine;

public sealed class ObjectHeadSmokeZone:MonoBehaviour
{
    private static readonly List<ObjectHeadSmokeZone> zones=new List<ObjectHeadSmokeZone>();
    private float radius;
    private int expiresRound;
    private TurnManager turns;
    private static Sprite fog;
    public static bool Contains(Vector2 point)
    {foreach(var z in zones)if(z!=null && Vector2.Distance(point,z.transform.position)<=z.radius)return true;return false;}
    public static void Create(Vector2 point,float radius,int rounds,TurnManager manager)
    {
        var go=new GameObject("SmokeZone");go.transform.position=point;var z=go.AddComponent<ObjectHeadSmokeZone>();
        z.radius=radius;z.turns=manager;z.expiresRound=(manager!=null?manager.RoundSerial:0)+Mathf.Max(1,rounds);zones.Add(z);
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker!=true)
        {
            var sprite=FogSprite();var r=go.AddComponent<SpriteRenderer>();r.sprite=sprite;r.sortingOrder=35;
            r.color=new Color(.86f,.89f,.88f,.86f);go.transform.localScale=Vector3.one*(radius*2/sprite.bounds.size.x);
        }
    }
    private static Sprite FogSprite()
    {
        if(fog!=null)return fog;
        const int size=128;var pixels=new Color[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            Vector2 p=new Vector2((x+.5f)/size*2-1,(y+.5f)/size*2-1);
            float angle=Mathf.Atan2(p.y,p.x),distance=p.magnitude;
            float edge=.96f+.025f*Mathf.Sin(angle*9)+.015f*Mathf.Cos(angle*13);
            float grain=.75f+.23f*Mathf.PerlinNoise(p.x*2.5f+3,p.y*2.5f+7);
            pixels[y*size+x]=new Color(grain,grain,grain,Mathf.Clamp01((edge-distance)*16)*.8f);
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);texture.SetPixels(pixels);texture.Apply(false,true);
        fog=Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),128);fog.name="SmokeRadiusFill";return fog;
    }
    private void Update(){if(turns!=null && turns.RoundSerial>=expiresRound)Destroy(gameObject);}
    private void OnDestroy(){zones.Remove(this);}
}
