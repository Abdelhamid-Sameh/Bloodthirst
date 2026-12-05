using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Room 4 (Ali): the live news report when the vampire walks out of the station into the street.
///
/// The same scene as the game's opening (IntroCutscene), copied into Level 2 as Room4_TVReport: the TV in the dark room,
/// the news camera rendering the street into the TV (NewsFeed), the channel's LIVE / BREAKING NEWS graphics, the anchor
/// with subtitles, the hand-held drift and the static. It opens on the TV the way Level 1 does, then keeps pushing in until
/// the screen fills the view. The anchor says the serum did not hold; on the TV he walks toward the police line, stops and
/// looks straight into the camera. Over the anchor's last words the signal breaks up (the picture flickers to static more and
/// more, the TV noise swells over the voice) until the screen is all snow; then the snow slowly dissolves into the street
/// itself, the same shot through the game's own camera, and the camera glides down into the gameplay view, where his power
/// wakes (TurningAbility.Awaken).
///
/// Starts from CP_4_Streets.onReached (Play), once. While it runs the police hold fire and the megaphone waits
/// (StandoffLine checks Playing). Hold Space, Enter or Esc to skip (the same ring prompt as the intro).
/// </summary>
public class StreetBroadcast : MonoBehaviour
{
    public static bool Playing { get; private set; }

    [Header("The TV scene (Room4_TVReport, a copy of the intro's)")]
    [Tooltip("Films the TV room.")]
    public Camera cutsceneCamera;
    public Transform tvShotStart;
    public Transform tvShotEnd;
    [Tooltip("Renders the street into the TV screen (NewsFeed), with the channel graphics on it.")]
    public Camera newsCamera;
    public Renderer tvScreen;
    public Light tvLight;
    public CanvasGroup black;
    public TMP_Text subtitle;
    public CanvasGroup skipHint;
    public TMP_Text headlineText;
    public TMP_Text tickerText;
    public float tickerSpeed = 120f;

    [Header("Report")]
    [Tooltip("news_report_live (ElevenLabs, the same anchor as the intro). Empty = subtitles timed by reading speed.")]
    public AudioClip newsVoice;
    [Tooltip("Seconds cut off the end of the voice, so the anchor is cut off mid-sentence when the signal dies.")]
    public float voiceCutTail = 0f;
    [TextArea(4, 10)]
    public string newsScript =
        "We interrupt our program with breaking news. " +
        "The man arrested last night has escaped the central police station. " +
        "An experimental serum, H-7, was meant to keep him weak. It didn't. " +
        "He's... he's looking right at us—";
    [Tooltip("The captions timed to the voice: start|end|text per line, in seconds from the start of the voice (measured from the recording's pauses).")]
    [TextArea(5, 12)]
    public string subtitleCues =
        "0.00|2.70|We interrupt our program with breaking news.\n" +
        "2.88|6.38|The man arrested last night has escaped the central police station.\n" +
        "6.58|10.50|An experimental serum, H-7, was meant to keep him weak.\n" +
        "10.84|11.80|It didn't.\n" +
        "11.98|14.60|He's... he's looking right at us.";
    public string headline = "SUSPECT ESCAPES CENTRAL POLICE STATION";
    public string ticker = "SERUM H-7 FAILED TO HOLD THE SUSPECT   •   CENTRAL STATION SURROUNDED   •   OFFICERS ORDERED TO HOLD FIRE   •   RESIDENTS URGED TO STAY INDOORS   •";
    [Tooltip("Reading speed used to time subtitles when there is no voice clip.")]
    public float charsPerSecond = 15f;

    [Header("The signal breaks up")]
    [Tooltip("tv_noise: the static that drowns the anchor's last words and dissolves into the street.")]
    public AudioClip tvNoise;
    [Range(0f, 1f)] public float noiseVolume = 0.85f;
    [Tooltip("Seconds before the end of the speech when the static starts creeping onto the picture.")]
    public float glitchLead = 2.6f;
    [Tooltip("Seconds after the speech until the camera reaches the screen, all static.")]
    public float afterSpeech = 0.9f;
    [Tooltip("Seconds the static takes to dissolve into the real street.")]
    public float dissolveSeconds = 1.8f;

