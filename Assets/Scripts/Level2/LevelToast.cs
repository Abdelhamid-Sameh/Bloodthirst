using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A short alert box in the upper third of the screen, clear of the vampire (the camera keeps him in the middle),
/// the HUD corners and the subtitles: "Checkpoint", "The Armoured Officer falls", "They're yours now".
/// It is the same box as the tutorial cards: a dark rounded panel with a thin blood-red edge, a red kicker word
/// between two blood drops, the headline in bone white and a short red rule; it grows in from slightly smaller and fades.
/// Call LevelToast.Show(title, subtitle) or LevelToast.Checkpoint(roomName) from anywhere; a new one replaces the current one.
/// </summary>
public class LevelToast : MonoBehaviour
{
    static LevelToast instance;

    static readonly Color Blood = new Color(0.93f, 0.24f, 0.21f);
    static readonly Color Edge = new Color(0.8f, 0.12f, 0.14f, 0.9f);
    static readonly Color Panel = new Color(0.035f, 0.025f, 0.05f, 1f);   // opaque, so the red edge underneath does not tint it
    static readonly Color Bone = new Color(0.96f, 0.91f, 0.81f);
    static readonly Color Ash = new Color(1f, 0.85f, 0.55f, 0.85f);   // the warm footnote colour of the tutorial cards
    const float RuleWidth = 150f;

    CanvasGroup group;
    RectTransform box, rule;
    TMP_Text kicker, headline, detail;
    Image dropLeft, dropRight;
    Coroutine playing;
    bool silenced;

    /// <summary>Clears the box and keeps it away for the rest of the scene (the ending is on screen).</summary>
    public static void Silence()
    {
        if (instance == null) instance = Build();
        foreach (var t in FindObjectsByType<LevelToast>(FindObjectsInactive.Include, FindObjectsSortMode.None))   // every box, in case there is more than one
        {
            if (t.playing != null) t.StopCoroutine(t.playing);
            t.playing = null;
            if (t.group != null) t.group.alpha = 0f;
            t.silenced = true;
        }
    }

    /// <summary>A headline with an optional line under it.</summary>
    public static void Show(string titleText, string subtitleText = "", float hold = 2.6f)
    {
        Present("", titleText, subtitleText, hold);
    }

    /// <summary>"CHECKPOINT" over the room's name.</summary>
    public static void Checkpoint(string roomName, Vector3? where = null)
    {
        bool named = !string.IsNullOrEmpty(roomName);
        Present("CHECKPOINT", named ? roomName : "Progress saved", named ? "Progress saved" : "", 2.8f);
    }

    static void Present(string kickerText, string headlineText, string detailText, float hold)
    {
        if (instance == null) instance = Build();
        var t = instance;
        if (t.silenced) return;
        bool hasKicker = !string.IsNullOrEmpty(kickerText), hasDetail = !string.IsNullOrEmpty(detailText);
        t.kicker.text = kickerText;
        t.headline.text = headlineText;
        t.detail.text = detailText;
        t.kicker.gameObject.SetActive(hasKicker);
        t.detail.gameObject.SetActive(hasDetail);
        t.dropLeft.enabled = t.dropRight.enabled = hasKicker;

        // lay the lines out from the top of the box down, and size the box to them
        const float pad = 30f;
        float y = -pad;
        if (hasKicker) { Place(t.kicker, ref y, 24f); y -= 4f; }
        Place(t.headline, ref y, 54f);
        t.rule.anchoredPosition = new Vector2(0f, y - 6f);
        y -= 18f;
        if (hasDetail) Place(t.detail, ref y, 30f);
        float height = -y + pad - 6f;
        float width = Mathf.Max(t.headline.GetPreferredValues(headlineText).x, hasDetail ? t.detail.GetPreferredValues(detailText).x : 0f,
                                hasKicker ? t.kicker.GetPreferredValues(kickerText).x + 70f : 0f);
        t.box.sizeDelta = new Vector2(Mathf.Clamp(width + 2f * 56f, 460f, 1400f), height);
        if (hasKicker)
        {
            float half = t.kicker.GetPreferredValues(kickerText).x * 0.5f + 20f;
            float ky = t.kicker.rectTransform.anchoredPosition.y;
            t.dropLeft.rectTransform.anchoredPosition = new Vector2(-half, ky);
            t.dropRight.rectTransform.anchoredPosition = new Vector2(half, ky);
        }
        if (t.playing != null) t.StopCoroutine(t.playing);
        t.playing = t.StartCoroutine(t.Play(hold));
    }

