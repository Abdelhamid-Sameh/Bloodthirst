using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// In-game UI: a controls card that appears after the vampire climbs out of his coffin and then fades,
/// a context prompt ("E  Bite", "F  Rest in coffin") when an action is available,
/// and a pause menu (Esc or P) that lists the controls.
/// </summary>
public class GameUI : MonoBehaviour
{
    public VampireController vampire;

    [Header("Controls card (tutorial)")]
    public CanvasGroup controlsCard;
    [Tooltip("Seconds the card stays fully visible.")]
    public float cardHoldTime = 5f;
    public float cardFadeInTime = 0.6f;
    public float cardFadeOutTime = 1.5f;

    [Header("Context prompt")]
    public CanvasGroup prompt;
    public TMP_Text promptKey;
    public TMP_Text promptLabel;
    public float promptFadeSpeed = 6f;

    [Header("Pause menu")]
    public CanvasGroup pauseMenu;
    public Button resumeButton;
    public Button restartButton;
    public Button quitButton;

    [Tooltip("Key that shows / hides the controls card at any time.")]
    public Key controlsKey = Key.H;
    [Tooltip("Rows shown only once their ability is unlocked (Row_Throw: the Bat Fang).")]
    public GameObject throwRow;

    bool cardShown;
    bool cardOpen;        // shown by the player with H
    Coroutine cardRoutine;
    CanvasGroup hint;     // the small "H  Controls" chip left on screen once the card has faded
    ThrowAbility throwAbility;

    void Awake()
    {
        if (vampire == null) vampire = FindFirstObjectByType<VampireController>();
        GameState.Paused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        SetGroup(controlsCard, 0f, false);
        SetGroup(prompt, 0f, false);
        SetGroup(pauseMenu, 0f, false);
        if (resumeButton != null) resumeButton.onClick.AddListener(() => SetPaused(false));
        if (restartButton != null) restartButton.onClick.AddListener(Restart);
        if (quitButton != null) quitButton.onClick.AddListener(Quit);
        if (throwRow == null && controlsCard != null) { Transform r = controlsCard.transform.Find("Row_Throw"); if (r != null) throwRow = r.gameObject; }
        BuildHint();
    }

    void OnEnable()
    {
        if (vampire != null) vampire.onEmerged.AddListener(ShowControlsCard);
    }

    void OnDisable()
    {
        if (vampire != null) vampire.onEmerged.RemoveListener(ShowControlsCard);
    }

    void Start()
    {
        // No coffin intro: show the card straight away.
        if (vampire == null || !vampire.startInCoffin) ShowControlsCard();
    }

    /// <summary>Shows the controls card once (called when he leaves the coffin, or by the intro cutscene).</summary>
    public void ShowControlsCard()
    {
        if (cardShown || controlsCard == null) return;
        cardShown = true;
        RefreshRows();
        cardRoutine = StartCoroutine(ControlsCardRoutine());
    }

    /// <summary>H: open or close the controls card.</summary>
    public void ToggleControlsCard()
    {
        if (controlsCard == null) return;
        cardShown = true;
        if (cardRoutine != null) { StopCoroutine(cardRoutine); cardRoutine = null; }
        cardOpen = controlsCard.alpha < 0.5f;
        if (cardOpen) RefreshRows();
        cardRoutine = StartCoroutine(Fade(controlsCard, cardOpen ? 1f : 0f, cardOpen ? 0.2f : 0.25f));
    }

    // abilities that are still locked are not listed
    void RefreshRows()
    {
        if (throwAbility == null && vampire != null) throwAbility = vampire.GetComponent<ThrowAbility>();
        if (throwRow != null) throwRow.SetActive(throwAbility != null && throwAbility.IsUnlocked);
    }

