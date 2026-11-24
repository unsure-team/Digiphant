using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Marks any object as something an <see cref="EdibleEater"/> can eat, like a reusable Blueprint component.
/// Add it to a prefab instance (a mushroom, fruit, grass tuft); no collider is needed.
/// When eaten, the object shrinks into the eater's mouth, its renderers and colliders switch off,
/// and it can optionally grow back later.
/// </summary>
[DisallowMultipleComponent]
[ExecuteAlways] // registers in Edit mode too, so editor validation can find edibles; animation runs only in Play mode
public sealed class Edible : MonoBehaviour
{
    static readonly List<Edible> available = new List<Edible>();
    /// <summary>Every enabled edible that can currently be eaten. Eaters search this instead of physics.</summary>
    public static IReadOnlyList<Edible> Available => available;

    [Tooltip("How much this food is worth. Eaters add it to their running total.")]
    public float nutrition = 1f;
    [Tooltip("Extra reach for large food: added to the eater's reach radius.")]
    [Min(0f)] public float extraReach = 0f;
    [Tooltip("Optional point the eater measures to, for example the mushroom cap. Defaults to this transform.")]
    public Transform bitePoint;

    [Header("Being eaten")]
    [Tooltip("Seconds to shrink away after being bitten.")]
    [Min(0f)] public float consumeSeconds = 0.4f;
    [Tooltip("Move toward the eater's mouth while shrinking.")]
    public bool pullTowardMouth = true;
    [Tooltip("Seconds before it grows back. 0 means it never comes back.")]
    [Min(0f)] public float respawnSeconds = 0f;
    [Tooltip("Seconds to grow back to full size after respawning.")]
    [Min(0f)] public float regrowSeconds = 1f;

    [Header("Events")]
    public UnityEvent onEaten = new UnityEvent();
    public UnityEvent onRespawned = new UnityEvent();

    enum State { Ready, BeingEaten, Gone, Regrowing }
    State state = State.Ready;
    float timer;
    Vector3 restPosition, restScale, consumeStartPosition;
    Transform mouth;
    Renderer[] renderers;
    Collider[] colliders;
    bool captured;

    /// <summary>True while it can be bitten.</summary>
    public bool IsAvailable => isActiveAndEnabled && state == State.Ready;
    public Vector3 BitePosition => bitePoint ? bitePoint.position : transform.position;
    /// <summary>Who ate it last, or null.</summary>
    public EdibleEater LastEater { get; private set; }

    void OnEnable()
    {
        if (state == State.Ready && !available.Contains(this)) available.Add(this);
    }

    void OnDisable() => available.Remove(this);

    void CaptureRest()
    {
        if (captured) return;
        captured = true;
        restPosition = transform.position;
        restScale = transform.localScale;
        renderers = GetComponentsInChildren<Renderer>(true);
        colliders = GetComponentsInChildren<Collider>(true);
    }

    /// <summary>
    /// Called by an eater. Returns false if it was already eaten. Plays the shrink and raises onEaten.
    /// </summary>
    public bool Consume(EdibleEater eater)
    {
        if (!IsAvailable) return false;
        CaptureRest();
        LastEater = eater;
        mouth = eater ? eater.Mouth : null;
        consumeStartPosition = transform.position;
        available.Remove(this);
        timer = 0f;
        state = State.BeingEaten;
        if (consumeSeconds <= 0f) FinishConsume();
        onEaten.Invoke();
        return true;
    }

    /// <summary>Brings it back at once, ignoring respawnSeconds. Useful for resetting a level.</summary>
    public void Respawn()
    {
        if (state == State.Ready) return;
        CaptureRest();
        transform.position = restPosition;
        SetVisible(true);
        timer = 0f;
        state = regrowSeconds > 0f ? State.Regrowing : State.Ready;
        transform.localScale = regrowSeconds > 0f ? Vector3.zero : restScale;
        if (state == State.Ready) BecomeReady();
    }

    void Update()
    {
        if (state == State.Ready || !Application.isPlaying) return;
        timer += Time.deltaTime;
        switch (state)
        {
            case State.BeingEaten:
                float t = Mathf.Clamp01(timer / consumeSeconds);
                float eased = t * t;
                transform.localScale = Vector3.LerpUnclamped(restScale, Vector3.zero, eased);
                if (pullTowardMouth && mouth)
                    transform.position = Vector3.Lerp(consumeStartPosition, mouth.position, eased);
                if (t >= 1f) FinishConsume();
                break;
            case State.Gone:
                if (respawnSeconds > 0f && timer >= respawnSeconds) Respawn();
                break;
            case State.Regrowing:
                float g = Mathf.Clamp01(timer / regrowSeconds);
                transform.localScale = restScale * Mathf.SmoothStep(0f, 1f, g);
                if (g >= 1f) BecomeReady();
                break;
        }
    }

    void FinishConsume()
    {
        transform.localScale = restScale;
        transform.position = restPosition;
        SetVisible(false);
        timer = 0f;
        state = State.Gone;
    }

    void BecomeReady()
    {
        transform.localScale = restScale;
        state = State.Ready;
        if (isActiveAndEnabled && !available.Contains(this)) available.Add(this);
        onRespawned.Invoke();
    }

    void SetVisible(bool visible)
    {
        foreach (var r in renderers) if (r) r.enabled = visible;
        foreach (var c in colliders) if (c) c.enabled = visible;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f);
        Gizmos.DrawWireSphere(BitePosition, Mathf.Max(0.1f, extraReach));
    }
}
