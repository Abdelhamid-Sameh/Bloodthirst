using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The boss health bar, Souls style: a long thin bar along the bottom of the screen with the boss's name above it.
/// Lost health first shows as a pale trail that catches up a moment later.
/// Call BossBar.Show(name, maxHealth) when the fight starts, BossBar.SetHealth(current) whenever he takes damage,
/// BossBar.Hide() when he falls. Builds itself on first use.
/// Armour (optional): BossBar.ShowArmor(maxArmor) adds a thin steel bar above the health bar, SetArmor(current) moves it,
/// FlashArmor() blinks it white (a blow glanced off the plate).
/// </summary>
public class BossBar : MonoBehaviour
{
    static BossBar instance;

    public float trailDelay = 0.6f;
    public float trailSpeed = 0.5f;   // part of the bar per second

    CanvasGroup group;
    TMP_Text nameText;
    RectTransform fill, trail, armorRow, armorFill;
    TMP_Text armorLabel;
    UnityEngine.UI.Image armorImage;
    static readonly Color ArmorColor = new Color(0.62f, 0.66f, 0.72f);
    float max = 1f, shown = 1f, trailValue = 1f, lastHit, armorMax = 1f, armorFlash;
    bool visible;

    public static void Show(string bossName, float maxHealth)
    {
        Ensure();
        instance.max = Mathf.Max(1f, maxHealth);
        instance.shown = instance.trailValue = 1f;
        instance.nameText.text = bossName;
        instance.visible = true;
        instance.Apply();
    }

    public static void SetHealth(float current)
    {
        if (instance == null) return;
        float f = Mathf.Clamp01(current / instance.max);
        if (f < instance.shown) instance.lastHit = Time.time;
        instance.shown = f;
        if (instance.trailValue < f) instance.trailValue = f;   // healed: no trail
        instance.Apply();
    }

    public static void ShowArmor(float maxArmor)
    {
        Ensure();
        instance.armorMax = Mathf.Max(1f, maxArmor);
        instance.armorRow.gameObject.SetActive(true);
        instance.armorLabel.gameObject.SetActive(false);   // the bars speak for themselves
        instance.armorFill.anchorMax = Vector2.one;
        instance.armorLabel.text = "ARMOUR";
        instance.armorLabel.color = ArmorColor;
    }

    public static void SetArmor(float current)
    {
        if (instance == null || instance.armorRow == null) return;
        instance.armorFill.anchorMax = new Vector2(Mathf.Clamp01(current / instance.armorMax), 1f);
        bool broken = current <= 0f;
        instance.armorLabel.text = broken ? "ARMOUR BROKEN" : "ARMOUR";
        instance.armorLabel.color = broken ? new Color(1f, 0.35f, 0.3f) : ArmorColor;
    }

    public static void FlashArmor()
    {
        if (instance != null) instance.armorFlash = 1f;
    }

    public static void Hide()
    {
        if (instance != null) instance.visible = false;
    }

    public static bool Visible => instance != null && instance.visible;

