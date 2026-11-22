using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(100)]
public sealed class ForestElephantCamera : MonoBehaviour
{
    [System.Serializable]
    public struct ActionFraming
    {
        [Tooltip("Degrees around the elephant from straight behind (180 = straight in front).")]
        [Range(0f, 180f)] public float angle;
        [Min(1f)] public float distance;
        [Range(-10f, 70f)] public float pitch;
        [Tooltip("Height of the point the camera looks at, above the elephant's feet.")]
        public float height;

        public ActionFraming(float angle, float distance, float pitch, float height)
        {
            this.angle = angle;
            this.distance = distance;
            this.pitch = pitch;
            this.height = height;
        }
    }

    public Transform target;
    public Vector3 targetOffset = new Vector3(0f, 2f, 0f);
    [Min(1f)] public float distance = 8f;
    public float yaw;
    [Range(-10f, 70f)] public float pitch = 18f;
    [Min(0f)] public float mouseSensitivity = 0.15f;
    [Min(0.01f)] public float followSmoothTime = 0.12f;
    [Min(0.01f)] public float collisionRadius = 0.25f;
    public LayerMask collisionMask = ~0;

    [Header("Follow")]
    [Tooltip("Swing the camera behind the elephant while it walks forward. Standing, turning on the spot " +
             "and walking backward leave the camera where it is.")]
    public bool followHeading = true;
    [Tooltip("Follow time while walking. Slower feels calmer.")]
    [Min(0.01f)] public float headingFollowTime = 0.9f;
    [Tooltip("Follow time at full run, so the camera keeps up and shows what is ahead.")]
    [Min(0.01f)] public float runFollowTime = 0.4f;
    [Tooltip("Follow time used when the camera has to swing a long way (e.g. from the front back to behind).")]
    [Min(0.01f)] public float headingReturnTime = 1.2f;
    [Tooltip("Forward speed (m/s) above which the camera follows the heading.")]
    [Min(0f)] public float followMinSpeed = 0.15f;
    [Tooltip("Seconds after a manual orbit before the camera starts following the heading again.")]
    [Min(0f)] public float manualOrbitHold = 2f;
    [Tooltip("Small heading changes inside this many degrees do not move the camera, so small steering corrections stay steady.")]
    [Range(0f, 45f)] public float followDeadZone = 15f;
    [Tooltip("After walking this long without turning, the camera recentres even inside the dead zone.")]
    [Min(0f)] public float recenterDelay = 1f;
    [Tooltip("Seconds for the camera to ease into and out of following, so leaving the dead zone is not a jolt.")]
    [Min(0.01f)] public float followEaseTime = 0.35f;
    [Tooltip("Smooths the camera's turning speed. Higher is softer but trails more.")]
    [Min(0.01f)] public float turnRateSmoothTime = 0.15f;
    [Tooltip("Fastest the camera swings while following, in degrees per second.")]
    [Min(1f)] public float maxFollowRate = 120f;

    [Header("Turning look-ahead")]
    [Tooltip("At a full walking or running turn, the camera trails the heading by this many degrees, showing the inside of the bend.")]
    [Range(0f, 40f)] public float turnLagAngle = 12f;
    [Tooltip("At a full turn, the look-at point shifts this far toward the turn, leaving room on screen for where the elephant is going.")]
    [Min(0f)] public float turnLookAhead = 1.5f;
    [Min(0.01f)] public float lookAheadSmoothTime = 0.5f;

    [Header("Collision")]
    [Tooltip("Collide with trees, rocks and bushes too. Off: the camera passes through them and they turn see-through instead; " +
             "it only collides with terrain and walls.")]
    public bool collideWithFadeable = false;
    [Tooltip("Seconds for the camera to move back out after an obstacle pushed it in.")]
    [Min(0.01f)] public float collisionReturnTime = 0.4f;
    [Tooltip("Gap kept between the camera and the elephant's body, in metres.")]
    [Min(0f)] public float bodyClearance = 0.5f;
    [Tooltip("If an obstacle would push the camera into the elephant, tilt up to this pitch to look over it instead.")]
    [Range(0f, 89f)] public float maxAvoidPitch = 75f;
    [Min(0.01f)] public float avoidPitchSmoothTime = 0.3f;

    [Header("See-through")]
    [Tooltip("Whole trees, rocks and bushes (Forest Toon materials) that block the view of the elephant turn see-through.")]
    public bool fadeOccluders = true;
    [Tooltip("Opacity of a blocking object (0 = hidden). Drawn with a fine dither pattern.")]
    [Range(0f, 1f)] public float fadeMinOpacity = 0.45f;
    [Tooltip("Seconds to fade out or back in.")]
    [Min(0.01f)] public float fadeTime = 0.25f;
    [Tooltip("An object stays faded this long after it stops blocking, so it does not flicker at the edge.")]
    [Min(0f)] public float fadeHoldTime = 0.3f;

