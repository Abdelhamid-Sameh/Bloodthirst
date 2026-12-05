using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Room 4's sound and the end of the game.
/// Desert stage: desert wind, and the march to the castle replaces the level music.
/// Ending stage (he walks through the castle gate): the crowd pours in, the gate swings shut behind them,
/// the screen fades, and a live news report plays over shots of the empty, burning city and the closed castle
/// (voice, headline, ticker, subtitles). Then the title card, the credits over the credits music, and the main menu.
/// Holding Esc, Enter or Space for a second skips the report or the credits.
/// </summary>
public class CastleEnding : MonoBehaviour
{
    [Header("Desert")]
    public AudioClip marchIntro;
    public AudioClip marchLoop;
    [Range(0f, 1f)] public float marchVolume = 0.55f;
    public AudioClip wind;
    [Range(0f, 1f)] public float windVolume = 0.35f;

    [Header("Gate")]
    [Tooltip("The two door leaves; open now, they swing shut (to no rotation) behind the crowd.")]
    public Transform gateLeafA;
    public Transform gateLeafB;
    [Tooltip("Seconds after he passes the gate before it closes, so his followers get in.")]
    public float gateDelay = 1.5f;
    [Tooltip("How long the doors take to swing shut (the creak's thud lands at about 5.5 s).")]
    public float gateCloseTime = 5.5f;
    public AudioClip gateSound;

    [Header("News report")]
    public AudioClip newsVoice;
    [Tooltip("The report as spoken, without the voice tags, one subtitle per line: the subtitles are timed from it.")]
    [TextArea(6, 16)]
    public string newsScript =
        "Good evening. We interrupt our program, once again, with breaking news.\n" +
        "Less than an hour ago, the man arrested last night escaped from police custody.\n" +
        "Officers say an experimental serum, H-7, was meant to hold him... It did not.\n" +
        "Shortly after, witnesses saw hundreds of people walking out of the city... police officers among them... in complete silence.\n" +
        "They did not answer when their names were called. They did not stop.\n" +
        "Fires are burning tonight across the streets they left behind.\n" +
        "Their trail leads west, along the desert road, to the old castle beyond the city limits. Its gates are now closed.\n" +
        "Authorities are urging everyone to stay indoors, to lock their doors... and not to open them, even for someone you know.\n" +
        "I'm being told... our crew at the castle has stopped responding.\n" +
        "We'll bring you more on this story... if we can.";
    [Tooltip("The captions timed to the voice: start|end|text per line, in seconds from the start of the voice (measured from the recording's pauses).")]
    [TextArea(6, 20)]
    public string subtitleCues =
        "0.00|3.50|Good evening. We interrupt our program, once again.\n" +
        "3.77|7.95|An hour ago, our live feed from the central police station was cut off.\n" +
        "8.14|9.85|We still don't know what happened there.\n" +
        "10.06|14.25|Shortly after, witnesses saw hundreds of people walking out of the city...\n" +
        "14.40|17.65|...police officers among them... in complete silence.\n" +
        "17.82|20.00|They did not answer when their names were called.\n" +
        "20.20|21.40|They did not stop.\n" +
        "21.66|25.00|Fires are burning tonight across the streets they left behind.\n" +
        "25.18|30.10|Their trail leads west, along the desert road, to the old castle beyond the city limits.\n" +
        "30.28|32.00|Its gates are now closed.\n" +
        "32.16|36.20|Authorities are urging everyone to stay indoors, to lock their doors...\n" +
        "36.35|39.30|...and not to open them, even for someone you know.\n" +
        "40.32|43.90|I'm being told... our crew at the castle has stopped responding.\n" +
        "44.21|46.90|We'll bring you more on this story... if we can.";
    public string headline = "THE CITY WALKS INTO THE DESERT";
    public string tickerText = "POLICE STATION BREACHED  •  SERUM H-7 FAILED  •  HUNDREDS MISSING  •  FIRES IN THE CITY CENTRE  •  STAY INDOORS AFTER DARK  •  CASTLE CREW NOT RESPONDING  •  ";
    [Tooltip("Camera spots for the report, in order; the camera drifts forward a little in each. They share the report's length.")]
    public Transform[] shots = new Transform[0];
    public float shotDrift = 3f;
    [Tooltip("Second of the voice at which each shot starts (one per shot), so the cuts land on the lines. Empty = the shots share the report equally.")]
    public float[] shotStarts = { 0f, 10.06f, 21.66f, 25.18f };

    [Header("The castle (the last pictures)")]
    [Tooltip("The final film (made with Gemini): the queue of people and police entering the gates, the camera rising to the balcony, the vampire watching, going in and closing the window. It is lined up to END with the voice, so the window shuts on \"if we can\".")]
    public UnityEngine.Video.VideoClip castleVideo;
    [Tooltip("The film never starts before this second of the voice (after \"Its gates are now closed.\").")]
    public float videoEarliest = 31.8f;
    [Tooltip("Seconds the report dissolves into the film.")]
    public float videoFade = 1.2f;
    [Tooltip("Seconds the last picture of the film (the shut window) takes to fade to black.")]
    public float filmFadeOut = 1.4f;
    [Tooltip("Seconds of black after the window closes before the title.")]
    public float afterVideo = 1.2f;
    [Tooltip("The credits music starts quietly under the film at this part of its full volume, and swells to full on the title.")]
    [Range(0f, 1f)] public float musicUnderFilm = 0.35f;
    [Tooltip("Shown (switched on) only during the report: fires in the empty streets.")]
    public GameObject fires;