    static void Ensure()
    {
        if (instance != null) return;
        instance = new GameObject("BossBar").AddComponent<BossBar>();
        instance.Build();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * (visible ? 1.5f : 0.8f));
        if (Time.time - lastHit > trailDelay && trailValue > shown)
        {
            trailValue = Mathf.MoveTowards(trailValue, shown, trailSpeed * Time.deltaTime);
            Apply();
        }
        if (armorFlash > 0f)
        {
            armorFlash = Mathf.MoveTowards(armorFlash, 0f, Time.unscaledDeltaTime * 4f);
            armorImage.color = Color.Lerp(ArmorColor, Color.white, armorFlash);
        }
    }

    void Apply()
    {
        fill.anchorMax = new Vector2(shown, 1f);
        trail.anchorMax = new Vector2(trailValue, 1f);
    }

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = group.interactable = false;

        var panel = Rect("Panel", transform);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
        panel.pivot = new Vector2(0.5f, 0f);
        panel.anchoredPosition = new Vector2(0f, 34f);   // the bottom edge: the ability row and its hint sit to the right, above
        panel.sizeDelta = new Vector2(1000f, 84f);

        nameText = Rect("Name", panel).gameObject.AddComponent<TextMeshProUGUI>();
        var nr = nameText.rectTransform;
        nr.anchorMin = new Vector2(0f, 0.6f); nr.anchorMax = Vector2.one;
        nr.offsetMin = new Vector2(4f, 0f); nr.offsetMax = Vector2.zero;
        nameText.fontSize = 26f;
        nameText.alignment = TextAlignmentOptions.BottomLeft;
        nameText.color = new Color(0.93f, 0.89f, 0.8f);
        nameText.raycastTarget = false;

        var frame = Rect("Frame", panel);   // thin dark edge around the bar
        frame.anchorMin = new Vector2(0f, 0f); frame.anchorMax = new Vector2(1f, 0.3f);
        frame.offsetMin = frame.offsetMax = Vector2.zero;
        Image(frame, new Color(0.05f, 0.04f, 0.04f, 0.9f));
        var back = Rect("Back", frame);
        back.anchorMin = Vector2.zero; back.anchorMax = Vector2.one;
        back.offsetMin = new Vector2(2f, 2f); back.offsetMax = new Vector2(-2f, -2f);
        Image(back, new Color(0.12f, 0.1f, 0.1f, 0.85f));
        trail = Rect("Trail", back);
        trail.anchorMin = Vector2.zero; trail.anchorMax = Vector2.one;
        trail.offsetMin = trail.offsetMax = Vector2.zero;
        Image(trail, new Color(0.85f, 0.72f, 0.42f));
        fill = Rect("Fill", back);
        fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        Image(fill, new Color(0.55f, 0.06f, 0.05f));

        // armour: a thinner steel bar between the name and the health bar, hidden until ShowArmor
        armorRow = Rect("Armor", panel);
        armorRow.anchorMin = new Vector2(0f, 0.38f); armorRow.anchorMax = new Vector2(1f, 0.5f);
        armorRow.offsetMin = armorRow.offsetMax = Vector2.zero;
        Image(armorRow, new Color(0.05f, 0.04f, 0.04f, 0.9f));
        armorFill = Rect("Fill", armorRow);
        armorFill.anchorMin = Vector2.zero; armorFill.anchorMax = Vector2.one;
        armorFill.offsetMin = new Vector2(1f, 1f); armorFill.offsetMax = new Vector2(-1f, -1f);
        Image(armorFill, ArmorColor);
        armorImage = armorFill.GetComponent<UnityEngine.UI.Image>();
        armorRow.gameObject.SetActive(false);

        // labels: "ARMOUR" right-aligned above the steel bar, "HEALTH" inside the red bar
        armorLabel = Rect("ArmorLabel", panel).gameObject.AddComponent<TextMeshProUGUI>();
        var al = armorLabel.rectTransform;
        al.anchorMin = new Vector2(0.5f, 0.5f); al.anchorMax = new Vector2(1f, 0.66f);
        al.offsetMin = al.offsetMax = Vector2.zero;
        armorLabel.fontSize = 15f;
        armorLabel.characterSpacing = 4f;
        armorLabel.fontStyle = FontStyles.Bold;
        armorLabel.alignment = TextAlignmentOptions.BottomRight;
        armorLabel.raycastTarget = false;
        armorLabel.gameObject.SetActive(false);
        var hl = Rect("HealthLabel", frame).gameObject.AddComponent<TextMeshProUGUI>();
        hl.rectTransform.anchorMin = Vector2.zero; hl.rectTransform.anchorMax = Vector2.one;
        hl.rectTransform.offsetMin = new Vector2(8f, 0f); hl.rectTransform.offsetMax = new Vector2(-8f, 0f);
        hl.text = "";
        hl.fontSize = 14f;
        hl.characterSpacing = 4f;
        hl.fontStyle = FontStyles.Bold;
        hl.alignment = TextAlignmentOptions.MidlineRight;
        hl.color = new Color(1f, 0.92f, 0.86f, 0.75f);
        hl.raycastTarget = false;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Image(RectTransform rt, Color c)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
    }
}
