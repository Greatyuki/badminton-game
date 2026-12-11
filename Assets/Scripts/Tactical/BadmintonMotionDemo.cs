using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A schematic movement illustration, not a validated technique animation.</summary>
[DisallowMultipleComponent]
public sealed class BadmintonMotionDemo : MonoBehaviour
{
    public const float Duration = 4f;
    public const float ContactProgress = 0.65f;
    public bool IsPlaying { get; private set; }
    public float Progress { get; private set; }
    public string PhaseLabel { get; private set; } = "准备";
    public Vector3 RacketPosition { get; private set; }
    public Vector3 WorldRacketPosition => root != null ? root.TransformPoint(RacketPosition) : RacketPosition;

    private Transform root;
    private Material bodyMaterial, racketMaterial;
    private LineRenderer spine, shoulders, hips, leftArm, rightArm, leftLeg, rightLeg, head;
    private LineRenderer racketHandle, racketHead;
    private Vector3 initialFeet, contact, contactFeet;
    private bool overhead, serve, paused;
    private readonly Vector3[] headPoints = new Vector3[25];
    private readonly Vector3[] racketPoints = new Vector3[33];

    // All input positions are in the supplied court's local coordinates.
    public void Play(Vector3 feet, Vector3 hitPoint, bool isOverhead, bool isServe, Transform court)
    {
        if (court == null) throw new System.ArgumentNullException(nameof(court));
        if (!Finite(feet) || !Finite(hitPoint)) throw new System.ArgumentException("Motion positions must be finite.");
        EnsureVisuals(court);
        initialFeet = ClampFeet(feet);
        contact = hitPoint;
        overhead = isOverhead && !isServe;
        serve = isServe;
        contactFeet = serve ? initialFeet
            : ClampFeet(new Vector3(contact.x - (overhead ? 0.3f : 0.55f), initialFeet.y, contact.z));
        root.gameObject.SetActive(true);
        paused = false;
        IsPlaying = true;
        SetProgress(0f);
    }

    public void Stop()
    {
        IsPlaying = false;
        paused = false;
        if (root != null) root.gameObject.SetActive(false);
    }

    public void SetPaused(bool pause) { paused = pause; }

    public void SetProgress(float normalized)
    {
        Progress = float.IsNaN(normalized) ? 0f : Mathf.Clamp01(normalized);
        PhaseLabel = Progress < 0.2f ? "准备" : Progress < 0.5f ? "到位" : Progress < 0.78f ? "触球" : "回动";
        if (root != null) DrawPose();
    }

    private void Update()
    {
        if (!IsPlaying || paused) return;
        SetProgress(Progress + Time.deltaTime / Duration);
        if (Progress >= 1f) IsPlaying = false;
    }

    private static bool Finite(Vector3 p)
    {
        return !float.IsNaN(p.x) && !float.IsInfinity(p.x)
            && !float.IsNaN(p.y) && !float.IsInfinity(p.y)
            && !float.IsNaN(p.z) && !float.IsInfinity(p.z);
    }

    private static Vector3 ClampFeet(Vector3 feet)
    {
        feet.x = Mathf.Clamp(feet.x, -6.5f, -0.35f);
        feet.z = Mathf.Clamp(feet.z, -2.8f, 2.8f);
        return feet;
    }

