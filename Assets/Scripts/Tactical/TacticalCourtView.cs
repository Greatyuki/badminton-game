using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Renders a small, oblique doubles-court view into the tactics panel. The court
/// is cloned into a private render layer so the overview camera does not change
/// the player's first-person view.
/// </summary>
[DisallowMultipleComponent]
public sealed class TacticalCourtView : MonoBehaviour
{
    private const int PreviewLayer = 31;
    private const float CourtHalfLength = 6.7f;
    private const float CourtHalfWidth = 3.05f;
    private const float Ground = 0.04f;
    private const string PreviewRootName = "Oblique Court Preview";

    private readonly List<Material> ownedMaterials = new List<Material>();
    private readonly List<Texture2D> ownedTextures = new List<Texture2D>();

    private Transform previewRoot;
    private Camera overviewCamera;
    private Camera gameplayCamera;
    private Transform playerMarker;
    private Transform partnerMarker;
    private Transform opponentAMarker;
    private Transform opponentBMarker;
    private Transform shuttle;
    private Transform previewShuttle;
    private Transform playerFigure;
    private Transform partnerFigure;
    private Transform opponentAFigure;
    private Transform opponentBFigure;
    private Transform playerUpperBody;
    private LineRenderer landingRing;
    private LineRenderer incomingTrail;
    private LineRenderer shotTrail;
    private LineRenderer recoveryTrail;
    private LineRenderer partnerTrail;
    private LineRenderer returnTrail;
    private LineRenderer hintRing;
    private TacticalShotTrainer trainer;
    private int originalGameplayCullingMask;
    private bool savedGameplayCullingMask;
    private bool initialized;

    public Texture Image { get; private set; }

    public void Initialize(Transform host, Camera sourceCamera, Transform courtMarkers, TacticalShotTrainer shotTrainer)
    {
        if (initialized || host == null || courtMarkers == null || shotTrainer == null)
            return;

        initialized = true;
        trainer = shotTrainer;
        gameplayCamera = sourceCamera;
        playerMarker = courtMarkers.Find("PLAYER");
        partnerMarker = courtMarkers.Find("PARTNER");
        opponentAMarker = courtMarkers.Find("OPPONENT A");
        opponentBMarker = courtMarkers.Find("OPPONENT B");
        shuttle = host.Find("Recovery Training Visuals/Shuttle");

        GameObject rootObject = new GameObject(PreviewRootName);
        rootObject.layer = PreviewLayer;
        previewRoot = rootObject.transform;
        previewRoot.SetParent(host, false);

        // The imported FBX is authored for the full scene and can carry a
        // different pivot/scale.  The tactical view uses the same metre
        // coordinates as the lesson data, so build a small deterministic
        // court here instead of relying on that asset's bounds.
        BuildPreviewCourt();
        BuildNet();
        CreateLandingRing();
        CreateTacticalLines();
        CreatePlayerFigures();
        CreateOverviewCamera();
        SetVisible(true);
    }

    public void SetVisible(bool visible)
    {
        if (!initialized)
            return;

        if (gameplayCamera != null)
        {
            if (visible)
            {
                if (!savedGameplayCullingMask)
                {
                    originalGameplayCullingMask = gameplayCamera.cullingMask;
                    savedGameplayCullingMask = true;
                }
                gameplayCamera.cullingMask = originalGameplayCullingMask & ~(1 << PreviewLayer);
            }
            else if (savedGameplayCullingMask)
            {
                gameplayCamera.cullingMask = originalGameplayCullingMask;
                savedGameplayCullingMask = false;
            }
        }

        if (overviewCamera != null)
            overviewCamera.enabled = visible;
        if (previewRoot != null)
            previewRoot.gameObject.SetActive(visible);
    }

