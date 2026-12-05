using System.Collections;
using UnityEngine;

/// <summary>
/// Level 1's short tutorial cards, each shown once, at the moment it is needed:
/// feeding (just out of the coffin), light (first burn), police too strong to bite (first one in reach),
/// coffins (first one in reach) and abilities (when mana first rises, or a little after the feeding card).
/// </summary>
public class Level1Tutorials : MonoBehaviour
{
    public VampireController vampire;
    [Tooltip("Seconds after he climbs out of the coffin before the feeding card.")]
    public float feedDelay = 2.5f;
    [Tooltip("Seconds of play after the feeding card before the abilities card, if mana has not risen before.")]
    public float abilitiesDelay = 25f;

    LightExposure light;
    VampireMana mana;
    float lastMana = -1f;
    bool emerged, abilitiesQueued, fedCardDone;
    Vector3 emergedAt;

    void Awake()
    {
        if (vampire == null) vampire = FindFirstObjectByType<VampireController>();
        if (vampire == null) { enabled = false; return; }
        light = vampire.GetComponent<LightExposure>();
        mana = vampire.GetComponent<VampireMana>();
        vampire.onEmerged.AddListener(OnEmerged);
    }

    void OnDestroy() { if (vampire != null) vampire.onEmerged.RemoveListener(OnEmerged); }

    void OnEmerged()
    {
        if (emerged) return;
        emerged = true;
        emergedAt = vampire.transform.position;
        StartCoroutine(FeedCard());
    }

    IEnumerator FeedCard()
    {
        yield return new WaitForSeconds(feedDelay);
        while (!Free) yield return null;
        TutorialCard.ShowOnce("feed", "TUTORIAL", "Feed", new[] {
            "His blood drains over time. <b>F</b> or <b>left click</b> bites a person in reach.",
            "<b>Esc</b> shows the controls." });
        fedCardDone = true;
        for (float t = 0f; t < abilitiesDelay; t += Time.deltaTime) yield return null;   // deltaTime is 0 while paused
        if (!abilitiesQueued) StartCoroutine(AbilitiesCard());
    }

    // no card over another card, the pause menu, a bite or before he is out
    bool Free => emerged && !GameState.Paused && !vampire.IsBusy && !vampire.IsDead;

    void Update()
    {
        float m = mana != null ? mana.Current : 0f;
        bool gained = lastMana >= 0f && m > lastMana + 0.5f;   // a hit or a bite filled mana
        lastMana = m;
        if (gained && emerged && !abilitiesQueued) StartCoroutine(AbilitiesCard());
        if (!Free || !fedCardDone) return;   // the feeding card comes first

        if (light != null && light.Exposed)
            TutorialCard.ShowOnce("light", "TUTORIAL", "Stay in the dark", new[] {
                "Light burns him and drains his blood fast. Keep to the shadows." });
        else if (vampire.StrongOfficerInReach)
            TutorialCard.ShowOnce("police", "TUTORIAL", "Wear them down", new[] {
                "Police are too strong to bite at first. Hit with <b>Q</b> or <b>right click</b> until he staggers, then bite." });
        else if (vampire.CoffinInReach != null && Vector3.Distance(vampire.CoffinInReach.transform.position, emergedAt) > 4f)   // not the coffin he rose from
            TutorialCard.ShowOnce("coffin", "TUTORIAL", "Coffins", new[] {
                "<b>F</b> rests in a coffin: it saves your progress." });
    }

    IEnumerator AbilitiesCard()
    {
        abilitiesQueued = true;
        while (!Free) yield return null;
        TutorialCard.ShowOnce("abilities", "TUTORIAL", "Abilities", new[] {
            "Abilities cost mana (blue bar). <b>R</b> or the <b>mouse wheel</b> picks an ability, <b>E</b> uses it." });
    }
}
