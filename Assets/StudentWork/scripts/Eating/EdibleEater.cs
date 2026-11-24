using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Lets this object eat any <see cref="Edible"/> within reach of its mouth (for the elephant, the trunk tip).
/// By default it follows ForestElephantMotor: when the Eat action (E) plays, it bites the nearest edible
/// once, partway through the clip. It can also eat automatically on contact, or only when scripts call TryEatNearest.
/// </summary>
[DisallowMultipleComponent]
public sealed class EdibleEater : MonoBehaviour
{
    public enum Trigger
    {
        [Tooltip("Bite once each time ForestElephantMotor plays its Eat action.")]
        EatAnimation,
        [Tooltip("Eat anything that comes within reach, with a cooldown between bites.")]
        Automatic,
        [Tooltip("Only when another script calls TryEatNearest().")]
        ScriptOnly,
    }

    [Tooltip("Where food is measured from and pulled into. For the elephant: elephant_Trunk7-nub_bone.")]
    public Transform mouth;
    public Trigger trigger = Trigger.EatAnimation;
    [Tooltip("Distance from the mouth to the food's bite point.")]
    [Min(0.01f)] public float reachRadius = 1.5f;

    [Header("Eat animation")]
    [Tooltip("Motor whose Eat action triggers a bite. Found on this object if left empty.")]
    public ForestElephantMotor motor;
    [Tooltip("Seconds into the Eat action when the trunk reaches the food and the bite happens.")]
    [Min(0f)] public float biteDelay = 0.6f;

    [Header("Automatic")]
    [Tooltip("Seconds between bites in Automatic mode.")]
    [Min(0f)] public float autoCooldown = 0.75f;

    [Header("Events")]
    public EdibleEvent onAte = new EdibleEvent();

    [System.Serializable] public class EdibleEvent : UnityEvent<Edible> { }

    public Transform Mouth => mouth ? mouth : transform;
    public int EatenCount { get; private set; }
    public float TotalNutrition { get; private set; }

    ElephantAction lastAction;
    float actionTime, cooldown;
    bool bitThisAction;

    void Awake()
    {
        if (!motor) motor = GetComponent<ForestElephantMotor>();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        switch (trigger)
        {
            case Trigger.EatAnimation: FollowMotor(dt); break;
            case Trigger.Automatic:
                cooldown -= dt;
                if (cooldown <= 0f && TryEatNearest()) cooldown = autoCooldown;
                break;
        }
    }

    void FollowMotor(float dt)
    {
        if (!motor) return;
        var action = motor.CurrentAction;
        if (action != lastAction) { actionTime = 0f; bitThisAction = false; lastAction = action; }
        if (action != ElephantAction.Eat || bitThisAction) return;
        actionTime += dt;
        if (actionTime < biteDelay) return;
        bitThisAction = true; // one bite per Eat, even if nothing was in reach
        TryEatNearest();
    }

    /// <summary>Nearest available edible within reach of the mouth, or null.</summary>
    public Edible FindNearest()
    {
        Vector3 from = Mouth.position;
        Edible best = null;
        float bestDistance = float.MaxValue;
        var all = Edible.Available;
        for (int i = 0; i < all.Count; i++)
        {
            var e = all[i];
            if (!e || !e.IsAvailable || e.transform.IsChildOf(transform)) continue; // never eat itself
            float d = Vector3.Distance(from, e.BitePosition);
            if (d <= reachRadius + e.extraReach && d < bestDistance) { best = e; bestDistance = d; }
        }
        return best;
    }

    /// <summary>Eats the nearest edible in reach. Returns true if something was eaten.</summary>
    public bool TryEatNearest()
    {
        var food = FindNearest();
        return food && Eat(food);
    }

    /// <summary>Eats a specific edible regardless of distance. Returns false if it was already eaten.</summary>
    public bool Eat(Edible food)
    {
        if (!food || !food.Consume(this)) return false;
        EatenCount++;
        TotalNutrition += food.nutrition;
        onAte.Invoke(food);
        return true;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 1f, 0.4f);
        Gizmos.DrawWireSphere(Mouth.position, reachRadius);
    }
}