    [Header("End")]
    public string title = "BLOODTHIRST";
    public string subtitle = "Thank you for playing";
    [TextArea(10, 40)]
    public string credits =
        "BLOODTHIRST\n\nA DMET 909 project\nGerman University in Cairo\n\n\n" +
        "Abdelhamid Sameh Ali\nLevel Design & Environments, Camera, UI & Tutorials, Cutscenes & Ending, Audio & Music, Game Logic & Balancing, Blood Leap, Level 2 Police Waves, Armoured Officer AI & Boss Fight, Integration & Builds\n\n" +
        "Sohaila Omara\nCharacters & Animation, Human AI, Vampire Melee, Armoured Officer Animations & Weapons, The Crowd & Followers\n\n" +
        "Ahmed Mohamed El-Sayed\nPolice Officers, Police AI & Combat, Level 2 Cell Block & Corridor Police\n\n" +
        "Ali Hesham\nVampire Movement & Abilities (Shadow Bite, Shield, Bat Fang, The Turning), Cell Escape, Health Bars, Ending Polish\n\n\n" +
        "Third-party assets\n\nPOLYGON city pack\nSimple Vehicle Pack\nLow Poly Police Station (free)\nMilitary Free (ithappy)\nModular Castle\nEmaceArt - Raft on the Desert\n" +
        "Prison block, rat, shotgun and flashlight models\nBatwing health bar (itch.io)\nCharacters and animations: Mixamo\nSand texture: ambientCG (CC0)\n" +
        "Fonts: Cinzel, Cormorant Garamond, Pirata One (OFL), Liberation Sans\nUnity glTFast\n" +
        "Sound effects: Pixabay, freesound, ElevenLabs\nVoices: ElevenLabs\nMusic made in Bosca Ceoil\n\n\n\nThe night is his.";
    public AudioClip creditsMusic;
    [Range(0f, 1f)] public float creditsVolume = 0.6f;
    [Tooltip("How long the credits take to scroll.")]
    public float creditsSeconds = 70f;
    public string menuScene = "MainMenu";
    public float holdToSkip = 1f;

    AudioSource marchA, marchB, windSource, voice, music;
    MusicPlayer levelMusic;
    float marchTarget, windTarget;
    bool ended;

    CanvasGroup black, news, endCard, creditsGroup, skipHint;
    TMP_Text subtitleText, creditsText;
    RectTransform tickerRect, creditsRect;
    Coroutine subtitleRoutine;
    float skipHeld;

    void Start()
    {
        var director = Level2Director.Instance;
        if (director == null) return;
        marchA = Source(marchIntro, false);
        marchB = Source(marchLoop, true);
        windSource = Source(wind, true);
        director.onStageChanged.AddListener(OnStage);
        if (director.Current >= Level2Director.Stage.Desert) OnStage(director.Current);
    }

    AudioSource Source(AudioClip clip, bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = loop;
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.ignoreListenerPause = true;
        s.volume = 0f;
        return s;
    }

    void OnStage(Level2Director.Stage stage)
    {
        if (stage >= Level2Director.Stage.Desert && marchTarget == 0f && !ended) StartDesert();
        if (stage == Level2Director.Stage.Ending && !ended) { ended = true; StartCoroutine(Ending()); }
    }

    void StartDesert()
    {
        levelMusic = FindFirstObjectByType<MusicPlayer>();
        if (levelMusic != null) levelMusic.duck = 0f;
        double start = AudioSettings.dspTime + 0.1;
        if (marchIntro != null) { marchA.PlayScheduled(start); start += (double)marchIntro.samples / marchIntro.frequency; }
        if (marchLoop != null) marchB.PlayScheduled(start);
        if (wind != null) windSource.Play();
        marchTarget = 1f;
        windTarget = 1f;
    }

    void Update()
    {
        if (marchA == null) return;
        float pause = GameState.Paused ? 0.4f : 1f;
        float m = Mathf.MoveTowards(marchA.volume, marchTarget * marchVolume * GameSettings.MusicVolume * pause, Time.unscaledDeltaTime / 2f);
        marchA.volume = marchB.volume = m;
        windSource.volume = Mathf.MoveTowards(windSource.volume, windTarget * windVolume, Time.unscaledDeltaTime / 2f);
        if (tickerRect != null && news.alpha > 0f)
        {
            tickerRect.anchoredPosition += Vector2.left * 140f * Time.unscaledDeltaTime;
            if (tickerRect.anchoredPosition.x < -tickerRect.rect.width * 0.5f) tickerRect.anchoredPosition = Vector2.zero;   // the text is doubled, so the wrap is seamless
        }
    }

    // ------------------------------------------------------------------ the ending