    private void LateUpdate()
    {
        if (!initialized || previewRoot == null || !previewRoot.gameObject.activeInHierarchy)
            return;

        UpdateFigure(playerFigure, playerUpperBody, Vector3.right, true,
            trainer != null ? trainer.PlayerPosition : Vector3.zero);
        UpdateFigure(partnerFigure, null, Vector3.right, false,
            partnerMarker != null ? partnerMarker.localPosition : Vector3.zero);
        UpdateFigure(opponentAFigure, null, Vector3.left, false,
            opponentAMarker != null ? opponentAMarker.localPosition : Vector3.zero);
        UpdateFigure(opponentBFigure, null, Vector3.left, false,
            opponentBMarker != null ? opponentBMarker.localPosition : Vector3.zero);

        if (previewShuttle != null && shuttle != null)
            previewShuttle.localPosition = shuttle.localPosition;

        if (landingRing != null)
        {
            bool showLanding = trainer != null && trainer.Response != null;
            landingRing.enabled = showLanding;
            if (showLanding)
                SetCircle(landingRing, trainer.Response.Landing, 0.23f, 0.055f);
        }

        UpdateTacticalLines();
    }

    private void UpdateFigure(Transform figure, Transform upperBody, Vector3 facing,
        bool isPlayer, Vector3 position)
    {
        if (figure == null)
            return;

        position.y = Ground;
        figure.localPosition = position;
        figure.localRotation = Quaternion.LookRotation(facing, Vector3.up);

        if (upperBody != null && isPlayer && trainer != null)
        {
            float lean = trainer.PlayerStance == TacticalShotTrainer.FootStance.FrontLunge ? -9f
                : trainer.PlayerStance == TacticalShotTrainer.FootStance.BackStep ? 8f
                : trainer.PlayerStance == TacticalShotTrainer.FootStance.SideStep ? 4f : 0f;
            upperBody.localRotation = Quaternion.Euler(lean, 0f, 0f);
        }
    }

    private void BuildPreviewCourt()
    {
        Transform court = new GameObject("Tactical court surface").transform;
        court.SetParent(previewRoot, false);

        Material green = MakeLitMaterial(new Color(0.055f, 0.29f, 0.24f));
        Material line = MakeUnlitMaterial(new Color(0.93f, 0.98f, 0.92f));

        MakePrimitive("Court floor", PrimitiveType.Cube, court,
            new Vector3(0f, -0.035f, 0f), Quaternion.identity,
            new Vector3(CourtHalfLength * 2f, 0.07f, CourtHalfWidth * 2f), green, false);

        float lineY = Ground + 0.012f;
        MakeCourtLine("Back boundary", court, new Vector3(-CourtHalfLength, lineY, -CourtHalfWidth),
            new Vector3(-CourtHalfLength, lineY, CourtHalfWidth), line);
        MakeCourtLine("Front boundary", court, new Vector3(CourtHalfLength, lineY, -CourtHalfWidth),
            new Vector3(CourtHalfLength, lineY, CourtHalfWidth), line);
        MakeCourtLine("Left doubles sideline", court, new Vector3(-CourtHalfLength, lineY, -CourtHalfWidth),
            new Vector3(CourtHalfLength, lineY, -CourtHalfWidth), line);
        MakeCourtLine("Right doubles sideline", court, new Vector3(-CourtHalfLength, lineY, CourtHalfWidth),
            new Vector3(CourtHalfLength, lineY, CourtHalfWidth), line);
        MakeCourtLine("Left singles sideline", court, new Vector3(-CourtHalfLength, lineY, -2.59f),
            new Vector3(CourtHalfLength, lineY, -2.59f), line, 0.014f);
        MakeCourtLine("Right singles sideline", court, new Vector3(-CourtHalfLength, lineY, 2.59f),
            new Vector3(CourtHalfLength, lineY, 2.59f), line, 0.014f);
        MakeCourtLine("Near short service", court, new Vector3(-1.98f, lineY, -CourtHalfWidth),
            new Vector3(-1.98f, lineY, CourtHalfWidth), line, 0.016f);
        MakeCourtLine("Far short service", court, new Vector3(1.98f, lineY, -CourtHalfWidth),
            new Vector3(1.98f, lineY, CourtHalfWidth), line, 0.016f);
        MakeCourtLine("Near doubles service", court, new Vector3(-5.94f, lineY, -CourtHalfWidth),
            new Vector3(-5.94f, lineY, CourtHalfWidth), line, 0.014f);
        MakeCourtLine("Far doubles service", court, new Vector3(5.94f, lineY, -CourtHalfWidth),
            new Vector3(5.94f, lineY, CourtHalfWidth), line, 0.014f);
        MakeCourtLine("Centre line", court, new Vector3(-1.98f, lineY, 0f),
            new Vector3(1.98f, lineY, 0f), line, 0.014f);
    }

