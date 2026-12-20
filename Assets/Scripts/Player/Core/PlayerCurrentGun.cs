/// Manages equipped weapons and switches between guns, grenades and melee attacks.
/// PlayerInputHandler queues requests. Animation events finish the switch or restore the weapon after an
/// action.

using System.Collections.Generic;
using UnityEngine;

public class PlayerCurrentGun : MonoBehaviour
{
    public GameObject CurrentGun;
    public GameObject NextGun;
    public GameObject Grenade;
    public GameObject Knife;
    private List<GameObject> _gunList = new List<GameObject>();

    public Transform GunHolder;
    public Transform GrenadeHolder;
    public Transform KnifeHolder;

    private string _primaryGun;
    private string _secondaryGun;

    [HideInInspector] public Animator GunAnimator;
    [HideInInspector] public Animator GrenadeAnimator;
    [HideInInspector] public Animator KnifeAnimator;

    public bool GunSwitching;
    public bool CanShoot;
    public bool CanSwitchGuns = true;
    public bool SwitchToPrimaryGun;
    public bool SwitchToSecondGun;
    public bool SwitchToAnyGunController;
    public bool SwitchToAnyGunMouse;
    public bool GrenadeActive;
    public bool KnifeActive;

    private Points _playerPoints;
    private GrenadeInventory _grenadeInventory;
    public Grenade GrenadeScript;
    public GrenadeInventory GrenadeCharges => _grenadeInventory;

    private Renderer[] _knifeHiddenGunRenderers;
    private bool[] _knifeHiddenGunRendererStates;
    private bool _knifeAttackStarted;

    public bool IsReloadCommitActive
    {
        get
        {
            if (CurrentGun == null)
                return false;

            RaycastGun raycastGun = CurrentGun.GetComponent<RaycastGun>();
            if (raycastGun != null)
                return raycastGun.IsReloadCommitted;

            Gun projectileGun = CurrentGun.GetComponent<Gun>();
            return projectileGun != null && projectileGun.IsReloadCommitted;
        }
    }

    // Collect weapons from WeaponHolder and make sure this player has a grenade inventory.
    private void Awake()
    {
        GunHolder = transform.Find("CameraHolder").transform.Find("CameraRecoil").
            transform.Find("GunCamera").transform.Find("WeaponHolder");

        _playerPoints = GetComponent<Points>();
        _grenadeInventory = GetComponent<GrenadeInventory>();
        if (_grenadeInventory == null)
            _grenadeInventory = gameObject.AddComponent<GrenadeInventory>();

        foreach (Transform child in GunHolder)
        {
            _gunList.Add(child.gameObject);
        }

        foreach (GameObject child in _gunList)
        {
            if (child.activeSelf)
            {
                CurrentGun = child;
            }
            else
            {
                NextGun = child;
            }
        }

        _primaryGun = CurrentGun.name;

        if (NextGun != null)
        {
            _secondaryGun = NextGun.name;
        }

        GunAnimator = CurrentGun.transform.Find("WeaponMesh").GetComponent<Animator>();

        GrenadeHolder = transform.Find("CameraHolder").transform.Find("CameraRecoil").transform.Find("GunCamera").transform.Find("GrenadeHolder");
        Grenade = GrenadeHolder.transform.Find("Grenade").gameObject;
        GrenadeAnimator = Grenade.transform.Find("GrenadeMesh").GetComponent<Animator>();
        GrenadeScript = Grenade.GetComponent<Grenade>();
        if (GrenadeScript != null)
            GrenadeScript.ConfigureOwner(this, _grenadeInventory);

        KnifeHolder = transform.Find("CameraHolder").transform.Find("CameraRecoil").transform.Find("GunCamera").transform.Find("KnifeHolder");
        Knife = KnifeHolder.transform.Find("Knife").gameObject;
        KnifeAnimator = Knife.transform.Find("KnifeMesh").transform.Find("KnifeModel").GetComponent<Animator>();
    }

    private void Start()
    {
        GunSwitching = false;
    }