    [Header("Audio (the intro's)")]
    public AudioClip newsBed;
    public AudioClip tvStatic;
    [Range(0f, 1f)] public float voiceVolume = 1f;
    [Range(0f, 1f)] public float bedVolume = 0.25f;
    [Range(0f, 1f)] public float bedIntroVolume = 0.7f;
    [Tooltip("Seconds after the TV turns on before the anchor speaks (as in the intro).")]
    public float voiceDelay = 2.5f;

    [Header("The street")]
    [Tooltip("Where the news camera films from (behind the police line). It creeps forward a little over the report.")]
    public Transform newsShot;
    public float newsCreep = 2f;
    [Tooltip("Where he walks to, toward the police line.")]
    public Transform walkTo;
    public float walkSpeed = 2.6f;
    [Tooltip("Seconds before the end when he turns to look into the news camera.")]
    public float lookLead = 2.6f;
    public float holdToSkip = 1f;

    [Header("After")]
    public TurningAbility turning;

    bool played, skip;
    float skipHold;
    Image skipRing;
    VampireController vampire;
    Camera gameplayCamera;
    IsometricCamera iso;
    AudioSource sfx, voice, bed, staticLoop, glitchSource, noise;
    float glitchAmount;   // 0..1: how much of the picture is static (frames flicker to static more and more often)
    Material screenMat;
    Texture screenFeed;
    Texture2D staticTex;
    float staticUntil, tvLightBase;
    RawImage fullFeed;   // the feed over the whole screen once we are "in" the TV
    readonly List<Canvas> hiddenCanvases = new List<Canvas>();
    readonly List<EntityHealthBar> hiddenBars = new List<EntityHealthBar>();
    GameUI gameUI;
    OcclusionFader fader;
    Vector2 subtitleBase;
    bool subtitleBaseSet;
    Vector3 cameraLook;

    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int RunSpeedHash = Animator.StringToHash("RunSpeed");

    void OnDestroy()
    {
        Playing = false;
        if (staticTex != null) Destroy(staticTex);
    }

    /// <summary>Plays the report (once). Hook CP_4_Streets.onReached here.</summary>
    [ContextMenu("Play now")]
    public void Play()
    {
        if (played) return;
        played = true;
        Playing = true;   // at once: the checkpoint moves to the Streets stage in the same frame, the megaphone must wait
        StartCoroutine(Run());
    }

    void Update()
    {
        if (!Playing) return;
        var kb = Keyboard.current;
        bool held = kb != null && (kb.spaceKey.isPressed || kb.enterKey.isPressed || kb.escapeKey.isPressed);
        skipHold = held ? skipHold + Time.unscaledDeltaTime : Mathf.Max(0f, skipHold - Time.unscaledDeltaTime * 2f);
        if (skipRing != null) skipRing.fillAmount = Mathf.Clamp01(skipHold / Mathf.Max(0.05f, holdToSkip));
        if (skipHold >= holdToSkip) skip = true;

        // the screen: live feed, or animated static while it glitches
        bool glitch = Time.time < staticUntil || (glitchAmount > 0f && Random.value < Mathf.Pow(glitchAmount, 0.7f));
        bool dissolving = fullFeed != null && fullFeed.enabled;
        if (!glitch && glitchSource != null && glitchSource.isPlaying) glitchSource.Stop();
        if (staticTex != null && (glitch || dissolving))
        {
            var px = staticTex.GetPixels32();
            for (int i = 0; i < px.Length; i++) { byte v = (byte)Random.Range(20, 255); px[i] = new Color32(v, v, v, 255); }
            staticTex.SetPixels32(px);
            staticTex.Apply();
        }
        if (screenMat != null) screenMat.SetTexture("_BaseMap", glitch ? staticTex : screenFeed);
        if (fullFeed != null && dissolving) fullFeed.texture = staticTex;   // the street appears through the snow
        if (tvLight != null) tvLight.intensity = tvLightBase * (glitch ? Random.Range(0.6f, 1.6f) : 0.8f + 0.35f * Mathf.PerlinNoise(Time.time * 3f, 0.3f));

        if (tickerText != null)
        {
            var rt = tickerText.rectTransform;
            var p = rt.anchoredPosition;
            p.x -= tickerSpeed * Time.deltaTime;
            if (p.x < -rt.rect.width) p.x = ((RectTransform)rt.parent).rect.width;
            rt.anchoredPosition = p;
        }
    }