    [Header("Running")]
    [Tooltip("Extra distance at full run.")]
    [Min(0f)] public float runExtraDistance = 1.3f;
    [Tooltip("Extra field of view (degrees) at full run.")]
    [Range(0f, 20f)] public float runExtraFov = 6f;
    [Min(0.01f)] public float runBlendTime = 0.6f;

    [Header("Zoom")]
    [Min(1f)] public float minDistance = 4f;
    [Min(1f)] public float maxDistance = 14f;
    [Tooltip("Zoom change per scroll unit (one mouse wheel notch is about 120 units).")]
    [Min(0f)] public float zoomSensitivity = 0.0012f;
    [Min(0.01f)] public float zoomSmoothTime = 0.15f;

    [Header("Action camera")]
    [Tooltip("When the elephant eats, drinks, trumpets, attacks or lies down, swing to a front three-quarter view.")]
    public bool actionCamera = true;
#if ENABLE_INPUT_SYSTEM
    public Key actionCameraKey = Key.V;
    [Tooltip("Frees the cursor for on-screen panels (like Escape), or resumes mouse look.")]
    public Key freeCursorKey = Key.Tab;
#endif
    [Min(0.01f)] public float actionBlendTime = 0.9f;
    public ActionFraming eatFraming = new ActionFraming(130f, 6f, 8f, 1.4f);
    public ActionFraming drinkFraming = new ActionFraming(130f, 6f, 8f, 1.4f);
    public ActionFraming trumpetFraming = new ActionFraming(135f, 7f, 4f, 2.4f);
    public ActionFraming attackFraming = new ActionFraming(120f, 7.5f, 12f, 2f);
    public ActionFraming lieDownFraming = new ActionFraming(110f, 9f, 25f, 1.2f);

    public ForestElephantMotor Motor => motor;
    public float CurrentDistance => currentDistance;
    public float TargetDistance => targetDistance;
    public float ActionBlend => actionBlend;
    public float EffectivePitch => Mathf.Lerp(pitch, framing.pitch, actionBlend);
    /// <summary>Camera distance this frame before collision, including zoom, run pull-back and action framing.</summary>
    public float EffectiveDistance => Mathf.Lerp(currentDistance > 0f ? currentDistance : distance, framing.distance, actionBlend)
                                      + runExtraDistance * runAmount * (1f - actionBlend);
    /// <summary>How far, in metres, the look-at point is shifted toward the elephant's right (negative: left).</summary>
    public float LookAheadOffset => lookAhead;
    /// <summary>0 at walking speed or slower, 1 at full run, smoothed.</summary>
    public float RunAmount => runAmount;
    /// <summary>True while the camera is swinging back behind the elephant.</summary>
    public bool Following => following;
    /// <summary>Camera turning speed from following, in degrees per second.</summary>
    public float FollowRate => followRate;
    /// <summary>0..1, how strongly the camera is following the heading this frame.</summary>
    public float FollowEngage => followEngage;

    /// <summary>Extra pitch currently added to look over the elephant because an obstacle pushed the camera in.</summary>
    public float AvoidPitch => avoidPitch;
    /// <summary>Distance from the look-at point to the camera this frame, after collision.</summary>
    public float PlacedDistance => placedDistance;
    /// <summary>The elephant's body box in its own space, used to keep the camera outside it.</summary>
    public Bounds BodyBounds => bodyBounds;
    /// <summary>Number of see-through objects found in the scene.</summary>
    public int FadeGroupCount => fadeGroups.Count;
    /// <summary>Number of see-through objects with a baked volume (the rest use a rough ellipsoid).</summary>
    public int BakedFadeGroupCount { get; private set; }

    public static readonly int ObjectFadeId = Shader.PropertyToID("_ObjectFade");

    /// <summary>Opacity of the see-through object this renderer belongs to (1 if it is not one).</summary>
    public float FadeOpacityOf(Renderer renderer) =>
        renderer && rendererGroups.TryGetValue(renderer, out FadeGroup group) ? group.opacity : 1f;

    /// <summary>True if the camera collides with this collider (false for see-through objects unless collideWithFadeable).</summary>
    public bool IsCameraObstacle(Collider collider)
    {
        if (!collider || !collider.enabled || collider.isTrigger) return false;
        if (target && (collider.transform == target || collider.transform.IsChildOf(target))) return false;
        return collideWithFadeable || !colliderGroups.ContainsKey(collider);
    }