    IEnumerator ControlsCardRoutine()
    {
        yield return Fade(controlsCard, 1f, cardFadeInTime);
        float t = 0f;
        while (t < cardHoldTime)
        {
            if (!GameState.Paused) t += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return Fade(controlsCard, 0f, cardFadeOutTime);
    }

    IEnumerator Fade(CanvasGroup group, float to, float duration)
    {
        float from = group.alpha;
        float t = 0f;
        while (t < 1f)
        {
            if (!GameState.Paused) t += Time.unscaledDeltaTime / Mathf.Max(0.01f, duration);
            group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
            yield return null;
        }
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) SetPaused(!GameState.Paused);
        if (kb != null && !GameState.Paused && kb[controlsKey].wasPressedThisFrame) ToggleControlsCard();
        UpdatePrompt();
        if (controlsCard != null && controlsCard.alpha > 0f) RefreshRows();   // a row appears as soon as its ability unlocks
        // the chip appears once the card has been seen and is closed
        if (hint != null)
        {
            bool show = cardShown && controlsCard != null && controlsCard.alpha < 0.05f && !GameState.Paused;
            hint.alpha = Mathf.MoveTowards(hint.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 3f);
        }
    }

    void UpdatePrompt()
    {
        if (prompt == null) return;
        string key = null, label = null;
        if (!GameState.Paused && vampire != null)
        {
            if (vampire.IsDead)
            {
                if (vampire.debugKeys) { key = "R"; label = "Rise again"; }
            }
            else if (!vampire.IsBusy && !vampire.AbilityAiming)   // the ability prompt takes over while aiming
            {
                if (vampire.BiteTargetInReach != null) { key = "E"; label = "Bite"; }
                else if (vampire.StrongOfficerInReach) { key = "Q"; label = "Weaken him to bite"; }   // an officer can only be bitten once his health is low
                else if (vampire.CoffinInReach != null) { key = "F"; label = "Rest in coffin"; }
                else { Interactable use = Interactable.InReach(vampire); if (use != null) { key = "F"; label = use.label; } }   // Level 2: levers, doors, documents
            }
        }

        if (key != null)
        {
            if (promptKey != null) promptKey.text = key;
            if (promptLabel != null) promptLabel.text = label;
        }
        prompt.alpha = Mathf.MoveTowards(prompt.alpha, key != null ? 1f : 0f, Time.unscaledDeltaTime * promptFadeSpeed);
    }

    public void SetPaused(bool paused)
    {
        GameState.Paused = paused;
        Time.timeScale = paused ? 0f : 1f;
        AudioListener.pause = paused;
        SetGroup(pauseMenu, paused ? 1f : 0f, paused);
        if (paused && resumeButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
    }

    public void Restart()
    {
        SetPaused(false);
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void Quit()
    {
        SetPaused(false);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // a small dark chip at the bottom left: [H] Controls
    void BuildHint()
    {
        if (controlsCard == null) return;
        var chip = new GameObject("ControlsHint", typeof(RectTransform));
        chip.transform.SetParent(controlsCard.transform.parent, false);
        var rt = (RectTransform)chip.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(32f, 32f);
        var bg = chip.AddComponent<Image>();
        bg.sprite = AbilityHUD.Rounded();
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.03f, 0.03f, 0.04f, 0.75f);
        bg.raycastTarget = false;
        var row = chip.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(10, 14, 6, 6);
        row.spacing = 10f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        var fit = chip.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        AbilityHUD.KeyCap(chip.transform, AbilityHUD.KeyLabel(controlsKey));
        AbilityHUD.Label(chip.transform, "Controls", 17, new Color(1f, 1f, 1f, 0.75f), 1f);
        hint = chip.AddComponent<CanvasGroup>();
        hint.alpha = 0f;
        hint.blocksRaycasts = hint.interactable = false;
    }

    static void SetGroup(CanvasGroup group, float alpha, bool interactive)
    {
        if (group == null) return;
        group.alpha = alpha;
        group.interactable = interactive;
        group.blocksRaycasts = interactive;
    }
}
