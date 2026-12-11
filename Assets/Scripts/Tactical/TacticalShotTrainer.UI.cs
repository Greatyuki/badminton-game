using UnityEngine;
using Shot = DoublesSituationLesson.Shot;

public sealed partial class TacticalShotTrainer
{
    private int configurationStep;
    private bool awaitingDirection;
    private Shot pendingShot;
    private int pendingLesson, pendingOpponent;
    private string lastDecisionKey;
    private Texture2D mapDotTexture;
    private Vector3 plannedPosition;
    private bool hasPlannedPosition;
    private float decisionChangedAt;
    private bool panelCollapsed;
    private GUIStyle primaryButtonStyle, quietButtonStyle, badgeStyle;
    private Texture2D badgeTexture;
    [SerializeField, Tooltip("Use static button feedback instead of press motion.")]
    private bool reduceButtonMotion;
    private readonly System.Collections.Generic.Dictionary<string, ButtonFeedback> buttonFeedback =
        new System.Collections.Generic.Dictionary<string, ButtonFeedback>();
    private sealed class ButtonFeedback
    {
        public float Scale = 1f, From = 1f, Target = 1f, Started;
    }
    private Texture2D panelTexture;
    private string toastBadge, toastText;
    private BadgeLevel toastLevel;
    private float toastShownAt = -10f;
    private Stage toastTrackedStage = Stage.Incoming;
    private readonly System.Collections.Generic.List<BadgeLevel> rallyBadges =
        new System.Collections.Generic.List<BadgeLevel>();
    private int lastTimelineShot;
    private static readonly string[] LessonLabels = {
        "变线与下一拍", "发短球后的网前分工", "接杀后的防守转进攻", "跟进与轮转", "搭档失位后的补位"
    };
    private static readonly string[] LessonDescriptions = {
        "直线、斜线、中路，比一比谁的下一拍更难处理。",
        "发完短球，前场和后场各管哪里。",
        "防住杀球之后，怎样把回合拉回来。",
        "前后站位怎样随球轮转。",
        "搭档不到位时，你往哪边补。"
    };
    private const string LessonProgressKeyPrefix = "TacticalTrainer.Lesson.";
    private const string UnlockAllKey = "TacticalTrainer.UnlockAll";
    private DoublesSituationLesson.Situation[] cardPreviews;

    private static int LessonProgress(int index) =>
        PlayerPrefs.GetInt(LessonProgressKeyPrefix + index + ".BestShot", 0);