    /// <summary>True if a point is inside the elephant's body box (plus clearance).</summary>
    public bool InsideElephant(Vector3 worldPoint)
    {
        if (!target) return false;
        Vector3 p = target.InverseTransformPoint(worldPoint) - bodyBounds.center;
        Vector3 e = bodyBounds.extents + Vector3.one * bodyClearance;
        return Mathf.Abs(p.x) < e.x && Mathf.Abs(p.y) < e.y && Mathf.Abs(p.z) < e.z;
    }
    public string HintText =>
#if ENABLE_INPUT_SYSTEM
        $"Mouse wheel   zoom camera\n{actionCameraKey}   action camera {(actionCamera ? "on" : "off")}";
#else
        "Mouse wheel   zoom camera";
#endif

    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly Collider[] overlaps = new Collider[32];
    private ForestElephantMotor motor;
    private Vector3 followVelocity;
    private Vector3 pivot;
    private bool initialized;
    private bool looking;
    private bool suppressUntilRelease;
    private CursorLockMode previousLock;
    private bool previousVisible;
    private float yawVelocity;
    private float clock;
    private float lastManualOrbit = float.NegativeInfinity;
    private float targetDistance;
    private float currentDistance;
    private float distanceVelocity;
    private float actionBlend;
    private float actionBlendVelocity;
    private ActionFraming framing;
    private float framingSide = 1f;
    private bool actionActive;
    private bool actionOverridden;
    private bool returnBehind;
    private bool following;
    private float lastFollowGoal;
    private float followRate;
    private float followEngage;
    private float followEngageVelocity;
    private bool hasFollowGoal;
    private float straightTime;
    private float lookAhead;
    private float lookAheadVelocity;
    private float runAmount;
    private float runVelocity;
    private Camera cam;
    private float baseFov = -1f;
    private float placedDistance = -1f;
    private float placedVelocity;
    private float avoidPitch;
    private float avoidPitchVelocity;
    private Bounds bodyBounds = new Bounds(new Vector3(0f, 1.7f, 0f), new Vector3(2.5f, 3.4f, 5.5f));

    private sealed class FadeGroup
    {
        public Transform root;
        public readonly List<Renderer> renderers = new List<Renderer>();
        public bool hasColliders;
        public Vector4[] spheres; // baked leaf/rock volume in world space; null = use the ellipsoid fallback
        public Bounds bounds;
        public float opacity = 1f;
        public float lastBlocked = float.NegativeInfinity;
        public bool applied;
        public Material[][] originals;                       // each renderer's own materials while faded
        public readonly Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
    }
    private readonly List<FadeGroup> fadeGroups = new List<FadeGroup>();
    private readonly Dictionary<Renderer, FadeGroup> rendererGroups = new Dictionary<Renderer, FadeGroup>();
    private readonly Dictionary<Collider, FadeGroup> colliderGroups = new Dictionary<Collider, FadeGroup>();
    private readonly List<FadeGroup> activeFades = new List<FadeGroup>();
    private readonly Vector3[] samplePoints = new Vector3[5];
    private bool occludersBuilt;

    private void OnEnable() => SnapToTarget();

    public void SnapToTarget()
    {
        if (!target) return;
        motor = target.GetComponentInParent<ForestElephantMotor>();
        if (!motor) motor = target.GetComponentInChildren<ForestElephantMotor>();
        pivot = target.position + targetOffset;
        followVelocity = Vector3.zero;
        if (followHeading) yaw = target.eulerAngles.y;
        yawVelocity = 0f;
        targetDistance = currentDistance = Mathf.Clamp(distance, minDistance, Mathf.Max(minDistance, maxDistance));
        distanceVelocity = 0f;
        actionBlend = actionBlendVelocity = 0f;
        actionActive = actionOverridden = returnBehind = following = hasFollowGoal = false;
        followRate = followEngage = followEngageVelocity = 0f;
        straightTime = lookAhead = lookAheadVelocity = runAmount = runVelocity = 0f;
        if (!cam) cam = GetComponent<Camera>();
        if (cam && baseFov < 0f) baseFov = cam.fieldOfView;
        if (cam) cam.fieldOfView = baseFov;
        lastManualOrbit = float.NegativeInfinity;
        if (!occludersBuilt) RefreshOccluders();
        MeasureBody();
        placedDistance = -1f;
        placedVelocity = avoidPitch = avoidPitchVelocity = 0f;
        initialized = true;
        PlaceCamera(0f);
    }

