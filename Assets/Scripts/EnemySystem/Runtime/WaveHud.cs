using UnityEngine;
using UnityEngine.UI;

// Wave HUD: wave number and enemies left in the top-right corner, a banner for "Wave incoming..." and the
// countdown to the next wave, and the start button's prompt. Driven by WaveManager and WaveStartButton events.
// Placeholder visuals, built entirely in code like WeaponAttachmentMenu.
public class WaveHud : MonoBehaviour
{
    private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.8f);

    //Refs #=======================#
    public WaveManager waves;
    public WaveStartButton button;

    //Config (canvas units at 1920x1080) #=======#
    public float screenMargin = 16f;
    public int counterFontSize = 26;
    public int bannerFontSize = 44;
    public int promptFontSize = 24;
    public float bannerDuration = 3f;
    public float bannerFadeTime = 0.5f;
    public string incomingText = "Wave incoming...";
    public string promptText = "[E] Start waves";

    //Runtime #====================#
    private Canvas canvas;
    private Font font;
    private Text waveLabel;
    private Text enemiesLabel;
    private Text banner;
    private Text prompt;
    private float bannerHideTime;
    private float nextWaveTime = -1f;
    private int clearedWave;
    private int shownSeconds = -1;

    private void Awake()
    {
        if (waves == null) waves = GetComponentInParent<WaveManager>();
        if (button == null) button = GetComponentInChildren<WaveStartButton>();

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildCanvas();
    }

    private void OnEnable()
    {
        if (waves != null)
        {
            waves.OnWaveStarted += ShowWave;
            waves.OnEnemiesLeftChanged += ShowEnemiesLeft;
            waves.OnWaveCleared += ShowCooldown;
        }
        if (button != null) button.OnFocusChanged += ShowPrompt;
    }

    private void OnDisable()
    {
        if (waves != null)
        {
            waves.OnWaveStarted -= ShowWave;
            waves.OnEnemiesLeftChanged -= ShowEnemiesLeft;
            waves.OnWaveCleared -= ShowCooldown;
        }
        if (button != null) button.OnFocusChanged -= ShowPrompt;
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void Update()
    {
        if (nextWaveTime >= 0f)
        {
            ShowCountdown(Mathf.CeilToInt(nextWaveTime - Time.time));
            return;
        }

        if (!banner.gameObject.activeSelf) return;
        float remaining = bannerHideTime - Time.time;
        if (remaining <= 0f) banner.gameObject.SetActive(false);
        else SetAlpha(banner, Mathf.Clamp01(remaining / Mathf.Max(bannerFadeTime, 1e-3f)));
    }

    //Event handlers #=============#
    private void ShowWave(int wave, int enemies)
    {
        nextWaveTime = -1f;
        waveLabel.text = "WAVE " + wave;
        waveLabel.gameObject.SetActive(true);
        enemiesLabel.gameObject.SetActive(true);

        banner.text = incomingText;
        SetAlpha(banner, 1f);
        banner.gameObject.SetActive(true);
        bannerHideTime = Time.time + bannerDuration;
    }

    private void ShowEnemiesLeft(int count)
    {
        enemiesLabel.text = "Enemies left: " + count;
    }

    private void ShowCooldown(int wave, float seconds)
    {
        clearedWave = wave;
        nextWaveTime = Time.time + seconds;
        shownSeconds = -1;
        SetAlpha(banner, 1f);
        banner.gameObject.SetActive(true);
        ShowCountdown(Mathf.CeilToInt(seconds));
    }

    private void ShowCountdown(int seconds)
    {
        seconds = Mathf.Max(seconds, 0);
        if (seconds == shownSeconds) return;
        shownSeconds = seconds;
        banner.text = "Wave " + clearedWave + " cleared\nNext wave in " + seconds;
    }

    private void ShowPrompt(bool visible)
    {
        prompt.gameObject.SetActive(visible);
    }

    //UI construction #============#
    private void BuildCanvas()
    {
        var canvasObject = new GameObject("WaveHudCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        float lineHeight = counterFontSize * 1.3f;
        var topRight = new Vector2(1f, 1f);
        waveLabel = CreateText("Wave", topRight, new Vector2(-screenMargin, -screenMargin), counterFontSize, TextAnchor.UpperRight);
        enemiesLabel = CreateText("EnemiesLeft", topRight, new Vector2(-screenMargin, -screenMargin - lineHeight), counterFontSize, TextAnchor.UpperRight);
        banner = CreateText("Banner", new Vector2(0.5f, 1f), new Vector2(0f, -200f), bannerFontSize, TextAnchor.UpperCenter);
        prompt = CreateText("Prompt", new Vector2(0.5f, 0f), new Vector2(0f, 260f), promptFontSize, TextAnchor.LowerCenter);
        prompt.text = promptText;

        waveLabel.gameObject.SetActive(false);
        enemiesLabel.gameObject.SetActive(false);
        banner.gameObject.SetActive(false);
        prompt.gameObject.SetActive(false);
    }

    private Text CreateText(string objectName, Vector2 anchor, Vector2 position, int fontSize, TextAnchor alignment)
    {
        var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = Vector2.zero;

        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;

        Shadow shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = ShadowColor;
        shadow.effectDistance = new Vector2(2f, -2f);
        return text;
    }

    private static void SetAlpha(Text text, float alpha)
    {
        Color color = text.color;
        color.a = alpha;
        text.color = color;
    }
}
