using UnityEngine;
using UnityEngine.SceneManagement;

// "The story goes on" between the games of a region: when a game is cleared and the next game
// of the same region loads, the screen shows where the journey goes next and fades to black;
// the next game fades in from black with a chapter card (title, subtitle, one story line).
// Drawn with IMGUI on top of everything, so it is in the host's video too.
// Lives across scene loads (created on first use). Nothing here changes game rules.
[DefaultExecutionOrder(9000)]
public class StageChapter : MonoBehaviour
{
    private const float FadeOutTime = 0.8f;
    private const float FadeInTime = 0.9f;
    private const float CardTime = 4.2f;
    private const float FallbackHold = 1.0f;   // a scene that never calls Arrive
    private const float LoadTimeout = 4f;      // the load did not happen: show the game again

    private static StageChapter instance;

    private string caption = "";
    private float captionStart = -100f;
    private bool leaving;
    private float leaveAt;
    private float alpha;
    private float holdUntil = -100f;
    private float fadeInStart = -100f;
    private string cardTitle = "", cardSubtitle = "", cardStory = "";
    private float cardStart = -100f;

    private GameRunnerState remote;
    private float received;
    private Camera shotCamera;
    private float savedFov;

    public static void Capture(GameRunnerState state)
    {
        var c = instance;
        if (c != null)
        {
            state.fade = c.alpha;
            state.caption = c.caption;
            state.captionAge = Now - c.captionStart;
            state.cardAge = Now - c.cardStart;
            if (state.cardAge < CardTime && c.cardStart > 0f)
            {
                state.card = c.cardTitle;
                state.subtitle = c.cardSubtitle;
                state.story = c.cardStory;
            }
        }
        var cam = Camera.main;
        if (cam == null || !(cam.TryGetComponent<StageIntroCamera>(out var intro) && intro.IsPlaying ||
            c != null && c.leaving)) return;
        state.shot = true;
        state.eye = cam.transform.position;
        state.rotation = cam.transform.rotation;
        state.fov = cam.fieldOfView;
    }

    public static void Mirror(GameRunnerState state)
    {
        var c = Instance;
        c.remote = state;
        c.received = Now;
        c.alpha = state.fade;
        c.caption = state.caption;
        c.captionStart = Now - state.captionAge;
        c.cardTitle = state.card;
        c.cardSubtitle = state.subtitle;
        c.cardStory = state.story;
        c.cardStart = Now - state.cardAge;
    }

    private void LateUpdate()
    {
        if (remote == null || !remote.shot || Now - received > 0.5f)
        {
            if (shotCamera != null) shotCamera.fieldOfView = savedFov;
            shotCamera = null;
            return;
        }
        if (shotCamera == null)
        {
            shotCamera = Camera.main;
            if (shotCamera == null) return;
            savedFov = shotCamera.fieldOfView;
        }
        shotCamera.transform.SetPositionAndRotation(remote.eye, remote.rotation);
        shotCamera.fieldOfView = remote.fov;
    }

    private static float Now => Time.unscaledTime;

    private static StageChapter Instance
    {
        get
        {
            if (instance != null) return instance;
            var go = new GameObject("Stage Chapter (overlay)");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<StageChapter>();
            return instance;
        }
    }

    // True while the screen is (fading in from) black or the chapter card is on screen: a game
    // that shows something to remember (the crypt arrows) waits for this to end.
    public static bool Showing
    {
        get
        {
            if (instance == null) return false;
            StageChapter c = instance;
            bool card = c.cardStart > 0f && Now - c.cardStart < CardTime && !string.IsNullOrEmpty(c.cardTitle);
            return card || c.alpha > 0.01f;
        }
    }

    // The game was cleared and the next game of the region loads in secondsUntilLoad:
    // a caption about what comes next, then a fade to black just before the load.
    public static void Continue(string nextCaption, float secondsUntilLoad, bool playSound = true)
    {
        StageChapter c = Instance;
        c.caption = nextCaption ?? "";
        c.captionStart = Now;
        if (playSound) NaWaBaAudio.Play(NaWaBaSfx.ChapterOut);
        c.leaving = true;
        c.leaveAt = Now + Mathf.Max(0.2f, secondsUntilLoad);
        c.cardStart = -100f;
    }

    // Called by a stage when it starts: chapter card, and a fade in when the screen is black.
    public static void Arrive(string title, string subtitle, string story)
    {
        StageChapter c = Instance;
        c.leaving = false;
        c.caption = "";
        c.cardTitle = title ?? "";
        c.cardSubtitle = subtitle ?? "";
        c.cardStory = story ?? "";
        NaWaBaAudio.Play(NaWaBaSfx.ChapterIn);
        c.cardStart = Now + (c.alpha > 0.01f ? 0.35f : 0f);
        if (c.alpha > 0.01f)
        {
            c.holdUntil = Now + 0.35f;
            c.fadeInStart = c.holdUntil;
        }
    }