    private LineRenderer MakeCourtLine(string name, Transform parent, Vector3 start, Vector3 end,
        Material material, float width = 0.024f)
    {
        return MakeLine(name, parent, start, end, width, material);
    }

    private void BuildNet()
    {
        Transform net = new GameObject("Doubles net and posts").transform;
        net.SetParent(previewRoot, false);

        Material postMaterial = MakeLitMaterial(new Color(0.055f, 0.095f, 0.15f));
        Material tapeMaterial = MakeLitMaterial(new Color(0.88f, 0.92f, 0.84f));
        Material cordMaterial = MakeUnlitMaterial(new Color(0.64f, 0.84f, 0.81f, 0.8f));
        ConfigureTransparency(cordMaterial);

        for (int side = -1; side <= 1; side += 2)
            MakePrimitive("Net post", PrimitiveType.Cylinder, net,
                new Vector3(0f, 0.78f, side * 3.06f), Quaternion.identity,
                new Vector3(0.075f, 0.78f, 0.075f), postMaterial, true);

        MakeLine("Net top tape", net, new Vector3(0f, 1.53f, -3.06f), new Vector3(0f, 1.53f, 3.06f),
            0.035f, tapeMaterial);
        MakeLine("Net lower tape", net, new Vector3(0f, 0.12f, -3.06f), new Vector3(0f, 0.12f, 3.06f),
            0.014f, tapeMaterial);

        for (float y = 0.22f; y < 1.50f; y += 0.115f)
            MakeLine("Net mesh horizontal", net, new Vector3(0f, y, -3.03f), new Vector3(0f, y, 3.03f),
                0.008f, cordMaterial);

        for (float z = -3.02f; z <= 3.03f; z += 0.15f)
            MakeLine("Net mesh vertical", net, new Vector3(0f, 0.15f, z), new Vector3(0f, 1.52f, z),
                0.008f, cordMaterial);
    }

    private void CreatePlayerFigures()
    {
        playerFigure = MakeFigure("You", new Color(0.24f, 0.59f, 1f), true);
        playerUpperBody = playerFigure.Find("Upper body");
        partnerFigure = MakeFigure("Partner", new Color(0.08f, 0.82f, 0.72f), false);
        opponentAFigure = MakeFigure("Opponent A", new Color(1f, 0.33f, 0.24f), false);
        opponentBFigure = MakeFigure("Opponent B", new Color(1f, 0.64f, 0.17f), false);
    }