    // Duolingo-lite path: a lesson opens once the previous one saw at least two shots.
    private static bool UnlockAll
    {
        get => PlayerPrefs.GetInt(UnlockAllKey, 0) == 1;
        set { PlayerPrefs.SetInt(UnlockAllKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    private static bool LessonUnlocked(int index) =>
        UnlockAll || index == 0 || LessonProgress(index - 1) >= 2;

    private void RecordLessonProgress()
    {
        if (ShotNumber > LessonProgress(lessonIndex))
        {
            PlayerPrefs.SetInt(LessonProgressKeyPrefix + lessonIndex + ".BestShot", ShotNumber);
            PlayerPrefs.Save();
        }
    }

    // Aim Lab style task cards: name, one-line gist, court preview and progress marker.
    private void DrawLessonCards(ref System.Action action)
    {
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), welcomeShadeTexture, ScaleMode.StretchToFill, true);
        if (cardPreviews == null)
        {
            cardPreviews = new DoublesSituationLesson.Situation[LessonLabels.Length];
            for (int i = 0; i < cardPreviews.Length; i++)
                cardPreviews[i] = DoublesAnalysisLesson.GetOpening((DoublesAnalysisLesson.Lesson)i);
        }
        float margin = Mathf.Max(24f, Screen.width * 0.06f);
        GUI.Label(new Rect(margin, Screen.height * 0.10f, Screen.width - margin * 2f, 40f),
            "选一个情境开始练", titleStyle);
        GUI.Label(new Rect(margin, Screen.height * 0.10f + 34f, Screen.width - margin * 2f, 24f),
            GreetingName() + "，每张卡片都是一种双打局面", smallStyle);
        int columns = Screen.width >= 1500 ? 3 : 2;
        int count = LessonLabels.Length;
        int rows = (count + columns - 1) / columns;
        const float cardWidth = 300f, gap = 18f;
        float startX = Mathf.Max(margin, (Screen.width - (columns * cardWidth + (columns - 1) * gap)) * 0.5f);
        float startY = Screen.height * 0.10f + 76f;
        float cardHeight = Mathf.Clamp((Screen.height - startY - 34f - (rows - 1) * gap) / rows, 150f, 250f);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            bool unlocked = LessonUnlocked(i);
            Rect card = new Rect(startX + (i % columns) * (cardWidth + gap),
                startY + (i / columns) * (cardHeight + gap), cardWidth, cardHeight);
            bool hover = unlocked && card.Contains(Event.current.mousePosition);
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, !unlocked ? 0.45f : hover ? 1f : 0.82f);
            GUI.DrawTexture(card, panelTexture);
            if (hover) Fill(new Rect(card.x, card.y, card.width, 3f), new Color(0.91f, 0.65f, 0.29f));
            GUI.color = previous;
            GUI.Label(new Rect(card.x + 14f, card.y + 10f, card.width - 28f, 26f), LessonLabels[i], titleStyle);
            GUI.Label(new Rect(card.x + 14f, card.y + 38f, card.width - 28f, 36f), LessonDescriptions[i], smallStyle);
            DrawCardCourt(new Rect(card.x + 14f, card.y + 76f, card.width - 28f, cardHeight - 114f), cardPreviews[i]);
            int best = LessonProgress(i);
            previous = GUI.color;
            GUI.color = !unlocked ? new Color(0.55f, 0.58f, 0.60f)
                : best > 0 ? BadgeColor(BadgeLevel.Good) : new Color(0.72f, 0.76f, 0.74f);
            GUI.Label(new Rect(card.x + 14f, card.yMax - 30f, card.width - 28f, 22f),
                !unlocked ? "完成上一情境 2 拍后解锁" : best > 0 ? "✓ 练到第 " + best + " 拍" : "还没练过", smallStyle);
            GUI.color = previous;
            if (GUI.enabled && hover && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                action = () => {
                    pendingLesson = index;
                    LoadSituation(index);
                    configurationStep = 1;
                };
                Event.current.Use();
            }
        }
        float bottomY = startY + rows * (cardHeight + gap) + 4f;
        GUI.Label(new Rect(margin, bottomY, Screen.width - margin * 2f, 24f),
            "点击卡片后，再选对手偏好", smallStyle);
        GUILayout.BeginArea(new Rect(margin, bottomY + 26f, 340f, 62f));
        GUILayout.Label("自由练习模式：所有情境直接可选", smallStyle);
        if (Button(UnlockAll ? "已开启 · 点击关闭" : "已关闭 · 点击开启", 28f, quiet: true)) UnlockAll = !UnlockAll;
        GUILayout.EndArea();
    }

    // Static opening formation of a lesson, drawn with the same metre coordinates as the live map.
    private void DrawCardCourt(Rect available, DoublesSituationLesson.Situation situation)
    {
        Rect court = DrawCourtBase(available);
        MapDot(court, situation.OpponentAStart, new Color(1f, 0.40f, 0.36f), "A");
        MapDot(court, situation.OpponentBStart, new Color(1f, 0.68f, 0.30f), "B");
        MapDot(court, situation.PartnerStart, new Color(0.17f, 0.91f, 0.74f), "");
        MapDot(court, situation.PlayerStart, new Color(0.30f, 0.68f, 1f), "");
        MapDot(court, situation.Contact, Color.white, "");
    }

    private static readonly string[] OpponentLabels = { "爱杀球", "压网前", "爱吊球" };
    private static readonly string[] DirectionLabels = { "直线", "斜线", "中路" };

    private static float PanelWidth() => Mathf.Min(480f, Screen.width * 0.45f);

    private Rect PanelRect()
    {
        float width = PanelWidth();
        return new Rect(Screen.width - width + width * panelSlideFraction, 0f, width, Mathf.Max(100f, Screen.height));
    }

    private void PrepareStyles()
    {
        if (bodyStyle != null) return;
        if (uiFont == null) uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial" }, 18);
        bodyStyle = new GUIStyle(GUI.skin.label) { font = uiFont, fontSize = 15, wordWrap = true };
        bodyStyle.normal.textColor = new Color(0.93f, 0.94f, 0.93f);
        titleStyle = new GUIStyle(bodyStyle) { fontSize = 20, fontStyle = FontStyle.Bold };
        smallStyle = new GUIStyle(bodyStyle) { fontSize = 13 };
        smallStyle.normal.textColor = new Color(0.72f, 0.76f, 0.74f);
        buttonStyle = new GUIStyle(GUI.skin.button) {
            font = uiFont, fontSize = 15, wordWrap = true,
            padding = new RectOffset(12, 12, 10, 10),
            margin = new RectOffset(3, 3, 4, 4),
            alignment = TextAnchor.MiddleCenter,
            border = new RectOffset(10, 10, 10, 10)
        };
        Texture2D normal = MakeButtonTexture(new Color(0.075f, 0.12f, 0.16f));
        Texture2D hover = MakeButtonTexture(new Color(0.11f, 0.18f, 0.22f));
        Texture2D pressed = MakeButtonTexture(new Color(0.045f, 0.085f, 0.12f));
        Texture2D focused = MakeButtonTexture(new Color(0.10f, 0.17f, 0.21f), new Color(0.48f, 0.79f, 0.92f));
        panelTexture = MakePanelTexture();
        mapDotTexture = MakeMapDotTexture();
        SetButtonBackgrounds(buttonStyle, normal, hover, pressed, focused);
        buttonStyle.normal.textColor = new Color(0.9f, 0.93f, 0.9f);
        buttonStyle.hover.textColor = Color.white;
        buttonStyle.active.textColor = Color.white;
        primaryButtonStyle = new GUIStyle(buttonStyle) { fontStyle = FontStyle.Bold };
        SetButtonBackgrounds(primaryButtonStyle,
            MakeButtonTexture(new Color(0.91f, 0.65f, 0.29f)),
            MakeButtonTexture(new Color(1f, 0.75f, 0.38f)),
            MakeButtonTexture(new Color(0.78f, 0.52f, 0.21f)),
            MakeButtonTexture(new Color(0.91f, 0.65f, 0.29f), Color.white));
        SetButtonTextColors(primaryButtonStyle, new Color(0.08f, 0.065f, 0.04f));
        quietButtonStyle = new GUIStyle(buttonStyle) { fontSize = 13 };
        SetButtonBackgrounds(quietButtonStyle,
            MakeButtonTexture(new Color(0.04f, 0.065f, 0.095f)), hover, pressed, focused);
        SetButtonTextColors(quietButtonStyle, new Color(0.77f, 0.83f, 0.85f));
        badgeTexture = MakeButtonTexture(Color.white);
        badgeStyle = new GUIStyle(bodyStyle) {
            fontSize = 13, fontStyle = FontStyle.Bold, wordWrap = false, alignment = TextAnchor.MiddleCenter
        };
    }

    // Verdict badges read green when good, amber when acceptable and grey when weak;
    // grey stays neutral because "difficult" is an estimate, not a failure.
    private enum BadgeLevel { Good, Okay, Weak }

    private static Color BadgeColor(BadgeLevel level)
    {
        switch (level)
        {
            case BadgeLevel.Good: return new Color(0.40f, 0.90f, 0.48f);
            case BadgeLevel.Okay: return new Color(0.97f, 0.74f, 0.32f);
            default: return new Color(0.66f, 0.72f, 0.78f);
        }
    }

    private Rect BadgeRect(string text)
    {
        float width = badgeStyle.CalcSize(new GUIContent(text)).x + 22f;
        return GUILayoutUtility.GetRect(width, 26f, GUILayout.MinWidth(width));
    }

    private void DrawBadge(Rect rect, string text, BadgeLevel level)
    {
        Color accent = BadgeColor(level);
        float alpha = GUI.color.a;
        Color previous = GUI.color;
        GUI.color = new Color(accent.r, accent.g, accent.b, 0.20f * alpha);
        GUI.DrawTexture(rect, badgeTexture);
        Fill(new Rect(rect.x + 1f, rect.y + 4f, 3f, rect.height - 8f),
            new Color(accent.r, accent.g, accent.b, alpha));
        GUI.color = new Color(accent.r, accent.g, accent.b, alpha);
        GUI.Label(rect, text, badgeStyle);
        GUI.color = previous;
    }

    // The badge carries the verdict at a glance; the detail line keeps the why.
    private void VerdictBadge(string badge, BadgeLevel level, string detail)
    {
        DrawBadge(BadgeRect(badge), badge, level);
        if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, smallStyle);
    }

    private static BadgeLevel InterceptBadgeLevel(DoublesInterceptModel.PositionVerdict verdict)
    {
        switch (verdict)
        {
            case DoublesInterceptModel.PositionVerdict.Arrived: return BadgeLevel.Good;
            case DoublesInterceptModel.PositionVerdict.Reasonable: return BadgeLevel.Okay;
            default: return BadgeLevel.Weak;
        }
    }

    private BadgeLevel ShotBadgeLevel() =>
        ShotJudgementTitle.StartsWith("认可") ? BadgeLevel.Good :
        ShotJudgementTitle.StartsWith("可行") ? BadgeLevel.Okay : BadgeLevel.Weak;

    private string ShotBadgeText()
    {
        switch (ShotBadgeLevel())
        {
            case BadgeLevel.Good: return "认可";
            case BadgeLevel.Okay: return "可行";
            default: return "不建议";
        }
    }

    private static BadgeLevel HandlingBadgeLevel(DoublesAnalysisLesson.Handling handling)
    {
        switch (handling)
        {
            case DoublesAnalysisLesson.Handling.Active: return BadgeLevel.Good;
            case DoublesAnalysisLesson.Handling.Limited: return BadgeLevel.Okay;
            default: return BadgeLevel.Weak;
        }
    }

    private bool Button(string label, float height = 40f, bool primary = false, bool quiet = false) =>
        DrawButton(new GUIContent(label), primary ? primaryButtonStyle : quiet ? quietButtonStyle : buttonStyle,
            GUILayout.MinHeight(Mathf.Max(36f, height)), GUILayout.ExpandWidth(true));

    private static void SetButtonTextColors(GUIStyle style, Color color)
    {
        style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = color;
    }

    private bool DrawButton(GUIContent content, GUIStyle style, params GUILayoutOption[] options)
    {
        Rect rect = GUILayoutUtility.GetRect(content, style, options);
        int id = GUIUtility.GetControlID(FocusType.Keyboard, rect);
        Event evt = Event.current;
        bool inside = rect.Contains(evt.mousePosition);
        bool clicked = false;
        // Capture the pointer until release; a drag outside cancels without changing the hit area.
        switch (evt.GetTypeForControl(id))
        {
            case EventType.MouseDown:
                if (GUI.enabled && inside && evt.button == 0)
                {
                    GUIUtility.hotControl = id;
                    GUIUtility.keyboardControl = id;
                    evt.Use();
                }
                break;
            case EventType.MouseUp:
                if (GUIUtility.hotControl == id && evt.button == 0)
                {
                    GUIUtility.hotControl = 0;
                    clicked = GUI.enabled && inside;
                    evt.Use();
                }
                break;
            case EventType.KeyDown:
                if (GUI.enabled && GUIUtility.keyboardControl == id &&
                    (evt.keyCode == KeyCode.Space || evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                {
                    clicked = true;
                    evt.Use();
                }
                break;
        }
        if (clicked) GUI.changed = true;

        // Keep tooltip handling native, including inside the scroll view.
        if (!string.IsNullOrEmpty(content.tooltip)) GUI.Label(rect, new GUIContent("", content.tooltip), GUIStyle.none);
        string key = content.text + "|" + content.tooltip;
        if (!buttonFeedback.TryGetValue(key, out ButtonFeedback feedback))
        {
            feedback = new ButtonFeedback();
            buttonFeedback.Add(key, feedback);
        }
        bool held = GUI.enabled && GUIUtility.hotControl == id && inside;
        float target = held && !reduceButtonMotion ? 0.97f : 1f;
        float now = Time.realtimeSinceStartup;
        // Re-target from the current scale, so quick repeated presses never jump.
        if (target != feedback.Target)
        {
            feedback.From = feedback.Scale;
            feedback.Target = target;
            feedback.Started = now;
        }
        if (evt.type == EventType.Repaint)
        {
            float t = Mathf.Clamp01((now - feedback.Started) / 0.12f);
            float curve = EaseOutBezier(t);
            feedback.Scale = reduceButtonMotion || !GUI.enabled ? 1f : Mathf.Lerp(feedback.From, feedback.Target, curve);
            Matrix4x4 matrix = GUI.matrix;
            Color color = GUI.color;
            if (!GUI.enabled) GUI.color = color * new Color(1f, 1f, 1f, 0.75f);
            GUIUtility.ScaleAroundPivot(Vector2.one * feedback.Scale, rect.center);
            bool hover = GUI.enabled && inside && evt.pointerType == PointerType.Mouse &&
                (GUIUtility.hotControl == 0 || GUIUtility.hotControl == id);
            style.Draw(rect, content, hover, held, false, GUI.enabled && GUIUtility.keyboardControl == id);
            GUI.matrix = matrix;
            GUI.color = color;
        }
        return clicked;
    }

    // Cubic-bezier(0.23, 1, 0.32, 1), the shared design-engineering ease-out.
    private static float EaseOutBezier(float t)
    {
        t = Mathf.Clamp01(t);
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 12; i++)
        {
            float u = (lo + hi) * 0.5f, v = 1f - u;
            float x = 3f * v * v * u * 0.23f + 3f * v * u * u * 0.32f + u * u * u;
            if (x < t) lo = u; else hi = u;
        }
        return 1f - Mathf.Pow(1f - (lo + hi) * 0.5f, 3f);
    }

    private void SetButtonBackgrounds(GUIStyle style, Texture2D normal, Texture2D hover, Texture2D active, Texture2D focused)
    {
        style.normal.background = normal;
        style.hover.background = hover;
        style.active.background = active;
        style.focused.background = focused;
    }

    private Texture2D MakeButtonTexture(Color baseColor, Color? outline = null)
    {
        const int width = 64, height = 64;
        const float radius = 10f;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {
            name = "Tactical UI button", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        uiTextures.Add(texture);
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Vector2 q = new Vector2(Mathf.Abs(x + 0.5f - width * 0.5f) - (width * 0.5f - radius),
                Mathf.Abs(y + 0.5f - height * 0.5f) - (height * 0.5f - radius));
            float distance = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude +
                Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
            Color face = Color.Lerp(baseColor * 0.96f, baseColor, y / (float)(height - 1));
            Color edge = outline ?? Color.Lerp(baseColor, Color.white, 0.13f);
            Color color = Color.Lerp(face, edge, Mathf.Clamp01(distance + 1.5f));
            color.a = Mathf.Clamp01(0.5f - distance);
            pixels[y * width + x] = color;
        }

        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private Texture2D MakePanelTexture()
    {
        const int width = 32, height = 128;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) {
            name = "Tactical UI panel", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        uiTextures.Add(texture);
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float topLight = 0.012f * (1f - y / (float)(height - 1));
            float sideLight = 0.008f * (1f - x / (float)(width - 1));
            pixels[y * width + x] = new Color(0.025f + topLight + sideLight, 0.045f + topLight + sideLight,
                0.072f + topLight + sideLight, 0.96f);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnGUI()
    {
        if (!initialized || Situation == null || !Application.isPlaying) return;
        PrepareStyles();
        System.Action action = null;
        bool wasEnabled = GUI.enabled;
        if (!welcomeDone)
        {
            PrepareWelcomeStyles();
            bool exiting = UpdateWelcomeTiming();
            DrawWelcome();
            if (!welcomeDone)
            {
                if (!exiting) { GUI.enabled = wasEnabled; return; }
                // The panel slides in under the fading welcome overlay but stays inert until it lands.
                GUI.enabled = false;
            }
        }
        Rect panel = PanelRect();
        // A verdict fires a brief toast so first-person players see it without turning to the panel.
        if (CurrentStage != toastTrackedStage)
        {
            toastTrackedStage = CurrentStage;
            if (CurrentStage == Stage.Verdict)
            {
                ShowToast(ShotBadgeText(), ShotBadgeLevel(),
                    "取位" + DoublesInterceptModel.PositionVerdictName(InterceptVerdict));
                // One timeline entry per shot; retries of the same shot do not duplicate it.
                if (ShotNumber > lastTimelineShot)
                {
                    rallyBadges.Add(ShotBadgeLevel());
                    lastTimelineShot = ShotNumber;
                }
            }
            else if (CurrentStage == Stage.Feedback && AnalysisReport != null)
                ShowToast(AnalysisReport.Label, HandlingBadgeLevel(AnalysisReport.Level), Consequence);
        }
        string decisionKey = configurationStep + ":" + CurrentStage + ":" + awaitingDirection + ":" + EditingPartnerPosition + ":" + ShotNumber;
        if (decisionKey != lastDecisionKey)
        {
            scroll = Vector2.zero;
            GUIUtility.keyboardControl = 0;
            hasPlannedPosition = false;
            lastDecisionKey = decisionKey;
            decisionChangedAt = Time.realtimeSinceStartup;
        }
        if (configurationStep == 0)
        {
            // The lesson cards take the whole screen; the 3D view stays parked behind them.
            System.Action pick = null;
            DrawLessonCards(ref pick);
            DrawTooltip();
            DrawToast();
            GUI.enabled = wasEnabled;
            if (pick != null)
            {
                pick.Invoke();
                GUIUtility.keyboardControl = 0;
            }
            return;
        }
        if (panelCollapsed)
        {
            DrawCollapsedHud();
            DrawTooltip();
            DrawToast();
            GUI.enabled = wasEnabled;
            return;
        }
        if ((Event.current.type == EventType.MouseDown && !panel.Contains(Event.current.mousePosition)) ||
            (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape))
            GUIUtility.keyboardControl = 0;
        GUI.DrawTexture(panel, panelTexture, ScaleMode.StretchToFill, true);
        Fill(new Rect(panel.x, panel.y, 3f, panel.height), new Color(0.89f, 0.62f, 0.2f, 0.9f));
        GUILayout.BeginArea(new Rect(panel.x + 14f, panel.y + 14f, panel.width - 28f, panel.height - 28f));
        GUILayout.Label("双打 · 一拍一选", titleStyle);
        GUILayout.Label(configurationStep < 2 ? GreetingName() + "，先选情境，再进入回合" :
            DoublesAnalysisLesson.LessonName(SelectedLesson) + " · 第 " + ShotNumber + " 拍", smallStyle);
        DrawStepProgress();
        float previewHeight = Mathf.Clamp(Screen.height * 0.39f, 170f, 330f);
        DrawMiniMap(GUILayoutUtility.GetRect(80f, previewHeight, GUILayout.ExpandWidth(true)));
        GUILayout.Space(4f);
        if (Button("收起面板 `", 26f, quiet: true)) action = TogglePanelCollapsed;
        GUILayout.Space(6f);
        scroll = GUILayout.BeginScrollView(scroll);
        DrawAnalysisControls(ref action, wasEnabled);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.enabled = wasEnabled;
        DrawOrientationCue();
        DrawTooltip();
        DrawToast();
        if (action != null)
        {
            Stage previousStage = CurrentStage;
            bool previousDemo = IsMotionDemo;
            int previousConfiguration = configurationStep;
            action.Invoke();
            if (CurrentStage != previousStage || IsMotionDemo != previousDemo || configurationStep != previousConfiguration)
                GUIUtility.keyboardControl = 0;
        }
    }

    private void DrawStepProgress()
    {
        string[] steps = { "取位", "回球", "判断", "回位", "结果" };
        int current = configurationStep < 2 ? 0 : CurrentStage == Stage.Feedback || CurrentStage == Stage.RallyEnded ? 4
            : CurrentStage == Stage.Outgoing || CurrentStage == Stage.RecoveryChoice || CurrentStage == Stage.OpponentReturn ? 3
            : CurrentStage == Stage.Verdict ? 2
            : CurrentStage == Stage.ShotChoice ? 1 : 0;
        Rect row = GUILayoutUtility.GetRect(80f, 28f, GUILayout.ExpandWidth(true));
        for (int i = 0; i < steps.Length; i++)
        {
            float width = row.width / steps.Length;
            Rect item = new Rect(row.x + i * width, row.y, width - 5f, 24f);
            Fill(new Rect(item.x, item.yMax - 2f, item.width, 2f), i <= current
                ? new Color(0.91f, 0.65f, 0.29f) : new Color(0.15f, 0.20f, 0.24f));
            GUI.Label(item, (i < current ? "✓ " : "") + steps[i], i == current ? bodyStyle : smallStyle);
        }
        GUILayout.Space(6f);
    }

    private void SelectShotOption(int index)
    {
        if (configurationStep < 2 || CurrentStage != Stage.ShotChoice || paused || awaitingDirection ||
            index < 0 || index >= Situation.Options.Length) return;
        pendingShot = Situation.Options[index];
        if (DoublesAnalysisLesson.IsServe(SelectedLesson, ShotNumber)) ChooseShot(pendingShot);
        else awaitingDirection = true;
    }

    private void SelectShotDirection(int index)
    {
        if (!awaitingDirection || CurrentStage != Stage.ShotChoice || paused || index < 0 || index >= 3) return;
        SetDirection((DoublesAnalysisLesson.Direction)index);
        ChooseShot(pendingShot);
        // An infeasible shot keeps the same single question and its explanatory notice visible.
        if (CurrentStage != Stage.ShotChoice) awaitingDirection = false;
    }

    private void DrawAnalysisControls(ref System.Action action, bool wasEnabled)
    {
        if (configurationStep == 1)
        {
            GUILayout.Label("02 / 选择对手偏好", titleStyle);
            GUILayout.Label(LessonLabels[pendingLesson], smallStyle);
            for (int i = 0; i < OpponentLabels.Length; i++)
            {
                int index = i;
                if (Button(OpponentLabels[i])) action = () => {
                    pendingOpponent = index;
                    ConfigureLesson((DoublesAnalysisLesson.Lesson)pendingLesson, (DoublesAnalysisLesson.OpponentStyle)pendingOpponent);
                    configurationStep = 2;
                };
            }
            return;
        }

        GUI.enabled = wasEnabled && !IsPaused;
        switch (CurrentStage)
        {
            case Stage.Incoming:
                GUILayout.Label(flightMode == FlightMode.Preview ? "看来球预演" : "来球", titleStyle);
                GUILayout.Label(flightMode == FlightMode.Preview
                    ? "如果没人接，球会落到它停下的位置。看清落点后，选择你在哪里接球。"
                    : "球正飞向你选定的击球点。", bodyStyle);
                break;
            case Stage.Intercept:
                GUILayout.Label("01 / 你在哪里接球？", titleStyle);
                GUILayout.Label("点击二维球盘的己方半场选择接球位置，再确认。", bodyStyle);
                GUILayout.Label("也可用方向键微调，回车确认。", smallStyle);
                GUILayout.Label(InterceptReadout(), bodyStyle);
                if (Button("确认取位", 44f, primary: true)) action = () => {
                    ConfirmIntercept();
                    hasPlannedPosition = false;
                };
                if (!InterceptHintUsed && Button("提示最佳区域", quiet: true)) action = ShowInterceptHint;
                if (Button("重置本回合", quiet: true)) action = ResetRally;
                break;
            case Stage.ShotChoice:
                if (Intercept != null)
                {
                    VerdictBadge(DoublesInterceptModel.PositionVerdictName(InterceptVerdict),
                        InterceptBadgeLevel(InterceptVerdict), "取位 · " + InterceptSummary);
                    GUILayout.Space(8f);
                }
                GUILayout.Label(awaitingDirection ? "03 / 打向哪里？" : "02 / 这一拍打什么？", titleStyle);
                GUILayout.Label(awaitingDirection ? DoublesSituationLesson.ShotName(pendingShot) + " · 再决定打向哪里"
                    : "结合击球点高度与四人站位，选择一种球路。", smallStyle);
                if (awaitingDirection)
                {
                    for (int i = 0; i < DirectionLabels.Length; i++)
                    {
                        int index = i;
                        if (Button(DirectionLabels[i], 44f)) action = () => SelectShotDirection(index);
                    }
                }
                else
                {
                    for (int i = 0; i < Situation.Options.Length; i++)
                    {
                        int index = i;
                        if (Button(DoublesSituationLesson.ShotName(Situation.Options[i]), 44f))
                            action = () => SelectShotOption(index);
                    }
                }
                if (awaitingDirection && Button("重新选择球种", quiet: true)) action = () => awaitingDirection = false;
                if (!string.IsNullOrEmpty(notice)) GUILayout.Label(notice, smallStyle);
                break;
            case Stage.Verdict:
                GUILayout.Label("本拍判断", titleStyle);
                VerdictBadge(DoublesInterceptModel.PositionVerdictName(InterceptVerdict),
                    InterceptBadgeLevel(InterceptVerdict), "取位 · " + InterceptSummary);
                GUILayout.Space(8f);
                VerdictBadge(ShotBadgeText(), ShotBadgeLevel(), "回球 · " + ShotJudgement);
                GUILayout.Space(8f);
                if (Button("继续：看回球并回位", 44f, primary: true)) action = ContinueFromVerdict;
                if (Button("重新取位", quiet: true)) action = RetryIntercept;
                if (Button("重选球种", quiet: true)) action = EnterShotChoice;
                break;
            case Stage.Outgoing:
                GUILayout.Label("观察回球", titleStyle);
                GUILayout.Label("球到对方场区后，先安排你的回位。", bodyStyle);
                break;
            case Stage.RecoveryChoice:
                GUILayout.Label(EditingPartnerPosition ? "05 / 搭档站在哪里？" : "04 / 你回到哪里？", titleStyle);
                GUILayout.Label("点击二维球盘的己方半场，再确认这个位置。", bodyStyle);
                GUILayout.Label(EditingPartnerPosition ? "也可用 WASD 微调搭档" : "也可用方向键微调自己", smallStyle);
                if (Button(EditingPartnerPosition ? "确认搭档站位" : "确认我的站位", 44f, primary: true))
                    action = () => {
    
                        ConfirmRecovery();
                        hasPlannedPosition = false;
                    };
                break;
            case Stage.OpponentReturn:
                GUILayout.Label("观察对手回复", titleStyle);
                GUILayout.Label("双方站位已确定，先看完这一次回球。", bodyStyle);
                break;
            case Stage.Feedback:
            case Stage.RallyEnded:
                GUILayout.Label("06 / 本拍结果", titleStyle);
                if (AnalysisReport != null)
                    DrawBadge(BadgeRect(AnalysisReport.Label), AnalysisReport.Label,
                        HandlingBadgeLevel(AnalysisReport.Level));
                // Game Review style timeline: every judged shot of this rally in order.
                if (rallyBadges.Count >= 2)
                {
                    GUILayout.Space(4f);
                    GUILayout.Label("本回合时间线", smallStyle);
                    Rect timeline = GUILayoutUtility.GetRect(80f, 28f, GUILayout.ExpandWidth(true));
                    float badgeX = timeline.x;
                    for (int i = 0; i < rallyBadges.Count; i++)
                    {
                        string text = "第" + (i + 1) + "拍";
                        float badgeWidth = badgeStyle.CalcSize(new GUIContent(text)).x + 16f;
                        if (badgeX + badgeWidth > timeline.xMax) break;
                        DrawBadge(new Rect(badgeX, timeline.y, badgeWidth, 26f), text, rallyBadges[i]);
                        badgeX += badgeWidth + 6f;
                    }
                    GUILayout.Space(6f);
                }
                if (!string.IsNullOrEmpty(Consequence)) GUILayout.Label(Consequence, bodyStyle);
                if (!string.IsNullOrEmpty(Instruction)) GUILayout.Label(Instruction, smallStyle);
                GUILayout.Space(8f);
                if (Button("按示例触球，进入下一拍", 44f, primary: true)) action = ContinueExample;
                if (Button("重选这一拍的球路", quiet: true)) action = CompareChoice;
                if (Button("重选情境", quiet: true)) action = () => {
                    configurationStep = 0;
                    awaitingDirection = false;
                    paused = false;
                };
                break;
        }
        GUI.enabled = wasEnabled;
        if (IsPaused) GUILayout.Label("已暂停 · 按空格继续", smallStyle);
    }

    private void TogglePanelCollapsed()
    {
        panelCollapsed = !panelCollapsed;
        ConfigureViewport();
    }

    // Collapsed HUD: a slim strip with shot context and the latest verdict badge,
    // plus a small clickable map at the bottom right for placement.
    private void DrawCollapsedHud()
    {
        Fill(new Rect(0f, 0f, Screen.width, 44f), new Color(0.03f, 0.05f, 0.07f, 0.85f));
        GUI.Label(new Rect(14f, 10f, 320f, 26f),
            DoublesAnalysisLesson.LessonName(SelectedLesson) + " · 第 " + ShotNumber + " 拍", bodyStyle);
        if (!string.IsNullOrEmpty(toastBadge))
        {
            float badgeWidth = badgeStyle.CalcSize(new GUIContent(toastBadge)).x + 22f;
            DrawBadge(new Rect(344f, 9f, badgeWidth, 26f), toastBadge, toastLevel);
        }
        GUILayout.BeginArea(new Rect(Screen.width - 150f, 6f, 136f, 32f));
        if (Button("展开面板 `", 28f, quiet: true)) TogglePanelCollapsed();
        GUILayout.EndArea();
        float mapWidth = Mathf.Min(220f, Screen.width * 0.2f);
        float mapHeight = (mapWidth - 56f) * 13.4f / 6.1f + 28f;
        DrawMiniMap(new Rect(Screen.width - mapWidth - 12f, Screen.height - mapHeight - 12f, mapWidth, mapHeight));
    }

    private string InterceptReadout()
    {
        Vector3 feet = hasPlannedPosition ? plannedPosition : PlayerPosition;
        if (interceptPreview == null || interceptPreview.Feet != feet || interceptPreviewSource != Situation)
        {
            interceptPreview = DoublesInterceptModel.Resolve(Situation, feet);
            interceptPreviewSource = Situation;
        }
        string zone = DoublesInterceptModel.ZoneName(feet);
        if (!interceptPreview.Reachable) return zone + " · 接不到：" + DoublesInterceptModel.MissReasonText(interceptPreview.Miss);
        return zone + " · 预计击球点高 " + interceptPreview.Contact.y.ToString("0.0") + " 米"
            + (interceptPreview.InFront ? "，在身前" : "，在身后")
            + " · 到位余量 " + interceptPreview.Margin.ToString("0.0") + " 秒";
    }

    private void ApplyPlannedPosition()
    {
        if (!CanMove || paused) return;
        if (EditingPartnerPosition) MoveMarker("PARTNER", plannedPosition);
        else
        {
            Vector3 movement = plannedPosition - PlayerPosition;
            PlayerPosition = plannedPosition;
            MoveMarker("PLAYER", PlayerPosition);
            UpdateFootPoseForMovement(movement);
            movementPath.Add(PlayerPosition);
        }
    }
    private void DrawOrientationCue()
    {
        string cue = IsMotionDemo ? DemoPhase
            : CurrentStage == Stage.ShotChoice ? "触球高度 " + Situation.Contact.y.ToString("0.0") + " m"
            : "第 " + ShotNumber + " 拍";
        float width = Mathf.Max(50f, Mathf.Min(240f, view.pixelRect.width - 28f));
        Rect bounds = new Rect(12f, Screen.height - 42f, width, 30f);
        Fill(bounds, new Color(0.095f, 0.115f, 0.105f, 0.88f));
        GUI.Label(new Rect(bounds.x + 8f, bounds.y + 4f, bounds.width - 16f, 24f), cue, smallStyle);
    }

    private void ShowToast(string badge, BadgeLevel level, string text)
    {
        toastBadge = badge;
        toastLevel = level;
        toastText = text;
        toastShownAt = Time.realtimeSinceStartup;
    }

    // Badge plus one sentence near the top of the 3D view; holds briefly then fades.
    private void DrawToast()
    {
        float age = Time.realtimeSinceStartup - toastShownAt;
        const float hold = 1.8f, fade = 0.5f;
        if (string.IsNullOrEmpty(toastBadge) || age < 0f || age > hold + fade) return;
        float alpha = reduceButtonMotion
            ? (age <= hold ? 1f : 0f)
            : age <= 0.25f ? age / 0.25f : age <= hold ? 1f : 1f - (age - hold) / fade;
        if (alpha <= 0f) return;
        float textWidth = Mathf.Min(420f, bodyStyle.CalcSize(new GUIContent(toastText)).x);
        float textHeight = bodyStyle.CalcHeight(new GUIContent(toastText), textWidth);
        float badgeWidth = badgeStyle.CalcSize(new GUIContent(toastBadge)).x + 22f;
        float width = badgeWidth + 10f + textWidth + 28f;
        float height = Mathf.Max(44f, textHeight + 18f);
        float x = Mathf.Max(12f, (view.pixelRect.width - width) * 0.5f);
        Rect box = new Rect(x, 40f, width, height);
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(box, panelTexture);
        DrawBadge(new Rect(box.x + 12f, box.y + (height - 26f) * 0.5f, badgeWidth, 26f), toastBadge, toastLevel);
        GUI.Label(new Rect(box.x + 12f + badgeWidth + 10f, box.y + 9f, textWidth, textHeight), toastText, bodyStyle);
        GUI.color = previous;
    }

    private void DrawTooltip()
    {
        if (string.IsNullOrEmpty(GUI.tooltip)) return;
        float width = Mathf.Min(230f, Mathf.Max(60f, Screen.width - 16f));
        float height = smallStyle.CalcHeight(new GUIContent(GUI.tooltip), width - 16f) + 12f;
        Vector2 mouse = Event.current.mousePosition;
        Rect bounds = new Rect(Mathf.Clamp(mouse.x - width, 8f, Mathf.Max(8f, Screen.width - width - 8f)),
            Mathf.Clamp(mouse.y - height - 12f, 8f, Mathf.Max(8f, Screen.height - height - 8f)), width, height);
        Fill(bounds, new Color(0.06f, 0.07f, 0.06f, 0.98f));
        GUI.Label(new Rect(bounds.x + 8f, bounds.y + 6f, bounds.width - 16f, bounds.height - 12f), GUI.tooltip, smallStyle);
    }

    private static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    private Texture2D MakeMapDotTexture()
    {
        const int size = 32;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) {
            name = "Tactical 2D marker", hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        uiTextures.Add(texture);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            pixels[y * size + x] = new Color(1, 1, 1,
                Mathf.Clamp01(size * 0.5f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size * 0.5f)));
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static Vector2 MapPoint(Rect court, Vector3 position) =>
        new Vector2(court.x + (3.05f - position.z) / 6.1f * court.width,
            court.y + (6.7f - position.x) / 13.4f * court.height);

    private void MapLine(Rect court, Vector3 from, Vector3 to, Color color, float thickness = 1.5f)
    {
        Vector2 a = MapPoint(court, from), b = MapPoint(court, to);
        float half = thickness * 0.5f;
        // Keep drawing in the panel's coordinate system. Rotating GUI.matrix also
        // transforms IMGUI's parent clip and cuts off the far side of the court.
        if (Mathf.Abs(a.x - b.x) < 0.01f)
        {
            Fill(new Rect(a.x - half, Mathf.Min(a.y, b.y) - half,
                thickness, Mathf.Abs(b.y - a.y) + thickness), color);
            return;
        }
        if (Mathf.Abs(a.y - b.y) < 0.01f)
        {
            Fill(new Rect(Mathf.Min(a.x, b.x) - half, a.y - half,
                Mathf.Abs(b.x - a.x) + thickness, thickness), color);
            return;
        }
        // Flight and movement paths share the same untransformed clip. Overlap
        // small samples so diagonal routes remain continuous, including at edges.
        int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)) * 2f);
        for (int i = 0; i <= steps; i++)
        {
            Vector2 point = Vector2.Lerp(a, b, i / (float)steps);
            Fill(new Rect(point.x - half, point.y - half, thickness, thickness), color);
        }
    }

    private void MapDot(Rect court, Vector3 position, Color color, string label, bool active = false)
    {
        Vector2 point = MapPoint(court, position);
        Color previous = GUI.color;
        float radius = active ? 10f : 8f;
        if (active)
        {
            GUI.color = new Color(color.r, color.g, color.b, 0.25f);
            GUI.DrawTexture(new Rect(point.x - 15f, point.y - 15f, 30f, 30f), mapDotTexture);
        }
        GUI.color = color;
        GUI.DrawTexture(new Rect(point.x - radius, point.y - radius, radius * 2f, radius * 2f), mapDotTexture);
        GUI.color = previous;
        if (!string.IsNullOrEmpty(label))
        {
            Rect text = new Rect(Mathf.Clamp(point.x + 11f, court.x - 12f, court.xMax - 22f),
                Mathf.Clamp(point.y - 12f, court.y, court.yMax - 20f), 42f, 24f);
            GUI.Label(text, label, smallStyle);
        }
    }

    // Court background, lines and side labels shared by the live mini map and lesson card previews.
    private Rect DrawCourtBase(Rect available)
    {
        Fill(available, new Color(0.025f, 0.075f, 0.085f));
        float height = Mathf.Min(available.height - 28f, (available.width - 56f) * 13.4f / 6.1f);
        float width = height * 6.1f / 13.4f;
        Rect court = new Rect(available.center.x - width * 0.5f, available.y + 14f, width, height);
        Fill(court, new Color(0.055f, 0.23f, 0.19f));
        Fill(new Rect(court.x, court.center.y, court.width, court.height * 0.5f), new Color(0.065f, 0.28f, 0.23f));
        Color line = new Color(0.68f, 0.83f, 0.76f, 0.8f);
        MapLine(court, new Vector3(-6.7f, 0, -3.05f), new Vector3(-6.7f, 0, 3.05f), line);
        MapLine(court, new Vector3(6.7f, 0, -3.05f), new Vector3(6.7f, 0, 3.05f), line);
        foreach (float z in new[] { -3.05f, -2.59f, 2.59f, 3.05f })
            MapLine(court, new Vector3(-6.7f, 0, z), new Vector3(6.7f, 0, z), line, 1f);
        foreach (float x in new[] { -5.94f, -1.98f, 1.98f, 5.94f })
            MapLine(court, new Vector3(x, 0, -3.05f), new Vector3(x, 0, 3.05f), line, 1f);
        MapLine(court, new Vector3(-6.7f, 0, 0), new Vector3(-1.98f, 0, 0), line, 1f);
        MapLine(court, new Vector3(1.98f, 0, 0), new Vector3(6.7f, 0, 0), line, 1f);
        MapLine(court, new Vector3(0, 0, -3.2f), new Vector3(0, 0, 3.2f), new Color(0.96f, 0.85f, 0.61f), 2.5f);
        GUI.Label(new Rect(available.x + 8f, available.y + 4f, 48f, 22f), "对方", smallStyle);
        GUI.Label(new Rect(available.x + 8f, available.yMax - 25f, 48f, 22f), "己方", smallStyle);
        return court;
    }

    // Spotlight: players not involved in the current shot fade to a dim ghost.
    private static Color Dim(Color color, bool dim) =>
        dim ? new Color(color.r, color.g, color.b, 0.28f) : color;

    private void DrawMiniMap(Rect available)
    {
        Rect court = DrawCourtBase(available);

        bool intercepting = configurationStep >= 2 && CurrentStage == Stage.Intercept;
        // The 3x3 grid stays implicit: the best zone is revealed only by the hint or by the verdict.
        bool showZone = interceptSource != null && (Intercept != null
            ? CurrentStage == Stage.ShotChoice || CurrentStage == Stage.Verdict
            : intercepting && InterceptHintUsed);
        if (showZone)
            MapZone(court, DoublesInterceptModel.ZoneRect(DoublesInterceptModel.Reference(interceptSource).Feet),
                new Color(0.4f, 1f, 0.45f, 0.24f));
        if (intercepting)
        {
            MapFlightAnimated(court, Situation, DoublesInterceptModel.LandingT(Situation), new Color(1f, 1f, 1f, 0.55f), 0f);
            MapDot(court, DoublesInterceptModel.Position(Situation, DoublesInterceptModel.LandingT(Situation)), Color.white, "落点");
        }
        if (Response != null) MapAnimatedLine(court, Situation.Contact, Response.Landing, new Color(0.96f, 0.72f, 0.30f), 2f, 0.12f);
        if (SelectedReturn != null && (CurrentStage == Stage.OpponentReturn || CurrentStage == Stage.Feedback))
            MapAnimatedLine(court, SelectedReturn.Start, SelectedReturn.Contact, new Color(0.79f, 0.61f, 1f), 2f, 0.24f);
        bool dimYou = false, dimPartner = false, dimOpponents = false;
        switch (CurrentStage)
        {
            case Stage.Incoming: dimPartner = dimOpponents = true; break;
            case Stage.ShotChoice:
            case Stage.Verdict: dimOpponents = true; break;
            case Stage.OpponentReturn: dimYou = dimPartner = true; break;
        }
        MapDot(court, PlayerPosition, Dim(new Color(0.30f, 0.68f, 1f), dimYou), "你",
            (CurrentStage == Stage.RecoveryChoice && !EditingPartnerPosition) || intercepting);
        if (intercepting)
        {
            InterceptReadout();
            Vector3 feet = hasPlannedPosition ? plannedPosition : PlayerPosition;
            Color reach = interceptPreview.Reachable ? new Color(0.4f, 1f, 0.45f) : new Color(1f, 0.45f, 0.4f);
            MapLine(court, feet, interceptPreview.Contact, reach, 1.5f);
            MapDot(court, interceptPreview.Contact, reach, "击球点");
        }
        MapDot(court, PartnerPosition, Dim(new Color(0.17f, 0.91f, 0.74f), dimPartner), "搭档",
            CurrentStage == Stage.RecoveryChoice && EditingPartnerPosition);
        Transform a = markers.Find("OPPONENT A"), b = markers.Find("OPPONENT B");
        if (a != null) MapDot(court, a.localPosition, Dim(new Color(1f, 0.40f, 0.36f), dimOpponents), "A");
        if (b != null) MapDot(court, b.localPosition, Dim(new Color(1f, 0.68f, 0.30f), dimOpponents), "B");
        if (shuttle != null) MapDot(court, shuttle.localPosition, Color.white, "");
        if (hasPlannedPosition)
        {
            Vector3 from = EditingPartnerPosition ? PartnerPosition : PlayerPosition;
            MapLine(court, from, plannedPosition, new Color(1f, 0.82f, 0.45f), 2f);
            MapDot(court, plannedPosition, new Color(1f, 0.82f, 0.45f), "选点", true);
        }
        // The diagram uses the same metre coordinates as the lesson model. No 3D camera or texture readback.
        bool placing = CurrentStage == Stage.RecoveryChoice || intercepting;
        if (configurationStep >= 2 && placing && !paused &&
            Event.current.type == EventType.MouseDown && Event.current.button == 0 && court.Contains(Event.current.mousePosition))
        {
            Vector2 pointer = Event.current.mousePosition;
            float x = 6.7f - (pointer.y - court.y) / court.height * 13.4f;
            if (x <= -0.35f)
            {
                plannedPosition = new Vector3(Mathf.Clamp(x, -6.55f, -0.35f), Ground,
                    Mathf.Clamp(3.05f - (pointer.x - court.x) / court.width * 6.1f, -2.9f, 2.9f));
                hasPlannedPosition = true;
                GUIUtility.keyboardControl = 0;
                Event.current.Use();
            }
        }
    }

    // Rect Y is court Z.
    private void MapZone(Rect court, Rect zone, Color color)
    {
        Vector2 min = MapPoint(court, new Vector3(zone.xMin, 0f, zone.yMax));
        Vector2 max = MapPoint(court, new Vector3(zone.xMax, 0f, zone.yMin));
        Fill(Rect.MinMaxRect(min.x, min.y, max.x, max.y), color);
    }

    // KlipDraw style chained reveal: each route line grows in over 0.4 s, staggered by delay.
    private float LineReveal(float delay)
    {
        if (reduceButtonMotion) return 1f;
        return EaseOutBezier(Mathf.Clamp01((Time.realtimeSinceStartup - decisionChangedAt - delay) / 0.4f));
    }

    private void MapAnimatedLine(Rect court, Vector3 from, Vector3 to, Color color, float thickness, float delay)
    {
        float reveal = LineReveal(delay);
        if (reveal > 0f) MapLine(court, from, Vector3.Lerp(from, to, reveal), color, thickness);
    }

    private void MapFlight(Rect court, DoublesSituationLesson.Situation situation, float toT, Color color)
    {
        Vector3 previous = DoublesInterceptModel.Position(situation, 0f);
        for (int i = 1; i <= 24; i++)
        {
            Vector3 point = DoublesInterceptModel.Position(situation, toT * i / 24f);
            MapLine(court, previous, point, color, 1.5f);
            previous = point;
        }
    }

    private void MapFlightAnimated(Rect court, DoublesSituationLesson.Situation situation, float toT, Color color, float delay)
    {
        float reveal = LineReveal(delay);
        if (reveal > 0f) MapFlight(court, situation, toT * reveal, color);
    }

}



