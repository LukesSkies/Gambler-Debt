/// Defines a weapon's firing, magazine, damage and handling settings.
/// Edit the shared asset to tune all weapons using it. Gun and RaycastGun read these values at runtime.

using UnityEngine;

[CreateAssetMenu(fileName = "GunSettings", menuName = "Gun/GunSettings")]
public class GunSettings : ScriptableObject
{
    [Header("Gun Settings")]
    public string GunName;
    public enum GunType
    {
        AssultRifle,
        SubMachineGun,
        Shotgun,
        Sniper,
        Launcher,
        SemiAutomaticRifle,
        Special
    }
    // FIRING
    public float GunRange;
    public float TimeBetweenShooting;
    public float Spread;
    public float ReloadTime;
    // Delay between shots within a burst.
    public float TimeBetweenShots;
    // AMMUNITION
    public int MagazineSize;
    public int ReserveAmmo;
    // Set how many projectiles or traces a single trigger press produces.
    public int BulletsPerTap;
    public bool AllowButtonHold;

    [Header("Bullet Settings")]
    public GameObject Bullet;
    public float ShootForce;
    public float UpwardForce;
    public float BulletDamage;
    public float HeadDamageMultiplier;
    public float ChestDamageMultiplier;
    public float AbdomenDamageMultiplier;
    [Tooltip("Maximum bullet-hit points this weapon can award from one enemy to one player. The kill bonus is separate.")]
    [Min(0)] public int MaximumBulletHitPointsPerEnemy = 100;
    // This radius controls how far the impact reaches.
    public float BulletRange;
    public int MaxCollisions;
    [Range(0, 1)] public float Bounciness;
    public bool UseGravity;
    public bool ExplodeOnTouch;

    [Header("Recoil Settings")]
    public float HipfireRecoilX;
    public float HipfireRecoilY;
    public float HipfireRecoilZ;
    public float AimRecoilX;
    public float AimRecoilY;
    public float AimRecoilZ;
    // Control how quickly the weapon follows the kick. ReturnSpeed controls recovery.
    public float Snappiness;
    public float ReturnSpeed;
}