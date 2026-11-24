using UnityEngine;

namespace BundleSmith
{
    [RequireComponent(typeof(Animator))]
    public class PlayForestAnimatorState : MonoBehaviour
    {
        public string stateName = "Idle"; // Name of the trigger in Animator Controller

        void Start()
        {
            Animator animator = GetComponent<Animator>();

            if (animator == null) return;

            // Reset all triggers first
            foreach (AnimatorControllerParameter param in animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Trigger)
                {
                    animator.ResetTrigger(param.name);
                }
            }
            animator.SetTrigger(stateName);
        }
    }

}