    private Transform MakeFigure(string figureName, Color shirtColor, bool isPlayer)
    {
        Transform figure = new GameObject(figureName).transform;
        figure.SetParent(previewRoot, false);
        figure.gameObject.layer = PreviewLayer;

        var skin = MakeLitMaterial(new Color(0.92f, 0.74f, 0.57f));
        var shorts = MakeLitMaterial(new Color(0.07f, 0.105f, 0.14f));
        var shirt = MakeLitMaterial(shirtColor);
        var headband = MakeLitMaterial(isPlayer ? new Color(0.1f, 0.43f, 0.85f) : new Color(0.08f, 0.12f, 0.17f));
        var racket = MakeLitMaterial(isPlayer ? new Color(0.58f, 0.88f, 1f) : new Color(1f, 0.77f, 0.38f));

        MakePrimitive("Left shoe", PrimitiveType.Cube, figure, new Vector3(0.20f, 0.09f, 0f),
            Quaternion.identity, new Vector3(0.16f, 0.095f, 0.25f), shorts, false);
        MakePrimitive("Right shoe", PrimitiveType.Cube, figure, new Vector3(-0.20f, 0.09f, 0f),
            Quaternion.identity, new Vector3(0.16f, 0.095f, 0.25f), shorts, false);
        MakeLimb("Left lower leg", figure, skin, new Vector3(0.16f, 0.68f, 0f), new Vector3(0.19f, 0.19f, 0.04f), 0.073f);
        MakeLimb("Right lower leg", figure, skin, new Vector3(-0.16f, 0.68f, 0f), new Vector3(-0.19f, 0.19f, 0.04f), 0.073f);
        MakeLimb("Left upper leg", figure, skin, new Vector3(0.16f, 0.77f, 0f), new Vector3(0.16f, 0.50f, 0f), 0.088f);
        MakeLimb("Right upper leg", figure, skin, new Vector3(-0.16f, 0.77f, 0f), new Vector3(-0.16f, 0.50f, 0f), 0.088f);
        MakePrimitive("Shorts", PrimitiveType.Capsule, figure, new Vector3(0f, 0.79f, 0f),
            Quaternion.identity, new Vector3(0.31f, 0.15f, 0.37f), shorts, true);

        Transform upperBody = new GameObject("Upper body").transform;
        upperBody.SetParent(figure, false);
        upperBody.gameObject.layer = PreviewLayer;
        MakePrimitive("Shirt", PrimitiveType.Capsule, upperBody, new Vector3(0f, 1.10f, 0f),
            Quaternion.identity, new Vector3(0.39f, 0.31f, 0.43f), shirt, true);
        MakePrimitive("Neck", PrimitiveType.Capsule, upperBody, new Vector3(0f, 1.40f, 0f),
            Quaternion.identity, new Vector3(0.12f, 0.085f, 0.12f), skin, true);
        MakePrimitive("Head", PrimitiveType.Sphere, upperBody, new Vector3(0f, 1.57f, 0f),
            Quaternion.identity, new Vector3(0.255f, 0.28f, 0.255f), skin, true);
        MakePrimitive("Headband", PrimitiveType.Cylinder, upperBody, new Vector3(0f, 1.62f, 0f),
            Quaternion.identity, new Vector3(0.267f, 0.035f, 0.267f), headband, false);

        // Figures face local +Z, so local +X is their right-hand side.
        MakeLimb("Left upper arm", upperBody, shirt, new Vector3(-0.20f, 1.30f, 0f), new Vector3(-0.34f, 1.15f, 0f), 0.072f);
        MakeLimb("Left forearm", upperBody, skin, new Vector3(-0.34f, 1.15f, 0f), new Vector3(-0.40f, 0.91f, 0.12f), 0.055f);
        MakeLimb("Racket upper arm", upperBody, shirt, new Vector3(0.20f, 1.30f, 0f), new Vector3(0.34f, 1.16f, 0f), 0.072f);
        MakeLimb("Racket forearm", upperBody, skin, new Vector3(0.34f, 1.16f, 0f), new Vector3(0.38f, 1.31f, 0.15f), 0.055f);
        MakeLimb("Racket shaft", upperBody, racket, new Vector3(0.38f, 1.31f, 0.15f), new Vector3(0.50f, 1.76f, 0.24f), 0.023f);

        LineRenderer racketHead = MakeLine("Racket head", upperBody, Vector3.zero, Vector3.zero, 0.022f, racket);
        const int racketSegments = 22;
        racketHead.positionCount = racketSegments + 1;
        for (int i = 0; i <= racketSegments; i++)
        {
            float angle = i / (float)racketSegments * Mathf.PI * 2f;
            racketHead.SetPosition(i, new Vector3(0.50f + Mathf.Cos(angle) * 0.18f,
                1.91f + Mathf.Sin(angle) * 0.12f, 0.24f));
        }
        racketHead.loop = false;

        MakePrimitive("Soft contact shadow", PrimitiveType.Sphere, figure, new Vector3(0f, 0.018f, 0f),
            Quaternion.identity, new Vector3(0.68f, 0.018f, 0.38f), GetSharedShadowMaterial(), false);
        return figure;
    }