    // Discard switch requests during grenade and knife actions so they cannot fire afterwards.
    private void Update()
    {
        if (GrenadeActive || KnifeActive)
        {
            ClearWeaponSwitchRequests();
            return;
        }

        bool switchRequested = SwitchToSecondGun || SwitchToPrimaryGun ||
                               SwitchToAnyGunController || SwitchToAnyGunMouse;

        if (switchRequested && !TryPrepareForPriorityAction())
        {
            ClearWeaponSwitchRequests();
            return;
        }

        if (NextGun != null && !GrenadeActive && !KnifeActive && CanSwitchGuns &&
            !GunSwitching)
        {
            if (SwitchToSecondGun)
            {
                GunAnimator.SetTrigger("PutAway");
                GunSwitching = true;
                SwitchToSecondGun = false;
            }
            else if (SwitchToPrimaryGun)
            {
                GunAnimator.SetTrigger("PutAway");
                GunSwitching = true;
                SwitchToPrimaryGun = false;
            }
            else if (SwitchToAnyGunController)
            {
                GunAnimator.SetTrigger("PutAway");
                GunSwitching = true;
                SwitchToAnyGunController = false;
            }
            else if (SwitchToAnyGunMouse)
            {
                GunAnimator.SetTrigger("PutAway");
                GunSwitching = true;
            }
        }
    }

    // Clear queued input so the same switch only happens once.
    private void ClearWeaponSwitchRequests()
    {
        SwitchToPrimaryGun = false;
        SwitchToSecondGun = false;
        SwitchToAnyGunController = false;
        SwitchToAnyGunMouse = false;
    }

    // Check whether the current reload can give way to another action.
    public bool TryPrepareForPriorityAction()
    {
        if (CurrentGun == null)
            return true;

        RaycastGun raycastGun = CurrentGun.GetComponent<RaycastGun>();
        if (raycastGun != null)
        {
            if (raycastGun.IsReloadCommitted)
                return false;

            raycastGun.CancelReloadAnimationTailForPriorityAction();
            return true;
        }

        Gun projectileGun = CurrentGun.GetComponent<Gun>();
        if (projectileGun != null)
        {
            if (projectileGun.IsReloadCommitted)
                return false;

            projectileGun.CancelReloadAnimationTailForPriorityAction();
        }

        return true;
    }

    public bool CurrentGunIsPrimary()
    {
        return CurrentGun.name == _primaryGun;
    }

    public bool CurrentGunIsSecondary()
    {
        return CurrentGun.name == _secondaryGun;
    }

    // WEAPON SWITCHING
    // Swap the active and reserve weapons when the switch animation reaches its handover frame.
    public void SwitchGun()
    {
        if (!TryPrepareForPriorityAction())
        {
            GunSwitching = false;
            return;
        }

        if (GrenadeActive)
        {
            GrenadeGunReset();
        }
        else
        {
            GameObject nextGun = NextGun;
            GameObject currentGun = CurrentGun;
            CurrentGun.SetActive(false);
            NextGun.SetActive(true);
            CurrentGun = nextGun;
            NextGun = currentGun;
            if (CurrentGun.GetComponent<RaycastGun>())
            {
                CurrentGun.GetComponent<RaycastGun>().UpdateHUD();
            }
            GunAnimator = CurrentGun.transform.Find("WeaponMesh").GetComponent<Animator>();
            GunSwitching = false;
        }
    }

    // Refill the matching weapon after an ammo purchase.
    public void WallBuyAmmo(bool mainGun, int pointCost)
    {
        if (mainGun)
        {
            if (CurrentGun.GetComponent<RaycastGun>().ReserveAmmo < CurrentGun.GetComponent<RaycastGun>().GunSettings.ReserveAmmo)
            {
                CurrentGun.GetComponent<RaycastGun>().ReserveAmmo = CurrentGun.GetComponent<RaycastGun>().GunSettings.ReserveAmmo;
                if (CurrentGun.GetComponent<RaycastGun>())
                {
                    CurrentGun.GetComponent<RaycastGun>().UpdateHUD();
                }
                _playerPoints.RemovePoints(pointCost);
            }
        }
        else
        {
            if (NextGun.GetComponent<RaycastGun>().ReserveAmmo < NextGun.GetComponent<RaycastGun>().GunSettings.ReserveAmmo)
            {
                NextGun.GetComponent<RaycastGun>().ReserveAmmo = NextGun.GetComponent<RaycastGun>().GunSettings.ReserveAmmo;
                _playerPoints.RemovePoints(pointCost);
            }
        }
    }

