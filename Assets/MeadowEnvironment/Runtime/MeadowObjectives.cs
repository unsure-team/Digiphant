using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// A short chain of objectives in the meadow, shown the way open-world games show a tracked quest: a light pillar
/// over the target, an on-screen marker with the distance that slides to the screen edge (with an arrow) when the
/// target is off-screen or behind, a banner with the current goal, and the target on the minimap.
/// An objective is done when the elephant reaches it, or reaches it and does its action (drink, eat...).
/// Waits for the title menu (if any) to finish before showing anything.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class MeadowObjectives : MonoBehaviour
{
    [System.Serializable]
    public sealed class Objective
    {
        public string title = "Go here";
        public Transform target;
        [Min(0.5f)] public float radius = 5f;
        [Tooltip("None: arriving is enough. Otherwise the elephant must do this action inside the radius.")]
        public ElephantAction action = ElephantAction.None;
        [Tooltip("Shown inside the radius while the action is still to do, e.g. \"Press Q to drink\".")]
        public string actionHint;
        [Tooltip("Shown when it is done.")]
        public string doneText = "ARRIVED";
    }

    public Objective[] objectives = new Objective[0];
    public ForestElephantMotor elephant;
    [Tooltip("Optional. With an eater, an Eat objective is done when it eats something inside the radius.")]
    public EdibleEater eater;
    [Tooltip("Optional. Nothing shows until the menu has woken the elephant.")]
    public ElephantWakeMenu menu;
    public Camera viewCamera;
    [Tooltip("Optional. Shows the current target on the minimap.")]
    public MeadowMinimap minimap;

    [Header("Look")]
    public Font font;
    public Color accent = new Color32(0xFF, 0xD2, 0x6A, 0xFF);
    public Material beaconMaterial;
    [Min(1f)] public float beaconHeight = 40f;
    [Min(0.1f)] public float beaconRadius = 0.9f;
    [Tooltip("Height above the target where the on-screen marker points.")]
    public float markerHeight = 3f;
    [Min(0f)] public float edgeMargin = 70f;
    [Min(0.5f)] public float doneMessageSeconds = 2.5f;

    public int CurrentIndex { get; private set; }
    public bool AllDone => CurrentIndex >= objectives.Length;
    public Objective Current => AllDone ? null : objectives[CurrentIndex];
    /// <summary>Flat distance from the elephant to the current target, or -1.</summary>
    public float CurrentDistance { get; private set; } = -1f;
    public bool MarkerOnScreen { get; private set; }

    VisualElement root, marker, icon, arrow, banner, toast;
    Label distanceLabel, bannerStep, bannerTitle, bannerHint, toastLabel;
    GameObject beacon;
    Mesh beaconMesh;
    float toastUntil;
    bool actionSeen;
    int eatenAtStart;

    void OnEnable()
    {
        BuildUi();
        if (eater) eater.onAte.AddListener(OnAte);
    }

    void OnDisable()
    {
        if (eater) eater.onAte.RemoveListener(OnAte);
        if (minimap) minimap.objective = null;
        if (beacon) beacon.SetActive(false);
    }

    void OnDestroy()
    {
        if (beaconMesh) Destroy(beaconMesh);
    }

    void Start()
    {
        if (!viewCamera) viewCamera = Camera.main;
        StartObjective(0);
    }

    bool Playing => !menu || menu.CurrentState == ElephantWakeMenu.State.Playing;

    void Update()
    {
        bool show = Playing && elephant;
        if (root != null) root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (show) FitToCameraView();
        if (beacon) beacon.SetActive(show && !AllDone);
        if (minimap) minimap.objective = show && !AllDone ? Current.target : null;
        if (!show) return;

        if (toast != null)
        {
            float left = toastUntil - Time.unscaledTime;
            toast.style.opacity = Mathf.Clamp01(left / 0.5f) * Mathf.Clamp01((doneMessageSeconds - left) / 0.25f + 0.2f);
            toast.style.display = left > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        }

        if (AllDone)
        {
            marker.style.display = DisplayStyle.None;
            banner.style.display = DisplayStyle.None;
            CurrentDistance = -1f;
            return;
        }

        Objective goal = Current;
        if (!goal.target) { Complete(); return; }
        Vector3 to = goal.target.position - elephant.transform.position;
        to.y = 0f;
        CurrentDistance = to.magnitude;
        bool inside = CurrentDistance <= goal.radius;
        FadeBeacon(Mathf.InverseLerp(goal.radius * 0.8f, goal.radius * 2.5f, CurrentDistance));

        if (inside && IsDone(goal)) Complete();
        else
        {
            bannerHint.text = inside && goal.action != ElephantAction.None ? goal.actionHint : "";
            bannerHint.style.display = bannerHint.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            PlaceMarker(goal);
        }
    }

    bool IsDone(Objective goal)
    {
        if (goal.action == ElephantAction.None) return true;
        // With an eater, eating means actually eating something here (the bite lands partway through the clip).
        if (goal.action == ElephantAction.Eat && eater) return ateHere && eater.EatenCount > eatenAtStart;
        // Otherwise the action must start inside the radius and play to its end.
        ElephantAction now = elephant.CurrentAction;
        if (now == goal.action || elephant.PendingAction == goal.action) actionSeen = true;
        else if (actionSeen) return true;
        return false;
    }

    bool ateHere;
    void OnAte(Edible food)
    {
        Objective goal = Current;
        if (goal == null || !goal.target || goal.action != ElephantAction.Eat) return;
        Vector3 d = food.transform.position - goal.target.position;
        d.y = 0f;
        if (d.magnitude <= goal.radius * 1.5f) ateHere = true;
    }

    void Complete()
    {
        Objective goal = Current;
        ShowToast(goal != null ? goal.doneText : "ARRIVED");
        StartObjective(CurrentIndex + 1);
    }

    /// <summary>Jumps to an objective (0-based). Past the last one, everything is done.</summary>
    public void StartObjective(int index)
    {
        CurrentIndex = Mathf.Clamp(index, 0, objectives.Length);
        actionSeen = ateHere = false;
        eatenAtStart = eater ? eater.EatenCount : 0;
        if (AllDone)
        {
            if (beacon) beacon.SetActive(false);
            return;
        }
        Objective goal = Current;
        bannerStep.text = $"{CurrentIndex + 1}/{objectives.Length}";
        bannerTitle.text = goal.title;
        banner.style.display = DisplayStyle.Flex;
        PlaceBeacon(goal);
    }

    // ---- world beacon ----

    void PlaceBeacon(Objective goal)
    {
        if (!beaconMaterial || !goal.target) return;
        if (!beacon)
        {
            beacon = new GameObject("Objective Beacon");
            beacon.AddComponent<MeshFilter>().sharedMesh = beaconMesh = BuildPillar(24);
            var r = beacon.AddComponent<MeshRenderer>();
            r.sharedMaterial = beaconMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        beacon.transform.SetPositionAndRotation(goal.target.position, Quaternion.identity);
        beacon.transform.localScale = new Vector3(beaconRadius, beaconHeight, beaconRadius);
    }

    // Up close the pillar would wash over the view, so it fades out as the elephant reaches the target.
    MaterialPropertyBlock beaconBlock;
    static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    void FadeBeacon(float amount)
    {
        if (!beacon || !beaconMaterial) return;
        beaconBlock ??= new MaterialPropertyBlock();
        beaconBlock.SetFloat(IntensityId, beaconMaterial.GetFloat(IntensityId) * Mathf.Lerp(0.08f, 1f, amount));
        beacon.GetComponent<MeshRenderer>().SetPropertyBlock(beaconBlock);
    }

    static Mesh BuildPillar(int sides)
    {
        var mesh = new Mesh { name = "Objective Pillar" };
        var v = new Vector3[(sides + 1) * 2];
        var n = new Vector3[v.Length];
        var uv = new Vector2[v.Length];
        var tri = new int[sides * 6];
        for (int i = 0; i <= sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 2] = dir; v[i * 2 + 1] = dir + Vector3.up;
            n[i * 2] = n[i * 2 + 1] = dir;
            uv[i * 2] = new Vector2(i / (float)sides, 0f); uv[i * 2 + 1] = new Vector2(i / (float)sides, 1f);
            if (i == sides) break;
            int t = i * 6, b = i * 2;
            tri[t] = b; tri[t + 1] = b + 1; tri[t + 2] = b + 2;
            tri[t + 3] = b + 2; tri[t + 4] = b + 1; tri[t + 5] = b + 3;
        }
        mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = tri;
        mesh.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 1f, 2f));
        return mesh;
    }

    // ---- screen marker ----

    void PlaceMarker(Objective goal)
    {
        var panel = root.panel;
        if (panel == null || !viewCamera) return;
        Vector3 world = goal.target.position + Vector3.up * markerHeight;
        Vector3 sp = viewCamera.WorldToScreenPoint(world);
        bool behind = sp.z < 0f;
        if (behind) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; }
        Vector2 p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(sp.x, Screen.height - sp.y)) - viewOrigin;
        Rect area = root.layout;
        if (float.IsNaN(area.width) || area.width <= 0f) return;
        var min = new Vector2(edgeMargin, edgeMargin + 40f);
        var max = new Vector2(area.width - edgeMargin, area.height - edgeMargin);
        Vector2 centre = (min + max) * 0.5f;

        bool onScreen = !behind && p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y;
        MarkerOnScreen = onScreen;
        if (!onScreen)
        {
            // Slide out from the centre along the direction to the target until it meets the screen edge.
            Vector2 d = p - centre;
            if (behind && d.y < 0f) d.y = -d.y * 0.2f + 1f; // behind: point to the bottom edge side, not the top
            if (d.sqrMagnitude < 0.01f) d = Vector2.down;
            float sx = d.x != 0f ? (max.x - centre.x) / Mathf.Abs(d.x) : float.PositiveInfinity;
            float sy = d.y != 0f ? (max.y - centre.y) / Mathf.Abs(d.y) : float.PositiveInfinity;
            p = centre + d * Mathf.Min(sx, sy);
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + 90f; // arrow art points up
            arrow.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
        }
        arrow.style.display = onScreen ? DisplayStyle.None : DisplayStyle.Flex;
        marker.style.display = DisplayStyle.Flex;
        marker.style.left = p.x - 40f;
        marker.style.top = p.y - 24f;
        distanceLabel.text = Mathf.RoundToInt(CurrentDistance) + " m";
    }

    // The UI covers only the camera's part of the screen (the DigiPhant panel can take the left side).
    Vector2 viewOrigin;
    void FitToCameraView()
    {
        var panel = root.panel;
        if (panel == null || !viewCamera) return;
        Rect px = viewCamera.pixelRect;
        Vector2 tl = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(px.xMin, Screen.height - px.yMax));
        Vector2 br = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(px.xMax, Screen.height - px.yMin));
        viewOrigin = tl;
        root.style.left = tl.x;
        root.style.top = tl.y;
        root.style.width = br.x - tl.x;
        root.style.height = br.y - tl.y;
    }

    // ---- UI ----

    void BuildUi()
    {
        var doc = GetComponent<UIDocument>();
        var docRoot = doc.rootVisualElement;
        if (docRoot == null) return;
        docRoot.Clear();
        root = new VisualElement { name = "objectives", pickingMode = PickingMode.Ignore };
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = 0f;
        root.style.width = root.style.height = new Length(100f, LengthUnit.Percent);
        docRoot.Add(root);

        // Banner, top centre.
        banner = new VisualElement { pickingMode = PickingMode.Ignore };
        banner.style.position = Position.Absolute;
        banner.style.top = 22f;
        banner.style.left = 0f; banner.style.right = 0f;
        banner.style.alignItems = Align.Center;
        root.Add(banner);
        var pill = new VisualElement { pickingMode = PickingMode.Ignore };
        pill.style.flexDirection = FlexDirection.Row;
        pill.style.alignItems = Align.Center;
        pill.style.backgroundColor = new Color(0.08f, 0.12f, 0.06f, 0.55f);
        pill.style.paddingLeft = 18f; pill.style.paddingRight = 22f; pill.style.paddingTop = 8f; pill.style.paddingBottom = 8f;
        Radius(pill, 22f);
        banner.Add(pill);
        bannerStep = Text("", 22f, accent);
        bannerStep.style.marginRight = 14f;
        pill.Add(bannerStep);
        bannerTitle = Text("", 28f, Color.white);
        pill.Add(bannerTitle);
        bannerHint = Text("", 24f, accent);
        bannerHint.style.marginTop = 8f;
        bannerHint.style.backgroundColor = new Color(0.08f, 0.12f, 0.06f, 0.55f);
        bannerHint.style.paddingLeft = 14f; bannerHint.style.paddingRight = 14f; bannerHint.style.paddingTop = 4f; bannerHint.style.paddingBottom = 4f;
        Radius(bannerHint, 14f);
        banner.Add(bannerHint);

        // Marker: diamond icon, arrow (only at the screen edge) and distance.
        marker = new VisualElement { name = "objective-marker", pickingMode = PickingMode.Ignore };
        marker.style.position = Position.Absolute;
        marker.style.width = 80f;
        marker.style.alignItems = Align.Center;
        root.Add(marker);
        var iconBox = new VisualElement { pickingMode = PickingMode.Ignore };
        iconBox.style.width = iconBox.style.height = 48f;
        iconBox.style.alignItems = Align.Center;
        iconBox.style.justifyContent = Justify.Center;
        marker.Add(iconBox);
        arrow = new VisualElement { pickingMode = PickingMode.Ignore };
        arrow.style.position = Position.Absolute;
        arrow.style.left = arrow.style.top = 0f;
        arrow.style.width = arrow.style.height = 48f;
        var tip = new VisualElement { pickingMode = PickingMode.Ignore };
        tip.style.position = Position.Absolute;
        tip.style.left = 17f; tip.style.top = -10f;
        tip.style.width = tip.style.height = 14f;
        tip.style.backgroundColor = accent;
        tip.style.rotate = new Rotate(new Angle(45f, AngleUnit.Degree));
        arrow.Add(tip);
        iconBox.Add(arrow);
        icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.style.width = icon.style.height = 22f;
        icon.style.backgroundColor = accent;
        icon.style.rotate = new Rotate(new Angle(45f, AngleUnit.Degree));
        Border(icon, 3f, new Color(0.1f, 0.12f, 0.05f, 0.85f));
        iconBox.Add(icon);
        distanceLabel = Text("", 22f, Color.white);
        distanceLabel.style.marginTop = -2f;
        distanceLabel.style.textShadow = new TextShadow { offset = new Vector2(0f, 2f), blurRadius = 4f, color = new Color(0f, 0f, 0f, 0.8f) };
        marker.Add(distanceLabel);

        // Done message, upper middle.
        toast = new VisualElement { pickingMode = PickingMode.Ignore };
        toast.style.position = Position.Absolute;
        toast.style.top = new Length(26f, LengthUnit.Percent);
        toast.style.left = 0f; toast.style.right = 0f;
        toast.style.alignItems = Align.Center;
        toast.style.display = DisplayStyle.None;
        root.Add(toast);
        toastLabel = Text("", 72f, accent);
        toastLabel.style.textShadow = new TextShadow { offset = new Vector2(0f, 4f), blurRadius = 10f, color = new Color(0f, 0f, 0f, 0.7f) };
        toast.Add(toastLabel);
    }

    void ShowToast(string text)
    {
        if (toastLabel == null || string.IsNullOrEmpty(text)) return;
        toastLabel.text = text;
        toastUntil = Time.unscaledTime + doneMessageSeconds;
    }

    Label Text(string text, float size, Color color)
    {
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.style.fontSize = size;
        label.style.color = color;
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0f;
        label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0f;
        if (font) label.style.unityFontDefinition = FontDefinition.FromFont(font);
        return label;
    }

    static void Radius(VisualElement e, float r) =>
        e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;

    static void Border(VisualElement e, float width, Color color)
    {
        e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = width;
        e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = color;
    }
}
