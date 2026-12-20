/// Passes objects entering the blast sphere to the grenade's damage handler.
/// GrenadeExplode checks layers and remembers which targets have already taken damage.

using UnityEngine;

[RequireComponent(typeof(SphereCollider))]
public sealed class GrenadeExplosionTrigger : MonoBehaviour
{
    private GrenadeExplode owner;

    // Link this trigger to the projectile that owns the blast.
    public void Initialise(GrenadeExplode grenadeOwner)
    {
        owner = grenadeOwner;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (owner == null)
            owner = GetComponentInParent<GrenadeExplode>();

        if (owner != null)
            owner.HandleExplosionTrigger(other);
    }
}