    // A short "back to the start" fade inside a game (a wrong answer in the vault).
    public static void Blink(float holdSeconds)
    {
        StageChapter c = Instance;
        c.alpha = 1f;
        c.leaving = false;
        c.holdUntil = Now + Mathf.Max(0f, holdSeconds);
        c.fadeInStart = c.holdUntil;
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (remote != null)
        {
            remote = null;
            cardTitle = "";
            alpha = 0f;
        }
        leaving = false;
        caption = "";
        // A stage that called Arrive in OnEnable has set the hold already.
        if (alpha > 0.01f && holdUntil < Now)
        {
            holdUntil = Now + FallbackHold;
            fadeInStart = holdUntil;
        }
    }

    private void Update()
    {
        if (remote != null)
        {
            if (Now - received < 1f) return;
            remote = null;
            caption = "";
            alpha = 0f;
        }
        if (leaving)
        {
            float k = (Now - (leaveAt - FadeOutTime)) / FadeOutTime;
            alpha = Mathf.Clamp01(k);
            if (Now > leaveAt + LoadTimeout)
            {
                // The next scene never came (load refused): let the game be seen again.
                leaving = false;
                caption = "";
                holdUntil = Now;
                fadeInStart = Now;
            }
            return;
        }
        if (alpha <= 0f) return;
        if (Now < holdUntil) { alpha = 1f; return; }
        alpha = 1f - Mathf.Clamp01((Now - fadeInStart) / FadeInTime);
    }

    private void OnGUI()
    {
        bool showCaption = !string.IsNullOrEmpty(caption);
        float cardAge = Now - cardStart;
        bool showCard = cardStart > 0f && cardAge >= 0f && cardAge < CardTime && !string.IsNullOrEmpty(cardTitle);
        if (alpha <= 0f && !showCaption && !showCard) return;
        NaWaBaGUI.Begin();
        GUI.depth = -1000;
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        Color old = GUI.color;

        if (alpha > 0f) NaWaBaGUI.Fill(new Rect(0, 0, w, h), new Color(0f, 0f, 0f, alpha));

        string shownCaption = Loc.T(caption);
        if (showCaption)
        {
            float a = Mathf.Clamp01((Now - captionStart) / 0.5f);
            GUI.color = new Color(1f, 1f, 1f, a);
            float width = Mathf.Min(w - 40f, Mathf.Max(560f, NaWaBaGUI.Measure(shownCaption, 22).x + 80f));
            var card = new Rect((w - width) / 2f, h - 190f, width, 104f);
            NaWaBaGUI.Panel(card);
            var tag = new Rect((w - 300f) / 2f, card.y - 22f, 300f, 44f);
            NaWaBaGUI.Panel(tag, UITone.Accent);
            NaWaBaGUI.Label(new Rect(tag.x, tag.y, tag.width, tag.height - NaWaBaUIArt.Depth), Loc.T("TO BE CONTINUED"), 15, Color.white);
            NaWaBaGUI.Label(new Rect(card.x + 24f, card.y + 30f, card.width - 48f, 60f), shownCaption, 22, NaWaBaUIArt.Text, TextAnchor.MiddleCenter, true, true, true);
        }

        if (showCard)
        {
            float a = Mathf.Clamp01(cardAge / 0.6f) * Mathf.Clamp01((CardTime - cardAge) / 0.8f);
            GUI.color = new Color(1f, 1f, 1f, a);
            float width = Mathf.Min(780f, w - 40f);
            var card = new Rect((w - width) / 2f, h * 0.2f + 30f, width, 150f);
            NaWaBaGUI.Panel(card);
            string title = Loc.T(cardTitle);
            float ribbonWidth = Mathf.Min(width - 40f, Mathf.Max(380f, NaWaBaGUI.Measure(title, 32).x + 110f));
            var ribbon = new Rect((w - ribbonWidth) / 2f, card.y - 36f, ribbonWidth, 72f);
            NaWaBaGUI.Panel(ribbon, UITone.Accent);
            NaWaBaGUI.Label(new Rect(ribbon.x, ribbon.y, ribbon.width, ribbon.height - NaWaBaUIArt.Depth), title, 32, Color.white);
            NaWaBaGUI.Label(new Rect(card.x, card.y + 44f, width, 32f), Loc.T(cardSubtitle), 21, NaWaBaUIArt.Gold);
            NaWaBaGUI.Label(new Rect(card.x + 24f, card.y + 80f, width - 48f, 56f), Loc.T(cardStory), 17, NaWaBaUIArt.SubText, TextAnchor.MiddleCenter, false, true, true);
        }
        GUI.color = old;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }
}