    private void MakeLimb(string name, Transform parent, Material material, Vector3 start, Vector3 end, float radius)
    {
        Vector3 delta = end - start;
        MakePrimitive(name, PrimitiveType.Capsule, parent, (start + end) * 0.5f,
            Quaternion.FromToRotation(Vector3.up, delta.normalized),
            new Vector3(radius * 2f, delta.magnitude * 0.5f, radius * 2f), material, true);
    }

    private void CreateLandingRing()
    {
        Material material = MakeUnlitMaterial(new Color(1f, 0.77f, 0.24f, 0.96f));
        landingRing = MakeLine("Shuttle landing estimate", previewRoot, Vector3.zero, Vector3.zero, 0.034f, material);
        landingRing.enabled = false;
    }

    private void CreateTacticalLines()
    {
        Material blue = MakeUnlitMaterial(new Color(0.29f, 0.70f, 1f, 0.94f));
        Material cyan = MakeUnlitMaterial(new Color(0.17f, 0.91f, 0.75f, 0.93f));
        Material orange = MakeUnlitMaterial(new Color(1f, 0.75f, 0.20f, 0.98f));
        Material purple = MakeUnlitMaterial(new Color(0.84f, 0.57f, 1f, 0.94f));
        Material incoming = MakeUnlitMaterial(new Color(0.90f, 0.95f, 1f, 0.88f));
        Material shuttleMaterial = MakeUnlitMaterial(Color.white);
        incomingTrail = MakeLine("Incoming shuttle path", previewRoot, Vector3.zero, Vector3.zero, 0.032f, incoming);
        shotTrail = MakeLine("Chosen shuttle path", previewRoot, Vector3.zero, Vector3.zero, 0.036f, orange);
        recoveryTrail = MakeLine("Your recovery movement", previewRoot, Vector3.zero, Vector3.zero, 0.034f, blue);
        partnerTrail = MakeLine("Partner rotation", previewRoot, Vector3.zero, Vector3.zero, 0.034f, cyan);
        returnTrail = MakeLine("Example return path", previewRoot, Vector3.zero, Vector3.zero, 0.036f, purple);
        hintRing = MakeLine("Suggested recovery zone", previewRoot, Vector3.zero, Vector3.zero, 0.035f, cyan);
        previewShuttle = MakePrimitive("Shuttle", PrimitiveType.Sphere, previewRoot, Vector3.zero,
            Quaternion.identity, Vector3.one * 0.11f, shuttleMaterial, false);
        incomingTrail.enabled = shotTrail.enabled = recoveryTrail.enabled = partnerTrail.enabled = returnTrail.enabled = hintRing.enabled = false;
    }

    private void UpdateTacticalLines()
    {
        if (trainer == null)
            return;

        bool hasSituation = trainer.Situation != null;
        bool showIncoming = hasSituation && (trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming
            || trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice);
        incomingTrail.enabled = showIncoming;
        if (showIncoming)
        {
            const int sampleCount = 28;
            incomingTrail.positionCount = sampleCount;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                incomingTrail.SetPosition(i, DoublesSituationLesson.IncomingPosition(trainer.Situation, t)
                    + Vector3.up * 0.045f);
            }
        }

