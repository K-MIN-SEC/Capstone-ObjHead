using UnityEngine;

/// <summary>Short, zoom-readable comic interjections. Bounded and purely cosmetic.</summary>
public sealed class ObjectHeadComicCaption : MonoBehaviour
{
    private static int active;
    private static float lastSpawn = -100;
    private TextMesh face, outline;
    private float age;
    private Vector2 origin;
    private Color color;
    private float impactScale=1,lifetime=1.05f;
    public static void Show(Vector2 point, string korean, string english, Color tint,float strength=-1)
    {
        if (ObjectHeadNetworkManager.Instance?.IsDedicatedWorker == true || active >= 5 ||
            ObjectHeadMicroFeedback.Load()?.effectsEnabled == false || Time.unscaledTime - lastSpawn < .18f) return;
        lastSpawn = Time.unscaledTime;
        var camera=Camera.main;
        if(camera!=null){var viewport=camera.WorldToViewportPoint(point);if(viewport.x<0 || viewport.x>1 || viewport.y<0 || viewport.y>1)return;}
        var root = new GameObject("ComicReaction");
        root.transform.position = point;
        var caption = root.AddComponent<ObjectHeadComicCaption>();
        caption.origin = point; caption.color = tint; active++;
        if(strength>=0){caption.impactScale=Mathf.Lerp(.65f,1.25f,Mathf.Clamp01(strength));caption.lifetime=Mathf.Lerp(.55f,.95f,Mathf.Clamp01(strength));}
        string text = PlayerPrefs.GetInt("ObjectHead.Language", 0) == 0 ? korean : english;
        caption.outline = caption.CreateText("Ink", text, new Color(.04f, .07f, .08f), 78);
        caption.face = caption.CreateText("Text", text, tint, 79);
    }

    private TextMesh CreateText(string label, string value, Color tint, int sorting)
    {
        var child = new GameObject(label); child.transform.SetParent(transform, false);
        var text = child.AddComponent<TextMesh>();
        text.text = value; text.fontSize = 72; text.characterSize = .085f;
        text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.color = tint;
        text.fontStyle = FontStyle.BoldAndItalic;
        var font = ObjectHeadContent.Load()?.uiFont;
        if (font != null) { text.font = font; child.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
        child.GetComponent<MeshRenderer>().sortingOrder = sorting;
        return text;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= lifetime) { Destroy(gameObject); return; }
        float view = Camera.main != null ? Camera.main.orthographicSize : 6f;
        float scale = Mathf.Clamp(view / 6f, .8f, 4f) * impactScale * (1f + .2f * Mathf.Sin(Mathf.Min(1, age * 7) * Mathf.PI));
        transform.localScale = new Vector3(1.12f,.96f,1) * scale;
        transform.position = origin + Vector2.up * ((.5f + age * .45f) * scale);
        float alpha = Mathf.Clamp01((lifetime - age) * 5);
        face.color = new Color(color.r, color.g, color.b, alpha);
        outline.color = new Color(.04f, .07f, .08f, alpha);
        outline.transform.localPosition = new Vector3(.035f, -.035f, 0);
        transform.rotation = Quaternion.Euler(0, 0, -5 + age * 7);
        var camera=Camera.main;
        if(camera!=null)
        {
            var viewport=camera.WorldToViewportPoint(transform.position);
            float margin=Mathf.Clamp(face.GetComponent<MeshRenderer>().bounds.extents.x/(camera.orthographicSize*2*camera.aspect)+.025f,.08f,.46f);
            viewport.x=Mathf.Clamp(viewport.x,margin,1-margin);viewport.y=Mathf.Clamp(viewport.y,.14f,.83f);
            transform.position=camera.ViewportToWorldPoint(viewport);
        }
    }
    private void OnDestroy() { active = Mathf.Max(0, active - 1); }
}
