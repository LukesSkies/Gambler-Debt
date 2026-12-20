/// Tells the held grenade when the throw animation reaches its release pose.
/// Place the event on the release frame. Grenade also waits for the player's button release.

using UnityEngine;

public class GrenadeAnimatorMethods : MonoBehaviour
{
    private Grenade grenade;

    private void Awake()
    {
        grenade = GetComponentInParent<Grenade>();
        if (grenade == null)
            Debug.LogError("GrenadeAnimatorMethods could not find a Grenade component in its parents.", this);
    }

    // Forward the animation cue to the Grenade component above this object.
    public void SetGrenadeAnimator()
    {
        if (grenade != null)
            grenade.NotifyThrowAnimationReady();
    }
}