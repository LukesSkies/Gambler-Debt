/// Passes weapon animation events to the gun and restores normal playback speed.
/// Keep these method names aligned with the animation events on the weapon clips.

using UnityEngine;

public class SwapGunMethod : MonoBehaviour
{
    private PlayerCurrentGun _playerCurrentGun;
    private RaycastGun _gun;
    private Gun _projectileGun;
    private Animator _animator;

    void Awake()
    {
        _playerCurrentGun = transform.root.GetComponent<PlayerCurrentGun>();
        _gun = GetComponentInParent<RaycastGun>();
        _projectileGun = GetComponentInParent<Gun>();
        _animator = GetComponent<Animator>();
    }

    // Tell PlayerCurrentGun when the holster animation reaches the swap frame.
    private void SwitchGun()
    {
        _playerCurrentGun.SwitchGun();
    }

    // Send the insertion event to the weapon that owns this animation.
    private void ReloadGun()
    {
        if (_gun != null)
            _gun.Reload();
        else if (_projectileGun != null)
            _projectileGun.Reload();
    }

    // Clear any temporary playback speed bonus at the end of the clip.
    private void ResetAnimator()
    {
        _animator.speed = 1;
    }
}