    IEnumerator Run()
    {
        vampire = Level2Director.Instance != null ? Level2Director.Instance.vampire : FindFirstObjectByType<VampireController>();
        if (turning == null && vampire != null) turning = vampire.GetComponent<TurningAbility>();
        gameplayCamera = Camera.main;
        iso = gameplayCamera != null ? gameplayCamera.GetComponent<IsometricCamera>() : null;
        fader = gameplayCamera != null ? gameplayCamera.GetComponent<OcclusionFader>() : null;
        if (fader != null) fader.enabled = false;   // the news camera hides nothing: the same shot must not either

        // still under the travel fade: lock him, hide the game, switch to the TV room
        if (vampire != null) vampire.BeginAbility();
        HideGameplayUI();
        Setup();
        black.alpha = 1f;
        if (iso != null) iso.enabled = false;   // its cutaway would hide buildings the feed shows
        if (gameplayCamera != null) gameplayCamera.enabled = false;
        cutsceneCamera.enabled = true;
        newsCamera.enabled = true;
        Vector3 shotPos = newsShot != null ? newsShot.position : newsCamera.transform.position;
        Quaternion shotRot = newsShot != null ? newsShot.rotation : newsCamera.transform.rotation;
        newsCamera.transform.SetPositionAndRotation(shotPos, shotRot);
        if (headlineText != null) headlineText.text = headline;
        if (tickerText != null) tickerText.text = ticker;
        if (subtitle != null) { subtitle.text = ""; LiftSubtitles(1f); SubtitleBackdrop.Add(subtitle); }   // one fixed height, above the channel's lower third, on a film box

        // ---- the TV report, as in the intro ----
        Glitch(0.5f, 0.2f);                                  // the TV flickers on
        StartCoroutine(Fade(black, 0f, 1.5f));
        StartCoroutine(Fade(skipHint, 1f, 1f));
        if (newsBed != null) { bed.clip = newsBed; bed.loop = false; bed.volume = bedIntroVolume; bed.Play(); }
        if (tvStatic != null) { staticLoop.clip = tvStatic; staticLoop.volume = 0.025f; staticLoop.Play(); }
        if (tvNoise != null) { noise.clip = tvNoise; noise.loop = true; noise.volume = 0f; noise.Play(); }

        float voiceLength = newsVoice != null ? Mathf.Max(1f, newsVoice.length - voiceCutTail) : newsScript.Length / Mathf.Max(1f, charsPerSecond);
        float speechEnd = voiceDelay + voiceLength;
        float fillAt = speechEnd + afterSpeech;              // the camera reaches the screen as the picture drowns in static
        float glitchStart = speechEnd - glitchLead;
        Coroutine subs = StartCoroutine(Subtitles(voiceDelay, voiceLength));

        Vector3 fillPos = FillPosition();
        float t = 0f;
        while (t < fillAt && !skip)
        {
            if (newsVoice != null && !voice.isPlaying && t >= voiceDelay && t < voiceDelay + 0.5f)
            { voice.clip = newsVoice; voice.volume = voiceVolume; voice.Play(); }

            // from the room to the TV (the intro's move), then on until the screen fills the frame
            float k = Mathf.Clamp01(t / fillAt);
            float a = Mathf.Clamp01(k / 0.8f), b = Mathf.Clamp01((k - 0.8f) / 0.2f);
            cutsceneCamera.transform.SetPositionAndRotation(
                Vector3.Lerp(Vector3.Lerp(tvShotStart.position, tvShotEnd.position, Mathf.SmoothStep(0f, 1f, a)), fillPos, Mathf.SmoothStep(0f, 1f, b)),
                Quaternion.Slerp(tvShotStart.rotation, tvShotEnd.rotation, Mathf.SmoothStep(0f, 1f, a)));
            cutsceneCamera.transform.position += new Vector3(Mathf.PerlinNoise(t * 0.4f, 1f) - 0.5f, Mathf.PerlinNoise(1f, t * 0.4f) - 0.5f, 0f) * 0.03f * (1f - b);

            // over the last words the signal starts to break up, then drowns the picture
            float g = Mathf.Clamp01((t - glitchStart) / Mathf.Max(0.1f, fillAt - glitchStart));
            glitchAmount = g * g;
            noise.volume = noiseVolume * Mathf.SmoothStep(0f, 1f, g);
            voice.volume = voiceVolume * (1f - 0.45f * g);
            bed.volume = Mathf.MoveTowards(bed.volume, (t >= voiceDelay ? bedVolume : bedIntroVolume) * (1f - g), Time.deltaTime * 0.8f);   // duck under the anchor

            newsCamera.transform.SetPositionAndRotation(shotPos + shotRot * Vector3.forward * (newsCreep * t / fillAt)
                + shotRot * new Vector3(Mathf.PerlinNoise(t * 0.3f, 4f) - 0.5f, Mathf.PerlinNoise(5f, t * 0.3f) - 0.5f, 0f) * 0.08f, shotRot);
            if (vampire != null)
            {
                if (!vampire.IsBusy) vampire.BeginAbility();   // nothing may hand him control back mid-report
                StepVampire(t, speechEnd);
            }
            t += Time.deltaTime;
            yield return null;
        }
        StopCoroutine(subs);
        if (vampire != null) Stand();
        if (subtitle != null) subtitle.text = "";
        StartCoroutine(Fade(skipHint, 0f, 0.3f));

        // ---- the static dissolves into the real street ----
        EnterStreet();
        glitchAmount = 0f;
        float dissolve = skip ? 0.6f : dissolveSeconds;
        float voiceFrom = voice.volume, bedFrom = bed.volume, noiseFrom = skip ? 0.5f * noiseVolume : noise.volume;
        for (float d = 0f; d < 1f; d += Time.deltaTime / dissolve)
        {
            float e = Mathf.SmoothStep(0f, 1f, d);
            fullFeed.color = new Color(1f, 1f, 1f, 1f - e);
            noise.volume = noiseFrom * (1f - e);
            voice.volume = voiceFrom * (1f - e);
            bed.volume = bedFrom * (1f - e);
            staticLoop.volume = 0.025f * (1f - e);
            t += Time.deltaTime;
            newsCamera.transform.SetPositionAndRotation(shotPos + shotRot * Vector3.forward * newsCreep
                + shotRot * new Vector3(Mathf.PerlinNoise(t * 0.3f, 4f) - 0.5f, Mathf.PerlinNoise(5f, t * 0.3f) - 0.5f, 0f) * 0.08f, shotRot);
            if (gameplayCamera != null) gameplayCamera.transform.SetPositionAndRotation(newsCamera.transform.position, newsCamera.transform.rotation);
            if (vampire != null) { if (!vampire.IsBusy) vampire.BeginAbility(); StepVampire(t, speechEnd); }
            yield return null;
        }
        voice.Stop(); bed.Stop(); staticLoop.Stop(); noise.Stop();
        fullFeed.enabled = false;
        newsCamera.enabled = false;
        cutsceneCamera.enabled = false;
        yield return new WaitForSeconds(skip ? 0f : 0.5f);   // a beat on him, staring into the lens

        // ---- the camera glides down into the gameplay view ----
        if (gameplayCamera != null)
        {
            gameplayCamera.enabled = true;
            Vector3 fromPos = gameplayCamera.transform.position;
            Quaternion fromRot = gameplayCamera.transform.rotation;
            float fromFov = gameplayCamera.fieldOfView;
            Vector3 toPos = fromPos; Quaternion toRot = fromRot; float toFov = savedFov;
            if (iso != null)
            {
                iso.enabled = true; iso.SnapToTarget();   // where the gameplay camera wants to be
                toPos = gameplayCamera.transform.position; toRot = gameplayCamera.transform.rotation; toFov = gameplayCamera.fieldOfView;
                iso.enabled = false;
            }
            for (float gl = 0f; gl < 1f; gl += Time.deltaTime / glideSeconds)
            {
                float e = Mathf.SmoothStep(0f, 1f, gl);
                gameplayCamera.transform.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, e), Quaternion.Slerp(fromRot, toRot, e));
                gameplayCamera.fieldOfView = Mathf.Lerp(fromFov, toFov, e);
                if (vampire != null && !vampire.IsBusy) vampire.BeginAbility();
                yield return null;
            }
            if (iso != null) { iso.enabled = true; iso.SnapToTarget(); }
        }
        if (fader != null) fader.enabled = true;
        black.alpha = 0f;
        RestoreGameplayUI();
        Playing = false;
        if (turning != null) turning.Awaken();   // he stays locked: the Turning gives him back when it is done
        else if (vampire != null) vampire.EndAbility();
    }

    [Tooltip("How far the subtitles rise while the TV screen fills the view, so they sit above the channel's lower third.")]
    public float subtitleLift = 220f;
    [Tooltip("Seconds the camera takes to glide from the news shot down into the gameplay view.")]
    public float glideSeconds = 2.2f;
    float savedFov = 30f;

    void LiftSubtitles(float amount)
    {
        if (subtitle == null) return;
        if (!subtitleBaseSet) { subtitleBase = subtitle.rectTransform.anchoredPosition; subtitleBaseSet = true; }
        subtitle.rectTransform.anchoredPosition = subtitleBase + Vector2.up * subtitleLift * Mathf.Clamp01(amount);
    }

    // the TV screen fills the view, all static: under it the game camera takes the same shot, and the snow dissolves into the street
    void EnterStreet()
    {
        fullFeed.enabled = true;
        fullFeed.texture = staticTex;
        fullFeed.color = Color.white;
        if (gameplayCamera != null)
        {
            savedFov = gameplayCamera.fieldOfView;
            gameplayCamera.fieldOfView = newsCamera.fieldOfView;
            gameplayCamera.transform.SetPositionAndRotation(newsCamera.transform.position, newsCamera.transform.rotation);
            gameplayCamera.enabled = true;
        }
        cutsceneCamera.enabled = false;   // the feed covers the screen at this moment
    }

    void Setup()
    {
        sfx = MakeSource(false);
        voice = MakeSource(false);
        bed = MakeSource(true);
        staticLoop = MakeSource(true);
        glitchSource = MakeSource(false);
        noise = MakeSource(true);
        screenMat = tvScreen.material;
        screenFeed = screenMat.GetTexture("_BaseMap");
        staticTex = new Texture2D(160, 90, TextureFormat.RGB24, false) { filterMode = FilterMode.Point };
        if (tvLight != null) tvLightBase = tvLight.intensity;
        if (skipHint != null) { skipHint.alpha = 0f; BuildSkipPrompt(); }

        // the feed over the whole screen, under the black and the subtitles
        var feed = new GameObject("FullScreenFeed", typeof(RectTransform));
        feed.transform.SetParent(black.transform.parent, false);
        feed.transform.SetSiblingIndex(black.transform.GetSiblingIndex());
        var rt = (RectTransform)feed.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        fullFeed = feed.AddComponent<RawImage>();
        fullFeed.texture = screenFeed;
        fullFeed.raycastTarget = false;
        fullFeed.enabled = false;
    }

    // where the cutscene camera sees nothing but the TV screen (a touch inside its edges)
    Vector3 FillPosition()
    {
        Bounds b = tvScreen.bounds;
        Vector3 toCam = tvShotEnd.position - b.center;
        Vector3 normal = Vector3.Project(toCam, tvScreen.transform.forward).normalized;
        if (normal.sqrMagnitude < 0.5f) normal = toCam.normalized;
        float vHalf = cutsceneCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float aspect = cutsceneCamera.aspect > 0f ? cutsceneCamera.aspect : 16f / 9f;
        float hHalf = Mathf.Atan(Mathf.Tan(vHalf) * aspect);
        Vector3 size = b.size;
        float w = Mathf.Max(size.x, size.z), h = size.y;
        float d = Mathf.Min((h * 0.5f) / Mathf.Tan(vHalf), (w * 0.5f) / Mathf.Tan(hHalf)) * 0.92f;
        return b.center + normal * d;
    }

    void Glitch(float duration, float volume)
    {
        staticUntil = Time.time + duration;
        if (tvStatic != null) { glitchSource.clip = tvStatic; glitchSource.volume = volume; glitchSource.Play(); }
    }

    // ------------------------------------------------------------------ the vampire in the feed

    void StepVampire(float t, float total)
    {
        Animator animator = vampire.GetComponent<Animator>();
        CharacterController body = vampire.GetComponent<CharacterController>();
        bool looking = t > total - lookLead;
        Vector3 to = walkTo != null ? walkTo.position - vampire.transform.position : Vector3.zero;
        to.y = 0f;
        bool walking = !looking && walkTo != null && to.magnitude > 0.3f;
        if (walking)
        {
            Vector3 dir = to.normalized;
            vampire.transform.rotation = Quaternion.RotateTowards(vampire.transform.rotation, Quaternion.LookRotation(dir), 360f * Time.deltaTime);
            if (body != null && body.enabled) body.Move(dir * walkSpeed * Time.deltaTime);
        }
        if (animator != null)
        {
            animator.SetFloat(SpeedHash, walking ? 1f : 0f, 0.15f, Time.deltaTime);
            animator.SetFloat(RunSpeedHash, walking ? walkSpeed / Mathf.Max(0.1f, vampire.moveSpeed) : 1f);
        }
        if (looking)
        {
            cameraLook = newsCamera.transform.position - vampire.transform.position;
            cameraLook.y = 0f;
            if (cameraLook.sqrMagnitude > 0.01f)
                vampire.transform.rotation = Quaternion.RotateTowards(vampire.transform.rotation, Quaternion.LookRotation(cameraLook), 140f * Time.deltaTime);
        }
    }

    void Stand()
    {
        Animator animator = vampire.GetComponent<Animator>();
        if (animator == null) return;
        animator.SetFloat(SpeedHash, 0f);
        animator.SetFloat(RunSpeedHash, 1f);
    }

    // ------------------------------------------------------------------ helpers (as in IntroCutscene)

    // each caption shows while the voice is actually at its words: timed from the voice's own playback position
    IEnumerator Subtitles(float delay, float length)
    {
        if (subtitle == null) yield break;
        yield return new WaitForSeconds(delay);
        var cues = ParseCues(subtitleCues);
        float startedAt = Time.time;
        System.Func<float> now = () => voice != null && voice.isPlaying ? voice.time : Time.time - startedAt;
        if (cues.Count == 0)
        {
            subtitle.text = newsScript;   // no cues: the whole line, untimed
            yield break;
        }
        foreach (var c in cues)
        {
            while (now() < c.start) yield return null;
            subtitle.text = c.text;
            while (now() < c.end) yield return null;
            subtitle.text = "";
        }
    }

    /// <summary>"start|end|text" per line (seconds into the voice). Parsed once.</summary>
    public static List<(float start, float end, string text)> ParseCues(string cues)
    {
        var list = new List<(float, float, string)>();
        if (string.IsNullOrEmpty(cues)) return list;
        foreach (string raw in cues.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            string[] p = line.Split(new[] { '|' }, 3);
            if (p.Length < 3) continue;
            if (float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s) &&
                float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float e))
                list.Add((s, e, p[2].Trim()));
        }
        return list;
    }

    AudioSource MakeSource(bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        return s;
    }

    static IEnumerator Fade(CanvasGroup g, float to, float time)
    {
        if (g == null) yield break;
        float from = g.alpha;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, time)) { g.alpha = Mathf.Lerp(from, to, t); yield return null; }
        g.alpha = to;
    }

    void HideGameplayUI()
    {
        gameUI = FindFirstObjectByType<GameUI>();
        if (gameUI != null) gameUI.enabled = false;   // no pause menu over the report
        hiddenCanvases.Clear();
        hiddenBars.Clear();
        foreach (var bar in FindObjectsByType<EntityHealthBar>(FindObjectsSortMode.None))   // they switch their own canvas back on every frame
            if (bar.enabled) { bar.enabled = false; hiddenBars.Add(bar); }
        Transform report = black != null ? black.transform.root : null;
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.isRootCanvas || !c.enabled) continue;
            if (report != null && c.transform.IsChildOf(report)) continue;   // the report's own graphics and overlay
            bool hud = c.renderMode == RenderMode.ScreenSpaceOverlay && (c.sortingOrder < 40 || c.GetComponentInChildren<LevelToast>() != null);
            if (hud || c.renderMode == RenderMode.WorldSpace) { c.enabled = false; hiddenCanvases.Add(c); }
        }
    }

    void RestoreGameplayUI()
    {
        // no more fights from here on: the police's and civilians' health bars stay off for the rest of the level
        foreach (var c in hiddenCanvases) if (c != null && !c.name.EndsWith("_HealthBar")) c.enabled = true;   // the bars are root objects named "<who>_HealthBar"
        hiddenCanvases.Clear();
        hiddenBars.Clear();
        if (gameUI != null) gameUI.enabled = true;
    }

    // the intro's skip prompt: [ring] [Space] Hold to skip, on a dark rounded panel at the bottom right
    void BuildSkipPrompt()
    {
        foreach (Transform child in skipHint.transform) child.gameObject.SetActive(false);
        var panel = ThrallAbility.NewUI("HoldToSkip", skipHint.transform);
        var rt = (RectTransform)panel.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        var bg = panel.AddComponent<Image>();
        bg.sprite = AbilityHUD.Rounded();
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.02f, 0.02f, 0.03f, 0.75f);
        bg.raycastTarget = false;
        var row = panel.AddComponent<HorizontalLayoutGroup>();
        row.padding = new RectOffset(10, 18, 8, 8);
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        var fit = panel.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var ringHolder = ThrallAbility.NewUI("Ring", panel.transform);
        var le = ringHolder.AddComponent<LayoutElement>();
        le.preferredWidth = le.minWidth = le.preferredHeight = le.minHeight = 30f;
        Sprite ring = ThrallAbility.MakeCircleSprite(64, 0.5f, 0.36f);
        ThrallAbility.AddChildImage(ringHolder.transform, "Track", ring, new Color(1f, 1f, 1f, 0.22f), new Vector2(30f, 30f));
        skipRing = ThrallAbility.AddChildImage(ringHolder.transform, "Fill", ring, Color.white, new Vector2(30f, 30f));
        skipRing.type = Image.Type.Filled;
        skipRing.fillMethod = Image.FillMethod.Radial360;
        skipRing.fillOrigin = (int)Image.Origin360.Top;
        skipRing.fillClockwise = true;
        skipRing.fillAmount = 0f;
        AbilityHUD.KeyCap(panel.transform, "Space");
        AbilityHUD.Label(panel.transform, "Hold to skip", 20, new Color(1f, 1f, 1f, 0.85f), 1f);
    }
}
