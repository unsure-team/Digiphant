using DigiPhant;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

/// <summary>
/// Title menu over a sleeping elephant (Figma frame "M2 · Menu idle"). The game opens with the camera on the sleeping
/// elephant and the menu on top. The player chooses RESUME, NEW GAME or EXIT and holds to confirm, which fills the
/// option's confirm bar. RESUME and NEW GAME wake the elephant: the menu fades, the elephant gets up, the camera swings
/// round behind it into the follow camera, and then the player takes control. EXIT quits.
///
/// Choose: Left/Right arrows or A/D, mouse hover, or lean left/right (DigiPhant camera, after setting a neutral pose).
/// Confirm: hold Space or Enter, hold the mouse button on an option, or raise either hand.
/// </summary>
[DefaultExecutionOrder(200)] // After ForestElephantCamera (100), so the wake swing can steer where the camera ends up.
[ExecuteAlways] // Outside Play Mode only the menu's look is set up (live scene, shades, layout); nothing in the scene changes.
public sealed class ElephantWakeMenu : MonoBehaviour
{
    public enum Option { Resume, NewGame, Exit }
    public enum State { Menu, Waking, Playing }

    [Header("Scene")]
    public UIDocument document;
    public ForestElephantMotor elephant;
    [Tooltip("The gameplay camera. It is switched off while the menu is up and blended into when the elephant wakes.")]
    public ForestElephantCamera followCamera;
    [Tooltip("Optional. Lean to choose and raise a hand to confirm.")]
    public DigiPhantController gestures;
    [Tooltip("Optional. When set, leaning to choose reads its steering mapping, so the menu turns the same way as the " +
             "elephant (the camera image is unmirrored, so leaning right reads as negative unless the mapping flips it).")]
    public ElephantCameraLocomotion steering;

    [Header("Menu camera (around the sleeping elephant)")]
    [Tooltip("Degrees from the elephant's heading. 180 is in front of it, looking back at it.")]
    public float menuYaw = 180f;
    [Range(-10f, 60f)] public float menuPitch = 9.5f;
    [Min(1f)] public float menuDistance = 14.6f;
    [Tooltip("Height above the elephant's feet that the camera looks at.")]
    public float menuLookHeight = 2.3f;
    [Tooltip("Slow side-to-side drift of the menu camera, in degrees. 0 keeps it still.")]
    [Range(0f, 10f)] public float menuSwayDegrees = 1.5f;
    [Min(1f)] public float menuSwaySeconds = 14f;

    [Header("\"WAKE THE ELEPHANT\" breathing")]
    [Tooltip("How much the subtitle grows at the top of each breath. 0 turns the breathing off.")]
    [Range(0f, 0.3f)] public float subtitleBreathScale = 0.06f;
    [Tooltip("Seconds for one breath in and out.")]
    [Min(0.2f)] public float subtitleBreathSeconds = 3f;

    [Header("Choosing")]
    public Option startOption = Option.NewGame;
    [Tooltip("Seconds of holding to confirm an option.")]
    [Min(0.1f)] public float holdSeconds = 1.2f;
    [Tooltip("Seconds for a full bar to empty after letting go.")]
    [Min(0.05f)] public float drainSeconds = 0.4f;
    public Key[] leftKeys = { Key.LeftArrow, Key.A };
    public Key[] rightKeys = { Key.RightArrow, Key.D };
    public Key[] confirmKeys = { Key.Space, Key.Enter, Key.NumpadEnter };

    [Header("Gestures (DigiPhant camera)")]
    public bool useGestures = true;
    [Min(1)] public int performer = 1;
    [Tooltip("Lean past this (from the neutral pose) to move one option left or right.")]
    [Range(0.05f, 1f)] public float leanThreshold = 0.35f;
    [Tooltip("Lean must come back under this before the next step.")]
    [Range(0f, 1f)] public float leanRearm = 0.15f;
    [Tooltip("Raise either hand above this (from the neutral pose) to hold confirm.")]
    [Range(0.05f, 1f)] public float handThreshold = 0.5f;
    [Tooltip("With two or more people the confirm bar splits into one segment per performer: each fills while that " +
             "person raises a hand, and the option is chosen once every segment is full. A segment turns red while " +
             "the camera cannot see its performer. Leaning to choose follows the elephant's steering performer.")]
    public bool groupConfirm = true;

