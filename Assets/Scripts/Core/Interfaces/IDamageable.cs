/// Defines how an object reports health, takes damage and receives healing.
/// Implement this interface on objects that can receive damage and healing through the same calls.

public interface IDamageable
{
    public float Health { get; set; }
    // Pass the base damage and an optional multiplier for the hit location.
    public void TakeDamage(float amount, float damageMultiplier = 1);
    // Ask the target to restore the supplied amount of health.
    public void Heal(float amount);
}