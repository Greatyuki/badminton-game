using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A readable first rally for the doubles tactics prototype. It uses a
/// controlled 3D arc so flight time, apex and landing position can be tuned
/// independently of the final shuttlecock physics.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class TacticalRallyPreview : MonoBehaviour
{
    [Header("Shuttle route (x = court length, y = height, z = court width)")]
    [SerializeField] private Vector3 startPoint = new Vector3(4.8f, 2.2f, 2.0f);
    [SerializeField] private Vector3 endPoint = new Vector3(-4.8f, 0.08f, -2.0f);
    [SerializeField] private float apexHeight = 4.2f;
    [SerializeField] private float flightTime = 1.4f;
    [SerializeField, Range(12, 64)] private int samples = 32;
    [SerializeField, Range(0f, 1f)] private float editPreviewProgress = 0.5f;

    [Header("Post-shot tactical suggestion")]
    [SerializeField] private Vector3 playerPosition = new Vector3(-4.8f, 0.08f, -1.55f);
    [SerializeField] private Vector3 recommendedRecoveryPosition = new Vector3(-3.6f, 0.08f, -0.25f);

    private const string TrajectoryRootName = "Tactical Rally Preview";
    private const string LineName = "Shuttle Flight Path";
    private const string ShuttleName = "Shuttle Preview";
    private const string CoverLineName = "Recommended Cover Arrow";
    private const string CoverTargetName = "Recommended Recovery Point";

    private LineRenderer trajectoryLine;
    private LineRenderer coverLine;
    private Transform shuttle;
    private Transform coverTarget;

    private bool rebuildRequested;
    private void OnEnable() => rebuildRequested = true;
    private void OnValidate() => rebuildRequested = true;

    private void Update()
    {
        if (rebuildRequested)
        {
            rebuildRequested = false;
            RebuildPreview();
        }
        if (Application.isPlaying)
        {
            float progress = Mathf.Repeat(Time.time, Mathf.Max(0.1f, flightTime)) / Mathf.Max(0.1f, flightTime);
            UpdateShuttle(progress);
        }
        else if (shuttle != null)
        {
            UpdateShuttle(editPreviewProgress);
        }
    }

    [ContextMenu("Rebuild Rally Preview")]
    public void RebuildPreview()
    {
        if (!gameObject.scene.IsValid())
            return;

        Transform root = GetOrCreateRoot();
        trajectoryLine = GetOrCreateLine(root, LineName, new Color(0.95f, 0.98f, 1f), 0.035f);
        coverLine = GetOrCreateLine(root, CoverLineName, new Color(1f, 0.75f, 0.12f), 0.055f);
        BuildTrajectory();
        BuildCoverArrow();
        shuttle = GetOrCreateShuttle(root);
        UpdateShuttle(Application.isPlaying ? 0f : editPreviewProgress);
    }

    private Transform GetOrCreateRoot()
    {
        Transform root = transform.Find(TrajectoryRootName);
        if (root != null)
            return root;

        GameObject rootObject = new GameObject(TrajectoryRootName);
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    private LineRenderer GetOrCreateLine(Transform root, string objectName, Color color, float width)
    {
        Transform existing = root.Find(objectName);
        GameObject lineObject = existing != null ? existing.gameObject : new GameObject(objectName);
        if (existing == null)
            lineObject.transform.SetParent(root, false);

        LineRenderer line = lineObject.GetComponent<LineRenderer>();
        if (line == null)
            line = lineObject.AddComponent<LineRenderer>();

        line.useWorldSpace = true;
        line.startWidth = width;
        line.endWidth = width;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.startColor = color;
        line.endColor = color;
        line.material = CreateMaterial(color);
        return line;
    }

    private void BuildTrajectory()
    {
        if (trajectoryLine == null)
            return;

        int count = Mathf.Clamp(samples, 12, 64);
        trajectoryLine.positionCount = count;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            trajectoryLine.SetPosition(i, EvaluateArc(t));
        }
    }

    private Vector3 EvaluateArc(float t)
    {
        Vector3 point = Vector3.Lerp(startPoint, endPoint, t);
        float arc = 4f * t * (1f - t) * apexHeight;
        point.y = Mathf.Lerp(startPoint.y, endPoint.y, t) + arc;
        return point;
    }

    private void BuildCoverArrow()
    {
        if (coverLine == null)
            return;

        coverLine.positionCount = 2;
        coverLine.SetPosition(0, playerPosition + Vector3.up * 0.03f);
        coverLine.SetPosition(1, recommendedRecoveryPosition + Vector3.up * 0.03f);

        Transform root = transform.Find(TrajectoryRootName);
        if (root == null)
            return;

        if (coverTarget == null)
        {
            Transform existing = root.Find(CoverTargetName);
            GameObject target = existing != null ? existing.gameObject : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            target.name = CoverTargetName;
            target.transform.SetParent(root, false);
            target.transform.localScale = new Vector3(0.38f, 0.025f, 0.38f);
            coverTarget = target.transform;

            Collider collider = target.GetComponent<Collider>();
            if (collider != null)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    DestroyImmediate(collider);
                else
#endif
                    Destroy(collider);
            }

            MeshRenderer renderer = target.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateMaterial(new Color(1f, 0.75f, 0.12f));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        coverTarget.position = recommendedRecoveryPosition;
    }

    private Transform GetOrCreateShuttle(Transform root)
    {
        Transform existing = root.Find(ShuttleName);
        if (existing != null)
            return existing;

        GameObject shuttleObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shuttleObject.name = ShuttleName;
        shuttleObject.transform.SetParent(root, false);
        shuttleObject.transform.localScale = Vector3.one * 0.16f;

        Collider collider = shuttleObject.GetComponent<Collider>();
        if (collider != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                DestroyImmediate(collider);
            else
#endif
                Destroy(collider);
        }

        MeshRenderer renderer = shuttleObject.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = CreateMaterial(Color.white);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return shuttleObject.transform;
    }

    private void UpdateShuttle(float progress)
    {
        if (shuttle != null)
            shuttle.position = EvaluateArc(Mathf.Clamp01(progress));
    }

    private static Material CreateMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
        Material material = new Material(shader) { color = color };
        material.enableInstancing = true;
        return material;
    }
}