        bool hasResponse = trainer.Response != null && hasSituation && trainer.Response.Feasible;
        shotTrail.enabled = hasResponse;
        if (shotTrail.enabled)
        {
            const int sampleCount = 22;
            shotTrail.positionCount = sampleCount;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                Vector3 point = DoublesRecoveryLesson.Arc(trainer.Situation.Contact,
                    trainer.Response.Landing, trainer.Response.ArcLift, t);
                shotTrail.SetPosition(i, point + Vector3.up * 0.025f);
            }
        }

        bool showRecovery = hasResponse && trainer.PlayerPosition != trainer.Situation.PlayerStart;
        recoveryTrail.enabled = showRecovery;
        if (showRecovery)
            SetTwoPointTrail(recoveryTrail, trainer.Situation.PlayerStart, trainer.PlayerPosition, 0.045f);

        bool showPartnerMove = trainer.Situation != null
            && Vector3.Distance(trainer.PartnerPosition, trainer.Situation.PartnerStart) > 0.12f;
        partnerTrail.enabled = showPartnerMove;
        if (showPartnerMove)
            SetTwoPointTrail(partnerTrail, trainer.Situation.PartnerStart, trainer.PartnerPosition, 0.055f);

        bool showReturn = trainer.SelectedReturn != null
            && (trainer.CurrentStage == TacticalShotTrainer.Stage.OpponentReturn
                || trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback
                || trainer.CurrentStage == TacticalShotTrainer.Stage.RallyEnded);
        returnTrail.enabled = showReturn;
        if (showReturn)
        {
            const int sampleCount = 22;
            returnTrail.positionCount = sampleCount;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                returnTrail.SetPosition(i, DoublesRecoveryLesson.Arc(trainer.SelectedReturn.Start,
                    trainer.SelectedReturn.Contact, trainer.SelectedReturn.Lift, t) + Vector3.up * 0.035f);
            }
        }

        bool showHint = trainer.Exchange != null && trainer.HintUsed;
        hintRing.enabled = showHint;
        if (showHint)
            SetCircle(hintRing, trainer.Exchange.RecommendedPosition, 0.8f, 0.065f);
    }

    private static void SetTwoPointTrail(LineRenderer line, Vector3 start, Vector3 end, float yLift)
    {
        start.y = end.y = Ground + yLift;
        line.positionCount = 2;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
    }

    private void CreateOverviewCamera()
    {
        GameObject cameraObject = new GameObject("Tactical court overview camera");
        cameraObject.layer = PreviewLayer;
        cameraObject.transform.SetParent(previewRoot, false);
        cameraObject.transform.localPosition = new Vector3(-9.2f, 12.6f, -2.4f);
        Vector3 target = new Vector3(0f, 0.30f, 0f);
        cameraObject.transform.localRotation = Quaternion.LookRotation(target - cameraObject.transform.localPosition, Vector3.up);

        overviewCamera = cameraObject.AddComponent<Camera>();
        UniversalAdditionalCameraData additionalCameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        additionalCameraData.renderType = CameraRenderType.Base;
        overviewCamera.name = "Tactical court overview";
        overviewCamera.clearFlags = CameraClearFlags.SolidColor;
        overviewCamera.backgroundColor = new Color(0.018f, 0.06f, 0.075f, 1f);
        overviewCamera.orthographic = true;
        overviewCamera.aspect = 480f / 840f;
        overviewCamera.orthographicSize = 8.8f;
        overviewCamera.nearClipPlane = 0.1f;
        overviewCamera.farClipPlane = 35f;
        overviewCamera.cullingMask = 1 << PreviewLayer;
        overviewCamera.useOcclusionCulling = false;
        overviewCamera.allowHDR = false;
        overviewCamera.allowMSAA = false;
        overviewCamera.depth = -20f;
        RenderTexture renderTexture = new RenderTexture(480, 840, 16, RenderTextureFormat.ARGB32)
        {
            name = "Tactical court render texture",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            antiAliasing = 1,
            useMipMap = false,
            autoGenerateMips = false
        };
        renderTexture.Create();
        overviewCamera.targetTexture = renderTexture;
        Image = renderTexture;
        overviewCamera.enabled = false;

        CenterAndFrameCamera(overviewCamera, previewRoot);
    }

    private static void CenterAndFrameCamera(Camera camera, Transform courtRoot)
    {
        const float maxShuttleHeight = 8f;
        Vector3 center = courtRoot.TransformPoint(new Vector3(0f, maxShuttleHeight * 0.5f, 0f));
        Vector3 right = camera.transform.right;
        Vector3 up = camera.transform.up;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;

        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        for (int y = 0; y <= 1; y++)
        {
            Vector3 corner = courtRoot.TransformPoint(new Vector3(x * (CourtHalfLength + 0.14f),
                y == 0 ? Ground : maxShuttleHeight, z * (CourtHalfWidth + 0.13f)));
            Vector3 relative = corner - center;
            float horizontal = Vector3.Dot(relative, right);
            float vertical = Vector3.Dot(relative, up);
            minX = Mathf.Min(minX, horizontal);
            maxX = Mathf.Max(maxX, horizontal);
            minY = Mathf.Min(minY, vertical);
            maxY = Mathf.Max(maxY, vertical);
        }

        Vector3 shift = right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f);
        camera.transform.position += shift;
        float verticalHalf = (maxY - minY) * 0.5f;
        float horizontalHalf = (maxX - minX) * 0.5f / camera.aspect;
        camera.orthographicSize = Mathf.Max(verticalHalf, horizontalHalf) * 1.10f;
    }

    private Material GetShadowMaterial()
    {
        Texture2D texture = new Texture2D(48, 48, TextureFormat.RGBA32, false)
        {
            name = "Soft tactical figure shadow",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        ownedTextures.Add(texture);
        var pixels = new Color[48 * 48];
        for (int y = 0; y < 48; y++)
        for (int x = 0; x < 48; x++)
        {
            float nx = (x + 0.5f) / 24f - 1f;
            float ny = (y + 0.5f) / 24f - 1f;
            float radius = nx * nx + ny * ny;
            float alpha = Mathf.Exp(-radius * 4.5f) * 0.32f;
            pixels[y * 48 + x] = new Color(0.08f, 0.12f, 0.15f, alpha);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);

        Material material = MakeUnlitMaterial(Color.white);
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
        ConfigureTransparency(material);
        return material;
    }

    private Material cachedShadowMaterial;

    private Material GetSharedShadowMaterial()
    {
        if (cachedShadowMaterial == null)
            cachedShadowMaterial = GetShadowMaterial();
        return cachedShadowMaterial;
    }

    private Material MakeLitMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader) { name = "Tactical figure material" };
        SetMaterialColor(material, color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.2f);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        ownedMaterials.Add(material);
        return material;
    }

    private Material MakeUnlitMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
        var material = new Material(shader) { name = "Tactical overview line material" };
        SetMaterialColor(material, color);
        ownedMaterials.Add(material);
        return material;
    }

    private static void SetMaterialColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
    }

    private static void ConfigureTransparency(Material material)
    {
        if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
        if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
        if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.SetOverrideTag("RenderType", "Transparent");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private Transform MakePrimitive(string objectName, PrimitiveType type, Transform parent, Vector3 position,
        Quaternion rotation, Vector3 scale, Material material, bool castShadows)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = objectName;
        obj.layer = PreviewLayer;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;
        obj.transform.localRotation = rotation;
        obj.transform.localScale = scale;

        Collider collider = obj.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        Renderer renderer = obj.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.receiveShadows = castShadows;
        return obj.transform;
    }

    private LineRenderer MakeLine(string objectName, Transform parent, Vector3 start, Vector3 end, float width, Material material)
    {
        GameObject obj = new GameObject(objectName);
        obj.layer = PreviewLayer;
        obj.transform.SetParent(parent, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = material;
        line.startWidth = width;
        line.endWidth = width;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.startColor = line.endColor = Color.white;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = 2;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        return line;
    }

    private static void SetCircle(LineRenderer line, Vector3 center, float radius, float lift)
    {
        const int segments = 32;
        line.positionCount = segments + 1;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            line.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, Ground + lift,
                center.z + Mathf.Sin(angle) * radius));
        }
    }

    private void OnDestroy()
    {
        if (gameplayCamera != null && savedGameplayCullingMask)
            gameplayCamera.cullingMask = originalGameplayCullingMask;

        if (overviewCamera != null && overviewCamera.targetTexture != null)
        {
            RenderTexture texture = overviewCamera.targetTexture;
            overviewCamera.targetTexture = null;
            texture.Release();
            Destroy(texture);
        }

        foreach (Material material in ownedMaterials)
            if (material != null) Destroy(material);
        foreach (Texture2D texture in ownedTextures)
            if (texture != null) Destroy(texture);

        if (previewRoot != null)
            Destroy(previewRoot.gameObject);
    }
}