    // The elephant's body box in its own space, from its skinned meshes at the current pose.
    private void MeasureBody()
    {
        bool any = false;
        Bounds b = default;
        foreach (SkinnedMeshRenderer skin in target.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            // localBounds is relative to the root bone when there is one, not to the renderer's own transform.
            Transform space = skin.rootBone ? skin.rootBone : skin.transform;
            Bounds local = skin.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = target.InverseTransformPoint(space.TransformPoint(corner));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        if (any) bodyBounds = b;
    }

    /// <summary>
    /// Finds see-through objects: every renderer whose Forest Toon material has _FadeOccluder on, grouped by object
    /// (all LODs of one tree or rock), plus the colliders that belong to them. Call again after adding scenery.
    /// </summary>
    public void RefreshOccluders()
    {
        ClearFades();
        DestroyFadeCopies();
        fadeGroups.Clear();
        rendererGroups.Clear();
        colliderGroups.Clear();
        var roots = new Dictionary<Transform, FadeGroup>();
        foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (target && renderer.transform.IsChildOf(target)) continue;
            if (!IsFadeable(renderer)) continue;
            Transform root = ObjectRoot(renderer.transform);
            if (!roots.TryGetValue(root, out FadeGroup group))
            {
                group = new FadeGroup { root = root, bounds = renderer.bounds };
                roots.Add(root, group);
                fadeGroups.Add(group);
            }
            group.renderers.Add(renderer);
            group.bounds.Encapsulate(renderer.bounds);
            rendererGroups[renderer] = group;
        }
        // Baked volumes (ForestOccluderProxies) in world space; scenery does not move, so this is done once.
        var proxies = Resources.Load<ForestOccluderProxies>(ForestOccluderProxies.ResourcePath);
        BakedFadeGroupCount = 0;
        foreach (FadeGroup group in fadeGroups)
        {
            group.spheres = null;
            if (!proxies) continue;
            Renderer source = null;
            Vector4[] local = null;
            foreach (Renderer renderer in group.renderers)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Vector4[] candidate = filter ? proxies.SpheresFor(filter.sharedMesh) : null;
                if (candidate == null) continue;
                // Prefer the most detailed LOD.
                if (source == null || renderer.name.EndsWith("LOD0")) { source = renderer; local = candidate; }
            }
            if (source == null) continue;
            Vector3 scale = source.transform.lossyScale;
            float radiusScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            group.spheres = new Vector4[local.Length];
            for (int i = 0; i < local.Length; i++)
            {
                Vector3 c = source.transform.TransformPoint(local[i]);
                group.spheres[i] = new Vector4(c.x, c.y, c.z, local[i].w * radiusScale);
            }
            BakedFadeGroupCount++;
        }
        foreach (Collider collider in FindObjectsByType<Collider>(FindObjectsInactive.Include))
        {
            if (collider is CharacterController) continue;
            if (roots.TryGetValue(ObjectRoot(collider.transform), out FadeGroup group))
            {
                colliderGroups[collider] = group;
                group.hasColliders = true;
            }
        }
        occludersBuilt = true;
    }

    private static bool IsFadeable(Renderer renderer)
    {
        foreach (Material material in renderer.sharedMaterials)
            if (material && material.HasProperty(ObjectFadeId) && material.HasProperty("_FadeOccluder") && material.GetFloat("_FadeOccluder") > 0f)
                return true;
        return false;
    }

    // One scenery object: its LOD group (or the renderer itself), widened to the parent when that parent is a small
    // wrapper holding the object's LODs and collision hulls rather than a big folder of many objects.
    private static Transform ObjectRoot(Transform t)
    {
        LODGroup lod = t.GetComponentInParent<LODGroup>();
        Transform root = lod ? lod.transform : t;
        if (root.parent && root.parent.childCount <= 8) root = root.parent;
        return root;
    }

    private void LateUpdate()
    {
        if (!target) return;
        if (!initialized) SnapToTarget();
        ReadInput(out bool held, out Vector2 delta, out float scroll, out bool toggleAction);
        if (toggleAction) actionCamera = !actionCamera;
        Step(Time.deltaTime, held, delta, scroll);
    }

    /// <summary>Advances the camera by one frame with the given input. Used by LateUpdate and by validation.</summary>
    public void Step(float dt, bool orbitHeld, Vector2 orbitDelta, float scroll)
    {
        if (!target) return;
        if (!initialized) SnapToTarget();
        clock += dt;
        UpdateOrbit(orbitHeld, orbitDelta);
        UpdateZoom(dt, scroll);
        UpdateAction(dt);
        UpdateMotionFraming(dt);
        UpdateYaw(dt);
        float height = Mathf.Lerp(targetOffset.y, framing.height, actionBlend);
        Vector3 offset = new Vector3(targetOffset.x, height, targetOffset.z) + target.right * (lookAhead * (1f - actionBlend));
        pivot = Vector3.SmoothDamp(pivot, target.position + offset, ref followVelocity,
            followSmoothTime, Mathf.Infinity, dt);
        PlaceCamera(dt);
        UpdateOccluderFade(dt);
    }

    private void UpdateOrbit(bool held, Vector2 delta)
    {
        // In free-look mode, only Escape or loss of focus suspends mouse look.
        // Left click in ReadInput resumes it; no right-button hold is required.
        bool shouldLook = held && !suppressUntilRelease;
        if (shouldLook && !looking)
        {
            if (Application.isPlaying)
            {
                previousLock = Cursor.lockState;
                previousVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            looking = true;
            delta = Vector2.zero;
        }
        else if (!shouldLook) ReleaseCursor();
        if (!looking) return;
        // Only count actual mouse movement as manual camera input.
        // This preserves idle auto-follow and action-camera framing.
        if (delta.sqrMagnitude < 0.0001f) return;
        lastManualOrbit = clock;
        yawVelocity = 0f;
        returnBehind = false;
        if (actionActive) actionOverridden = true;
        yaw += delta.x * mouseSensitivity;
        pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, -10f, 70f);
    }

    private void UpdateZoom(float dt, float scroll)
    {
        float max = Mathf.Max(minDistance, maxDistance);
        if (targetDistance <= 0f) targetDistance = Mathf.Clamp(distance, minDistance, max);
        if (scroll != 0f)
        {
            targetDistance = Mathf.Clamp(targetDistance * Mathf.Exp(-scroll * zoomSensitivity), minDistance, max);
            distance = targetDistance;
        }
        currentDistance = Mathf.SmoothDamp(currentDistance <= 0f ? targetDistance : currentDistance, targetDistance,
            ref distanceVelocity, zoomSmoothTime, Mathf.Infinity, dt);
    }

    private void UpdateAction(float dt)
    {
        ElephantAction current = motor ? motor.CurrentAction : ElephantAction.None;
        // Eating on the move: keep following from behind while walking forward, frame the face when stopped.
        bool active = current != ElephantAction.None &&
                      !(motor.ActionAllowsMovement && motor.Speed > followMinSpeed);
        if (active && !actionActive)
        {
            // Pick the side the camera is already closer to, so the swing is as short as possible.
            float relative = Mathf.DeltaAngle(target.eulerAngles.y, yaw);
            framingSide = relative >= 0f ? 1f : -1f;
            actionOverridden = false;
        }
        else if (!active && actionActive)
        {
            // Swing back behind once the action ends, unless the player moved the camera themselves.
            if (!actionOverridden && actionCamera && actionBlend > 0.01f) returnBehind = true;
            actionOverridden = false;
        }
        actionActive = active;
        if (active) framing = FramingFor(current);
        float goal = active && actionCamera && !actionOverridden ? 1f : 0f;
        actionBlend = Mathf.Clamp01(Mathf.SmoothDamp(actionBlend, goal, ref actionBlendVelocity, actionBlendTime,
            Mathf.Infinity, dt));
        if (goal == 0f && actionBlend < 0.001f) actionBlend = 0f;
    }

    private void UpdateYaw(float dt)
    {
        float heading = target.eulerAngles.y;
        if (actionActive && actionCamera && !actionOverridden)
        {
            float goal = heading + framing.angle * framingSide;
            yaw = Mathf.SmoothDampAngle(yaw, goal, ref yawVelocity, actionBlendTime, Mathf.Infinity, dt);
            following = hasFollowGoal = false;
            followRate = followEngage = followEngageVelocity = 0f;
            return;
        }
        if (!followHeading || clock - lastManualOrbit <= manualOrbitHold)
        {
            following = hasFollowGoal = false;
            followRate = followEngage = followEngageVelocity = 0f;
            return;
        }
        bool movingForward = !motor || motor.Speed > followMinSpeed;

        // Trail the heading a little in a turn so the inside of the bend is visible.
        float turn = motor ? motor.TurnAmount * Mathf.Clamp01(Mathf.Max(0f, motor.Speed) / Mathf.Max(0.01f, motor.walkSpeed)) : 0f;
        float followGoal = heading - turn * turnLagAngle;
        float gap = Mathf.DeltaAngle(yaw, followGoal);
        float goalRate = hasFollowGoal && dt > 0f ? Mathf.DeltaAngle(lastFollowGoal, followGoal) / dt : 0f;
        lastFollowGoal = followGoal;
        hasFollowGoal = true;
        bool turning = motor && Mathf.Abs(motor.YawRate) > 5f;
        straightTime = turning ? 0f : straightTime + dt;

        if (!movingForward && !returnBehind) following = false;
        // Dead zone with hysteresis: start following beyond the dead zone (or after walking straight for a while),
        // then keep going until the camera is centred.
        else if (!following && (Mathf.Abs(gap) > followDeadZone || (straightTime > recenterDelay && Mathf.Abs(gap) > 1f) || returnBehind))
            following = true;
        else if (following && Mathf.Abs(gap) < 0.5f && !turning)
        {
            following = false;
            returnBehind = false;
        }

        // Ease in and out of following, and smooth the turning speed itself, so the camera accelerates and
        // brakes instead of snapping between still and moving. The goal's own turn rate is fed forward so a
        // steady turn does not leave the camera far behind.
        followEngage = Mathf.Clamp01(Mathf.SmoothDamp(followEngage, following ? 1f : 0f, ref followEngageVelocity,
            followEaseTime, Mathf.Infinity, dt));
        float follow = Mathf.Lerp(headingFollowTime, runFollowTime, runAmount);
        float smooth = Mathf.Lerp(follow, headingReturnTime, Mathf.InverseLerp(30f, 150f, Mathf.Abs(gap)));
        float desired = followEngage * (goalRate * (movingForward ? 1f : 0f) + gap / smooth);
        desired = Mathf.Clamp(desired, -maxFollowRate, maxFollowRate);
        followRate = Mathf.Lerp(followRate, desired, 1f - Mathf.Exp(-dt / turnRateSmoothTime));
        yaw += followRate * dt;
    }

    // Fades whole objects that stand between the camera and the elephant, and fades them back when they no longer do.
    private void UpdateOccluderFade(float dt)
    {
        if (!fadeOccluders || !target)
        {
            ClearFades();
            return;
        }
        Vector3 from = transform.position;
        Vector3 center = target.TransformPoint(bodyBounds.center);
        Vector3 forward = target.forward * (bodyBounds.extents.z * 0.7f);
        Vector3 up = target.up * (bodyBounds.extents.y * 0.6f);
        samplePoints[0] = center;
        samplePoints[1] = center + forward;
        samplePoints[2] = center - forward;
        samplePoints[3] = center + up;
        samplePoints[4] = pivot;
        // Casts miss colliders they start inside, and the camera now passes through trees, so check for that first.
        int inside = Physics.OverlapSphereNonAlloc(from, collisionRadius, overlaps, collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < inside; i++)
            if (colliderGroups.TryGetValue(overlaps[i], out FadeGroup group)) MarkBlocked(group);
        for (int p = 0; p < samplePoints.Length; p++)
        {
            Vector3 point = samplePoints[p];
            Vector3 delta = point - from;
            float length = delta.magnitude;
            if (length < 0.01f) continue;
            Vector3 direction = delta / length;
            int count = Physics.SphereCastNonAlloc(from, 0.2f, direction, hits, length, collisionMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider && colliderGroups.TryGetValue(hits[i].collider, out FadeGroup group)) MarkBlocked(group);
            // Canopies: tree collision hulls only wrap the trunk (or are missing), so also test the sight line against
            // each object's baked volume. It blocks if the line enters that volume before reaching the elephant, even
            // when the elephant stands under the tree. The look-at point leads turns, so it is left out here.
            if (p > 3) continue;
            Ray ray = new Ray(from, direction);
            foreach (FadeGroup group in fadeGroups)
                if (SightBlockedBy(group, ray, length - 0.5f)) MarkBlocked(group);
        }

        float step = dt / Mathf.Max(0.01f, fadeTime);
        for (int i = activeFades.Count - 1; i >= 0; i--)
        {
            FadeGroup group = activeFades[i];
            bool blocked = clock - group.lastBlocked <= fadeHoldTime;
            group.opacity = dt > 0f ? Mathf.MoveTowards(group.opacity, blocked ? fadeMinOpacity : 1f, step) : group.opacity;
            if (group.opacity >= 0.999f && !blocked)
            {
                group.opacity = 1f;
                ApplyFade(group);
                activeFades.RemoveAt(i);
            }
            else ApplyFade(group);
        }
    }

    private static bool SightBlockedBy(FadeGroup group, Ray ray, float before)
    {
        if (before <= 0f) return false;
        Bounds b = group.bounds;
        if (!b.Contains(ray.origin) && !(b.IntersectRay(ray, out float boxEntry) && boxEntry < before)) return false;
        if (group.spheres == null)
            return EllipsoidEntry(ray.origin, ray.direction, b.center, b.extents * 0.8f, out float entry) && entry < before;
        foreach (Vector4 sphere in group.spheres)
        {
            Vector3 toCenter = new Vector3(sphere.x, sphere.y, sphere.z) - ray.origin;
            float along = Vector3.Dot(toCenter, ray.direction);
            float r2 = sphere.w * sphere.w;
            float miss2 = toCenter.sqrMagnitude - along * along;
            if (miss2 > r2) continue;
            float entry = along - Mathf.Sqrt(r2 - miss2);
            if (along + Mathf.Sqrt(r2 - miss2) >= 0f && entry < before) return true;
        }
        return false;
    }

    // Where a ray first enters an axis-aligned ellipsoid (0 if it starts inside). False if it misses or it lies behind.
    private static bool EllipsoidEntry(Vector3 origin, Vector3 direction, Vector3 center, Vector3 radii, out float entry)
    {
        entry = 0f;
        Vector3 o = new Vector3((origin.x - center.x) / radii.x, (origin.y - center.y) / radii.y, (origin.z - center.z) / radii.z);
        Vector3 d = new Vector3(direction.x / radii.x, direction.y / radii.y, direction.z / radii.z);
        float a = Vector3.Dot(d, d), b = Vector3.Dot(o, d), c = Vector3.Dot(o, o) - 1f;
        float disc = b * b - a * c;
        if (disc < 0f) return false;
        float root = Mathf.Sqrt(disc);
        float t0 = (-b - root) / a, t1 = (-b + root) / a;
        if (t1 < 0f) return false;
        entry = Mathf.Max(0f, t0);
        return true;
    }

    private void MarkBlocked(FadeGroup group)
    {
        if (group.lastBlocked < clock - fadeHoldTime && !activeFades.Contains(group)) activeFades.Add(group);
        group.lastBlocked = clock;
    }

    // A faded object swaps to its own copies of its materials with _ObjectFade lowered, and swaps back once opaque.
    // Copies keep the same shader variant and stay on the SRP Batcher. (A MaterialPropertyBlock would take the
    // renderer off the SRP Batcher onto a variant that may still be compiling, which shows as a cyan flash in the editor.)
    private void ApplyFade(FadeGroup group)
    {
        bool faded = group.opacity < 0.999f;
        if (faded && !group.applied)
        {
            group.originals = new Material[group.renderers.Count][];
            for (int r = 0; r < group.renderers.Count; r++)
            {
                Renderer renderer = group.renderers[r];
                if (!renderer) continue;
                Material[] own = renderer.sharedMaterials;
                group.originals[r] = own;
                var swapped = new Material[own.Length];
                for (int m = 0; m < own.Length; m++) swapped[m] = FadedCopy(group, own[m]);
                renderer.sharedMaterials = swapped;
            }
            group.applied = true;
        }
        if (faded)
        {
            foreach (Material copy in group.clones.Values) copy.SetFloat(ObjectFadeId, group.opacity);
        }
        else if (group.applied)
        {
            for (int r = 0; r < group.renderers.Count; r++)
                if (group.renderers[r] && group.originals[r] != null) group.renderers[r].sharedMaterials = group.originals[r];
            group.originals = null;
            group.applied = false;
        }
    }

    private static Material FadedCopy(FadeGroup group, Material original)
    {
        if (!original || !original.HasProperty(ObjectFadeId)) return original;
        if (!group.clones.TryGetValue(original, out Material copy))
        {
            copy = new Material(original) { name = original.name + " (see-through)", hideFlags = HideFlags.DontSave };
            group.clones.Add(original, copy);
        }
        return copy;
    }

    private void DestroyFadeCopies()
    {
        foreach (FadeGroup group in fadeGroups)
        {
            foreach (Material copy in group.clones.Values)
                if (copy) { if (Application.isPlaying) Destroy(copy); else DestroyImmediate(copy); }
            group.clones.Clear();
        }
    }

    private void ClearFades()
    {
        foreach (FadeGroup group in activeFades)
        {
            group.opacity = 1f;
            group.lastBlocked = float.NegativeInfinity;
            ApplyFade(group);
        }
        activeFades.Clear();
    }

    // Look-ahead toward the turn and the running pull-back, both smoothed.
    private void UpdateMotionFraming(float dt)
    {
        float forward = motor ? Mathf.Max(0f, motor.Speed) : 0f;
        float moving = motor ? Mathf.Clamp01(forward / Mathf.Max(0.01f, motor.walkSpeed)) : 0f;
        float aheadGoal = motor ? motor.TurnAmount * moving * turnLookAhead : 0f;
        lookAhead = Mathf.SmoothDamp(lookAhead, aheadGoal, ref lookAheadVelocity, lookAheadSmoothTime, Mathf.Infinity, dt);
        float runGoal = motor ? Mathf.InverseLerp(motor.walkSpeed, motor.runSpeed, forward) : 0f;
        runAmount = Mathf.Clamp01(Mathf.SmoothDamp(runAmount, runGoal, ref runVelocity, runBlendTime, Mathf.Infinity, dt));
        if (!cam) cam = GetComponent<Camera>();
        if (cam)
        {
            if (baseFov < 0f) baseFov = cam.fieldOfView;
            cam.fieldOfView = baseFov + runExtraFov * runAmount * (1f - actionBlend);
        }
    }

    private ActionFraming FramingFor(ElephantAction action)
    {
        switch (action)
        {
            case ElephantAction.Eat: return eatFraming;
            case ElephantAction.Drink: return drinkFraming;
            case ElephantAction.Trumpet: return trumpetFraming;
            case ElephantAction.Attack: return attackFraming;
            default: return lieDownFraming;
        }
    }

    private void ReadInput(out bool held, out Vector2 delta, out float scroll, out bool toggleAction)
    {
        held = false;
        delta = Vector2.zero;
        scroll = 0f;
        toggleAction = false;
        bool escape = false;
        if (!Application.isFocused) return;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            held = true; // Free mouse-look: no right mouse button needed.
            delta = Mouse.current.delta.ReadValue();
            scroll = Mouse.current.scroll.ReadValue().y;
            if (Mouse.current.leftButton.wasPressedThisFrame && ClickResumesLook(Mouse.current.position.ReadValue()))
                suppressUntilRelease = false; // Click the 3D view to re-lock after Escape; panel clicks stay free.
        }
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            escape = keyboard.escapeKey.wasPressedThisFrame;
            if (actionCameraKey != Key.None) toggleAction = keyboard[actionCameraKey].wasPressedThisFrame;
            if (freeCursorKey != Key.None && keyboard[freeCursorKey].wasPressedThisFrame)
                suppressUntilRelease = !suppressUntilRelease;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        held = true; // Free mouse-look: no right mouse button needed.
        if (Input.GetMouseButtonDown(0) && ClickResumesLook(Input.mousePosition))
            suppressUntilRelease = false; // Click the 3D view to re-lock after Escape; panel clicks stay free.
        delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        scroll = Input.mouseScrollDelta.y * 120f;
        escape = Input.GetKeyDown(KeyCode.Escape);
