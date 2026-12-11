using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// Creates the first tactical training view: a readable camera angle and four
/// position markers. The markers are deliberately abstract so the ball route
/// and coverage information remain the focus of the prototype.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class TacticalCourtSetup : MonoBehaviour
{
    [Header("Court coordinates (metres)")]
    [SerializeField] private float courtLength = 13.4f;
    [SerializeField] private float courtWidth = 6.1f;
    [SerializeField] private float markerHeight = 0.08f;

    [Header("View")]
    [SerializeField] private bool configureMainCamera = true;
    [SerializeField] private Vector3 cameraPosition = new Vector3(-14f, 10f, -11f);
    [SerializeField] private Vector3 cameraTarget = new Vector3(0f, 0.6f, 0f);
    [SerializeField] private float cameraFieldOfView = 55f;

    private const string MarkersRootName = "Tactical Markers";
    private readonly Dictionary<string, Color> markerColors = new Dictionary<string, Color>
    {
        { "PLAYER", new Color(0.15f, 0.55f, 1f) },
        { "PARTNER", new Color(0.1f, 0.9f, 0.75f) },
        { "OPPONENT A", new Color(1f, 0.25f, 0.2f) },
        { "OPPONENT B", new Color(1f, 0.65f, 0.1f) }
    };
    // Imported figure prefabs (Resources paths) standing on the markers.
    private static readonly Dictionary<string, string> figures = new Dictionary<string, string>
    {
        { "PARTNER", "Characters/RogueHooded" },
        { "OPPONENT A", "Characters/Knight" },
        { "OPPONENT B", "Characters/RogueHooded" }
    };
    // The partner shares a model with opponent B, so its outfit is tinted to the partner colour.
    private const string TintedFigure = "PARTNER";
    private static readonly Color partnerTint = new Color(0.5f, 1f, 0.82f);
    private const float FigureScale = 0.68f;
    // Carried accessories hidden on the court; outfit parts (helmet, cape) stay.
    private static readonly string[] figureHideKeywords = {
        "Sword", "Shield", "Knife", "Crossbow", "Throwable", "Arrow", "Bow",
        "Staff", "Wand", "Axe", "Dagger", "Spear", "Mug", "Spellbook", "Smokebomb", "Quiver"
    };

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            EditorApplication.delayCall += DelayedEditorSetup;
            return;
        }
#endif
        EnsureSetup();
    }

    private void Start() => EnsureSetup();

    private void Update()
    {
        if (Application.isPlaying)
            FaceLabelsToCamera();
    }

#if UNITY_EDITOR
    private void DelayedEditorSetup()
    {
        if (this == null || !gameObject.scene.IsValid())
            return;

        EnsureSetup();
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    [ContextMenu("Rebuild Tactical View")]
    public void EnsureSetup()
    {
        if (!gameObject.scene.IsValid())
            return;

        if (configureMainCamera)
            ConfigureCamera();

        Transform root = GetOrCreateMarkersRoot();
        CreateOrUpdateMarker(root, "PLAYER", new Vector3(-4.8f, markerHeight, -1.55f));
        CreateOrUpdateMarker(root, "PARTNER", new Vector3(-4.8f, markerHeight, 1.55f));
        CreateOrUpdateMarker(root, "OPPONENT A", new Vector3(4.8f, markerHeight, -1.55f));
        CreateOrUpdateMarker(root, "OPPONENT B", new Vector3(4.8f, markerHeight, 1.55f));

        FaceLabelsToCamera();
    }

    private Transform GetOrCreateMarkersRoot()
    {
        Transform root = transform.Find(MarkersRootName);
        if (root != null)
            return root;

        GameObject rootObject = new GameObject(MarkersRootName);
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    private void CreateOrUpdateMarker(Transform root, string markerName, Vector3 localPosition)
    {
        Transform marker = root.Find(markerName);
        if (marker == null)
        {
            GameObject markerObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            markerObject.name = markerName;
            markerObject.transform.SetParent(root, false);
            marker = markerObject.transform;
            marker.localScale = new Vector3(0.42f, 0.05f, 0.42f);

            Collider collider = markerObject.GetComponent<Collider>();
            if (collider != null)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    DestroyImmediate(collider);
                else
#endif
                    Destroy(collider);
            }

            MeshRenderer renderer = markerObject.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = CreateMarkerMaterial(markerColors[markerName]);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            GameObject labelObject = new GameObject("Label");
            labelObject.transform.SetParent(marker, false);
            labelObject.transform.localPosition = Vector3.up * 0.35f;
            TextMesh label = labelObject.AddComponent<TextMesh>();
            label.text = markerName;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 48;
            label.characterSize = 0.12f;
            label.color = Color.white;
        }

        marker.localPosition = localPosition;

        if (figures.TryGetValue(markerName, out string resource) && marker.Find("Figure") == null)
        {
            GameObject prefab = Resources.Load<GameObject>(resource);
            if (prefab != null)
            {
                GameObject figure = Instantiate(prefab, marker);
                figure.name = "Figure";
                figure.transform.localPosition = Vector3.zero;
                // The marker is a scaled disc; counter its scale so the figure stands at real size.
                // Only y-rotation is used and the disc keeps x == z, so no shear is introduced.
                Vector3 s = marker.localScale;
                figure.transform.localScale = new Vector3(FigureScale / s.x, FigureScale / s.y, FigureScale / s.z);
                // Figures face across the net: opponents toward the player's half, the partner toward them.
                figure.transform.localRotation = Quaternion.Euler(0f, markerName == TintedFigure ? 90f : -90f, 0f);
                foreach (MeshRenderer part in figure.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool accessory = false;
                    foreach (string keyword in figureHideKeywords)
                        if (part.name.Contains(keyword)) { part.enabled = false; accessory = true; break; }
                    if (markerName == TintedFigure && !accessory) part.material.color = partnerTint;
                }
                var animator = figure.GetComponent<Animator>();
                if (animator != null)
                    animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(resource);
            }
        }
    }

    private static Material CreateMarkerMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material material = new Material(shader) { color = color };
        material.enableInstancing = true;
        return material;
    }

    private void ConfigureCamera()
    {
        Camera camera = Camera.main;
        if (camera == null)
            return;

        camera.transform.position = cameraPosition;
        camera.transform.rotation = Quaternion.LookRotation(cameraTarget - cameraPosition, Vector3.up);
        camera.fieldOfView = cameraFieldOfView;
        camera.nearClipPlane = 0.1f;
        float courtDiagonal = Mathf.Sqrt(courtLength * courtLength + courtWidth * courtWidth);
        camera.farClipPlane = Mathf.Max(camera.farClipPlane, courtDiagonal * 3f);
    }

    private void FaceLabelsToCamera()
    {
        Camera camera = Camera.main;
        if (camera == null)
            return;

        Transform root = transform.Find(MarkersRootName);
        if (root == null)
            return;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform label = root.GetChild(i).Find("Label");
            if (label != null)
                label.rotation = Quaternion.LookRotation(camera.transform.position - label.position, Vector3.up);
        }
    }
}
