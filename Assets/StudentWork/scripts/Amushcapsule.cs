
using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class AmbushCapsule : MonoBehaviour
{
    [Header("Player")]
    public Transform player;

    [Header("Trigger")]
    public float detectDistance = 10f;

    [Header("Rush")]
    public float rushDistance = 4f;
    public float rushSpeed = 7f;

    [Header("Turning")]
    public float turnSpeed = 240f;

    [Header("Escape")]
    public float escapeSpeed = 7f;

    private Vector3 startPosition;
    private Vector3 endPosition;
    private Quaternion startRotation;

    private Vector3 rotationAxis;
    private float currentTurnAngle = 0f;

    private enum State
    {
        Waiting,
        Rushing,
        TurningToPlayer,
        FacingPlayer,
        TurningAway,
        Escaping,
        Finished
    }

    private State state = State.Waiting;

    void Start()
    {
        // Save original position and rotation
        startPosition = transform.position;
        startRotation = transform.rotation;

        // Capsule's LOCAL Z axis for turning
        rotationAxis = startRotation * Vector3.forward;

        // Rush in the direction of the capsule's HEAD
        // Local +Y = transform.up
        Vector3 rushDirection = transform.up;

        // Fixed destination
        endPosition = startPosition
            + rushDirection * rushDistance;
    }

    void Update()
    {
        if (player == null) return;

        // F triggers escape after rushing
        if ((state == State.TurningToPlayer ||
             state == State.FacingPlayer) && AttackPressed())
        {
            TakeHit();
        }

        switch (state)
        {
            case State.Waiting:

                if (Vector3.Distance(
                    player.position, startPosition
                ) <= detectDistance)
                {
                    state = State.Rushing;
                }
                break;

            case State.Rushing:

                // Move straight along initial head direction
                transform.position = Vector3.MoveTowards(
                    transform.position,
                    endPosition,
                    rushSpeed * Time.deltaTime
                );

                if (Vector3.Distance(
                    transform.position, endPosition
                ) < 0.02f)
                {
                    state = State.TurningToPlayer;
                }
                break;

            case State.TurningToPlayer:

                if (TurnTowards(player.position))
                {
                    state = State.FacingPlayer;
                }
                break;

            case State.FacingPlayer:

                // Wait for F
                break;

            case State.TurningAway:

                if (TurnTowards(startPosition))
                {
                    state = State.Escaping;
                }
                break;

            case State.Escaping:

                transform.position = Vector3.MoveTowards(
                    transform.position,
                    startPosition,
                    escapeSpeed * Time.deltaTime
                );

                if (Vector3.Distance(
                    transform.position, startPosition
                ) < 0.02f)
                {
                    state = State.Finished;
                    gameObject.SetActive(false);
                }
                break;
        }
    }

    // Rotate around the capsule's ORIGINAL LOCAL Z axis
    bool TurnTowards(Vector3 target)
    {
        Vector3 direction = target - transform.position;

        // Project target onto the rotation plane
        direction = Vector3.ProjectOnPlane(
            direction, rotationAxis
        );

        if (direction.sqrMagnitude < 0.001f)
            return true;

        // Capsule's original head direction
        Vector3 originalForward =
            startRotation * Vector3.up;

        float targetAngle = Vector3.SignedAngle(
            originalForward,
            direction,
            rotationAxis
        );

        currentTurnAngle = Mathf.MoveTowardsAngle(
            currentTurnAngle,
            targetAngle,
            turnSpeed * Time.deltaTime
        );

        transform.rotation =
            Quaternion.AngleAxis(
                currentTurnAngle,
                rotationAxis
            ) * startRotation;

        return Mathf.Abs(Mathf.DeltaAngle(
            currentTurnAngle, targetAngle
        )) < 1f;
    }

    public void TakeHit()
    {
        if (state == State.TurningToPlayer ||
            state == State.FacingPlayer)
        {
            state = State.TurningAway;
            Debug.Log("Capsule hit! Escaping!");
        }
    }

    bool AttackPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null
            && Keyboard.current.fKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.F);
#else
        return false;
#endif
    }

    void OnDrawGizmosSelected()
    {
        Vector3 origin = Application.isPlaying
            ? startPosition
            : transform.position;

        Quaternion rotation = Application.isPlaying
            ? startRotation
            : transform.rotation;

        // Yellow = detection radius
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(
            origin, detectDistance
        );

        // Cyan = exact rush direction
        Vector3 direction = rotation * Vector3.up;

        Vector3 destination =
            origin + direction * rushDistance;

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(origin, destination);
        Gizmos.DrawWireSphere(destination, 0.3f);
    }
}