    IEnumerator Ending()
    {
        var vampire = Level2Director.Instance.vampire;
        HideGameplayUI();
        LevelToast.Silence();
        BuildUI();
        vampire.BeginAbility();
        var cam = Camera.main;
        var iso = cam != null ? cam.GetComponent<IsometricCamera>() : null;
        if (iso != null) iso.enabled = false;
        if (cam != null) gameplayFov = cam.fieldOfView;
        if (fires != null) fires.SetActive(true);
        // the city is empty now: anyone who did not follow him is gone from the streets the report shows
        foreach (var h in FindObjectsByType<HumanAI>(FindObjectsSortMode.None)) if (h.GetComponent<CrowdFollower>() == null) h.gameObject.SetActive(false);
        foreach (var p in FindObjectsByType<PoliceAI>(FindObjectsSortMode.None)) if (p.GetComponent<CrowdFollower>() == null) p.gameObject.SetActive(false);
        StartProcession(vampire);

        var cuts = ParseCuts();
        // the jump to the castle happens during the last report shot before the castle shot
        for (int i = 0; i < cuts.Count; i++) if (cuts[i].at <= arriveAt && cuts[i].news) jumpAt = cuts[i].at;
        if (jumpAt == float.MaxValue) jumpAt = arriveAt;
        float craneAt = float.MaxValue;
        for (int i = 0; i < cuts.Count; i++)
        {
            if (!cuts[i].news && cuts[i].live == "crane") { craneAt = cuts[i].at; craneSeconds = (i + 1 < cuts.Count ? cuts[i + 1].at : craneAt + 8f) - craneAt; }
            if (!cuts[i].news && cuts[i].live == "balcony") balconyAt = cuts[i].at;
        }

        voice = Source(newsVoice, false);
        voice.volume = 1f;
        float length = newsVoice != null ? newsVoice.length : newsScript.Length / 15f;
        float pre = prerollSeconds;
        voice.PlayDelayed(pre);
        subtitleRoutine = StartCoroutine(Subtitles(length, pre));
        marchTarget = 0.35f;   // the march sinks under the voice
        windTarget = 0.6f;

        float videoLength = castleVideo != null ? (float)castleVideo.length : 0f;
        float videoAt = castleVideo != null ? Mathf.Max(videoEarliest, length - videoLength) : float.MaxValue;   // voice time
        if (castleVideo != null) PrepareVideo();

        Vector3 camFrom = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion camFromRot = cam != null ? cam.transform.rotation : Quaternion.identity;
        bool skipped = false, filmStarted = false, dipping = false;
        int cutIndex = -1;
        float shotTime = 0f;
        float endAt = balconyAt < float.MaxValue ? Mathf.Max(length, balconyAt + finaleLength) : length;   // the finale runs on after the report
        for (float t = 0f; t < pre + endAt && !skipped; t += Time.deltaTime)
        {
            float vt = t - pre;   // where the voice is
            UpdateProcession(vt, t, Time.deltaTime);
            UpdateFinale(vt, craneAt);

            // which picture: before the voice it is the procession forming (a glide from the game camera)
            int want = -1;
            for (int i = 0; i < cuts.Count; i++) if (vt >= cuts[i].at) want = i;
            int next = want + 1;
            if (!dipping && next < cuts.Count && vt >= cuts[next].at - 0.2f) { dipping = true; StartCoroutine(Dip()); }   // to black just before the cut
            if (want != cutIndex)
            {
                cutIndex = want; shotTime = 0f; dipping = false;
                bool isNews = want >= 0 && cuts[want].news;
                news.alpha = isNews ? 1f : 0f;
                if (isNews && cam != null)
                {
                    int s = Mathf.Clamp(cuts[want].shot, 0, shots.Length - 1);
                    if (shots.Length > 0 && shots[s] != null) cam.transform.SetPositionAndRotation(shots[s].position, shots[s].rotation);
                    if (gameplayFov > 0f) cam.fieldOfView = gameplayFov;   // the report shots were framed with the gameplay lens
                }
            }
            shotTime += Time.deltaTime;
            if (cam != null)
            {
                if (cutIndex < 0)
                {
                    // the opening: from the game camera round to the side of the lines
                    LiveCamera(cam, "side", 0f, vt);
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.1f, pre * 0.8f)));
                    cam.transform.position = Vector3.Lerp(camFrom, cam.transform.position, k);
                    cam.transform.rotation = Quaternion.Slerp(camFromRot, cam.transform.rotation, k);
                    cam.fieldOfView = Mathf.Lerp(gameplayFov, liveFov, k);
                }
                else if (cuts[cutIndex].news)
                {
                    int s = Mathf.Clamp(cuts[cutIndex].shot, 0, shots.Length - 1);
                    if (shots.Length > 0 && shots[s] != null) cam.transform.position = shots[s].position + shots[s].forward * (shotDrift * Mathf.Clamp01(shotTime / 10f));
                }
                else LiveCamera(cam, cuts[cutIndex].live, shotTime, vt);
            }

            if (!gateClosing && vt >= arriveAt && (TailThroughGate() || vt >= gateLatest))
            {
                gateClosing = true;
                if (gateSound != null && gateLeafA != null) AudioSource.PlayClipAtPoint(gateSound, gateLeafA.position, 1f);
                StartCoroutine(CloseGate());
            }
            if (!filmStarted && vt >= videoAt)
            {
                filmStarted = true;
                StartCoroutine(StartFilm(videoAt < length ? length - videoAt : videoLength));
            }
            skipped = Skipping();
            yield return null;
        }
        if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
        subtitleText.text = "";
        if (voice != null) voice.Stop();
        marchTarget = windTarget = 0f;
        // let the film finish (the window closing), unless skipped
        if (filmStarted && !skipped && film != null)
            while (film.isPlaying && !Skipping()) yield return null;
        yield return Fade(black, 1f, filmFadeOut);   // a slow fade on the shut window, then the credits
        news.alpha = 0f;
        if (filmGroup != null) filmGroup.alpha = 0f;
        if (film != null) film.Stop();
        foreach (var m in marchers) if (m.follower != null) m.follower.gameObject.SetActive(false);
        yield return new WaitForSeconds(afterVideo);

        yield return TitleAndCredits();
    }

    int ShotAt(float voiceTime)
    {
        if (shots.Length == 0) return -1;
        if (shotStarts == null || shotStarts.Length != shots.Length)
        {
            float len = newsVoice != null ? newsVoice.length : 30f;
            return Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(0f, voiceTime) / (len / shots.Length)), 0, shots.Length - 1);
        }
        int s = 0;
        for (int i = 0; i < shotStarts.Length; i++) if (voiceTime >= shotStarts[i]) s = i;
        return s;
    }

    IEnumerator Dip()
    {
        yield return Fade(black, 1f, 0.2f);
        yield return Fade(black, 0f, 0.3f);
    }

    // ------------------------------------------------------------------ the castle film

    UnityEngine.Video.VideoPlayer film;
    CanvasGroup filmGroup;
    RenderTexture filmTexture;

    void PrepareVideo()
    {
        filmTexture = new RenderTexture(1920, 1080, 0);
        film = gameObject.AddComponent<UnityEngine.Video.VideoPlayer>();
        film.playOnAwake = false;
        film.isLooping = false;
        film.clip = castleVideo;
        film.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
        film.targetTexture = filmTexture;
        film.audioOutputMode = UnityEngine.Video.VideoAudioOutputMode.None;   // the report and the music carry the sound
        film.Prepare();   // ready before it is needed, so it starts on time
        var img = filmGroup.gameObject.AddComponent<RawImage>();
        img.texture = filmTexture;
        img.raycastTarget = false;
    }

    // the report dissolves into the film; the credits music begins quietly under it
    IEnumerator StartFilm(float duration)
    {
        if (film == null) yield break;
        film.Play();
        music = Source(creditsMusic, false);
        music.volume = musicUnderFilm * creditsVolume * GameSettings.MusicVolume;
        if (creditsMusic != null) music.Play();
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.05f, videoFade))
        {
            filmGroup.alpha = t;
            news.alpha = 1f - t;
            yield return null;
        }
        filmGroup.alpha = 1f;
        news.alpha = 0f;
    }

    /// <summary>Debug (F3): the title card and the credits on their own, from wherever he is.</summary>
    public void ShowCredits()
    {
        if (ended) return;
        ended = true;
        StartCoroutine(CreditsOnly());
    }

    IEnumerator CreditsOnly()
    {
        Level2Director.Instance.vampire.BeginAbility();
        HideGameplayUI();
        BossBar.Hide();
        BuildUI();
        marchTarget = windTarget = 0f;
        yield return Fade(black, 1f, 1f);
        // only the credits music from here: whatever was playing where he stood (level or boss music, alarms) stops
        foreach (var a in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (a.gameObject != gameObject) a.Stop();
        yield return TitleAndCredits();
    }

    IEnumerator TitleAndCredits()
    {
        yield return Fade(endCard, 1f, 1.5f);
        yield return WaitOrSkip(3f);
        if (music == null || !music.isPlaying)
        {
            music = Source(creditsMusic, false);
            music.volume = creditsVolume * GameSettings.MusicVolume;
            music.Play();
        }
        else StartCoroutine(Swell(music, creditsVolume * GameSettings.MusicVolume, 2.5f));   // it began under the film
        yield return Fade(endCard, 0f, 1f);
        creditsGroup.alpha = 1f;
        float travel = creditsRect.rect.height + 1080f;
        for (float t = 0f; t < creditsSeconds; t += Time.deltaTime)
        {
            creditsRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-540f, travel - 540f, t / creditsSeconds));
            if (Skipping()) break;
            yield return null;
        }
        float startVolume = music.volume;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 2f) { music.volume = Mathf.Lerp(startVolume, 0f, t); yield return null; }
        SceneManager.LoadScene(menuScene);
    }

    static IEnumerator Swell(AudioSource s, float to, float time)
    {
        float from = s.volume;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.05f, time)) { if (s == null) yield break; s.volume = Mathf.Lerp(from, to, t); yield return null; }
        if (s != null) s.volume = to;
    }

    // ------------------------------------------------------------------ the procession (the ending)
    //
    // The ending starts on the desert road. From there the game drives everything: he walks to the castle at the
    // crowd's slow walk, his followers fall in behind him in two lines, and the news report plays over it. The
    // pictures cut between the report and the procession (cut list below), so the voice and the walk tell one story:
    // "hundreds of people walking out of the city" over the two lines on the road, "its gates are now closed" as
    // the gate shuts behind the last of them. While the report is on screen the procession is moved on, so the walk
    // fits the report whatever the crowd's size; whoever is inside the keep is out of the scene.

    [Header("Procession")]
    [Tooltip("The keep door (its threshold): he and his crowd walk in through it.")]
    public Vector3 courtyardPoint = new Vector3(-355.96f, 0.05f, 300f);
    [Tooltip("The gate line (x).")]
    public float gateX = -336f;
    [Tooltip("The crowd's walk (m/s): their slow, dragging walk, and his with them.")]
    public float walkSpeed = 1.3f;
    [Tooltip("Distance between the two lines.")]
    public float columnGap = 1.5f;
    [Tooltip("Distance between one pair and the next.")]
    public float rowSpacing = 1.3f;
    [Tooltip("Distance from him to the first pair.")]
    public float firstRowGap = 1.9f;
    [Tooltip("Seconds of procession (the lines forming) before the report starts.")]
    public float prerollSeconds = 3f;
    [Tooltip("Second of the voice at which the procession is shown again at the castle (he is a few steps from the door).")]
    public float arriveAt = 25.1f;
    [Tooltip("Where he is (x) at that moment.")]
    public float arriveLeaderX = -352.4f;
    [Tooltip("The gate shuts once the last pair is through it, and at the latest at this second of the voice.")]
    public float gateLatest = 28.5f;
    [Tooltip("The pictures, in order: second of the voice | what is shown. 'news N' is report shot N (Shots list); 'live side' tracks the lines on the road, 'live ahead' watches them come from in front, 'live castle' is the front of the castle.")]
    [TextArea(4, 10)]
    public string cutList = "0|news 0\n10.06|live side\n17.82|live ahead\n21.55|news 1\n25.1|live castle\n32.1|news 2\n36.3|news 3\n40.3|live crane\n46.95|live balcony";
    public float liveFov = 40f;
    [Header("Front of the castle (the 'live castle' shot)")]
    public Vector3 frontShotPosition = new Vector3(-310f, 27f, 300f);
    public Vector3 frontShotLookAt = new Vector3(-352f, 6f, 300f);
    public float frontShotFov = 55f;
    public float frontShotDrift = 4f;

    class Marcher
    {
        public CrowdFollower follower;
        public Animator animator;
        public bool walkMul;
        public Vector3 from, last;
        public float jitter, sway, speed;
    }

    readonly System.Collections.Generic.List<Marcher> marchers = new System.Collections.Generic.List<Marcher>();
    VampireController leader;
    Animator leaderAnimator;
    float startX, gameplayFov = -1f, jumpAt = float.MaxValue;
    int maxRowsAtCastle = 99;
    bool leaderInside, gateClosing, onBalcony;
    static readonly int SpeedHash = Animator.StringToHash("Speed"), WalkMulHash = Animator.StringToHash("WalkMul"), RunHash = Animator.StringToHash("RunSpeed");

    void OnDestroy() { CrowdFollower.StopGathering(); CrowdFollower.Scripted = false; }

    struct Cut { public float at; public bool news; public int shot; public string live; }

    System.Collections.Generic.List<Cut> ParseCuts()
    {
        var list = new System.Collections.Generic.List<Cut>();
        foreach (var raw in cutList.Split('\n'))
        {
            var parts = raw.Trim().Split('|');
            if (parts.Length < 2) continue;
            float at;
            if (!float.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at)) continue;
            var words = parts[1].Trim().ToLowerInvariant().Split(' ');
            var c = new Cut { at = at, news = words[0] == "news" };
            if (c.news) { int n = 0; if (words.Length > 1) int.TryParse(words[1], out n); c.shot = n; }
            else c.live = words.Length > 1 ? words[1] : "side";
            list.Add(c);
        }
        list.Sort((a, b) => a.at.CompareTo(b.at));
        return list;
    }

    void StartProcession(VampireController vampire)
    {
        leader = vampire;
        leaderAnimator = vampire.GetComponent<Animator>();
        if (leaderAnimator != null) { leaderAnimator.SetFloat(SpeedHash, 0f); leaderAnimator.CrossFadeInFixedTime("ProcessionWalk", 0.3f, 0); }
        var body = vampire.GetComponent<CharacterController>();
        if (body != null) body.enabled = false;   // the game moves him now
        foreach (var b in vampire.GetComponents<Behaviour>()) if (b.GetType().Name == "LightExposure") b.enabled = false;   // no burning on the way in
        if (SunriseClock.Instance != null && SunriseClock.Instance.Running) SunriseClock.Instance.Stop();
        startX = vampire.transform.position.x;

        CrowdFollower.Scripted = true;
        var all = new System.Collections.Generic.List<CrowdFollower>();
        foreach (var f in CrowdFollower.All) if (f != null && f.gameObject.activeInHierarchy) all.Add(f);
        Vector3 me = vampire.transform.position;
        all.Sort((a, b) => (a.transform.position - me).sqrMagnitude.CompareTo((b.transform.position - me).sqrMagnitude));   // nearest him at the front
        marchers.Clear();
        foreach (var f in all)
        {
            var agent = f.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            var m = new Marcher { follower = f, animator = f.GetComponentInChildren<Animator>(), from = f.transform.position, last = f.transform.position,
                                  jitter = (Random.value - 0.5f) * 0.35f, sway = Random.value * 6.28f };
            if (m.animator != null && m.animator.runtimeAnimatorController != null) foreach (var p in m.animator.parameters) if (p.nameHash == WalkMulHash) m.walkMul = true;
            marchers.Add(m);
        }
        // at the castle the line is cut where it would still be outside the gate when it should shut
        maxRowsAtCastle = Mathf.Max(2, Mathf.FloorToInt((gateX + 3f - (arriveLeaderX + firstRowGap)) / rowSpacing) + 1);
    }

    float LeaderX(float vt)
    {
        if (vt < jumpAt)
        {
            float x = startX - walkSpeed * (vt + prerollSeconds);
            return Mathf.Max(x, arriveLeaderX + 0.5f);   // never ahead of where the castle shot picks him up
        }
        return arriveLeaderX - walkSpeed * (vt - arriveAt);   // the line keeps walking in after he is through
    }

    static float Ground(Vector3 p)
    {
        UnityEngine.AI.NavMeshHit hit;
        return UnityEngine.AI.NavMesh.SamplePosition(p + Vector3.up, out hit, 3f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position.y : p.y;
    }

    void UpdateProcession(float vt, float t, float dt)
    {
        float lx = LeaderX(vt);
        float door = courtyardPoint.x;
        float hx = Mathf.Max(lx, door + 0.3f);   // he stops at the dark end of the passage, out of sight
        // him (until he shows himself on the balcony)
        if (leader != null && !onBalcony)
        {
            Vector3 p = new Vector3(hx, 0f, courtyardPoint.z);
            p.y = Ground(p);
            Vector3 was = leader.transform.position;
            leader.transform.position = p;
            leader.transform.rotation = Quaternion.LookRotation(Vector3.left);
            if (leaderAnimator != null) leaderAnimator.SetFloat(SpeedHash, 0f);   // his walk is its own state (ProcessionWalk), not the run
            if (!leaderInside && lx < door + 0.6f)
            {
                leaderInside = true;
                foreach (var r in leader.GetComponentsInChildren<Renderer>()) r.enabled = false;
            }
        }
        // them: two lines behind him, forming up during the first seconds
        float form = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.1f, prerollSeconds)));
        bool atCastle = vt >= jumpAt;
        for (int i = 0; i < marchers.Count; i++)
        {
            var m = marchers[i];
            if (m.follower == null || !m.follower.gameObject.activeSelf) continue;
            int row = i / 2;
            if (atCastle && row >= maxRowsAtCastle) { m.follower.gameObject.SetActive(false); continue; }   // already inside, unseen
            float side = (i % 2 == 0 ? -1f : 1f) * columnGap * 0.5f;
            float x = lx + firstRowGap + row * rowSpacing + m.jitter;
            float z = courtyardPoint.z + side + Mathf.Sin(t * 1.3f + m.sway) * 0.08f;
            Vector3 slot = new Vector3(x, 0f, z);
            Vector3 pos = form < 1f ? Vector3.Lerp(m.from, slot, form) : slot;
            if (x < door + 0.5f) { m.follower.gameObject.SetActive(false); continue; }   // into the dark at the end of the passage
            pos.y = Ground(pos);
            Vector3 move = pos - m.last; move.y = 0f;
            m.follower.transform.position = pos;
            Vector3 face = move.sqrMagnitude > 0.0004f ? move.normalized : Vector3.left;
            m.follower.transform.rotation = Quaternion.Slerp(m.follower.transform.rotation, Quaternion.LookRotation(face), 8f * dt);
            float v = dt > 0f ? Mathf.Min(move.magnitude / dt, 4f) : 0f;
            if (move.magnitude > 3f) v = walkSpeed;   // a jump while the report is on: do not let the legs spin
            m.speed = Mathf.Lerp(m.speed, v, 10f * dt);
            if (m.animator != null && m.animator.runtimeAnimatorController != null && m.animator.isActiveAndEnabled)
            {
                m.animator.SetFloat(SpeedHash, m.speed);
                if (m.walkMul) m.animator.SetFloat(WalkMulHash, Mathf.Clamp(m.speed / 0.9f, 0.5f, 4f));
            }
            m.last = pos;
        }
    }

    bool TailThroughGate()
    {
        for (int i = marchers.Count - 1; i >= 0; i--)
        {
            var m = marchers[i];
            if (m.follower != null && m.follower.gameObject.activeSelf) return m.follower.transform.position.x < gateX - 1.5f;
        }
        return true;
    }

    void LiveCamera(Camera cam, string kind, float shotTime, float vt)
    {
        float lx = LeaderX(vt);
        float z = courtyardPoint.z;
        Vector3 pos, look;
        float fov = liveFov;
        switch (kind)
        {
            case "ahead":
                float back = Mathf.Lerp(9f, 6.5f, Mathf.Clamp01(shotTime / 4f));
                pos = new Vector3(lx - back, 1.9f, z + 2.6f);
                look = new Vector3(lx + 4f, 1.4f, z);
                break;
            case "castle":
                Vector3 dir = (frontShotLookAt - frontShotPosition).normalized;
                pos = frontShotPosition + dir * (frontShotDrift * (1f - Mathf.Exp(-shotTime / 8f)));
                look = pos + dir;
                fov = frontShotFov;
                break;
            case "crane":
            {
                // from the courtyard, where the last of them walk in, up to him on the balcony
                float k = Mathf.Clamp01(shotTime / Mathf.Max(1f, craneSeconds));
                k = k * k * k * (k * (6f * k - 15f) + 10f);
                pos = Vector3.Lerp(new Vector3(-337.5f, 2.2f, 296.5f), new Vector3(-345.8f, 21.6f, 304.0f), k);
                look = Vector3.Lerp(new Vector3(-352f, 3.5f, 300f), new Vector3(-356.4f, 20.9f, 299.7f), k);
                fov = Mathf.Lerp(45f, 38f, k);
                break;
            }
            case "balcony":
            {
                // him on the balcony, the candlelit room behind him; a slow push in
                float k = Mathf.Clamp01(shotTime / 14f);
                pos = Vector3.Lerp(new Vector3(-346.9f, 21.1f, 303.9f), new Vector3(-348.4f, 20.95f, 303.1f), k);
                look = new Vector3(-357.0f, 20.9f, 299.6f);
                fov = 36f;
                break;
            }
            default:   // side: alongside the lines, a little ahead of him
                pos = new Vector3(lx + 7f - shotTime * 0.25f, 4.6f, z - 11.5f);
                look = new Vector3(lx + 5f, 1.2f, z);
                break;
        }
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
        cam.fieldOfView = fov;
    }

    // ------------------------------------------------------------------ the finale (after the report)
    //
    // The keep's balcony and the dining room behind it (KeepFinale, built in Blender: a real room with depth, lit
    // only by candles and the fire). He stands on the balcony over his crowd; the butler comes in from the servants'
    // door and says "Sir... dinner is ready."; he chuckles, turns, and walks in past him; the butler shuts the glass
    // doors behind him and the curtains close. Then the slow fade, and the credits.

    [Header("Finale")]
    [Tooltip("The balcony, window and dining room (KeepFinale); found by name under this object if empty.")]
    public Transform finale;
    public AudioClip butlerLine;
    public AudioClip chuckle;
    [TextArea(1, 2)] public string butlerSubtitle = "Sir... dinner is ready.";
    [Tooltip("Seconds the finale runs after the balcony shot starts (the curtains are shut by about 14.6 s).")]
    public float finaleLength = 15.6f;

    float craneSeconds = 8f, balconyAt = float.MaxValue;
    bool butlerSpoke, chuckled;
    Transform butler, hingeL, hingeR, curtainL, curtainR, balconyMark;
    Animator butlerAnimator;
    Quaternion hingeOpenL, hingeOpenR;
    float curtainOpen = 0.26f;
    Vector3 butlerLast;

    static readonly Vector3[] ButlerPath = { new Vector3(-363.4f, 19f, 297.3f), new Vector3(-359.9f, 19f, 297.6f), new Vector3(-359.2f, 19f, 298.6f) };
    static readonly Vector3 ButlerAtDoors = new Vector3(-357.7f, 19f, 299.0f);
    static readonly Vector3 ButlerBackInside = new Vector3(-359.8f, 19f, 299.2f);   // behind the curtain line (x -358.2), so the curtains hide him
    static readonly Vector3 VampireInside = new Vector3(-359.7f, 19f, 300.1f);

    void FindFinale()
    {
        if (finale == null) finale = transform.Find("KeepFinale");
        if (finale == null) return;
        Transform room = finale.Find("KeepDiningRoom");
        hingeL = room.Find("WinDoorHinge_L"); hingeR = room.Find("WinDoorHinge_R");
        curtainL = room.Find("Curtain_L"); curtainR = room.Find("Curtain_R");
        balconyMark = finale.Find("KeepBalconyNew/BalconyMark");
        butler = finale.Find("Butler");
        if (butler != null) { butlerAnimator = butler.GetComponent<Animator>(); butler.gameObject.SetActive(false); }
        hingeOpenL = hingeL.localRotation; hingeOpenR = hingeR.localRotation;
        curtainOpen = curtainL.localScale.z;
    }

    static Vector3 Along(Vector3[] path, float distance)
    {
        for (int i = 0; i < path.Length - 1; i++)
        {
            float L = Vector3.Distance(path[i], path[i + 1]);
            if (distance <= L) return Vector3.Lerp(path[i], path[i + 1], distance / L);
            distance -= L;
        }
        return path[path.Length - 1];
    }

    void Walk(Transform who, Animator anim, Vector3 to, float speed, bool vampireWalk)
    {
        Vector3 d = to - who.position; d.y = 0f;
        float step = speed * Time.deltaTime;
        bool moving = d.magnitude > 0.03f;
        if (moving)
        {
            who.position += d.normalized * Mathf.Min(step, d.magnitude);
            who.rotation = Quaternion.RotateTowards(who.rotation, Quaternion.LookRotation(d.normalized), 300f * Time.deltaTime);
        }
        if (anim == null) return;
        if (vampireWalk) { if (!moving) anim.CrossFadeInFixedTime("ProcessionStand", 0.3f, 0); }
        else anim.SetFloat("Speed", moving ? speed : 0f);
    }

    void UpdateFinale(float vt, float craneAt)
    {
        if (vt < craneAt || leader == null) return;
        if (finale == null || hingeL == null) FindFinale();
        if (finale == null) return;
        if (!onBalcony)
        {
            onBalcony = true;   // he shows himself on the balcony, over his crowd
            leader.transform.SetPositionAndRotation(balconyMark.position, Quaternion.LookRotation(Vector3.right));
            foreach (var r in leader.GetComponentsInChildren<Renderer>()) r.enabled = true;
            if (leaderAnimator != null) leaderAnimator.CrossFadeInFixedTime("ProcessionStand", 0.05f, 0);
        }
        if (vt < balconyAt) return;
        float s = vt - balconyAt;

        // the butler comes in from the servants' door and stops a step inside the window
        if (butler != null)
        {
            if (s > 0.6f && !butler.gameObject.activeSelf) { butler.gameObject.SetActive(true); butler.SetPositionAndRotation(ButlerPath[0], Quaternion.LookRotation(Vector3.right)); }
            if (butler.gameObject.activeSelf)
            {
                if (s < 10.2f) Walk(butler, butlerAnimator, Along(ButlerPath, (s - 0.6f) * 1.1f), 1.1f, false);
                else if (s < 12.7f) Walk(butler, butlerAnimator, ButlerAtDoors, 1.1f, false);   // to the doors, once he has gone past
                else Walk(butler, butlerAnimator, ButlerBackInside, 1.5f, false);   // doors shut: he steps back in before the curtains close
                if (s > 4.9f && s < 10.2f) butler.rotation = Quaternion.RotateTowards(butler.rotation, Quaternion.LookRotation(Vector3.right), 200f * Time.deltaTime);
            }
        }
        if (s > 5.2f && !butlerSpoke)
        {
            butlerSpoke = true;
            if (butlerLine != null) { var a = Source(butlerLine, false); a.volume = 1f; a.Play(); }   // heard clearly, whatever the camera
            subtitleText.text = butlerSubtitle;
        }
        if (butlerSpoke && s > 5.2f + (butlerLine != null ? butlerLine.length : 2.5f) + 0.3f && subtitleText.text == butlerSubtitle) subtitleText.text = "";

        // he turns from the crowd with a chuckle, and walks in past the butler
        if (s > 7.6f && s < 8.4f)
            leader.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(Vector3.right), Quaternion.LookRotation(Vector3.left), Mathf.SmoothStep(0f, 1f, (s - 7.6f) / 0.7f));
        if (s > 7.7f && !chuckled)
        {
            chuckled = true;
            if (chuckle != null) { var a = Source(chuckle, false); a.volume = 0.9f; a.Play(); }
        }
        if (s > 8.4f)
        {
            if (s - Time.deltaTime <= 8.4f && leaderAnimator != null) leaderAnimator.CrossFadeInFixedTime("ProcessionWalk", 0.25f, 0);
            Walk(leader.transform, leaderAnimator, VampireInside, 1.3f, true);
        }

        // the butler shuts the glass doors behind him, then the curtains close
        float d = Mathf.SmoothStep(0f, 1f, (s - 11.6f) / 1.3f);
        hingeL.localRotation = Quaternion.Slerp(hingeOpenL, Quaternion.identity, d);
        hingeR.localRotation = Quaternion.Slerp(hingeOpenR, Quaternion.identity, d);
        float c = Mathf.SmoothStep(0f, 1f, (s - 13.1f) / 1.5f);
        float z = Mathf.Lerp(curtainOpen, 1f, c);
        curtainL.localScale = new Vector3(1f, 1f, z);
        curtainR.localScale = new Vector3(1f, 1f, z);
    }

    IEnumerator CloseGate()
    {
        if (gateLeafA == null || gateLeafB == null) yield break;
        Quaternion a0 = gateLeafA.localRotation, b0 = gateLeafB.localRotation;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, gateCloseTime))
        {
            float k = t * t;   // heavy: slow to start, then it swings home
            gateLeafA.localRotation = Quaternion.Slerp(a0, Quaternion.identity, k);
            gateLeafB.localRotation = Quaternion.Slerp(b0, Quaternion.identity, k);
            yield return null;
        }
        gateLeafA.localRotation = gateLeafB.localRotation = Quaternion.identity;
    }

    // each caption shows while the voice is actually at its words: timed from the voice's own playback position
    IEnumerator Subtitles(float length, float delay = 0.6f)
    {
        yield return new WaitForSeconds(delay);   // the voice starts this long after (PlayDelayed)
        var cues = StreetBroadcast.ParseCues(subtitleCues);
        float startedAt = Time.time;
        System.Func<float> now = () => voice != null && voice.isPlaying ? voice.time : Time.time - startedAt;
        if (cues.Count == 0)
        {
            // no cues: the old way, each line its share of the voice
            string[] lines = newsScript.Split('\n');
            int total = 0;
            foreach (var l in lines) total += Mathf.Max(1, l.Trim().Length);
            foreach (var l in lines)
            {
                subtitleText.text = l.Trim();
                yield return new WaitForSeconds(length * Mathf.Max(1, l.Trim().Length) / total);
            }
            subtitleText.text = "";
            yield break;
        }
        foreach (var c in cues)
        {
            while (now() < c.start) yield return null;
            subtitleText.text = c.text;
            while (now() < c.end) yield return null;
            subtitleText.text = "";
        }
    }

    bool Skipping()
    {
        var kb = Keyboard.current;
        bool held = kb != null && (kb.escapeKey.isPressed || kb.enterKey.isPressed || kb.spaceKey.isPressed);
        skipHeld = held ? skipHeld + Time.unscaledDeltaTime : 0f;
        skipHint.alpha = Mathf.MoveTowards(skipHint.alpha, held ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        if (skipHeld < holdToSkip) return false;
        skipHeld = 0f;
        return true;
    }

    IEnumerator WaitOrSkip(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime) { if (Skipping()) yield break; yield return null; }
    }

    static IEnumerator Fade(CanvasGroup g, float to, float time)
    {
        float from = g.alpha;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, time)) { g.alpha = Mathf.Lerp(from, to, t); yield return null; }
        g.alpha = to;
    }

    static void HideGameplayUI()
    {
        var gameUI = FindFirstObjectByType<GameUI>();
        if (gameUI != null) gameUI.enabled = false;   // no pause menu over the ending
        // every HUD canvas (blood, stamina, abilities, sunrise); the fades and toasts sort above 40 and stay
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay && c.sortingOrder < 40) c.enabled = false;
    }

    // ------------------------------------------------------------------ screen

    void BuildUI()
    {
        var root = new GameObject("EndingUI", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // the castle film, over the game and under the broadcast graphics and subtitles
        filmGroup = Group("Film", root.transform);
        filmGroup.alpha = 0f;

        // the broadcast
        news = Group("News", root.transform);
        var live = Box("Live", news.transform, new Color(0.75f, 0.06f, 0.06f), new Vector2(0f, 1f), new Vector2(60f, -60f), new Vector2(110f, 44f));
        Text("Text", live, "LIVE", 28f, Color.white, TextAlignmentOptions.Center);
        var tag = Box("Breaking", news.transform, new Color(0.75f, 0.06f, 0.06f), Vector2.zero, new Vector2(60f, 150f), new Vector2(300f, 50f));
        Text("Text", tag, "BREAKING NEWS", 28f, Color.white, TextAlignmentOptions.Center);
        var head = Box("Headline", news.transform, new Color(0.96f, 0.95f, 0.92f), Vector2.zero, new Vector2(60f, 80f), new Vector2(1100f, 70f));
        Text("Text", head, headline, 38f, new Color(0.08f, 0.08f, 0.1f), TextAlignmentOptions.MidlineLeft).margin = new Vector4(24f, 0f, 0f, 0f);
        var strip = Box("Ticker", news.transform, new Color(0.05f, 0.06f, 0.12f), Vector2.zero, Vector2.zero, new Vector2(0f, 44f));
        strip.anchorMax = new Vector2(1f, 0f);
        strip.gameObject.AddComponent<RectMask2D>();
        var tick = Text("Text", strip, tickerText + tickerText, 24f, new Color(0.95f, 0.9f, 0.7f), TextAlignmentOptions.MidlineLeft);
        tick.textWrappingMode = TextWrappingModes.NoWrap;
        tickerRect = tick.rectTransform;
        tickerRect.anchorMin = Vector2.zero; tickerRect.anchorMax = new Vector2(0f, 1f); tickerRect.pivot = new Vector2(0f, 0.5f);
        tickerRect.sizeDelta = new Vector2(tick.GetPreferredValues().x, 0f);
        subtitleText = Text("Subtitle", root.transform, "", 34f, Color.white, TextAlignmentOptions.Bottom);   // on its own: it stays over the castle film
        var sr = subtitleText.rectTransform;
        sr.anchorMin = new Vector2(0.15f, 0f); sr.anchorMax = new Vector2(0.85f, 0f);
        sr.offsetMin = new Vector2(0f, 230f); sr.offsetMax = new Vector2(0f, 360f);
        subtitleText.outlineWidth = 0.25f; subtitleText.outlineColor = Color.black; SubtitleBackdrop.Add(subtitleText);
        news.alpha = 0f;

        black = Group("Black", root.transform);
        var img = black.gameObject.AddComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;
        black.alpha = 0f;

        // title card and credits, on the black
        endCard = Group("EndCard", root.transform);
        Text("Title", endCard.transform, title, 110f, new Color(0.75f, 0.08f, 0.08f), TextAlignmentOptions.Center).characterSpacing = 18f;
        var sub = Text("Subtitle", endCard.transform, subtitle, 30f, new Color(0.9f, 0.86f, 0.78f), TextAlignmentOptions.Center);
        sub.rectTransform.offsetMin = new Vector2(0f, -200f); sub.rectTransform.offsetMax = new Vector2(0f, -200f);
        endCard.alpha = 0f;
        creditsGroup = Group("Credits", root.transform);
        creditsText = Text("Text", creditsGroup.transform, credits, 34f, new Color(0.92f, 0.88f, 0.8f), TextAlignmentOptions.Top);
        creditsRect = creditsText.rectTransform;
        creditsRect.anchorMin = creditsRect.anchorMax = new Vector2(0.5f, 0.5f);
        creditsRect.pivot = new Vector2(0.5f, 1f);
        creditsRect.sizeDelta = new Vector2(1400f, creditsText.GetPreferredValues(credits, 1400f, 0f).y + 40f);
        creditsRect.anchoredPosition = new Vector2(0f, -540f);
        creditsGroup.alpha = 0f;

        skipHint = Group("SkipHint", root.transform);
        var hint = Text("Text", skipHint.transform, "Hold to skip", 24f, new Color(1f, 1f, 1f, 0.7f), TextAlignmentOptions.BottomRight);
        hint.margin = new Vector4(0f, 0f, 40f, 60f);
        skipHint.alpha = 0f;
    }

    static CanvasGroup Group(string name, Transform parent)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var g = rt.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = g.interactable = false;
        return g;
    }

    static RectTransform Box(string name, Transform parent, Color color, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0f, anchor.y);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    static TMP_Text Text(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        return t;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }
}