    private void EnsureVisuals(Transform court)
    {
        if (root != null)
        {
            root.SetParent(court, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
            return;
        }

        root = new GameObject("Motion demonstration - schematic").transform;
        root.SetParent(court, false);
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
        if (shader == null) throw new System.InvalidOperationException("An unlit shader is required for the motion demonstration.");
        bodyMaterial = MakeMaterial(shader, new Color(1f, 0.65f, 0.18f));
        racketMaterial = MakeMaterial(shader, Color.white);
        spine = MakeLine("Torso", 0.075f, bodyMaterial);
        shoulders = MakeLine("Shoulders", 0.07f, bodyMaterial);
        hips = MakeLine("Hips", 0.065f, bodyMaterial);
        leftArm = MakeLine("Non-racket arm", 0.055f, bodyMaterial);
        rightArm = MakeLine("Racket arm", 0.055f, bodyMaterial);
        leftLeg = MakeLine("Left leg", 0.065f, bodyMaterial);
        rightLeg = MakeLine("Right leg", 0.065f, bodyMaterial);
        head = MakeLine("Head", 0.045f, bodyMaterial);
        racketHandle = MakeLine("Racket shaft", 0.026f, racketMaterial);
        racketHead = MakeLine("Racket face", 0.022f, racketMaterial);
    }

    private static Material MakeMaterial(Shader shader, Color color)
    {
        var material = new Material(shader) { name = "Motion demonstration material", hideFlags = HideFlags.DontSave };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        return material;
    }

    private LineRenderer MakeLine(string lineName, float width, Material material)
    {
        var obj = new GameObject(lineName);
        obj.transform.SetParent(root, false);
        var line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = material;
        line.startWidth = width;
        line.endWidth = width;
        line.numCapVertices = 3;
        line.numCornerVertices = 3;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void DrawPose()
    {
        float arrival = Smooth(0.18f, 0.48f, Progress);
        float recovery = Smooth(0.78f, 1f, Progress);
        float action = arrival * (1f - recovery);
        Vector3 feet = Vector3.Lerp(initialFeet, contactFeet, arrival);
        // Recovery illustrates rebalancing after the stroke, not a prescribed tactical base.
        feet = Vector3.Lerp(feet, Vector3.Lerp(contactFeet, initialFeet, 0.25f), recovery);
        float low = overhead || serve ? 0f : Mathf.Clamp01((1.4f - contact.y) / 0.9f);
        float jump = overhead ? Mathf.Clamp(contact.y - initialFeet.y - 2.65f, 0f, 0.7f) : 0f;
        float jumpPhase = Mathf.Sin(Mathf.PI * Smooth(0.42f, 0.88f, Progress));
        Vector3 pelvis = feet + new Vector3(0.06f * low * action, 0.92f - 0.3f * low * action + jump * jumpPhase, 0f);
        Vector3 chest = pelvis + new Vector3(0.11f * low * action, 0.43f, 0f);
        Vector3 shoulderLeft = chest + new Vector3(0f, 0f, 0.23f);
        Vector3 shoulderRight = chest + new Vector3(0f, 0f, -0.23f);
        Segment(spine, pelvis, chest + Vector3.up * 0.15f);
        Segment(shoulders, shoulderLeft, shoulderRight);
        Segment(hips, pelvis + Vector3.forward * 0.16f, pelvis - Vector3.forward * 0.16f);

        Vector3 leftFoot = ClampFeet(feet + new Vector3(-0.15f - low * action * 0.15f, 0f, 0.25f));
        Vector3 rightFoot = ClampFeet(feet + new Vector3(0.16f + low * action * 0.34f, 0f, -0.25f));
        leftFoot.y = rightFoot.y = initialFeet.y + jump * jumpPhase;
        Vector3 leftHip = pelvis + Vector3.forward * 0.16f;
        Vector3 rightHip = pelvis - Vector3.forward * 0.16f;
        Joint(leftLeg, leftHip, Vector3.Lerp(leftHip, leftFoot, 0.55f) + Vector3.right * (0.1f + low * action * 0.1f), leftFoot);
        Joint(rightLeg, rightHip, Vector3.Lerp(rightHip, rightFoot, 0.55f) + Vector3.right * (0.1f + low * action * 0.17f), rightFoot);

        Vector3 readyHand = shoulderRight + new Vector3(0.42f, -0.05f, 0.01f);
        Vector3 preparedHand = overhead
            ? shoulderRight + new Vector3(-0.28f, 0.38f, -0.1f)
            : shoulderRight + new Vector3(serve ? -0.03f : 0.12f, -0.5f, -0.1f);
        Vector3 impactHand = contact - new Vector3(overhead ? 0.25f : 0.46f, overhead ? 0.5f : 0.18f, 0f);
        Vector3 hand;
        if (Progress < 0.48f) hand = Vector3.Lerp(readyHand, preparedHand, arrival);
        else if (Progress <= ContactProgress) hand = Vector3.Lerp(preparedHand, impactHand, Smooth(0.48f, ContactProgress, Progress));
        else hand = Vector3.Lerp(impactHand, readyHand + new Vector3(0.12f, -0.2f, 0.14f), Smooth(ContactProgress, 0.85f, Progress));
        hand = Vector3.Lerp(hand, readyHand, recovery);
        Vector3 elbow = Vector3.Lerp(shoulderRight, hand, 0.5f) + new Vector3(-0.08f, overhead ? 0.14f : -0.12f, -0.13f);
        Joint(rightArm, shoulderRight, elbow, hand);
        Vector3 leftHand = shoulderLeft + new Vector3(0.24f, overhead ? 0.18f * action : -0.26f, 0.05f);
        if (serve) leftHand = Vector3.Lerp(leftHand, contact + new Vector3(-0.08f, 0.15f, 0.15f), action * (1f - Smooth(0.48f, 0.72f, Progress)));
        Joint(leftArm, shoulderLeft, Vector3.Lerp(shoulderLeft, leftHand, 0.5f) + new Vector3(-0.06f, -0.14f, 0.1f), leftHand);

        Vector3 headCenter = chest + Vector3.up * 0.3f;
        for (int i = 0; i < headPoints.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / (headPoints.Length - 1);
            headPoints[i] = headCenter + new Vector3(0f, Mathf.Cos(angle) * 0.16f, Mathf.Sin(angle) * 0.13f);
        }
        head.positionCount = headPoints.Length;
        head.SetPositions(headPoints);

        Vector3 readyRacket = hand + new Vector3(0.24f, 0.51f, 0f);
        Vector3 preparedRacket = hand + (overhead ? new Vector3(-0.15f, 0.52f, 0f) : new Vector3(-0.05f, -0.55f, 0f));
        if (Progress < 0.48f) RacketPosition = Vector3.Lerp(readyRacket, preparedRacket, arrival);
        else if (Progress <= ContactProgress) RacketPosition = Vector3.Lerp(preparedRacket, contact, Smooth(0.48f, ContactProgress, Progress));
        else RacketPosition = Vector3.Lerp(contact, hand + new Vector3(0.5f, -0.12f, 0.04f), Smooth(ContactProgress, 0.85f, Progress));
        RacketPosition = Vector3.Lerp(RacketPosition, readyRacket, recovery);
        Vector3 shaft = (RacketPosition - hand).normalized;
        if (shaft.sqrMagnitude < 0.001f) shaft = Vector3.up;
        Vector3 widthAxis = Vector3.Cross(shaft, Vector3.right).normalized;
        if (widthAxis.sqrMagnitude < 0.001f) widthAxis = Vector3.forward;
        Segment(racketHandle, hand, RacketPosition - shaft * 0.17f);
        for (int i = 0; i < racketPoints.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / (racketPoints.Length - 1);
            racketPoints[i] = RacketPosition + shaft * (Mathf.Cos(angle) * 0.18f) + widthAxis * (Mathf.Sin(angle) * 0.125f);
        }
        racketHead.positionCount = racketPoints.Length;
        racketHead.SetPositions(racketPoints);
    }

    private static float Smooth(float start, float end, float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
    }

    private static void Segment(LineRenderer line, Vector3 a, Vector3 b)
    {
        line.positionCount = 2;
        line.SetPosition(0, a);
        line.SetPosition(1, b);
    }

    private static void Joint(LineRenderer line, Vector3 a, Vector3 b, Vector3 c)
    {
        line.positionCount = 3;
        line.SetPosition(0, a);
        line.SetPosition(1, b);
        line.SetPosition(2, c);
    }

    private void OnDisable() { Stop(); }

    private void OnDestroy()
    {
        if (root != null) Release(root.gameObject);
        if (bodyMaterial != null) Release(bodyMaterial);
        if (racketMaterial != null) Release(racketMaterial);
    }

    private static void Release(Object owned)
    {
        if (Application.isPlaying) Destroy(owned);
        else DestroyImmediate(owned);
    }
}
