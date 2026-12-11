using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Presentation of the shuttle only: flight trail, ground shadow and model
/// orientation. Positions come from wherever the trainer moves the shuttle.
/// </summary>
public sealed class ShuttleVisual : MonoBehaviour
{
    // The model faces its cork along local +Z with the origin at the cork tip.
    public const string ModelPath = "Shuttle/Shuttle";
    const float TrailSeconds = 0.35f;
    const float MinStep = 0.02f;
    const float Teleport = 1.5f;
    const float LineWidth = 0.09f;
    const float Floor = DoublesRecoveryLesson.Floor;

    struct Sample
    {
        public Vector3 Point;
        public float Time;
    }

    readonly List<Sample> samples = new List<Sample>();
    readonly Vector3[] points = new Vector3[96];
    LineRenderer trail;
    Transform shadow, model;
    Renderer fallback;
    Material shadowMaterial;
    Texture2D shadowTexture;
    Vector3 previous;
    Quaternion facing = Quaternion.identity;
    float spin, previousDelta;
    bool hasPrevious;
    Color drawnColor = Color.clear;

    /// <summary>Line colour while the shuttle is in flight; left alone when it is not.</summary>
    public Color TrailColor { private get; set; }
    public bool HasModel => model != null;
    public int TrailPoints => samples.Count;

    public void Build()
    {
        GameObject lineObject = new GameObject("Shuttle trail");
        lineObject.transform.SetParent(transform.parent, false);
        trail = lineObject.AddComponent<LineRenderer>();
        trail.useWorldSpace = false;
        trail.numCornerVertices = 3;
        trail.widthMultiplier = LineWidth;
        trail.widthCurve = AnimationCurve.Linear(0f, 0.06f, 1f, 1f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        Shader glow = Shader.Find("Badminton/Glow Additive");
        trail.sharedMaterial = glow != null ? new Material(glow) : new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.white };
        trail.enabled = false;

        shadow = GameObject.CreatePrimitive(PrimitiveType.Quad).transform;
        shadow.name = "Shuttle shadow";
        shadow.SetParent(transform.parent, false);
        shadow.localRotation = Quaternion.Euler(90f, 0f, 0f);
        shadow.localScale = new Vector3(0.5f, 0.5f, 1f);
        Destroy(shadow.GetComponent<Collider>());
        shadowTexture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        shadowTexture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[64 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float edge = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f);
                pixels[y * 64 + x] = new Color32(0, 0, 0, (byte)(edge * edge * (3f - 2f * edge) * 255f));
            }
        shadowTexture.SetPixels32(pixels);
        shadowTexture.Apply();
        shadowMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(0f, 0f, 0f, 0.42f) };
        shadowMaterial.mainTexture = shadowTexture;
        shadowMaterial.SetFloat("_Surface", 1f);
        shadowMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        shadowMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        shadowMaterial.SetFloat("_ZWrite", 0f);
        shadowMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        shadowMaterial.DisableKeyword("_ALPHATEST_ON");
        shadowMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        shadowMaterial.SetOverrideTag("RenderType", "Transparent");
        Renderer shadowRenderer = shadow.GetComponent<Renderer>();
        shadowRenderer.sharedMaterial = shadowMaterial;
        shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shadowRenderer.receiveShadows = false;

        fallback = GetComponent<Renderer>();
        GameObject prefab = Resources.Load<GameObject>(ModelPath);
        if (prefab == null) return;
        model = Instantiate(prefab, transform).transform;
        model.name = "Model";
        fallback.enabled = false;
    }

    private void LateUpdate()
    {
        Vector3 position = transform.localPosition;
        float now = Time.time;
        if (!hasPrevious)
        {
            previous = position;
            hasPrevious = true;
        }
        Vector3 delta = position - previous;
        previous = position;
        // A reset or a jump to the next contact must not draw a line across the court.
        // A fast ball may also cover a lot in one frame, so compare with the frame before.
        if (delta.sqrMagnitude > Teleport * Teleport && delta.magnitude > previousDelta * 3f + 0.5f) samples.Clear();
        previousDelta = delta.magnitude;

        if (model != null && delta.sqrMagnitude > 0.000001f)
        {
            facing = Quaternion.LookRotation(delta.normalized);
            spin += delta.magnitude * 240f;
            model.localRotation = facing * Quaternion.AngleAxis(spin, Vector3.forward);
        }

        while (samples.Count > 0 && now - samples[0].Time > TrailSeconds) samples.RemoveAt(0);
        if (samples.Count == 0 || (position - samples[samples.Count - 1].Point).sqrMagnitude >= MinStep * MinStep)
            samples.Add(new Sample { Point = position, Time = now });

        if (samples.Count >= 2)
        {
            int count = 0;
            for (int i = 0; i < samples.Count && count < points.Length - 1; i++) points[count++] = samples[i].Point;
            points[count++] = position;
            trail.positionCount = count;
            trail.SetPositions(points);
            if (TrailColor != drawnColor)
            {
                drawnColor = TrailColor;
                trail.colorGradient = new Gradient {
                    colorKeys = new[] { new GradientColorKey(TrailColor, 0f), new GradientColorKey(TrailColor, 1f) },
                    alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0.95f, 1f) }
                };
            }
            trail.enabled = true;
        }
        else trail.enabled = false;

        float height = Mathf.Clamp01((position.y - Floor) / 3f);
        shadow.localPosition = new Vector3(position.x, Floor + 0.006f, position.z);
        float size = Mathf.Lerp(0.56f, 0.26f, height);
        shadow.localScale = new Vector3(size, size, 1f);
        shadowMaterial.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.5f, 0.16f, height));
    }

    private void OnDestroy()
    {
        if (trail != null) Destroy(trail.sharedMaterial);
        if (shadowMaterial != null) Destroy(shadowMaterial);
        if (shadowTexture != null) Destroy(shadowTexture);
    }
}
