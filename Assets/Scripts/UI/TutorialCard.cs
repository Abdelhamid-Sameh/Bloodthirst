using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A tutorial card on the left of the screen: a small kicker ("NEW ABILITY"), a title and a few lines of how-to.
/// The game pauses while it is up (time stops, gameplay ignores input); Space or Enter closes it and play goes on.
/// TutorialCard.Show(kicker, title, lines). Builds itself on first use.
/// </summary>
public class TutorialCard : MonoBehaviour
{
    static TutorialCard instance;

    public float holdSeconds = 11f;

    CanvasGroup group;
    RectTransform panel;
    TMP_Text kicker, title;
    RectTransform list;                                        // one row per point: a blood-drop marker and the text
    readonly System.Collections.Generic.List<GameObject> rows = new System.Collections.Generic.List<GameObject>();
    TMP_FontAsset bodyFont;
    Coroutine playing;

    /// <summary>One card that has been shown (the pause menu lists them).</summary>
    public class Entry { public string kicker, title; public string[] lines; }

    /// <summary>Every card shown this play session, oldest first (kept across scenes: Level 1's cards are still listed in Level 2).</summary>
    public static readonly System.Collections.Generic.List<Entry> History = new System.Collections.Generic.List<Entry>();
    static readonly System.Collections.Generic.HashSet<string> shownKeys = new System.Collections.Generic.HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() { History.Clear(); shownKeys.Clear(); }

    /// <summary>True while a card is up (it pauses the game).</summary>
    public static bool Showing => instance != null && instance.playing != null;

    /// <summary>Shows the card only the first time this key is asked for in the play session.</summary>
    public static bool ShowOnce(string key, string kickerText, string titleText, string[] lines)
    {
        if (!shownKeys.Add(key)) return false;
        Show(kickerText, titleText, lines);
        return true;
    }

    public static void Show(string kickerText, string titleText, string[] lines, float hold = -1f)
    {
        if (!History.Exists(e => e.title == titleText)) History.Add(new Entry { kicker = kickerText, title = titleText, lines = lines });
        if (instance == null) instance = Build();
        instance.kicker.text = kickerText;
        instance.title.text = titleText;
        instance.SetLines(lines);
        if (instance.playing != null) instance.StopCoroutine(instance.playing);
        instance.playing = instance.StartCoroutine(instance.Play(hold > 0f ? hold : instance.holdSeconds));
    }

    IEnumerator Play(float hold)
    {
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime * 3f)
        {
            group.alpha = t;
            panel.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, 0f, 1f - (1f - t) * (1f - t)));
            yield return null;
        }
        group.alpha = 1f;
        panel.anchoredPosition = Vector2.zero;
        bool pausedHere = !GameState.Paused;
        if (pausedHere) { GameState.Paused = true; Time.timeScale = 0f; }
        for (float t = 0f; ; t += Time.unscaledDeltaTime)
        {
            Keyboard kb = Keyboard.current;
            if (t > 0.6f && kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) break;
            if (pausedHere && !GameState.Paused) { pausedHere = false; break; }   // the pause menu was opened and closed meanwhile
            yield return null;
        }
        yield return null;   // resume a frame later, so the Space that closed the card is not also a jump
        if (pausedHere) { GameState.Paused = false; Time.timeScale = 1f; }
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime * 2f) { group.alpha = t; yield return null; }
        group.alpha = 0f;
        playing = null;
    }

    static TutorialCard Build()
    {
        var root = new GameObject("TutorialCard", typeof(RectTransform));
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 35;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var card = root.AddComponent<TutorialCard>();
        card.group = root.AddComponent<CanvasGroup>();
        card.group.alpha = 0f;
        card.group.blocksRaycasts = card.group.interactable = false;

        GameObject p = ThrallAbility.NewUI("Panel", root.transform);
        card.panel = p.GetComponent<RectTransform>();
        card.panel.anchorMin = card.panel.anchorMax = card.panel.pivot = new Vector2(0.5f, 0.5f);   // the centre of the screen (the game is paused while it is up)
        card.panel.anchoredPosition = Vector2.zero;
        var bg = p.AddComponent<Image>();
        bg.sprite = AbilityHUD.Rounded();
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.035f, 0.025f, 0.05f, 0.92f);
        bg.raycastTarget = false;
        var col = p.AddComponent<VerticalLayoutGroup>();
        col.padding = new RectOffset(44, 44, 30, 26);
        col.spacing = 12f;
        col.childControlWidth = col.childControlHeight = true;
        col.childForceExpandWidth = col.childForceExpandHeight = false;
        var fit = p.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        card.kicker = AbilityHUD.Label(p.transform, "", 16f, new Color(0.95f, 0.3f, 0.3f), 6f);
        card.title = AbilityHUD.Label(p.transform, "", 40f, new Color(0.95f, 0.92f, 0.86f), 2f);
        // a short blood-red rule under the title
        var rule = ThrallAbility.NewUI("Rule", p.transform).AddComponent<Image>();
        rule.color = new Color(0.8f, 0.12f, 0.14f, 0.9f);
        rule.raycastTarget = false;
        AbilityHUD.Fixed(rule, 56f, 2f);
        var gap = ThrallAbility.NewUI("Gap", p.transform).AddComponent<LayoutElement>();
        gap.preferredHeight = gap.minHeight = 4f;

        // the points, as separate rows with real space between them
        var listGo = ThrallAbility.NewUI("Points", p.transform);
        card.list = listGo.GetComponent<RectTransform>();
        var lv = listGo.AddComponent<VerticalLayoutGroup>();
        lv.spacing = 20f;
        lv.childControlWidth = lv.childControlHeight = true;
        lv.childForceExpandWidth = lv.childForceExpandHeight = false;
        card.bodyFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");   // sentences read better in a plain sans than in the title font
        var gap2 = ThrallAbility.NewUI("Gap2", p.transform).AddComponent<LayoutElement>();
        gap2.preferredHeight = gap2.minHeight = 6f;
        var foot = AbilityHUD.Label(p.transform, "Space / Enter  to continue", 17f, new Color(1f, 0.85f, 0.55f, 0.85f), 1f);
        foot.alignment = TextAlignmentOptions.Right;
        return card;
    }

    // one row per point: a small blood drop in the card's red, hanging beside text that wraps under itself
    void SetLines(string[] lines)
    {
        foreach (var r in rows) Destroy(r);
        rows.Clear();
        foreach (string line in lines)
        {
            var row = ThrallAbility.NewUI("Point", list);
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 14f;
            h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            var holder = ThrallAbility.NewUI("Marker", row.transform);   // keeps the drop level with the first line of text
            var hv = holder.AddComponent<VerticalLayoutGroup>();
            hv.padding = new RectOffset(0, 0, 5, 0);
            hv.childControlWidth = hv.childControlHeight = true;
            hv.childForceExpandWidth = hv.childForceExpandHeight = false;
            var marker = ThrallAbility.NewUI("Drop", holder.transform).AddComponent<Image>();
            marker.sprite = AbilityHUD.Drop();
            marker.color = new Color(0.9f, 0.18f, 0.2f);
            marker.raycastTarget = false;
            AbilityHUD.Fixed(marker, 12f, 16f);

            var text = AbilityHUD.Label(row.transform, line, 22f, new Color(1f, 1f, 1f, 0.88f), 0f);
            text.fontStyle = FontStyles.Normal;
            if (bodyFont != null) text.font = bodyFont;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.lineSpacing = 4f;
            var le = text.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = le.minWidth = 640f;
            rows.Add(row);
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
    }

    void OnDestroy() { if (instance == this) instance = null; }
}
