///    Passes impacts from the grenade's physical collider to the explosion controller.
///   Use this on the solid collider when the projectile's Rigidbody and blast trigger are on different
///    objects.

using UnityEngine;

[DisallowMultipleComponent]
public sealed class GrenadeCollisionRelay : MonoBehaviour
{
    private GrenadeExplode owner;

    public void Initialise(GrenadeExplode grenadeOwner)
    {
        owner = grenadeOwner;
    }

    private void Awake()
    {
        if (owner == null)
            owner = GetComponentInParent<GrenadeExplode>();
    }

    // Forward the contact data so GrenadeExplode can calculate the bounce.
    private void OnCollisionEnter(Collision collision)
    {
        if (owner == null)
            owner = GetComponentInParent<GrenadeExplode>();

        if (owner != null)
            owner.HandlePhysicalCollision(collision);
    }
}