    [Header("Waking")]
    [Min(0.05f)] public float menuFadeSeconds = 0.6f;
    [Tooltip("Seconds for the camera to swing from the menu view into the follow camera.")]
    [Min(0.1f)] public float cameraSwingSeconds = 3f;
    [Tooltip("Extra pitch at the middle of the swing, so the camera rises over the bushes on its way round.")]
    [Range(0f, 45f)] public float swingRise = 18f;
    [Tooltip("Which way the camera swings round the elephant when the start and end are about opposite: 1 or -1.")]
    public int swingSide = -1;

    public State CurrentState { get; private set; } = State.Menu;
    public Option Selected { get; private set; }
    /// <summary>Confirm bar of the selected option, 0..1.</summary>
    public float Progress { get; private set; }
    /// <summary>Group confirm: fill of each performer's segment (0..1), index 0 = P1.</summary>
    public float SegmentProgress(int performerIndex) => performerIndex >= 0 && performerIndex < groupProgress.Length ? groupProgress[performerIndex] : 0f;
    /// <summary>Segments in the confirm bar (1 = a single bar).</summary>
    public int SegmentCount { get; private set; } = 1;
    private readonly float[] groupProgress = new float[4];
    private readonly bool[] groupVisible = { true, true, true, true };
    /// <summary>The option that woke the elephant (Resume or NewGame) once the menu is confirmed.</summary>
    public Option Chosen { get; private set; }

    // Figma "Menu Option v2" colors: the selected option is outlined and its confirm bar shows.
    static readonly Color SelectedBorder = new Color32(0xF7, 0xFB, 0xEE, 0xFF);
    static readonly Color SelectedFill = new Color(1f, 1f, 1f, 0.12f);
    static readonly Color SelectedText = Color.white;
    static readonly Color SelectedTrack = new Color(1f, 1f, 1f, 0.2f);
    static readonly Color IdleText = new Color32(0xF2, 0xF7, 0xEA, 0xFF);
    static readonly Color BarColor = new Color32(0xD6, 0xF5, 0x7A, 0xFF);
    // Group confirm: the segment of a performer the camera cannot see.
    static readonly Color MissingTrack = new Color(1f, 0.35f, 0.3f, 0.55f);
    static readonly string[] OptionTexts = { "RESUME", "NEW GAME", "EXIT" };
    const string SubtitleText = "WAKE THE ELEPHANT";

    private sealed class OptionView
    {
        public VisualElement box, track, fill;
        public Label label;
        public VisualElement[] segments, segmentFills; // group confirm, one per performer
    }

    private readonly OptionView[] options = new OptionView[3];
    private VisualElement menuRoot;
    private VisualElement menuScreen; // full-screen container of the Figma frame and its shades
    private VisualElement menuFrame;  // the 1920x1080 Figma frame
    private Label subtitle;
    private float breathTime;
    private Camera viewCamera;
    private Rect fittedRect = new Rect(-1f, -1f, -1f, -1f);
    private Vector2 fittedPanel;
    private bool pointerHolding;
    private bool leanArmed = true;
    private float stateTime;
    private float swingTime;
    private bool followCameraActionCamera;
    private Transform cameraTransform;
    private bool started;
    private float menuSway;