    // GRENADE AND KNIFE ACTIONS
    // Hand control to the grenade and hide the gun while the player cooks it.
    public bool GrenadePull()
    {
        if ((GameManager.Instance != null && GameManager.Instance.PlayerDead) ||
            GrenadeActive || KnifeActive || !TryPrepareForPriorityAction())
            return false;

        if (GrenadeScript == null || !GrenadeScript.BeginCook())
            return false;

        GrenadeActive = true;
        CanSwitchGuns = false;

        bool canFireWhileThrowing = PerkSystemManager.Instance != null &&
                                    PerkSystemManager.Instance.CanShootDuringGrenade;
        if (CurrentGun != null && !canFireWhileThrowing)
            CurrentGun.SetActive(false);

        if (Grenade != null)
            Grenade.SetActive(true);

        if (GrenadeAnimator != null)
            GrenadeAnimator.SetBool("GrenadePull", true);

        return true;
    }

    // Start one melee swing and hide the gun without disabling its behaviour.
    public bool KnifeAttack()
    {
        if (_knifeAttackStarted || KnifeActive || GrenadeActive ||
            !TryPrepareForPriorityAction())
        {
            return false;
        }

        _knifeAttackStarted = true;
        KnifeActive = true;
        CanSwitchGuns = false;

        HideCurrentGunRenderersForKnife();

        if (Knife != null)
        {
            Knife.SetActive(true);

            KnifeAnimatorEvents knifeEvents = Knife.GetComponentInChildren<KnifeAnimatorEvents>(true);
            if (knifeEvents != null)
                knifeEvents.BeginSwing();
        }

        if (KnifeAnimator != null)
            KnifeAnimator.SetBool("KnifePull", true);

        return true;
    }

    // Hide the gun during the swing while keeping its object active.
    private void HideCurrentGunRenderersForKnife()
    {
        RestoreCurrentGunRenderersAfterKnife();

        if (CurrentGun == null)
            return;

        _knifeHiddenGunRenderers = CurrentGun.GetComponentsInChildren<Renderer>(true);
        _knifeHiddenGunRendererStates = new bool[_knifeHiddenGunRenderers.Length];

        for (int i = 0; i < _knifeHiddenGunRenderers.Length; i++)
        {
            Renderer weaponRenderer = _knifeHiddenGunRenderers[i];
            if (weaponRenderer == null)
                continue;

            _knifeHiddenGunRendererStates[i] = weaponRenderer.enabled;
            weaponRenderer.enabled = false;
        }
    }

    // Restore the renderer states saved at the start of the swing.
    private void RestoreCurrentGunRenderersAfterKnife()
    {
        if (_knifeHiddenGunRenderers != null && _knifeHiddenGunRendererStates != null)
        {
            int count = Mathf.Min(
                _knifeHiddenGunRenderers.Length,
                _knifeHiddenGunRendererStates.Length);

            for (int i = 0; i < count; i++)
            {
                Renderer weaponRenderer = _knifeHiddenGunRenderers[i];
                if (weaponRenderer != null)
                    weaponRenderer.enabled = _knifeHiddenGunRendererStates[i];
            }
        }

        _knifeHiddenGunRenderers = null;
        _knifeHiddenGunRendererStates = null;
    }

    // WEAPON RESTORATION
    // Hide the held grenade and reactivate the gun after the throw or in-hand explosion.
    public void GrenadeGunReset()
    {
        GrenadeActive = false;
        CanSwitchGuns = true;

        if (GrenadeAnimator != null)
            GrenadeAnimator.SetBool("GrenadePull", false);

        bool playerIsDead = GameManager.Instance != null && GameManager.Instance.PlayerDead;
        if (!playerIsDead && CurrentGun != null)
            CurrentGun.SetActive(true);

        if (Grenade != null)
            Grenade.SetActive(false);
    }

    // End the melee state and restore the gun so firing and reload input can resume.
    public void KnifeGunReset()
    {
        KnifeActive = false;
        _knifeAttackStarted = false;
        CanSwitchGuns = true;

        if (CurrentGun != null && !CurrentGun.activeSelf)
            CurrentGun.SetActive(true);

        RestoreCurrentGunRenderersAfterKnife();

        if (Knife != null)
            Knife.SetActive(false);
    }
}