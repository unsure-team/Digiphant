using UnityEngine;

namespace BundleSmith
{
    public class ForestDemoSwitcher : MonoBehaviour
    {
        /// <summary>
        /// Called by UI buttons to switch animation on all animals.
        /// </summary>
        public void PlayAnimation(string animationName)
        {
            Animator[] animators = GetComponentsInChildren<Animator>();

            foreach (Animator animator in animators)
            {
                if (animator == null) continue;

                // Reset all triggers first
                foreach (AnimatorControllerParameter param in animator.parameters)
                {
                    if (param.type == AnimatorControllerParameterType.Trigger)
                    {
                        animator.ResetTrigger(param.name);
                    }
                }
                animator.SetTrigger(animationName);
            }
        }
    }
}
