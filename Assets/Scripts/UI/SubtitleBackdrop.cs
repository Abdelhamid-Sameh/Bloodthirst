using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A film-style box behind a subtitle: 50% black, hugging the text with a little padding, hidden while the text is empty.
/// Add it to any TMP subtitle (the news reports add it themselves).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public class SubtitleBackdrop : MonoBehaviour
{
    public Color color = new Color(0f, 0f, 0f, 0.5f);
    public Vector2 padding = new Vector2(22f, 10f);

    TMP_Text text;
    RectTransform box;
    Image image;

    public static SubtitleBackdrop Add(TMP_Text t)
    {
        if (t == null) return null;
        var b = t.GetComponent<SubtitleBackdrop>();
        return b != null ? b : t.gameObject.AddComponent<SubtitleBackdrop>();
    }

    void Awake()
    {
        text = GetComponent<TMP_Text>();
        var go = new GameObject("SubtitleBox", typeof(RectTransform));
        box = (RectTransform)go.transform;
        box.SetParent(text.transform.parent, false);
        box.SetSiblingIndex(text.transform.GetSiblingIndex());   // just behind the text
        image = go.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        image.enabled = false;
    }

    void OnDestroy() { if (box != null) Destroy(box.gameObject); }

    void LateUpdate()
    {
        bool show = text.isActiveAndEnabled && !string.IsNullOrEmpty(text.text) && text.alpha > 0.01f;
        image.enabled = show;
        if (!show) return;
        text.ForceMeshUpdate();
        Bounds b = text.textBounds;   // the rendered text, in the text's local space
        if (b.size.x <= 0f) { image.enabled = false; return; }
        RectTransform tr = text.rectTransform;
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0.5f, 0.5f);
        Vector3 centre = box.parent.InverseTransformPoint(tr.TransformPoint(b.center));
        box.localPosition = centre;
        box.localRotation = Quaternion.identity;
        box.localScale = Vector3.one;
        Vector3 s = tr.lossyScale, ps = box.parent.lossyScale;
        box.sizeDelta = new Vector2(b.size.x * s.x / ps.x + padding.x * 2f, b.size.y * s.y / ps.y + padding.y * 2f);
        image.color = new Color(color.r, color.g, color.b, color.a * text.alpha);
    }
}