#endif
        if (escape) suppressUntilRelease = true;
    }

    private void PlaceCamera(float dt)
    {
        float basePitch = EffectivePitch;
        float wanted = EffectiveDistance;

        // If an obstacle would push the camera into the elephant, tilt up until it clears the body.
        float neededPitch = 0f;
        if (ClearDistance(basePitch, wanted) < BodyExit(basePitch))
        {
            neededPitch = Mathf.Max(0f, maxAvoidPitch - basePitch);
            for (float extra = 5f; basePitch + extra <= maxAvoidPitch; extra += 5f)
                if (ClearDistance(basePitch + extra, wanted) >= BodyExit(basePitch + extra)) { neededPitch = extra; break; }
        }
        // Tilt up quickly (the camera is being squeezed), settle back down slowly.
        float tiltTime = neededPitch > avoidPitch ? avoidPitchSmoothTime * 0.35f : avoidPitchSmoothTime;
        avoidPitch = dt > 0f
            ? Mathf.SmoothDamp(avoidPitch, neededPitch, ref avoidPitchVelocity, tiltTime, Mathf.Infinity, dt)
            : neededPitch;

        float finalPitch = basePitch + avoidPitch;
        float allowed = ClearDistance(finalPitch, wanted);
        // Move in at once so the camera never ends up inside an obstacle; ease back out.
        if (placedDistance < 0f || dt <= 0f || allowed <= placedDistance)
        {
            placedDistance = allowed;
            placedVelocity = 0f;
        }
        else placedDistance = Mathf.SmoothDamp(placedDistance, allowed, ref placedVelocity, collisionReturnTime, Mathf.Infinity, dt);
        // Never stop inside the body, even when nothing else fits.
        placedDistance = Mathf.Max(placedDistance, Mathf.Min(BodyExit(finalPitch) + 0.05f, wanted));

        Quaternion rotation = Quaternion.Euler(finalPitch, yaw, 0f);
        transform.SetPositionAndRotation(pivot + rotation * Vector3.back * placedDistance, rotation);
    }

    // How far the camera can go back from the look-at point at this pitch before hitting a camera obstacle.
    private float ClearDistance(float atPitch, float wanted)
    {
        Vector3 direction = Quaternion.Euler(atPitch, yaw, 0f) * Vector3.back;
        float allowed = wanted;
        int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, direction, hits, wanted,
            collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IsCameraObstacle(hits[i].collider)) continue;
            // A zero-distance hit means the cast started inside the collider; skip it rather than collapsing to 0.
            if (hits[i].distance <= 0f && hits[i].point == Vector3.zero) continue;
            allowed = Mathf.Min(allowed, Mathf.Max(0.3f, hits[i].distance - 0.08f));
        }
        return allowed;
    }

    // Distance from the look-at point, along the camera direction at this pitch, to just outside the elephant's body.
    private float BodyExit(float atPitch)
    {
        if (!target) return 0f;
        Vector3 direction = target.InverseTransformDirection(Quaternion.Euler(atPitch, yaw, 0f) * Vector3.back);
        Vector3 origin = target.InverseTransformPoint(pivot) - bodyBounds.center;
        Vector3 extents = bodyBounds.extents + Vector3.one * bodyClearance;
        float exit = float.PositiveInfinity, enter = float.NegativeInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = origin[axis], d = direction[axis], e = extents[axis];
            if (Mathf.Abs(d) < 1e-5f)
            {
                if (Mathf.Abs(o) > e) return 0f; // parallel and outside this slab: the ray never enters the body
                continue;
            }
            float t1 = (-e - o) / d, t2 = (e - o) / d;
            enter = Mathf.Max(enter, Mathf.Min(t1, t2));
            exit = Mathf.Min(exit, Mathf.Max(t1, t2));
        }
        return exit > Mathf.Max(0f, enter) ? exit : 0f;
    }

    // A click only resumes mouse look inside this camera's viewport. Overlays that shrink the viewport,
    // such as the DigiPhant control panel, keep their area clickable while the cursor is free.
    private bool ClickResumesLook(Vector2 screenPosition)
    {
        if (!cam) cam = GetComponent<Camera>();
        return !cam || cam.pixelRect.Contains(screenPosition);
    }

    private void ReleaseCursor()
    {
        if (!looking) return;
        if (Application.isPlaying)
        {
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
        }
        looking = false;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) return;
        ReleaseCursor();
        suppressUntilRelease = true;
    }

    private void OnDestroy()
    {
        ClearFades();
        DestroyFadeCopies();
    }

    private void OnDisable()
    {
        ReleaseCursor();
        ClearFades();
        if (cam && baseFov > 0f) cam.fieldOfView = baseFov;
    }
}
