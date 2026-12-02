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
    TMP_Text kicker, title, body;
    Coroutine playing;

    public static void Show(string kickerText, string titleText, string[] lines, float hold = -1f)
    {
        if (instance == null) instance = Build();
        instance.kicker.text = kickerText;
        instance.title.text = titleText;
        instance.body.text = "• " + string.Join("\n• ", lines);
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
        col.padding = new RectOffset(26, 26, 18, 18);
        col.spacing = 6f;
        col.childControlWidth = col.childControlHeight = true;
        col.childForceExpandWidth = col.childForceExpandHeight = false;
        var fit = p.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        card.kicker = AbilityHUD.Label(p.transform, "", 16f, new Color(0.95f, 0.3f, 0.3f), 6f);
        card.title = AbilityHUD.Label(p.transform, "", 34f, new Color(0.95f, 0.92f, 0.86f), 2f);
        card.body = AbilityHUD.Label(p.transform, "", 19f, new Color(1f, 1f, 1f, 0.85f), 0f);
        card.body.fontStyle = FontStyles.Normal;
        var plain = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");   // sentences read better in a plain sans than in the title font
        if (plain != null) card.body.font = plain;
        card.body.enableWordWrapping = true;
        card.body.lineSpacing = 12f;
        var bodyLe = card.body.gameObject.AddComponent<LayoutElement>();
        bodyLe.preferredWidth = bodyLe.minWidth = 468f;
        var foot = AbilityHUD.Label(p.transform, "Space / Enter  to continue", 15f, new Color(1f, 0.85f, 0.55f, 0.85f), 1f);
        foot.alignment = TextAlignmentOptions.Right;
        return card;
    }

    void OnDestroy() { if (instance == this) instance = null; }
}
