using UnityEngine;


[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public class PlayerRootMotionRelay : MonoBehaviour
{
    private PlayerHandler playerHandler;
    private Animator animator;

    public void Initialize(PlayerHandler owner, Animator source)
    {
        playerHandler = owner;
        animator = source;
    }

    public void Release(PlayerHandler owner)
    {
        if (playerHandler == owner)
        {
            playerHandler = null;
        }
    }

    private void OnAnimatorMove()
    {
        if (animator == null)
        {
            return;
        }

        if (playerHandler != null && playerHandler.isActiveAndEnabled)
        {
            playerHandler.ApplyAttackRootMotion(animator);
        }
        else if (animator.applyRootMotion)
        {
            animator.ApplyBuiltinRootMotion();
        }
    }

}

