using UnityEngine;

public sealed partial class TacticalShotTrainer
{
    private const string NicknameKey = "TacticalTrainer.Nickname";
    private const string WelcomeControlName = "WelcomeNickname";
    private const float WelcomeExitDuration = 0.5f;
    private bool welcomeDone, welcomeFocusRequested;
    private float welcomeStartedAt = -1f, welcomeExitAt = -1f, welcomeExitEase;
    private float panelSlideFraction;
    private string nickname = "";
    private GUIStyle welcomeTitleStyle, welcomeSubtitleStyle, welcomeInputStyle;
    private Texture2D welcomeShadeTexture;

    private string GreetingName() => string.IsNullOrEmpty(nickname) ? "球友" : nickname;

    public void FinishWelcome()
    {
        if (welcomeDone || welcomeExitAt >= 0f) return;
        nickname = string.IsNullOrWhiteSpace(nickname) ? "球友" : nickname.Trim();
        PlayerPrefs.SetString(NicknameKey, nickname);
        PlayerPrefs.Save();
        welcomeExitAt = Time.realtimeSinceStartup;
        GUIUtility.keyboardControl = 0;
    }

    // Returns true while the exit transition is still animating; completes the welcome once it lands.
    private bool UpdateWelcomeTiming()
    {
        welcomeExitEase = 0f;
        panelSlideFraction = 0f;
        if (welcomeExitAt < 0f) return false;
        float t = Mathf.Clamp01((Time.realtimeSinceStartup - welcomeExitAt) / WelcomeExitDuration);
        welcomeExitEase = EaseOutBezier(t);
        if (t >= 1f)
        {
            welcomeDone = true;
            ConfigureViewport();
            return false;
        }
        if (!reduceButtonMotion) panelSlideFraction = 1f - welcomeExitEase;
        return true;
    }

    private void PrepareWelcomeStyles()
    {
        if (welcomeTitleStyle != null) return;
        welcomeTitleStyle = new GUIStyle(bodyStyle) { fontSize = 54, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        welcomeTitleStyle.normal.textColor = Color.white;
        welcomeSubtitleStyle = new GUIStyle(bodyStyle) { fontSize = 17 };
        welcomeSubtitleStyle.normal.textColor = new Color(0.74f, 0.78f, 0.76f);
        welcomeInputStyle = new GUIStyle(GUI.skin.textField) {
            font = uiFont, fontSize = 17, alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(14, 14, 12, 12), border = new RectOffset(10, 10, 10, 10)
        };
        SetButtonBackgrounds(welcomeInputStyle,
            MakeButtonTexture(new Color(0.075f, 0.12f, 0.16f)),
            MakeButtonTexture(new Color(0.11f, 0.18f, 0.22f)),
            MakeButtonTexture(new Color(0.075f, 0.12f, 0.16f)),
            MakeButtonTexture(new Color(0.10f, 0.17f, 0.21f), new Color(0.91f, 0.65f, 0.29f)));
        welcomeInputStyle.normal.textColor = welcomeInputStyle.hover.textColor =
            welcomeInputStyle.focused.textColor = new Color(0.94f, 0.95f, 0.93f);
        welcomeShadeTexture = MakeWelcomeShade();
    }

    private Texture2D MakeWelcomeShade()
    {
        const int width = 2, height = 128;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {
            name = "Tactical welcome shade", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        uiTextures.Add(texture);
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = new Color(0.012f + 0.01f * v, 0.022f + 0.012f * v, 0.035f + 0.015f * v,
                    Mathf.Lerp(0.72f, 0.62f, v));
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private float FadeIn(float enter, float delay, float duration) =>
        EaseOutBezier(Mathf.Clamp01((enter - delay) / duration));

    private void DrawWelcome()
    {
        float enter = Time.realtimeSinceStartup - welcomeStartedAt;
        bool exiting = welcomeExitAt >= 0f;
        float alpha = 1f - welcomeExitEase;
        bool motion = !reduceButtonMotion;
        Color previous = GUI.color;

        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), welcomeShadeTexture, ScaleMode.StretchToFill, true);

        float lift = motion ? -34f * welcomeExitEase : 0f;
        float x = Mathf.Max(48f, Screen.width * 0.14f);
        float y = Mathf.Max(80f, Screen.height * 0.27f) + lift;
        DrawWelcomeTitle(x, y, enter, alpha, motion);

        float subtitleAlpha = FadeIn(enter, motion ? 0.7f : 0f, 0.5f) * alpha;
        if (subtitleAlpha > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, subtitleAlpha);
            GUI.Label(new Rect(x + 2f, y + 76f, Mathf.Max(300f, Screen.width - x - 60f), 30f),
                "双打 · 一拍一选 —— 看清来球，再做选择", welcomeSubtitleStyle);
        }

        float formAlpha = FadeIn(enter, motion ? 0.95f : 0.05f, 0.5f) * alpha;
        if (formAlpha > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, formAlpha);
            float formY = y + 128f;
            Rect inputRect = new Rect(x + 2f, formY, 260f, 50f);
            GUI.SetNextControlName(WelcomeControlName);
            string edited = GUI.TextField(inputRect, nickname, 12, welcomeInputStyle);
            if (edited != nickname) { nickname = edited; GUI.changed = true; }
            if (string.IsNullOrEmpty(nickname) && GUI.GetNameOfFocusedControl() != WelcomeControlName)
            {
                GUI.color = new Color(0.55f, 0.60f, 0.60f, formAlpha);
                GUI.Label(new Rect(inputRect.x + 14f, inputRect.y + 13f, inputRect.width - 28f, 24f), "怎么称呼你？", smallStyle);
                GUI.color = new Color(1f, 1f, 1f, formAlpha);
            }
            GUILayout.BeginArea(new Rect(inputRect.xMax + 12f, formY, 180f, 54f));
            if (Button("开始训练", 50f, primary: true)) FinishWelcome();
            GUILayout.EndArea();
            GUI.color = new Color(1f, 1f, 1f, FadeIn(enter, motion ? 1.25f : 0.1f, 0.5f) * alpha);
            GUI.Label(new Rect(x + 4f, formY + 62f, 320f, 24f), "昵称会记住，回车也可以开始", smallStyle);
        }
        GUI.color = previous;

        if (!welcomeFocusRequested && !exiting && Event.current.type == EventType.Repaint)
        {
            GUI.FocusControl(WelcomeControlName);
            welcomeFocusRequested = true;
        }
        if (!exiting && Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
        {
            FinishWelcome();
            Event.current.Use();
        }
    }

    private void DrawWelcomeTitle(float x, float y, float enter, float alpha, bool motion)
    {
        const string title = "来练球吧！";
        Color previous = GUI.color;
        float cursor = x;
        for (int i = 0; i < title.Length; i++)
        {
            string ch = title[i].ToString();
            Vector2 size = welcomeTitleStyle.CalcSize(new GUIContent(ch));
            float progress = FadeIn(enter, motion ? 0.15f + i * 0.09f : 0f, motion ? 0.55f : 0.4f);
            if (progress > 0f)
            {
                Color tint = ch == "！" ? new Color(0.98f, 0.72f, 0.35f) : Color.white;
                GUI.color = new Color(tint.r, tint.g, tint.b, progress * alpha);
                float rise = motion ? (1f - progress) * 24f : 0f;
                GUI.Label(new Rect(cursor, y + rise, size.x + 6f, 84f), ch, welcomeTitleStyle);
            }
            cursor += size.x;
        }
        GUI.color = previous;
    }
}
