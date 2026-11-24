using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// Corner minimap: a top-down picture of the play area baked in the editor (no extra camera at runtime), with a
/// north-up arrow for the player and dots for the animals. The picture covers <see cref="worldMin"/> to
/// <see cref="worldMin"/> + <see cref="worldSize"/> on the X/Z plane. Press <see cref="toggleKey"/> to show or hide it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public sealed class MeadowMinimap : MonoBehaviour
{
    [Header("Map picture")]
    public Texture2D map;
    [Tooltip("World X/Z at the picture's bottom-left corner.")]
    public Vector2 worldMin;
    [Tooltip("World width (X) and depth (Z) the picture covers.")]
    public Vector2 worldSize = new Vector2(100f, 100f);

    [Header("Markers")]
    public Transform player;
    [Tooltip("Optional. Every Animator under this shows as a dot.")]
    public Transform animalsRoot;
    public Color playerColor = new Color32(0xFF, 0xF4, 0xD6, 0xFF);
    public Color animalColor = new Color32(0xF2, 0x9B, 0x38, 0xFF);

    [Header("Layout (panel pixels at 1920x1080)")]
    [Min(80f)] public float longSide = 280f;
    [Min(0f)] public float margin = 24f;
    public Key toggleKey = Key.N;

    [Header("Objective")]
    [Tooltip("Current target (set by MeadowObjectives). Stays on the map's edge when it lies outside the picture.")]
    public Transform objective;
    public Color objectiveColor = new Color32(0xFF, 0xD2, 0x6A, 0xFF);
    [Tooltip("Optional. The minimap hides until the menu has woken the elephant.")]
    public ElephantWakeMenu menu;

    VisualElement frame, playerMarker, objectiveMarker;
    readonly List<(Transform target, VisualElement dot)> animalDots = new List<(Transform, VisualElement)>();
    Texture2D arrowTexture;
    Vector2 mapPixels;
    bool hiddenByKey;

    void OnEnable()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        if (root == null || !map) return;
        root.Clear();
        animalDots.Clear();

        float aspect = worldSize.x / Mathf.Max(0.01f, worldSize.y);
        mapPixels = aspect >= 1f ? new Vector2(longSide, longSide / aspect) : new Vector2(longSide * aspect, longSide);

        frame = new VisualElement { name = "minimap", pickingMode = PickingMode.Ignore };
        frame.style.position = Position.Absolute;
        frame.style.right = margin;
        frame.style.top = margin;
        frame.style.width = mapPixels.x;
        frame.style.height = mapPixels.y;
        frame.style.backgroundImage = map;
        frame.style.overflow = Overflow.Hidden;
        SetRadius(frame, 14f);
        SetBorder(frame, 3f, new Color(0.96f, 0.99f, 0.89f, 0.9f));
        root.Add(frame);

        if (animalsRoot)
            foreach (var animator in animalsRoot.GetComponentsInChildren<Animator>())
            {
                var dot = Dot(7f, animalColor);
                frame.Add(dot);
                animalDots.Add((animator.transform, dot));
            }

        objectiveMarker = new VisualElement { name = "objective", pickingMode = PickingMode.Ignore };
        objectiveMarker.style.position = Position.Absolute;
        objectiveMarker.style.width = objectiveMarker.style.height = 13f;
        objectiveMarker.style.backgroundColor = objectiveColor;
        objectiveMarker.style.rotate = new Rotate(new Angle(45f, AngleUnit.Degree));
        SetBorder(objectiveMarker, 2f, new Color(0.1f, 0.12f, 0.05f, 0.9f));
        objectiveMarker.style.display = DisplayStyle.None;
        frame.Add(objectiveMarker);

        if (!arrowTexture) arrowTexture = MakeArrow(64);
        playerMarker = new VisualElement { name = "player", pickingMode = PickingMode.Ignore };
        playerMarker.style.position = Position.Absolute;
        playerMarker.style.width = playerMarker.style.height = 22f;
        playerMarker.style.backgroundImage = arrowTexture;
        playerMarker.style.unityBackgroundImageTintColor = playerColor;
        frame.Add(playerMarker);

        var north = new Label("N") { pickingMode = PickingMode.Ignore };
        north.style.position = Position.Absolute;
        north.style.top = 4f;
        north.style.left = 0f;
        north.style.right = 0f;
        north.style.unityTextAlign = TextAnchor.UpperCenter;
        north.style.color = new Color(1f, 1f, 1f, 0.85f);
        north.style.fontSize = 14f;
        north.style.unityFontStyleAndWeight = FontStyle.Bold;
        frame.Add(north);
    }

    void OnDestroy()
    {
        if (arrowTexture) Destroy(arrowTexture);
    }

    void Update()
    {
        if (frame == null) return;
        var keyboard = Application.isFocused ? Keyboard.current : null;
        if (keyboard != null && toggleKey != Key.None && keyboard[toggleKey].wasPressedThisFrame) hiddenByKey = !hiddenByKey;
        bool playing = !menu || menu.CurrentState == ElephantWakeMenu.State.Playing;
        frame.style.display = playing && !hiddenByKey ? DisplayStyle.Flex : DisplayStyle.None;

        if (objective)
        {
            Vector2 p = MapPoint(objective.position);
            const float inset = 10f;
            p.x = Mathf.Clamp(p.x, inset, mapPixels.x - inset);
            p.y = Mathf.Clamp(p.y, inset, mapPixels.y - inset);
            objectiveMarker.style.left = p.x - 6.5f;
            objectiveMarker.style.top = p.y - 6.5f;
            objectiveMarker.style.display = DisplayStyle.Flex;
        }
        else objectiveMarker.style.display = DisplayStyle.None;

        if (player)
        {
            Place(playerMarker, player.position, 22f);
            playerMarker.style.rotate = new Rotate(new Angle(player.eulerAngles.y, AngleUnit.Degree));
        }
        foreach (var (target, dot) in animalDots)
            if (target) Place(dot, target.position, 7f);
    }

    /// <summary>Panel position inside the map (0..width, 0..height, y down) of a world point.</summary>
    public Vector2 MapPoint(Vector3 world) => new Vector2(
        (world.x - worldMin.x) / worldSize.x * mapPixels.x,
        (1f - (world.z - worldMin.y) / worldSize.y) * mapPixels.y);

    void Place(VisualElement element, Vector3 world, float size)
    {
        Vector2 p = MapPoint(world);
        element.style.left = p.x - size * 0.5f;
        element.style.top = p.y - size * 0.5f;
    }

    static VisualElement Dot(float size, Color color)
    {
        var dot = new VisualElement { pickingMode = PickingMode.Ignore };
        dot.style.position = Position.Absolute;
        dot.style.width = dot.style.height = size;
        dot.style.backgroundColor = color;
        SetRadius(dot, size * 0.5f);
        SetBorder(dot, 1f, new Color(0f, 0f, 0f, 0.5f));
        return dot;
    }

    static void SetRadius(VisualElement e, float r) =>
        e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = r;

    static void SetBorder(VisualElement e, float width, Color color)
    {
        e.style.borderTopWidth = e.style.borderBottomWidth = e.style.borderLeftWidth = e.style.borderRightWidth = width;
        e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = color;
    }

    // White arrow pointing up (north = the player's forward at yaw 0), with a dark rim so it reads on any ground.
    static Texture2D MakeArrow(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Minimap Arrow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var px = new Color32[size * size];
        Vector2 tip = new Vector2(0.5f, 0.95f), left = new Vector2(0.12f, 0.08f), right = new Vector2(0.88f, 0.08f), notch = new Vector2(0.5f, 0.3f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
            bool inside = InTriangle(p, tip, left, notch) || InTriangle(p, tip, notch, right);
            bool rim = !inside && (InTriangle(p, tip + new Vector2(0f, 0.04f), left + new Vector2(-0.05f, -0.04f), notch + new Vector2(0f, -0.05f)) ||
                                   InTriangle(p, tip + new Vector2(0f, 0.04f), notch + new Vector2(0f, -0.05f), right + new Vector2(0.05f, -0.04f)));
            px[y * size + x] = inside ? new Color32(255, 255, 255, 255) : rim ? new Color32(20, 30, 20, 200) : new Color32(0, 0, 0, 0);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
        bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(neg && pos);
    }

    static float Sign(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
}
