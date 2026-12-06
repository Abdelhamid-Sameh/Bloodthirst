using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// In-game UI: a context prompt ("E  Bite", "F  Rest in coffin") when an action is available,
/// and a pause menu (Esc or P) with two tabs: the controls, and every tutorial card seen so far.
/// </summary>
public class GameUI : MonoBehaviour
{
    public VampireController vampire;

    [Header("Controls card (no longer shown: the controls are in the pause menu)")]
    public CanvasGroup controlsCard;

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

    [Tooltip("Rows shown only once their ability is unlocked (Row_Throw: the Bat Fang).")]
    public GameObject throwRow;

    GameObject controlsPanel, tutorialsPanel;
    Image controlsTab, tutorialsTab;
    Transform tutorialList;
    TMP_Text tutorialBody;
    int listedTutorials = -1;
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
        BuildPauseTabs();   // the controls live in the pause menu only (no card, no H)
    }

    /// <summary>Kept for callers (the intro cutscene): the controls are in the pause menu now, so nothing pops up.</summary>
    public void ShowControlsCard() { }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame) && !TutorialCard.Showing) SetPaused(!GameState.Paused);
        UpdatePrompt();
    }

    void UpdatePrompt()
    {
        if (prompt == null) return;
        string key = null, label = null;
        if (!GameState.Paused && vampire != null)
        {
            if (vampire.IsDead)
            {
                if (vampire.canRiseAgain) { key = "R"; label = "Rise again"; }
            }
            else if (!vampire.IsBusy && !vampire.AbilityAiming)   // the ability prompt takes over while aiming
            {
                if (vampire.BiteTargetInReach != null) { key = "F"; label = "Bite"; }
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
        if (paused) ShowTab(false);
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

    // ------------------------------------------------------------------ pause menu: Controls / Tutorials

    static readonly Color TabOn = new Color(0.55f, 0.06f, 0.08f, 0.95f), TabOff = new Color(0.08f, 0.08f, 0.1f, 0.85f);

    // Builds two tabs over the pause menu's Controls panel and a Tutorials panel next to it (a list of the cards seen so far).
    void BuildPauseTabs()
    {
        if (pauseMenu == null) return;
        Transform column = pauseMenu.transform.Find("Column");
        Transform controls = column != null ? column.Find("Controls") : null;
        if (controls == null) return;
        controlsPanel = controls.gameObject;

        var tabs = new GameObject("Tabs", typeof(RectTransform));
        tabs.transform.SetParent(column, false);
        tabs.transform.SetSiblingIndex(controls.GetSiblingIndex());
        var row = tabs.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        controlsTab = Tab(tabs.transform, "Controls", () => ShowTab(false));
        tutorialsTab = Tab(tabs.transform, "Tutorials", () => ShowTab(true));

        // same panel look as Controls, emptied
        tutorialsPanel = Instantiate(controlsPanel, column);
        tutorialsPanel.name = "Tutorials";
        tutorialsPanel.transform.SetSiblingIndex(controls.GetSiblingIndex() + 1);
        foreach (Transform child in tutorialsPanel.transform) Destroy(child.gameObject);
        tutorialList = new GameObject("List", typeof(RectTransform)).transform;
        tutorialList.SetParent(tutorialsPanel.transform, false);
        var grid = tutorialList.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(250f, 36f);
        grid.spacing = new Vector2(8f, 6f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 3;
        grid.childAlignment = TextAnchor.UpperCenter;
        tutorialBody = AbilityHUD.Label(tutorialsPanel.transform, "", 19, new Color(1f, 1f, 1f, 0.9f), 1.15f);
        tutorialBody.textWrappingMode = TextWrappingModes.Normal;
        tutorialBody.fontStyle = FontStyles.Normal;
        var le = tutorialBody.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = 780f;
        tutorialsPanel.SetActive(false);
    }

    Image Tab(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(label + "Tab", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var bg = go.AddComponent<Image>();
        bg.sprite = AbilityHUD.Rounded();
        bg.type = Image.Type.Sliced;
        go.AddComponent<Button>().onClick.AddListener(onClick);
        var pad = go.AddComponent<HorizontalLayoutGroup>();
        pad.padding = new RectOffset(18, 18, 6, 6);
        pad.childControlWidth = pad.childControlHeight = true;
        var text = AbilityHUD.Label(go.transform, label, 20, Color.white, 1f);
        text.raycastTarget = false;
        return bg;
    }

    void ShowTab(bool tutorials)
    {
        if (controlsPanel == null || tutorialsPanel == null) return;
        if (throwRow == null) { Transform r = controlsPanel.transform.Find("Row_Throw"); if (r != null) throwRow = r.gameObject; }
        if (throwAbility == null && vampire != null) throwAbility = vampire.GetComponent<ThrowAbility>();
        if (throwRow != null) throwRow.SetActive(throwAbility != null && throwAbility.IsUnlocked);   // locked abilities are not listed
        controlsPanel.SetActive(!tutorials);
        tutorialsPanel.SetActive(tutorials);
        controlsTab.color = tutorials ? TabOff : TabOn;
        tutorialsTab.color = tutorials ? TabOn : TabOff;
        if (tutorials) ListTutorials();
    }

    void ListTutorials()
    {
        var history = TutorialCard.History;
        if (history.Count == 0) { tutorialBody.text = "No tutorials yet."; return; }
        if (listedTutorials == history.Count) return;
        listedTutorials = history.Count;
        foreach (Transform child in tutorialList) Destroy(child.gameObject);
        foreach (var entry in history)
        {
            var e = entry;
            Tab(tutorialList, e.title, () => ShowTutorial(e));
        }
        ShowTutorial(history[history.Count - 1]);
    }

    void ShowTutorial(TutorialCard.Entry e)
    {
        foreach (Transform child in tutorialList)
        {
            var img = child.GetComponent<Image>();
            img.color = child.name == e.title + "Tab" ? TabOn : TabOff;
        }
        tutorialBody.text = "<b>" + e.title + "</b>\n\n\u2022 " + string.Join("\n\u2022 ", e.lines);
    }

    static void SetGroup(CanvasGroup group, float alpha, bool interactive)
    {
        if (group == null) return;
        group.alpha = alpha;
        group.interactable = interactive;
        group.blocksRaycasts = interactive;
    }
}