    private void Reset()
    {
        document = GetComponent<UIDocument>();
        elephant = FindAnyObjectByType<ForestElephantMotor>();
        followCamera = FindAnyObjectByType<ForestElephantCamera>();
        gestures = FindAnyObjectByType<DigiPhantController>();
        steering = FindAnyObjectByType<ElephantCameraLocomotion>();
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorApplication.update -= EditModePreview;
            UnityEditor.EditorApplication.update += EditModePreview;
            return;
        }
#endif
        // UIDocument rebuilds its tree when re-enabled; the first bind happens in Start, once it surely exists.
        if (started && document) BindMenu(document.rootVisualElement);
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditModePreview;
#endif
    }

    // Outside Play Mode the Game view shows the menu as it looks in game: no screenshot background, full-screen shades,
    // centred on the camera view. UIDocument rebuilds its tree whenever the UXML or USS changes, so check every tick.
    private void EditModePreview()
    {
        if (Application.isPlaying || !this || !document) return;
        VisualElement root = document.rootVisualElement;
        if (root == null) return;
        if (root != menuRoot || root.Q(className: "main-menu__vignette") == null)
        {
            BindMenu(root);
            // The Game view does not redraw on its own outside Play Mode, so without this it keeps showing the
            // Figma screenshot it drew before the swap until something else repaints it.
#if UNITY_EDITOR
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
#endif
        }
        if (!viewCamera)
        {
            if (followCamera) viewCamera = followCamera.GetComponent<Camera>();
            else if (Camera.main) viewCamera = Camera.main;
        }
        FitToCameraView();
    }

    private void Start()
    {
        if (!Application.isPlaying) return;
        // ForestElephantMotor.Start has respawned the elephant by now (Start runs in execution order),
        // so putting it to sleep here sticks.
        if (document) BindMenu(document.rootVisualElement);
        started = true;
        if (followCamera) cameraTransform = followCamera.transform;
        else if (elephant && elephant.cameraTransform) cameraTransform = elephant.cameraTransform;
        else if (Camera.main) cameraTransform = Camera.main.transform;
        if (cameraTransform) viewCamera = cameraTransform.GetComponent<Camera>();
        EnterMenu();
    }

    /// <summary>Shows the menu over the sleeping elephant. Called at start; call it again to return to the title.</summary>
    public void EnterMenu()
    {
        CurrentState = State.Menu;
        stateTime = 0f;
        Progress = 0f;
        pointerHolding = false;
        Select(startOption);
        if (menuRoot != null)
        {
            menuRoot.style.display = DisplayStyle.Flex;
            menuRoot.style.opacity = 1f;
        }
        if (elephant)
        {
            elephant.InputLocked = true;
            elephant.StartAsleep();
        }
        if (followCamera) followCamera.enabled = false;
        PlaceMenuCamera();
    }

    private void Update()
    {
        if (!started) return;
        FitToCameraView();
        float dt = Time.unscaledDeltaTime;
        stateTime += dt;
        switch (CurrentState)
        {
            case State.Menu: UpdateMenu(dt); Breathe(dt); break;
            case State.Waking: UpdateWaking(); break;
        }
    }

    private void LateUpdate()
    {
        if (!started) return;
        if (CurrentState == State.Menu) PlaceMenuCamera();
        else if (swingTime < cameraSwingSeconds) SwingCamera(Time.unscaledDeltaTime);
    }

    private void UpdateMenu(float dt)
    {
        Keyboard keyboard = Application.isFocused ? Keyboard.current : null;
        int step = 0;
        bool holding = pointerHolding;
        if (keyboard != null)
        {
            if (AnyPressed(keyboard, leftKeys)) step--;
            if (AnyPressed(keyboard, rightKeys)) step++;
            holding |= AnyHeld(keyboard, confirmKeys);
        }

        if (useGestures && gestures && gestures.inputMode == InputMode.Camera && gestures.IsCalibrated)
        {
            float now = Time.realtimeSinceStartup;
            if (ReadLean(now, out float lean))
            {
                if (leanArmed && Mathf.Abs(lean) >= leanThreshold)
                {
                    step += lean > 0f ? 1 : -1;
                    leanArmed = false;
                }
                else if (Mathf.Abs(lean) <= leanRearm) leanArmed = true;
            }
            if (SegmentCount <= 1) holding |= HandUp(performer, now);
        }

        if (step != 0)
        {
            Select((Option)Mathf.Clamp((int)Selected + step, 0, OptionTexts.Length - 1));
            if (!pointerHolding) holding = false; // A new choice starts from an empty bar.
        }

        SetSegmentCount(groupConfirm && gestures ? Mathf.Clamp(gestures.performerCount, 1, 4) : 1);
        if (SegmentCount <= 1)
            Progress = holding
                ? Mathf.MoveTowards(Progress, 1f, dt / holdSeconds)
                : Mathf.MoveTowards(Progress, 0f, dt / drainSeconds);
        else
        {
            // Each performer fills their own segment; keys and the mouse fill them all.
            bool camera = useGestures && gestures && gestures.inputMode == InputMode.Camera;
            float now = Time.realtimeSinceStartup;
            float least = 1f;
            for (int i = 0; i < SegmentCount; i++)
            {
                groupVisible[i] = !camera || gestures.IsTracked(i + 1, now);
                bool up = holding || (camera && gestures.IsCalibrated && HandUp(i + 1, now));
                groupProgress[i] = up
                    ? Mathf.MoveTowards(groupProgress[i], 1f, dt / holdSeconds)
                    : Mathf.MoveTowards(groupProgress[i], 0f, dt / drainSeconds);
                least = Mathf.Min(least, groupProgress[i]);
            }
            Progress = least;
        }
        ShowProgress();
        if (Progress >= 1f) Confirm(Selected);
    }

    private bool HandUp(int who, float now) =>
        (gestures.TryReadMovement(who, Movement.LeftHandHeight, now, out float leftHand) && leftHand >= handThreshold) ||
        (gestures.TryReadMovement(who, Movement.RightHandHeight, now, out float rightHand) && rightHand >= handThreshold);

    private void SetSegmentCount(int count)
    {
        if (count == SegmentCount) return;
        SegmentCount = count;
        for (int i = 0; i < groupProgress.Length; i++) groupProgress[i] = 0f;
        Progress = 0f;
        BuildSegments();
        Select(Selected);
    }

    // One segment per performer inside each option's confirm track (the Figma single fill is hidden meanwhile).
    private void BuildSegments()
    {
        foreach (OptionView view in options)
        {
            if (view?.track == null) continue;
            if (view.segments != null) foreach (VisualElement old in view.segments) old.parent?.RemoveFromHierarchy();
            view.segments = view.segmentFills = null;
            if (view.fill != null) view.fill.style.display = SegmentCount > 1 ? DisplayStyle.None : DisplayStyle.Flex;
            if (SegmentCount <= 1) continue;
            view.segments = new VisualElement[SegmentCount];
            view.segmentFills = new VisualElement[SegmentCount];
            float share = 100f / SegmentCount;
            for (int i = 0; i < SegmentCount; i++)
            {
                // A slot of the track, an inset bar inside it (leaves a small gap between segments), and its fill.
                var slot = new VisualElement { name = "confirm-segment-P" + (i + 1), pickingMode = PickingMode.Ignore };
                slot.style.position = Position.Absolute;
                slot.style.top = 0f; slot.style.bottom = 0f;
                slot.style.left = Length.Percent(share * i);
                slot.style.width = Length.Percent(share);
                var segment = new VisualElement { pickingMode = PickingMode.Ignore };
                segment.style.position = Position.Absolute;
                segment.style.top = 0f; segment.style.bottom = 0f;
                segment.style.left = i == 0 ? 0f : 3f;
                segment.style.right = i == SegmentCount - 1 ? 0f : 3f;
                segment.style.overflow = Overflow.Hidden;
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.style.position = Position.Absolute;
                fill.style.left = 0f; fill.style.top = 0f; fill.style.bottom = 0f;
                fill.style.width = Length.Percent(0f);
                segment.Add(fill);
                slot.Add(segment);
                view.track.Add(slot);
                view.segments[i] = segment;
                view.segmentFills[i] = fill;
            }
        }
    }

    // "WAKE THE ELEPHANT" slowly grows and shrinks like a sleeping breath, about its centre.
    private void Breathe(float dt)
    {
        if (subtitle == null) return;
        breathTime += dt;
        // 0..1..0 over one breath, eased at both ends so it lingers at the smallest and largest size.
        float phase = 0.5f - 0.5f * Mathf.Cos(breathTime * Mathf.PI * 2f / subtitleBreathSeconds);
        float scale = 1f + subtitleBreathScale * phase;
        subtitle.style.scale = new Scale(new Vector2(scale, scale));
    }

    // Lean to the performer's right is positive. Uses the elephant's steering mapping when there is one, so flipping
    // its direction (or changing its body source) changes the menu too.
    private bool ReadLean(float now, out float lean)
    {
        if (steering && steering.steering != null && steering.steering.sources != null && steering.steering.sources.Length > 0)
            return steering.steering.TryRead(gestures, now, out lean);
        return gestures.TryReadMovement(performer, Movement.Lean, now, out lean);
    }

    /// <summary>Acts on an option at once, as if its bar had filled.</summary>
    public void Confirm(Option option)
    {
        if (CurrentState != State.Menu) return;
        if (option == Option.Exit)
        {
            Progress = 0f;
            ShowProgress();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
            return;
        }

        Chosen = option;
        CurrentState = State.Waking;
        stateTime = 0f;
        swingTime = 0f;
        pointerHolding = false;
        if (elephant) elephant.WakeUp();
        if (followCamera)
        {
            // The follow camera works out where it wants to be; the swing blends into that. Its action camera would
            // frame the get-up from the side, so keep it off until the elephant is standing.
            followCameraActionCamera = followCamera.actionCamera;
            followCamera.actionCamera = false;
            followCamera.enabled = true;
        }
    }

    private void UpdateWaking()
    {
        if (menuRoot != null)
        {
            float alpha = 1f - Mathf.Clamp01(stateTime / menuFadeSeconds);
            menuRoot.style.opacity = alpha;
            if (alpha <= 0f) menuRoot.style.display = DisplayStyle.None;
        }

        bool standing = !elephant || !elephant.IsLyingDown;
        if (standing && swingTime >= cameraSwingSeconds && stateTime >= menuFadeSeconds)
        {
            CurrentState = State.Playing;
            if (elephant) elephant.InputLocked = false;
            if (followCamera) followCamera.actionCamera = followCameraActionCamera;
        }
    }

    // ---- Camera ----

    private Vector3 MenuLookPoint() => elephant.transform.position + Vector3.up * menuLookHeight;

    private void MenuPose(out Vector3 position, out Quaternion rotation)
    {
        menuSway = menuSwayDegrees * Mathf.Sin(stateTime * Mathf.PI * 2f / menuSwaySeconds);
        rotation = Quaternion.Euler(menuPitch, elephant.transform.eulerAngles.y + menuYaw + menuSway, 0f);
        position = MenuLookPoint() - rotation * Vector3.forward * menuDistance;
    }

    private void PlaceMenuCamera()
    {
        if (!elephant || !cameraTransform) return;
        MenuPose(out Vector3 position, out Quaternion rotation);
        cameraTransform.SetPositionAndRotation(position, rotation);
    }

    // Swings from the menu view round the elephant into wherever the follow camera has just put itself this frame.
    private void SwingCamera(float dt)
    {
        if (!elephant || !cameraTransform) { swingTime = cameraSwingSeconds; return; }
        swingTime += dt;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(swingTime / cameraSwingSeconds));
        Vector3 endPosition = cameraTransform.position;
        Quaternion endRotation = cameraTransform.rotation;
        if (t >= 1f) return;

        // The menu view as it was when the menu closed (menuSway stops updating then).
        Quaternion startRotation = Quaternion.Euler(menuPitch, elephant.transform.eulerAngles.y + menuYaw + menuSway, 0f);
        Vector3 startLook = MenuLookPoint();
        Vector3 startPosition = startLook - startRotation * Vector3.forward * menuDistance;

        // Orbit about a point above the elephant: blend yaw, pitch and distance, rising over the middle of the swing.
        Vector3 endLook = followCamera && followCamera.target ? followCamera.target.position + followCamera.targetOffset : startLook;
        Vector3 look = Vector3.Lerp(startLook, endLook, t);
        Spherical(startPosition - startLook, out float yawA, out float pitchA, out float distA);
        Spherical(endPosition - endLook, out float yawB, out float pitchB, out float distB);
        float turn = Mathf.DeltaAngle(yawA, yawB);
        if (Mathf.Abs(turn) > 150f) turn = swingSide >= 0 ? Mathf.Abs(turn) : -Mathf.Abs(turn);
        float yaw = yawA + turn * t;
        float pitch = Mathf.Lerp(pitchA, pitchB, t) + swingRise * Mathf.Sin(t * Mathf.PI);
        float dist = Mathf.Lerp(distA, distB, t);
        Vector3 position = look + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * dist;

        // Aim at the look point, easing into the follow camera's own small offsets by the end.
        Quaternion aim = Quaternion.LookRotation(look - position, Vector3.up);
        Quaternion endAim = Quaternion.LookRotation(endLook - endPosition, Vector3.up);
        Quaternion endOffset = endRotation * Quaternion.Inverse(endAim);
        cameraTransform.SetPositionAndRotation(position, Quaternion.Slerp(Quaternion.identity, endOffset, t) * aim);
    }

    // Direction from the look point to the camera as yaw/pitch (pitch positive above) and distance.
    private static void Spherical(Vector3 offset, out float yaw, out float pitch, out float distance)
    {
        distance = offset.magnitude;
        yaw = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        pitch = distance > 0.0001f ? Mathf.Asin(Mathf.Clamp(offset.y / distance, -1f, 1f)) * Mathf.Rad2Deg : 0f;
    }

    // ---- UI ----

    private void BindMenu(VisualElement root)
    {
        menuRoot = root;
        menuFrame = root.Q(className: FrameClass);
        menuScreen = menuFrame?.parent;
        subtitle = root.Query<Label>().Where(l => l.text == SubtitleText).First();
        fittedRect = new Rect(-1f, -1f, -1f, -1f);
        ShowLiveScene(root);
        for (int i = 0; i < OptionTexts.Length; i++)
        {
            options[i] = null;
            Label label = root.Query<Label>().Where(l => l.text == OptionTexts[i]).First();
            if (label == null || label.parent == null) continue;
            VisualElement box = label.parent;
            VisualElement track = box.childCount > 1 ? box[1] : null;
            options[i] = new OptionView { box = box, label = label, track = track, fill = track != null && track.childCount > 0 ? track[0] : null };

            var option = (Option)i;
            box.RegisterCallback<PointerEnterEvent>(_ => { if (CurrentState == State.Menu && Selected != option) Select(option); });
            box.RegisterCallback<PointerDownEvent>(_ => { if (CurrentState == State.Menu) { Select(option); pointerHolding = true; } });
            box.RegisterCallback<PointerUpEvent>(_ => pointerHolding = false);
            box.RegisterCallback<PointerLeaveEvent>(_ => pointerHolding = false);
        }
        // A rebuilt tree has fresh option elements: put the group segments back.
        if (SegmentCount > 1) BuildSegments();
    }

    // The Figma frame carries a screenshot of the scene as its background, and its vignette and top shade are fixed
    // 1920x1080 images. In game the real scene shows through, and the shades are drawn here from gradient textures
    // stretched over the whole game view, so they fit any screen size and aspect.
    private void ShowLiveScene(VisualElement root)
    {
        if (menuFrame == null || menuScreen == null) return;
        menuFrame.style.backgroundImage = StyleKeyword.None;
        foreach (VisualElement child in menuFrame.Children())
            if (child.childCount == 0 && !(child is TextElement)) child.style.display = DisplayStyle.None;

        if (!vignetteTexture) vignetteTexture = MakeVignette();
        if (!topShadeTexture) topShadeTexture = MakeTopShade();
        menuScreen.Insert(0, Shade("main-menu__top-shade", topShadeTexture, TopShadeHeight));
        menuScreen.Insert(0, Shade("main-menu__vignette", vignetteTexture, 1f));
    }

    // Figma: "Vignette" radial gradient over the frame, #0B2412 clear at 45% to 85% at the edge;
    // "Top shade" #0B2412 70% at the top to clear at 620 of 1080 px.
    private static readonly Color32 ShadeColor = new Color32(0x0B, 0x24, 0x12, 0xFF);
    private const float VignetteInner = 0.45f, VignetteAlpha = 0.85f, TopShadeAlpha = 0.7f, TopShadeHeight = 620f / 1080f;
    private Texture2D vignetteTexture, topShadeTexture;

    private static VisualElement Shade(string className, Texture2D texture, float heightShare)
    {
        var shade = new VisualElement { name = className, pickingMode = PickingMode.Ignore };
        shade.AddToClassList(className);
        shade.style.position = Position.Absolute;
        shade.style.left = shade.style.top = 0f;
        shade.style.width = Length.Percent(100f);
        shade.style.height = Length.Percent(heightShare * 100f);
        shade.style.backgroundImage = texture;
        shade.style.backgroundSize = new BackgroundSize(Length.Percent(100f), Length.Percent(100f));
        return shade;
    }

    private static Texture2D MakeVignette()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Menu Vignette", hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
            float t = Mathf.InverseLerp(VignetteInner, 1f, Mathf.Sqrt(u * u + v * v));
            Color32 c = ShadeColor;
            c.a = (byte)Mathf.RoundToInt(t * VignetteAlpha * 255f);
            pixels[y * size + x] = c;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static Texture2D MakeTopShade()
    {
        const int height = 128;
        var texture = new Texture2D(1, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Menu Top Shade", hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[height];
        for (int y = 0; y < height; y++)
        {
            Color32 c = ShadeColor;
            c.a = (byte)Mathf.RoundToInt((y + 0.5f) / height * TopShadeAlpha * 255f); // texture rows run bottom to top
            pixels[y] = c;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDestroy()
    {
        DestroyTexture(vignetteTexture);
        DestroyTexture(topShadeTexture);
    }

    private static void DestroyTexture(Texture2D texture)
    {
        if (!texture) return;
        if (Application.isPlaying) Destroy(texture);
        else DestroyImmediate(texture);
    }

    // The game view is the camera's viewport, which DigiPhant shrinks to the right of its control panel. Keep the menu
    // centred on that part of the screen, and scale the frame down when it is narrower or shorter than 1920x1080.
    private void FitToCameraView()
    {
        if (menuScreen == null || menuFrame == null || menuRoot == null) return;
        Rect view = viewCamera ? viewCamera.rect : new Rect(0f, 0f, 1f, 1f);
        Vector2 panel = new Vector2(menuRoot.layout.width, menuRoot.layout.height);
        if (view == fittedRect && panel == fittedPanel) return;
        fittedRect = view;
        fittedPanel = panel;
        menuScreen.style.left = Length.Percent(view.x * 100f);
        menuScreen.style.right = Length.Percent((1f - view.xMax) * 100f);
        menuScreen.style.top = Length.Percent((1f - view.yMax) * 100f);
        menuScreen.style.bottom = Length.Percent(view.y * 100f);
        if (float.IsNaN(panel.x) || panel.x <= 0f || panel.y <= 0f) { fittedPanel = Vector2.zero; return; }
        float fit = Mathf.Min(1f, panel.x * view.width / 1920f, panel.y * view.height / 1080f);
        menuFrame.style.scale = new Scale(new Vector2(fit, fit));
    }

    private const string FrameClass = "m2-menu-idle-orbit-270-side-view";

    private void Select(Option option)
    {
        if (Selected != option)
        {
            Progress = 0f;
            for (int i = 0; i < groupProgress.Length; i++) groupProgress[i] = 0f;
        }
        Selected = option;
        for (int i = 0; i < options.Length; i++)
        {
            OptionView view = options[i];
            if (view == null) continue;
            bool on = i == (int)option;
            Color border = on ? SelectedBorder : Color.clear;
            view.box.style.borderTopColor = view.box.style.borderBottomColor = border;
            view.box.style.borderLeftColor = view.box.style.borderRightColor = border;
            view.box.style.backgroundColor = on ? SelectedFill : Color.clear;
            view.label.style.color = on ? SelectedText : IdleText;
            if (view.track != null) view.track.style.backgroundColor = on ? SelectedTrack : Color.clear;
            if (view.fill != null) view.fill.style.backgroundColor = on ? BarColor : Color.clear;
            if (view.segments != null)
                for (int k = 0; k < view.segments.Length; k++)
                    view.segmentFills[k].style.backgroundColor = on ? BarColor : Color.clear;
        }
        ShowProgress();
    }

    private void ShowProgress()
    {
        for (int i = 0; i < options.Length; i++)
        {
            OptionView view = options[i];
            if (view?.segments != null)
            {
                bool on = i == (int)Selected;
                if (view.track != null) view.track.style.backgroundColor = Color.clear;
                for (int k = 0; k < view.segments.Length; k++)
                {
                    view.segments[k].style.backgroundColor = !on ? Color.clear : groupVisible[k] ? SelectedTrack : MissingTrack;
                    view.segmentFills[k].style.width = Length.Percent((on ? groupProgress[k] : 0f) * 100f);
                }
                continue;
            }
            if (view?.fill == null) continue;
            float value = i == (int)Selected ? Progress : 0f;
            view.fill.style.width = Length.Percent(value * 100f);
        }
    }

    private static bool AnyPressed(Keyboard keyboard, Key[] keys)
    {
        foreach (Key key in keys) if (key != Key.None && keyboard[key].wasPressedThisFrame) return true;
        return false;
    }

    private static bool AnyHeld(Keyboard keyboard, Key[] keys)
    {
        foreach (Key key in keys) if (key != Key.None && keyboard[key].isPressed) return true;
        return false;
    }
}
