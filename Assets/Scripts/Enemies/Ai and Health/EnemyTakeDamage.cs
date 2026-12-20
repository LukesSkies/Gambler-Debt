/// Links a body collider to its enemy and stores the damage multiplier for that body part.
/// Weapons read BulletBodyType and DamageMultiplier here, then apply damage to the shared EnemyHealth.

using UnityEngine;

public class EnemyTakeDamage : MonoBehaviour
{
    public enum BodyType
    {
        Head,
        Chest,
        Abdomen
    }

    public EnemyHealth EnemyHealth;
    public EnemyStateMachine EnemyStateMachine;
    public float DamageMultiplier;
    public BodyType BulletBodyType;

    // Register this collider with the older state machine for barrier collision changes.
    void Start()
    {
        EnemyStateMachine.EnemyColliders.Add(transform.GetComponent<Collider>());
    }
}