    static void Place(TMP_Text text, ref float y, float lineHeight)
    {
        text.rectTransform.anchoredPosition = new Vector2(0f, y - lineHeight * 0.5f);
        y -= lineHeight;
    }

    IEnumerator Play(float hold)
    {
        float from = group.alpha;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.4f)
        {
            float k = 1f - Mathf.Pow(1f - t, 3f);   // ease out
            group.alpha = Mathf.Lerp(from, 1f, Mathf.Clamp01(t * 1.6f));
            box.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, k);
            rule.sizeDelta = new Vector2(RuleWidth * k, 2f);
            yield return null;
        }
        group.alpha = 1f; box.localScale = Vector3.one; rule.sizeDelta = new Vector2(RuleWidth, 2f);
        yield return new WaitForSecondsRealtime(hold);
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / 0.5f) { group.alpha = t; yield return null; }
        group.alpha = 0f;
        playing = null;
    }

    static LevelToast Build()
    {
        var root = new GameObject("LevelToast", typeof(RectTransform));
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var toast = root.AddComponent<LevelToast>();
        toast.group = root.AddComponent<CanvasGroup>();
        toast.group.alpha = 0f;
        toast.group.blocksRaycasts = toast.group.interactable = false;

        // the box: a thin blood-red edge (the panel's own shape, 2 px bigger) under the dark panel; centred in the upper third
        toast.box = NewRect("Box", root.transform, new Vector2(0.5f, 0.78f), new Vector2(600f, 160f));
        var edge = toast.box.gameObject.AddComponent<Image>();
        edge.sprite = AbilityHUD.Rounded();
        edge.type = Image.Type.Sliced;
        edge.color = Edge;
        edge.raycastTarget = false;
        var shadow = toast.box.gameObject.AddComponent<Shadow>();   // lifts it off a bright street
        shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
        shadow.effectDistance = new Vector2(0f, -4f);
        var inner = NewRect("Panel", toast.box, new Vector2(0.5f, 0.5f), Vector2.zero);
        inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one;
        inner.offsetMin = new Vector2(2f, 2f); inner.offsetMax = new Vector2(-2f, -2f);
        var panel = inner.gameObject.AddComponent<Image>();
        panel.sprite = AbilityHUD.Rounded();
        panel.type = Image.Type.Sliced;
        panel.color = Panel;
        panel.raycastTarget = false;

        toast.kicker = Text(toast.box, "Kicker", 20f, Blood, FontStyles.SmallCaps | FontStyles.Bold);
        toast.kicker.characterSpacing = 16f;
        toast.headline = Text(toast.box, "Headline", 42f, Bone, FontStyles.Normal);
        toast.headline.characterSpacing = 2f;
        toast.detail = Text(toast.box, "Detail", 21f, Ash, FontStyles.SmallCaps);
        toast.detail.characterSpacing = 6f;

        toast.rule = NewRect("Rule", toast.box, new Vector2(0.5f, 1f), new Vector2(0f, 2f));
        var ruleImg = toast.rule.gameObject.AddComponent<Image>();
        ruleImg.color = Edge;
        ruleImg.raycastTarget = false;

        toast.dropLeft = Drop(toast.box);
        toast.dropRight = Drop(toast.box);
        return toast;
    }

    static RectTransform NewRect(string name, Transform parent, Vector2 anchor, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        return rt;
    }

    static Image Drop(RectTransform parent)
    {
        var rt = NewRect("Drop", parent, new Vector2(0.5f, 1f), new Vector2(11f, 15f));
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = AbilityHUD.Drop();
        img.color = Blood;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return img;
    }

    static TMP_Text Text(RectTransform parent, string name, float size, Color color, FontStyles style)
    {
        var rt = NewRect(name, parent, new Vector2(0.5f, 1f), new Vector2(1300f, size * 1.4f));
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }
}
