using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// One ability slot instead of one key per ability. R picks the next ability, E uses it (the mouse wheel is the camera's zoom).
/// The abilities keep their own buttons (icon, cooldown, mana cost) and their own behaviour; this lines the buttons up
/// in one row at the bottom right, marks the selected one, dims the others, and lets only the selected ability answer E
/// (each ability asks IsSelected before reacting to its key). Added to the vampire by ThrallAbilityInstaller.
/// A newly unlocked ability (the Bat Fang) becomes the selected one.
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class AbilitySelector : MonoBehaviour
{
    public static AbilitySelector Instance { get; private set; }

    public Key nextKey = Key.R;
    public Key useKey = Key.E;
    [Tooltip("Gap between the buttons in the row (canvas units).")]
    public float gap = 28f;
    public Color highlight = new Color(1f, 0.82f, 0.35f);

    struct Slot { public MonoBehaviour ability; public string name; public RectTransform button; public CanvasGroup dim; }

    readonly List<Slot> slots = new List<Slot>();
    int selected;
    float nextScan;
    VampireController controller;
    RectTransform frame;
    Image frameImage;
    TMP_Text nameText;
    CanvasGroup hintGroup;

    /// <summary>True if this ability is the selected one (or no selector exists): only then does it answer its key.</summary>
    public static bool IsSelected(MonoBehaviour ability) => Instance == null || Instance.Current == ability;

    // One press of the use key does one thing: once an ability has used it (to cancel, say), no other ability reacts to it this frame.
    static int consumedFrame = -1;
    public static void ConsumeUse() => consumedFrame = Time.frameCount;
    public static bool UseConsumed => consumedFrame == Time.frameCount;

    public MonoBehaviour Current => selected >= 0 && selected < slots.Count ? slots[selected].ability : null;

    void Awake()
    {
        Instance = this;
        controller = GetComponent<VampireController>();
        BuildHint();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (hintGroup != null) Destroy(hintGroup.gameObject);
    }

    void Update()
    {
        // never re-pick while an ability is choosing a target: the one aiming must stay selected so its key can cancel it
        if (Time.unscaledTime >= nextScan && (controller == null || !controller.AbilityAiming)) { nextScan = Time.unscaledTime + 0.25f; Scan(); }
        if (slots.Count == 0) { hintGroup.alpha = 0f; return; }

        bool canSwitch = !GameState.Paused && !IntroCutscene.Playing && controller != null && !controller.AbilityAiming && !controller.IsDead;
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (canSwitch)
        {
            if (kb != null && kb[nextKey].wasPressedThisFrame) Step(1);
        }
        Layout();
    }

    void Step(int by)
    {
        selected = ((selected + by) % slots.Count + slots.Count) % slots.Count;
    }

    // the abilities he has right now, in a fixed order; a newly available one is selected
    void Scan()
    {
        MonoBehaviour current = Current;
        var found = new List<Slot>();
        Add(found, GetComponent<BloodLeapAbility>(), "Blood Leap", true);
        Add(found, GetComponent<ShieldAbility>(), "Shield", true);
        foreach (ThrallAbility a in GetComponents<ThrallAbility>()) if (a.GetType() == typeof(ThrallAbility)) Add(found, a, "Shadow Bite", true);
        ThrowAbility t = GetComponent<ThrowAbility>();
        Add(found, t, "Bat Fang", t != null && t.IsUnlocked);

        MonoBehaviour newcomer = null;
        if (slots.Count > 0) foreach (Slot s in found) if (!slots.Exists(o => o.ability == s.ability)) newcomer = s.ability;
        slots.Clear();
        slots.AddRange(found);
        MonoBehaviour want = newcomer != null ? newcomer : current;
        selected = Mathf.Max(0, slots.FindIndex(s => s.ability == want));
    }

    void Add(List<Slot> list, MonoBehaviour ability, string name, bool available)
    {
        if (ability == null || !available) return;
        RectTransform button = HudButtonOf(ability);
        if (button == null) return;   // its UI is not built yet
        var slot = new Slot { ability = ability, name = name, button = button, dim = button.GetComponent<CanvasGroup>() };
        if (slot.dim == null)
        {
            slot.dim = button.gameObject.AddComponent<CanvasGroup>();
            button.anchorMin = button.anchorMax = button.pivot = new Vector2(1f, 0f);
            Transform cap = button.Find("KeyCap");
            if (cap != null) cap.gameObject.SetActive(false);   // one key (E) for all, shown by the hint
        }
        SetKey(ability);
        list.Add(slot);
    }

    void SetKey(MonoBehaviour ability)
    {
        if (ability is ThrallAbility th) th.hotkey = useKey;
        else if (ability is ShieldAbility sh) sh.hotkey = useKey;
        else if (ability is ThrowAbility tw) tw.hotkey = useKey;
    }

    static RectTransform HudButtonOf(MonoBehaviour ability)
    {
        if (ability is ThrallAbility th) return th.HudButton;
        if (ability is ShieldAbility sh) return sh.HudButton;
        if (ability is ThrowAbility tw) return tw.HudButton;
        return null;
    }

    static void SetRest(MonoBehaviour ability, Vector2 p)
    {
        if (ability is ThrallAbility th) th.SetHudRest(p);
        else if (ability is ShieldAbility sh) sh.SetHudRest(p);
        else if (ability is ThrowAbility tw) tw.SetHudRest(p);
    }

    // one row along the bottom right, the selected button framed, the others dimmed
    void Layout()
    {
        const float size = 124f * AbilityHUD.ButtonScale, right = -56f, bottom = 52f;
        int n = slots.Count;
        for (int i = 0; i < n; i++)
        {
            Slot s = slots[i];
            if (s.button == null) continue;
            SetRest(s.ability, new Vector2(right - (n - 1 - i) * (size + gap), bottom));
            s.dim.alpha = Mathf.MoveTowards(s.dim.alpha, i == selected ? 1f : 0.45f, Time.unscaledDeltaTime * 5f);
        }
        Slot cur = slots[selected];
        if (cur.button != null && frame.parent != cur.button)
        {
            frame.SetParent(cur.button, false);
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = Vector2.zero;
            frame.SetAsFirstSibling();
        }
        nameText.text = cur.name;
        bool show = !GameState.Paused && !IntroCutscene.Playing;
        hintGroup.alpha = Mathf.MoveTowards(hintGroup.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 3f);
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
        frameImage.color = new Color(highlight.r, highlight.g, highlight.b, pulse);
    }

    // the gold frame around the selected button, and the "R switch · E use" line above the row
    void BuildHint()
    {
        var root = new GameObject("AbilitySelectorUI");
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        hintGroup = root.AddComponent<CanvasGroup>();
        hintGroup.alpha = 0f;
        hintGroup.blocksRaycasts = hintGroup.interactable = false;

        GameObject f = ThrallAbility.NewUI("SelectedFrame", root.transform);
        frame = f.GetComponent<RectTransform>();
        frame.sizeDelta = new Vector2(150f, 150f);
        frameImage = f.AddComponent<Image>();
        frameImage.sprite = Sprite.Create(FrameTexture(128), new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
        frameImage.raycastTarget = false;

        GameObject line = ThrallAbility.NewUI("Hint", root.transform);
        var lr = line.GetComponent<RectTransform>();
        lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(1f, 0f);
        lr.anchoredPosition = new Vector2(-56f, 52f + 124f * AbilityHUD.ButtonScale + 18f);
        lr.sizeDelta = new Vector2(620f, 40f);
        var row = line.AddComponent<HorizontalLayoutGroup>();
        row.childAlignment = TextAnchor.MiddleRight;
        row.spacing = 8f;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;

        nameText = AbilityHUD.Label(line.transform, "", 26f, highlight, 2f);
        AbilityHUD.Label(line.transform, "   ", 22f, Color.white, 0f);
        AbilityHUD.KeyCap(line.transform, AbilityHUD.KeyLabel(nextKey));
        AbilityHUD.Label(line.transform, "switch", 20f, new Color(1f, 1f, 1f, 0.8f), 0f);
        AbilityHUD.Label(line.transform, "  ", 22f, Color.white, 0f);
        AbilityHUD.KeyCap(line.transform, AbilityHUD.KeyLabel(useKey));
        AbilityHUD.Label(line.transform, "use", 20f, new Color(1f, 1f, 1f, 0.8f), 0f);
    }

    static Texture2D FrameTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.9f) / 0.06f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }
}
