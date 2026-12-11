using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using Shot = DoublesSituationLesson.Shot;

/// <summary>First-person observation, contextual shot choice, and recovery movement.</summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed partial class TacticalShotTrainer : MonoBehaviour
{
    public enum Stage { Incoming, ShotChoice, Outgoing, RecoveryChoice, OpponentReturn, RallyEnded, Feedback }
    public enum FootStance { Parallel, Staggered, FrontLunge, BackStep, SideStep, Recovery }
    public Stage CurrentStage { get; private set; }
    public string Feedback { get; private set; } = "";
    public string ShotFeedback { get; private set; } = "";
    public bool HintUsed { get; private set; }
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
    public bool CanMove => CurrentStage == Stage.RecoveryChoice && !IsMotionDemo;
    // Recovery planning is deliberately split into two confirmations: player first, partner second.
    public bool EditingPartnerPosition { get; private set; }

    private const float Ground = DoublesRecoveryLesson.Floor;
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Texture2D> uiTextures = new List<Texture2D>();
    private readonly List<Vector3> movementPath = new List<Vector3>();
    private readonly List<Renderer> playerRenderers = new List<Renderer>();
    private readonly List<bool> playerVisibility = new List<bool>();
    private readonly Dictionary<string, Transform> standingMarkers = new Dictionary<string, Transform>();
    private Transform visuals, markers, shuttle;
    private LineRenderer incomingLine, outgoingLine, recoveryLine, partnerLine, areaLine, dangerLine, returnLine, receiveLine;
    private DoublesRallyModel.ReturnRoute returnRoute;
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
        incomingLine = MakeLine("Incoming", Color.white, 0.018f);
        outgoingLine = MakeLine("Shot", new Color(1f, 0.76f, 0.15f), 0.025f);
        recoveryLine = MakeLine("Your recovery", new Color(0.2f, 0.65f, 1f), 0.045f);
        partnerLine = MakeLine("Partner rotation", new Color(0.15f, 1f, 0.78f), 0.035f);
        areaLine = MakeLine("Suggested area", new Color(0.4f, 1f, 0.3f), 0.045f);
        dangerLine = MakeLine("Next shot caution", new Color(1f, 0.25f, 0.2f), 0.04f);
        returnLine = MakeLine("Opponent return", new Color(0.85f, 0.55f, 1f), 0.035f);
        receiveLine = MakeLine("Receiving point", new Color(0.85f, 0.55f, 1f), 0.04f);
        shuttle = MakePrimitive("Shuttle", PrimitiveType.Sphere, Vector3.one * 0.12f, Color.white);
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
        visuals.gameObject.SetActive(true);
        ConfigureViewport();
    }

    private void Update()
    {
        if (!initialized) return;
        if (Screen.width != lastWidth || Screen.height != lastHeight) ConfigureViewport();
        // Setup is a sequence of choices, so the rally cannot run behind its cards.
        if (configurationStep < 2) return;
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
                float incomingT = Mathf.Clamp01(elapsed / Situation.IncomingDuration);
                shuttle.localPosition = DoublesSituationLesson.IncomingPosition(Situation, incomingT);
                DrawIncomingTail(incomingT);
                if (incomingT >= 1f) EnterShotChoice();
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
                DrawOutgoingTail(flightT);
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
        CurrentStage = Stage.Outgoing;
        incomingLine.enabled = false;
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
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
        UpdateFootPoseForContact(returnRoute.Contact);
        Consequence = AnalysisReport.Consequence;
        Instruction = AnalysisReport.Instruction;
        Feedback = Consequence + "\n" + Instruction;
        movementPath.Add(PlayerPosition);
        recoveryLine.positionCount = movementPath.Count;
        recoveryLine.SetPositions(movementPath.ToArray());
        recoveryLine.enabled = true;
        if (HintUsed) RevealAreas();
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
        areaLine.enabled = dangerLine.enabled = recoveryLine.enabled = partnerLine.enabled = returnLine.enabled = receiveLine.enabled = false;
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
        Feedback = ShotFeedback = notice = "";
        Consequence = Instruction = "";
        CurrentStage = Stage.Incoming;
        SetPlayerStart();
        MoveMarker("PARTNER", Situation.PartnerStart);
        MoveMarker("OPPONENT A", Situation.OpponentAStart);
        MoveMarker("OPPONENT B", Situation.OpponentBStart);
        outgoingLine.enabled = recoveryLine.enabled = partnerLine.enabled = areaLine.enabled = dangerLine.enabled = returnLine.enabled = receiveLine.enabled = false;
        incomingLine.enabled = false;
        shuttle.localPosition = Situation.IncomingStart;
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
        view.rect = new Rect(0f, 0f, Mathf.Max(0.2f, (PanelRect().xMin - 8f) / Mathf.Max(1, Screen.width)), 1f);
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

    private LineRenderer MakeLine(string name, Color color, float width)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(visuals, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.widthMultiplier = width;
        line.numCapVertices = line.numCornerVertices = 3;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = MakeMaterial(color);
        line.enabled = false;
        return line;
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

    private void DrawIncomingTail(float t)
    {
        incomingLine.positionCount = 16;
        // Show only the last 0.10 seconds already flown, never the future path.
        for (int i = 0; i < 16; i++)
            incomingLine.SetPosition(i, DoublesSituationLesson.IncomingPosition(Situation, Mathf.Lerp(Mathf.Max(0, t - 0.10f / Situation.IncomingDuration), t, i / 15f)));
        incomingLine.enabled = t > 0f;
    }

    private void DrawOutgoingTail(float t)
    {
        outgoingLine.positionCount = 20;
        for (int i = 0; i < 20; i++)
            outgoingLine.SetPosition(i, DoublesRecoveryLesson.Arc(Situation.Contact, Response.Landing, Response.ArcLift, Mathf.Lerp(Mathf.Max(0, t - 0.18f), t, i / 19f)));
        outgoingLine.enabled = true;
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
