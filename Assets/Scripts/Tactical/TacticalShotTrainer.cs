using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using Shot = DoublesSituationLesson.Shot;

/// <summary>First-person observation, intercept positioning, contextual shot choice, and recovery movement.</summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed partial class TacticalShotTrainer : MonoBehaviour
{
    public enum Stage { Incoming, Intercept, ShotChoice, Verdict, Outgoing, RecoveryChoice, OpponentReturn, RallyEnded, Feedback }
    public enum FootStance { Parallel, Staggered, FrontLunge, BackStep, SideStep, Recovery }
    private enum FlightMode { Preview, Replay }
    public Stage CurrentStage { get; private set; }
    public string Feedback { get; private set; } = "";
    public string ShotFeedback { get; private set; } = "";
    public bool HintUsed { get; private set; }
    public DoublesInterceptModel.Intercept Intercept { get; private set; }
    public DoublesInterceptModel.PositionVerdict InterceptVerdict { get; private set; }
    public string InterceptSummary { get; private set; } = "";
    public bool InterceptHintUsed { get; private set; }
    public bool ShotApproved { get; private set; }
    public string ShotJudgement { get; private set; } = "";
    public string ShotJudgementTitle { get; private set; } = "";
    public bool AwaitingVerdict => CurrentStage == Stage.Verdict;
    public Vector3 ChosenPosition { get; private set; }
    public Vector3 PlayerPosition { get; private set; }
    public Vector3 PartnerPosition { get; private set; }
    public Vector3 LeftFootPosition { get; private set; }
    public Vector3 RightFootPosition { get; private set; }
    public float LeftFootAngle { get; private set; }
    public float RightFootAngle { get; private set; }
    public FootStance PlayerStance { get; private set; }
    public DoublesSituationLesson.Situation Situation { get; private set; }
    public DoublesSituationLesson.Response Response { get; private set; }
    public DoublesRallyModel.Exchange Exchange { get; private set; }
    public DoublesRallyModel.PositionReport PositionReport { get; private set; }
    public int ShotNumber { get; private set; } = 1;
    public string Consequence { get; private set; } = "";
    public string Instruction { get; private set; } = "";
    public bool IsPaused => paused;
    public bool CanRecover => CurrentStage == Stage.Outgoing || CurrentStage == Stage.RecoveryChoice;
    public bool CanMove => (CurrentStage == Stage.RecoveryChoice || CurrentStage == Stage.Intercept) && !IsMotionDemo;
    // Recovery planning is deliberately split into two confirmations: player first, partner second.
    public bool EditingPartnerPosition { get; private set; }
    public bool CanIntercept => CurrentStage == Stage.Intercept;

    private const float Ground = DoublesRecoveryLesson.Floor;
    private const float FlightStep = 0.005f;
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Texture2D> uiTextures = new List<Texture2D>();
    private readonly List<Vector3> movementPath = new List<Vector3>();
    private readonly List<Renderer> playerRenderers = new List<Renderer>();
    private readonly List<bool> playerVisibility = new List<bool>();
    private readonly List<Renderer> labelRenderers = new List<Renderer>();
    private readonly Dictionary<string, Transform> standingMarkers = new Dictionary<string, Transform>();
    private Transform visuals, markers, shuttle;
    private LineRenderer recoveryLine, partnerLine, areaLine, dangerLine, returnLine, receiveLine, zoneLine, landingRing, hitRing;
    private Transform leftShoe, rightShoe;
    private ShuttleVisual shuttleVisual;
    private Vector3 hitPoint;
    private float hitTime = -10f;
    private DoublesRallyModel.ReturnRoute returnRoute;
    private DoublesSituationLesson.Situation interceptSource;
    private DoublesInterceptModel.Intercept interceptPreview;
    private DoublesSituationLesson.Situation interceptPreviewSource;
    private FlightMode flightMode;
    private float flightLimit;
    private int lessonIndex;
    private float elapsed, recoveryTime;
    private bool paused, initialized, lookAtBall = true;
    private Camera view;
    private Rect originalCameraRect;
    private Vector3 originalCameraPosition;
    private Quaternion originalCameraRotation;
    private float originalOrthoSize, originalFieldOfView, originalNearClip;
    private bool originalOrthographic;
    private int lastWidth, lastHeight;
    private TacticalRallyPreview oldPreview;
    private Transform oldPreviewRoot;
    private bool oldPreviewEnabled, oldRootActive;
    private Vector2 lookOffset;
    private string notice = "";
    private Font uiFont;
    private GUIStyle titleStyle, bodyStyle, smallStyle, buttonStyle;
    private Vector2 scroll;

    private void Start()
    {
        GetComponent<TacticalCourtSetup>()?.EnsureSetup();
        markers = transform.Find("Tactical Markers");
        view = Camera.main;
        if (markers == null || view == null)
        {
            Debug.LogError("第一视角训练需要 TacticalCourtSetup 和 Main Camera。", this);
            enabled = false;
            return;
        }
        originalCameraRect = view.rect;
        originalCameraPosition = view.transform.position;
        originalCameraRotation = view.transform.rotation;
        originalOrthoSize = view.orthographicSize;
        originalOrthographic = view.orthographic;
        originalFieldOfView = view.fieldOfView;
        originalNearClip = view.nearClipPlane;
        oldPreview = GetComponent<TacticalRallyPreview>();
        if (oldPreview != null) oldPreviewEnabled = oldPreview.enabled;
        oldPreviewRoot = transform.Find("Tactical Rally Preview");
        if (oldPreviewRoot != null) oldRootActive = oldPreviewRoot.gameObject.activeSelf;
        var ownMarker = markers.Find("PLAYER");
        if (ownMarker != null)
            foreach (Renderer renderer in ownMarker.GetComponentsInChildren<Renderer>(true))
            {
                playerRenderers.Add(renderer);
                playerVisibility.Add(renderer.enabled);
            }

        visuals = new GameObject("Recovery Training Visuals").transform;
        visuals.SetParent(transform, false);
        recoveryLine = MakeLine("Your recovery", new Color(0.2f, 0.65f, 1f), 0.045f);
        partnerLine = MakeLine("Partner rotation", new Color(0.15f, 1f, 0.78f), 0.035f);
        areaLine = MakeLine("Suggested area", new Color(0.4f, 1f, 0.3f), 0.045f);
        dangerLine = MakeLine("Next shot caution", new Color(1f, 0.25f, 0.2f), 0.04f);
        returnLine = MakeLine("Opponent return", new Color(0.85f, 0.55f, 1f), 0.035f);
        receiveLine = MakeLine("Receiving point", new Color(0.85f, 0.55f, 1f), 0.04f);
        zoneLine = MakeLine("Best intercept zone", new Color(0.4f, 1f, 0.3f), 0.05f);
        landingRing = MakeLine("Untouched landing", new Color(1f, 0.93f, 0.7f), 0.028f, glow: true);
        hitRing = MakeLine("Contact flash", new Color(1f, 0.97f, 0.9f), 0.03f, glow: true);
        shuttle = MakePrimitive("Shuttle", PrimitiveType.Sphere, Vector3.one * 0.12f, Color.white);
        shuttleVisual = shuttle.gameObject.AddComponent<ShuttleVisual>();
        shuttleVisual.Build();
        leftShoe = MakePrimitive("Left shoe", PrimitiveType.Cube, new Vector3(0.27f, 0.06f, 0.11f), new Color(0.82f, 0.9f, 1f));
        rightShoe = MakePrimitive("Right shoe", PrimitiveType.Cube, new Vector3(0.27f, 0.06f, 0.11f), new Color(0.82f, 0.9f, 1f));
        for (int i = 0; i < markers.childCount; i++)
        {
            Transform label = markers.GetChild(i).Find("Label");
            if (label != null) labelRenderers.AddRange(label.GetComponentsInChildren<Renderer>());
        }
        nickname = PlayerPrefs.GetString(NicknameKey, "");
        welcomeStartedAt = Time.realtimeSinceStartup;
        initialized = true;
        EnableTraining();
        LoadSituation(0);
    }

    private void OnEnable() { if (initialized) EnableTraining(); }

    private void EnableTraining()
    {
        if (oldPreview != null) oldPreview.enabled = false;
        if (oldPreviewRoot != null) oldPreviewRoot.gameObject.SetActive(false);
        foreach (Renderer renderer in playerRenderers) if (renderer != null) renderer.enabled = false;
        // The 2D map names every marker; the mirrored scene labels only distract in first person.
        foreach (Renderer renderer in labelRenderers) if (renderer != null) renderer.enabled = false;
        visuals.gameObject.SetActive(true);
        ConfigureViewport();
    }

    private void Update()
    {
        if (!initialized) return;
        UpdateEffects();
        if (Screen.width != lastWidth || Screen.height != lastHeight) ConfigureViewport();
        if (!welcomeDone)
        {
            // Animate the camera from full screen to the panel layout during the exit fade.
            if (welcomeExitAt >= 0f) ConfigureViewport();
            return;
        }
        // Setup is a sequence of choices, so the rally cannot run behind its cards.
        if (configurationStep < 2) return;
        if (Pressed(Keyboard.current?.backquoteKey)) { TogglePanelCollapsed(); return; }
        if (IsMotionDemo)
        {
            if (Pressed(Keyboard.current?.escapeKey)) CloseMotionDemo();
            else if (GUIUtility.keyboardControl == 0 && Pressed(Keyboard.current?.spaceKey)) ToggleMotionDemo();
            return;
        }
        if (Pressed(Keyboard.current?.rKey)) { ResetRally(); return; }
        if (Pressed(Keyboard.current?.nKey)) { NextSituation(); return; }
        if (GUIUtility.keyboardControl == 0 && Pressed(Keyboard.current?.spaceKey)) TogglePause();
        ReadLook();
        if (paused) return;
        if (CanMove)
        {
            var k = Keyboard.current;
            Vector2 direction = EditingPartnerPosition
                ? new Vector2((Held(k?.dKey) ? 1f : 0f) - (Held(k?.aKey) ? 1f : 0f),
                    (Held(k?.wKey) ? 1f : 0f) - (Held(k?.sKey) ? 1f : 0f))
                : new Vector2((Held(k?.rightArrowKey) ? 1f : 0f) - (Held(k?.leftArrowKey) ? 1f : 0f),
                    (Held(k?.upArrowKey) ? 1f : 0f) - (Held(k?.downArrowKey) ? 1f : 0f));
            bool precise = Held(k?.leftShiftKey) || Held(k?.rightShiftKey);
            if (EditingPartnerPosition)
                MovePartner(direction * (precise ? 0.25f : 1f), Time.deltaTime);
            else
                MoveRecovery(direction * (precise ? 0.25f : 1f), Time.deltaTime);
            recoveryTime += Time.deltaTime;
        }
        elapsed += Time.deltaTime;
        switch (CurrentStage)
        {
            case Stage.Incoming:
                // Preview shows where an untouched shuttle lands; replay flies to the player's contact.
                float seconds = Mathf.Min(elapsed, DoublesInterceptModel.TimeAt(Flight, flightLimit));
                float incomingT = FlightParameter(seconds);
                shuttle.localPosition = DoublesInterceptModel.Position(Flight, incomingT);
                if (incomingT >= flightLimit)
                {
                    if (flightMode == FlightMode.Replay)
                    {
                        // The replay ends where the player meets the shuttle.
                        Flash(shuttle.localPosition);
                        EnterShotChoice();
                    }
                    else if (Situation.IncomingDuration <= 0f) EnterShotChoice();
                    else EnterIntercept();
                }
                break;
            case Stage.ShotChoice:
                if (Pressed(Keyboard.current?.digit1Key) || Pressed(Keyboard.current?.numpad1Key)) ChooseOption(0);
                else if (Pressed(Keyboard.current?.digit2Key) || Pressed(Keyboard.current?.numpad2Key)) ChooseOption(1);
                else if (Pressed(Keyboard.current?.digit3Key) || Pressed(Keyboard.current?.numpad3Key)) ChooseOption(2);
                break;
            case Stage.Outgoing:
                float t = Mathf.Clamp01(elapsed / Exchange.TimeToOpponent);
                float flightT = t * Exchange.OutgoingFraction;
                shuttle.localPosition = DoublesRecoveryLesson.Arc(Situation.Contact, Response.Landing, Response.ArcLift, flightT);
                MoveMarker("PARTNER", Vector3.Lerp(Situation.PartnerStart, Response.Partner, t));
                MoveMarker("OPPONENT A", Vector3.Lerp(Situation.OpponentAStart, Response.OpponentA, t));
                MoveMarker("OPPONENT B", Vector3.Lerp(Situation.OpponentBStart, Response.OpponentB, t));
                if (t >= 1f) { CurrentStage = Stage.RecoveryChoice; lookAtBall = false; lookOffset = new Vector2(0f, 12f); }
                break;
            case Stage.OpponentReturn:
                UpdateOpponentReturn();
                break;
            case Stage.RecoveryChoice:
                if (GUIUtility.keyboardControl == 0 &&
                    (Pressed(Keyboard.current?.enterKey) || Pressed(Keyboard.current?.numpadEnterKey))) ConfirmRecovery();
                break;
            case Stage.Intercept:
                if (GUIUtility.keyboardControl == 0 &&
                    (Pressed(Keyboard.current?.enterKey) || Pressed(Keyboard.current?.numpadEnterKey))) ConfirmIntercept();
                break;
        }
    }

    // After an intercept the situation is replaced by the derived one, so the
    // replay must keep flying the original flight.
    private DoublesSituationLesson.Situation Flight => flightMode == FlightMode.Replay ? interceptSource : Situation;

    private float FlightParameter(float seconds)
    {
        for (int i = 0; ; i++)
        {
            float t = i * FlightStep;
            if (t >= flightLimit || DoublesInterceptModel.TimeAt(Flight, t) >= seconds) return Mathf.Min(t, flightLimit);
        }
    }

    private void LateUpdate() { if (initialized) UpdateView(); }
    private static bool Pressed(KeyControl key) => key != null && key.wasPressedThisFrame;
    private static bool Held(KeyControl key) => key != null && key.isPressed;
    public void TogglePause()
    {
        if (IsMotionDemo) ToggleMotionDemo();
        else paused = !paused;
    }

    private void ChooseOption(int index)
    {
        if (awaitingDirection) SelectShotDirection(index);
        else SelectShotOption(index);
    }

    public void ChooseShot(Shot shot)
    {
        if (!initialized || paused || IsMotionDemo || CurrentStage != Stage.ShotChoice) return;
        if (System.Array.IndexOf(Situation.Options, shot) < 0) return;
        bool serve = DoublesAnalysisLesson.IsServe(SelectedLesson, ShotNumber);
        Response = DoublesAnalysisLesson.Evaluate(Situation, shot, SelectedDirection, serve);
        ShotFeedback = Response.Verdict + "\n" + Response.ShotReason;
        if (!Response.Feasible) { notice = ShotFeedback; return; }
        Exchange = DoublesAnalysisLesson.BuildExchange(Situation, Response, PlayerPosition, SelectedLesson, serve);
        Response.Partner = Exchange.PartnerPosition;
        if (Exchange.OpponentIsA)
        {
            Response.OpponentA = Exchange.OpponentPosition;
            Response.OpponentB = Situation.OpponentBStart;
        }
        else
        {
            Response.OpponentB = Exchange.OpponentPosition;
            Response.OpponentA = Situation.OpponentAStart;
        }
        PositionReport = null;
        AnalysisReport = null;
        returnRoute = null;
        Consequence = Exchange.Consequence;
        Instruction = Exchange.Instruction;
        returnLine.enabled = receiveLine.enabled = areaLine.enabled = dangerLine.enabled = recoveryLine.enabled = false;
        movementPath.Clear();
        movementPath.Add(PlayerPosition);
        notice = "";
        elapsed = recoveryTime = 0f;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
        if (Intercept == null)
        {
            // A serve has no intercept to judge.
            StartOutgoing();
            return;
        }
        var contactClass = DoublesInterceptModel.Classify(Intercept);
        int rank = DoublesInterceptModel.Rank(contactClass, shot);
        ShotApproved = rank == 0;
        ShotJudgementTitle = rank == 0 ? "认可" : rank == 1 ? "可行，但有更好选择" : "不建议";
        ShotJudgement = rank == 0 ? Response.Verdict + "。" + Response.ShotReason
            : (rank == 1 ? "你的选择可行。" : "这个选择风险较高。") + DoublesInterceptModel.ShotAdvice(contactClass, shot);
        CurrentStage = Stage.Verdict;
    }

    public void ContinueFromVerdict()
    {
        if (!initialized || paused || IsMotionDemo || CurrentStage != Stage.Verdict || Exchange == null) return;
        StartOutgoing();
    }

    private void StartOutgoing()
    {
        elapsed = recoveryTime = 0f;
        CurrentStage = Stage.Outgoing;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
        Flash(Situation.Contact);
    }

    private void EnterIntercept()
    {
        interceptSource = Situation;
        Intercept = null;
        interceptPreview = null;
        interceptPreviewSource = null;
        InterceptSummary = "";
        InterceptHintUsed = false;
        zoneLine.enabled = false;
        CurrentStage = Stage.Intercept;
        elapsed = 0f;
        scroll = Vector2.zero;
        // The eyes stay on the court while the shuttle rests on its untouched landing spot.
        lookAtBall = false;
        lookOffset = new Vector2(0f, 12f);
        shuttle.localPosition = DoublesInterceptModel.Position(Situation, DoublesInterceptModel.LandingT(Situation));
        UpdateView();
    }

    public void ConfirmIntercept()
    {
        if (!initialized || paused || IsMotionDemo || CurrentStage != Stage.Intercept) return;
        if (hasPlannedPosition) { ApplyPlannedPosition(); hasPlannedPosition = false; }
        DoublesInterceptModel.Intercept actual = DoublesInterceptModel.Resolve(Situation, PlayerPosition);
        if (!actual.Reachable)
        {
            // The verdict needs the situation before it is replaced by the derived one.
            InterceptSummary = DoublesInterceptModel.PositionSummary(Situation, actual);
            InterceptVerdict = DoublesInterceptModel.PositionVerdict.Unreachable;
            notice = "接不到球，请重新取位。" + InterceptSummary;
            return;
        }
        InterceptVerdict = DoublesInterceptModel.JudgePosition(Situation, actual);
        InterceptSummary = DoublesInterceptModel.PositionSummary(Situation, actual);
        Intercept = actual;
        Situation = DoublesInterceptModel.Derive(Situation, actual);
        UpdateFootPoseForContact(actual.Contact);
        zoneLine.enabled = false;
        notice = "";
        // Replay the flight up to the contact the player earned.
        flightMode = FlightMode.Replay;
        flightLimit = actual.Parameter;
        elapsed = 0f;
        CurrentStage = Stage.Incoming;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
        shuttle.localPosition = Situation.IncomingStart;
        UpdateView();
    }

    public void ShowInterceptHint()
    {
        if (!initialized || !CanIntercept || paused) return;
        InterceptHintUsed = true;
        DoublesInterceptModel.Intercept reference = DoublesInterceptModel.Reference(Situation);
        DrawRect(zoneLine, DoublesInterceptModel.ZoneRect(reference.Feet));
    }

    public void RetryIntercept()
    {
        if (!initialized || IsMotionDemo || interceptSource == null
            || CurrentStage != Stage.ShotChoice && CurrentStage != Stage.Verdict) return;
        Situation = interceptSource;
        Intercept = null;
        InterceptSummary = "";
        ShotJudgement = "";
        Response = null;
        Exchange = null;
        returnRoute = null;
        notice = "";
        SetPlayerStart();
        shuttle.localPosition = DoublesInterceptModel.Position(Situation, DoublesInterceptModel.LandingT(Situation));
        EnterIntercept();
    }

    // W/S advance/retreat relative to the net; A/D move across the court.
    public void MoveRecovery(Vector2 direction, float seconds)
    {
        if (!initialized || paused || !CanMove || EditingPartnerPosition || direction.sqrMagnitude == 0f || seconds <= 0f) return;
        if (hasPlannedPosition) { ApplyPlannedPosition(); hasPlannedPosition = false; }
        direction = Vector2.ClampMagnitude(direction, 1f);
        Vector3 next = PlayerPosition + new Vector3(direction.y, 0f, -direction.x) * (DoublesRallyModel.MoveSpeed * Mathf.Min(seconds, 0.25f));
        next.x = Mathf.Clamp(next.x, -6.55f, -0.35f);
        next.z = Mathf.Clamp(next.z, -2.9f, 2.9f);
        next.y = Ground;
        PlayerPosition = next;
        Vector3 movement = new Vector3(direction.y, 0f, -direction.x);
        UpdateFootPoseForMovement(movement);
        MoveMarker("PLAYER", next);
        if (Vector3.Distance(movementPath[movementPath.Count - 1], next) >= 0.08f) movementPath.Add(next);
    }

    // During the second planning step, WASD moves the partner independently.
    public void MovePartner(Vector2 direction, float seconds)
    {
        if (!initialized || paused || !CanMove || !EditingPartnerPosition || direction.sqrMagnitude == 0f || seconds <= 0f) return;
        if (hasPlannedPosition) { ApplyPlannedPosition(); hasPlannedPosition = false; }
        direction = Vector2.ClampMagnitude(direction, 1f);
        Vector3 next = PartnerPosition + new Vector3(direction.y, 0f, -direction.x)
            * (DoublesRallyModel.MoveSpeed * Mathf.Min(seconds, 0.25f));
        next.x = Mathf.Clamp(next.x, -6.55f, -0.35f);
        next.z = Mathf.Clamp(next.z, -2.9f, 2.9f);
        next.y = Ground;
        MoveMarker("PARTNER", next);
    }

    public bool ConfirmRecovery()
    {
        if (!initialized || paused || IsMotionDemo || CurrentStage != Stage.RecoveryChoice) return false;
        if (hasPlannedPosition) { ApplyPlannedPosition(); hasPlannedPosition = false; }
        if (!EditingPartnerPosition)
        {
            EditingPartnerPosition = true;
            Consequence = "你的站位已锁定，可以继续调整搭档的覆盖位置。";
            Instruction = "用 WASD 调整搭档；确认两人的间距和中路覆盖后再次确认。";
            return false;
        }
        ChosenPosition = PlayerPosition;
        Exchange.PartnerPosition = PartnerPosition;
        Response.Partner = PartnerPosition;
        returnRoute = DoublesAnalysisLesson.SelectReturn(Exchange, SelectedOpponent, branchSeed);
        AnalysisReport = DoublesAnalysisLesson.Assess(Exchange, returnRoute, PlayerPosition);
        RecordLessonProgress();
        UpdateFootPoseForContact(returnRoute.Contact);
        Consequence = AnalysisReport.Consequence;
        Instruction = AnalysisReport.Instruction;
        Feedback = Consequence + "\n" + Instruction;
        movementPath.Add(PlayerPosition);
        recoveryLine.positionCount = movementPath.Count;
        recoveryLine.SetPositions(movementPath.ToArray());
        recoveryLine.enabled = true;
        if (HintUsed) RevealAreas();
        Flash(returnRoute.Start);
        shuttle.localPosition = returnRoute.Start;
        DrawReturnRoute();
        elapsed = 0f;
        CurrentStage = Stage.OpponentReturn;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
        return true;
    }

    public void ShowHint()
    {
        if (!initialized || !CanRecover || paused) return;
        HintUsed = true;
        RevealAreas();
    }

    private void RevealAreas()
    {
        DrawCircle(areaLine, Exchange.RecommendedPosition, 0.8f);
        dangerLine.enabled = false;
        partnerLine.positionCount = 2;
        partnerLine.SetPositions(new[] { Situation.PartnerStart, Response.Partner });
        partnerLine.enabled = true;
    }

    public void RetryRecovery()
    {
        if (!initialized || IsMotionDemo || CurrentStage != Stage.Feedback || Exchange == null) return;
        SaveComparison();
        CurrentStage = Stage.RecoveryChoice;
        EditingPartnerPosition = false;
        Feedback = notice = "";
        paused = HintUsed = false;
        ChosenPosition = Vector3.zero;
        recoveryTime = 0f;
        SetPlayerStart();
        MoveMarker("PARTNER", Exchange.PartnerPosition);
        Consequence = Exchange.Consequence;
        Instruction = Exchange.Instruction;
        PositionReport = null;
        AnalysisReport = null;
        returnRoute = null;
        shuttle.localPosition = Exchange.OpponentContact;
        areaLine.enabled = dangerLine.enabled = recoveryLine.enabled = partnerLine.enabled = returnLine.enabled = receiveLine.enabled = zoneLine.enabled = false;
        scroll = Vector2.zero;
        lookAtBall = false;
        lookOffset = new Vector2(0f, 12f);
        UpdateView();
    }

    public void LoadSituation(int index)
    {
        if (!initialized) return;
        lessonIndex = ((index % 5) + 5) % 5;
        SelectedLesson = (DoublesAnalysisLesson.Lesson)lessonIndex;
        ResetRally();
    }

    public void NextSituation() { if (Situation != null) LoadSituation((lessonIndex + 1) % 5); }

    public void ResetRally()
    {
        if (!initialized) return;
        awaitingDirection = false;
        hasPlannedPosition = false;
        CloseMotionDemo();
        Situation = DoublesAnalysisLesson.GetOpening(SelectedLesson);
        ShotNumber = 1;
        branchSeed = 1709 + lessonIndex * 97;
        checkpoint = null;
        CompareSummary = "";
        SelectedDirection = DoublesAnalysisLesson.Direction.Straight;
        elapsed = recoveryTime = 0f;
        paused = HintUsed = false;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        Response = null;
        Exchange = null;
        PositionReport = null;
        AnalysisReport = null;
        returnRoute = null;
        ChosenPosition = Vector3.zero;
        EditingPartnerPosition = false;
        Intercept = null;
        interceptSource = null;
        interceptPreview = null;
        interceptPreviewSource = null;
        InterceptSummary = "";
        ShotJudgement = "";
        flightMode = FlightMode.Preview;
        flightLimit = Situation.IncomingDuration > 0f ? DoublesInterceptModel.LandingT(Situation) : 1f;
        Feedback = ShotFeedback = notice = "";
        Consequence = Instruction = "";
        rallyBadges.Clear();
        lastTimelineShot = 0;
        CurrentStage = Stage.Incoming;
        SetPlayerStart();
        MoveMarker("PARTNER", Situation.PartnerStart);
        MoveMarker("OPPONENT A", Situation.OpponentAStart);
        MoveMarker("OPPONENT B", Situation.OpponentBStart);
        recoveryLine.enabled = partnerLine.enabled = areaLine.enabled = dangerLine.enabled = returnLine.enabled = receiveLine.enabled = zoneLine.enabled = false;
        shuttle.localPosition = Situation.IncomingStart;
        Flash(Situation.IncomingStart);
        scroll = Vector2.zero;
        if (Situation.IncomingDuration <= 0f) EnterShotChoice();
        UpdateView();
    }

    private void SetPlayerStart()
    {
        PlayerPosition = Situation.PlayerStart;
        FootStance ready = SelectedLesson == DoublesAnalysisLesson.Lesson.ServeNet
            || SelectedLesson == DoublesAnalysisLesson.Lesson.Rotation
            ? FootStance.Staggered : FootStance.Parallel;
        SetFootPose(ready, Situation.Contact - PlayerPosition);
        MoveMarker("PLAYER", PlayerPosition);
        movementPath.Clear();
        movementPath.Add(PlayerPosition);
    }

    private void UpdateFootPoseForMovement(Vector3 movement)
    {
        if (movement.sqrMagnitude < 0.0001f) return;
        if (Mathf.Abs(movement.x) > Mathf.Abs(movement.z))
            SetFootPose(movement.x >= 0f ? FootStance.FrontLunge : FootStance.BackStep, movement);
        else
            SetFootPose(FootStance.SideStep, movement);
    }

    private void UpdateFootPoseForContact(Vector3 contact)
    {
        Vector3 toContact = contact - PlayerPosition;
        if (Mathf.Abs(toContact.x) > Mathf.Abs(toContact.z) * 1.15f)
            SetFootPose(toContact.x >= 0f ? FootStance.FrontLunge : FootStance.BackStep, toContact);
        else
            SetFootPose(FootStance.SideStep, toContact);
    }

    private void SetFootPose(FootStance stance, Vector3 direction)
    {
        Vector3 forward = direction;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.right;
        forward.Normalize();
        Vector3 lateral = new Vector3(-forward.z, 0f, forward.x);
        Vector3 center = PlayerPosition;
        float lateralGap = stance == FootStance.SideStep ? 0.24f : 0.18f;
        Vector3 leftOffset = lateral * lateralGap;
        Vector3 rightOffset = -lateral * lateralGap;
        switch (stance)
        {
            case FootStance.Staggered:
                leftOffset += forward * 0.12f;
                rightOffset -= forward * 0.12f;
                break;
            case FootStance.FrontLunge:
                leftOffset += forward * 0.30f;
                rightOffset -= forward * 0.12f;
                break;
            case FootStance.BackStep:
                leftOffset -= forward * 0.26f;
                rightOffset += forward * 0.12f;
                break;
            case FootStance.SideStep:
                leftOffset += lateral * 0.16f;
                rightOffset -= lateral * 0.08f;
                break;
            case FootStance.Recovery:
                leftOffset += forward * 0.05f;
                rightOffset -= forward * 0.05f;
                break;
        }
        Vector3 leftFoot = center + leftOffset;
        Vector3 rightFoot = center + rightOffset;
        leftFoot.y = rightFoot.y = Ground;
        LeftFootPosition = leftFoot;
        RightFootPosition = rightFoot;
        float angle = Mathf.Atan2(forward.z, forward.x) * Mathf.Rad2Deg;
        LeftFootAngle = angle - (stance == FootStance.Parallel ? 3f : 0f);
        RightFootAngle = angle + (stance == FootStance.Parallel ? 3f : 0f);
        PlayerStance = stance;
    }

    private void ReadLook()
    {
        var mouse = Mouse.current;
        if (Pressed(Keyboard.current?.fKey)) ResetLook();
        if (Pressed(Keyboard.current?.tabKey)) ObserveCourt();
        if (mouse == null || !mouse.rightButton.isPressed || !view.pixelRect.Contains(mouse.position.ReadValue())) return;
        if (lookAtBall)
        {
            // Start manual look from the eyes' current direction, without snapping to the net.
            Vector3 direction = transform.InverseTransformDirection(view.transform.forward).normalized;
            lookOffset = new Vector2(Mathf.Atan2(-direction.z, direction.x) * Mathf.Rad2Deg,
                -Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg);
            lookAtBall = false;
        }
        Vector2 delta = mouse.delta.ReadValue();
        lookOffset.x = Mathf.Repeat(lookOffset.x + delta.x * 0.13f + 180f, 360f) - 180f;
        lookOffset.y = Mathf.Clamp(lookOffset.y - delta.y * 0.13f, -85f, 80f);
    }

    public void ResetLook()
    {
        lookAtBall = CurrentStage == Stage.Incoming || CurrentStage == Stage.ShotChoice || CurrentStage == Stage.Outgoing || CurrentStage == Stage.OpponentReturn;
        lookOffset = lookAtBall ? Vector2.zero : new Vector2(0f, 12f);
    }

    private void ConfigureViewport()
    {
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        float panelWidth = panelCollapsed ? 0f : PanelWidth();
        float target = Mathf.Max(0.2f, (Screen.width - panelWidth - 8f) / Mathf.Max(1, Screen.width));
        float width = target;
        if (!welcomeDone)
        {
            float ease = welcomeExitAt >= 0f
                ? EaseOutBezier(Mathf.Clamp01((Time.realtimeSinceStartup - welcomeExitAt) / WelcomeExitDuration))
                : 0f;
            width = Mathf.Lerp(target, 1f, 1f - ease);
        }
        view.rect = new Rect(0f, 0f, width, 1f);
        view.orthographic = false;
        view.fieldOfView = 90f;
        view.nearClipPlane = 0.04f;
        UpdateView();
    }

    private void UpdateView()
    {
        if (Situation == null) return;
        if (IsMotionDemo) { UpdateDemoView(); return; }
        // Keep a stable wide field of view across decisions and flight instead of zooming at every step.
        float aspect = Mathf.Max(0.5f, view.pixelRect.width / Mathf.Max(1f, view.pixelRect.height));
        view.fieldOfView = Mathf.Clamp(Camera.HorizontalToVerticalFieldOfView(112f, aspect), 72f, 100f);
        Vector3 eye = transform.TransformPoint(PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Vector2 angles = lookOffset;
        if (lookAtBall)
        {
            Vector3 direction = transform.InverseTransformDirection(shuttle.position - eye).normalized;
            float yaw = Mathf.Atan2(-direction.z, direction.x) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            // Let the shuttle move within the field of view and retain the court as a reference.
            // At overhead contact, centering the ball would otherwise show almost only the ceiling.
            angles = new Vector2(Mathf.Clamp(yaw, -35f, 35f), Mathf.Clamp(pitch, -12f, 16f));
        }
        Quaternion rotation = Quaternion.LookRotation(transform.TransformDirection(Vector3.right), transform.up) * Quaternion.Euler(angles.y, angles.x, 0f);
        view.transform.SetPositionAndRotation(eye, rotation);
    }

    private void MoveMarker(string name, Vector3 position)
    {
        Transform marker = markers.Find(name);
        if (marker != null) marker.localPosition = position;
        if (name == "PARTNER") PartnerPosition = position;
        if (standingMarkers.TryGetValue(name, out Transform standing)) standing.localPosition = position + Vector3.up * 0.75f;
    }

    private LineRenderer MakeLine(string name, Color color, float width, bool glow = false)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(visuals, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.widthMultiplier = width;
        line.numCapVertices = line.numCornerVertices = 3;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = glow ? MakeGlowMaterial(color) : MakeMaterial(color);
        line.enabled = false;
        return line;
    }

    private Material MakeGlowMaterial(Color color)
    {
        Shader shader = Shader.Find("Badminton/Glow Additive");
        if (shader == null) return MakeMaterial(color);
        var material = new Material(shader) { color = color };
        materials.Add(material);
        return material;
    }

    private Transform MakePrimitive(string name, PrimitiveType type, Vector3 scale, Color color)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(visuals, false);
        obj.transform.localScale = scale;
        Destroy(obj.GetComponent<Collider>());
        var renderer = obj.GetComponent<Renderer>();
        renderer.sharedMaterial = MakeMaterial(color);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return obj.transform;
    }

    private Material MakeMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
        var material = new Material(shader) { color = color };
        materials.Add(material);
        return material;
    }

    // Trail colour, the untouched landing spot, the contact flash and the player's feet.
    private void UpdateEffects()
    {
        switch (CurrentStage)
        {
            case Stage.Incoming: shuttleVisual.TrailColor = new Color(0.45f, 0.85f, 1f); break;
            case Stage.Outgoing: shuttleVisual.TrailColor = new Color(1f, 0.6f, 0.15f); break;
            case Stage.OpponentReturn: shuttleVisual.TrailColor = new Color(0.75f, 0.45f, 1f); break;
        }

        if (CurrentStage == Stage.Intercept && !IsMotionDemo)
        {
            float pulse = (Mathf.Sin(Time.time * 5f) + 1f) * 0.5f;
            Vector3 landing = DoublesInterceptModel.Position(Situation, DoublesInterceptModel.LandingT(Situation));
            DrawCircle(landingRing, landing, 0.24f + 0.05f * pulse);
            landingRing.sharedMaterial.color = new Color(1f, 0.93f, 0.7f, 0.55f + 0.45f * pulse);
        }
        else landingRing.enabled = false;

        float age = Time.time - hitTime;
        if (age < 0.3f)
        {
            float t = age / 0.3f;
            DrawCircle(hitRing, hitPoint, Mathf.Lerp(0.10f, 0.55f, t));
            hitRing.sharedMaterial.color = new Color(1f, 0.97f, 0.9f, 1f - t);
        }
        else hitRing.enabled = false;

        bool showFeet = !IsMotionDemo && Situation != null;
        leftShoe.gameObject.SetActive(showFeet);
        rightShoe.gameObject.SetActive(showFeet);
        if (!showFeet) return;
        leftShoe.localPosition = LeftFootPosition + Vector3.up * 0.03f;
        rightShoe.localPosition = RightFootPosition + Vector3.up * 0.03f;
        leftShoe.localRotation = Quaternion.Euler(0f, -LeftFootAngle, 0f);
        rightShoe.localRotation = Quaternion.Euler(0f, -RightFootAngle, 0f);
    }

    private void Flash(Vector3 at)
    {
        hitPoint = at;
        hitTime = Time.time;
    }

    private static void DrawRect(LineRenderer line, Rect rect)
    {
        line.positionCount = 5;
        line.SetPositions(new[] {
            new Vector3(rect.xMin, Ground, rect.yMin), new Vector3(rect.xMax, Ground, rect.yMin),
            new Vector3(rect.xMax, Ground, rect.yMax), new Vector3(rect.xMin, Ground, rect.yMax),
            new Vector3(rect.xMin, Ground, rect.yMin) });
        line.enabled = true;
    }

    private void OnDisable()
    {
        if (!initialized) return;
        CloseMotionDemo();
        if (view != null)
        {
            view.rect = originalCameraRect;
            view.orthographic = originalOrthographic;
            view.orthographicSize = originalOrthoSize;
            view.fieldOfView = originalFieldOfView;
            view.nearClipPlane = originalNearClip;
            view.transform.SetPositionAndRotation(originalCameraPosition, originalCameraRotation);
        }
        for (int i = 0; i < playerRenderers.Count; i++)
            if (playerRenderers[i] != null) playerRenderers[i].enabled = playerVisibility[i];
        foreach (Renderer renderer in labelRenderers) if (renderer != null) renderer.enabled = true;
        if (visuals != null) visuals.gameObject.SetActive(false);
        if (oldPreview != null) oldPreview.enabled = oldPreviewEnabled;
        if (oldPreviewRoot != null) oldPreviewRoot.gameObject.SetActive(oldRootActive);
    }

    private void OnDestroy()
    {
        if (motionDemo != null) Destroy(motionDemo);
        if (visuals != null) Destroy(visuals.gameObject);
        foreach (Material material in materials) if (material != null) Destroy(material);
        foreach (Texture2D texture in uiTextures) if (texture != null) Destroy(texture);
        if (uiFont != null) Destroy(uiFont);
    }
}
