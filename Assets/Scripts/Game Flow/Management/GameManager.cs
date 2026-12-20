/// Stores shared game settings, round health values and scoring rules.
/// Weapon scripts read reward values here. The pause and round menus also use this script for cursor
/// control.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;

    public static GameManager Instance
    {
        get
        {
            if (_instance == null)
                Debug.LogError("Need GameManager in the scene :(");

            return _instance;
        }
    }

    [Header("Point Values")]
    [Tooltip("Reward for a non-lethal damage hit. A killing blow does not also receive this value; it receives only its separate kill reward.")]
    [Min(0)] public int HitPoints = 10;
    [Tooltip("Bonus awarded when a normal body shot is the killing blow.")]
    [Min(0)] public int EndTorsoPoints = 60;
    [Tooltip("Bonus awarded when a headshot is the killing blow.")]
    [Min(0)] public int EndHeadshotPoints = 100;
    [Tooltip("Bonus awarded when a melee strike is the killing blow.")]
    [Min(0)] public int EndKnifePoints = 130;

    // HIT AND KILL REWARDS
    // Use the configured hit reward or fall back to ten points.
    public int GetDamageHitPoints() => HitPoints > 0 ? HitPoints : 10;

    // Keep older weapon calls on the same hit reward as other damage sources.
    public int GetBulletHitPoints() => GetDamageHitPoints();

    public int GetStandardKillPoints() => EndTorsoPoints > 0 ? EndTorsoPoints : 60;
    public int GetHeadshotKillPoints() => EndHeadshotPoints > 0 ? EndHeadshotPoints : 100;
    public int GetMeleeKillPoints() => EndKnifePoints > 0 ? EndKnifePoints : 130;

    [Header("Health Values")]
    public int ZombieHealth;
    public int PlayerHealth = 90;
    public int PlayerHealthRegen = 40;

    [Header("Player Values")]
    public int PlayerStamina = 4;

    [Header("Legacy Perk Values")]
    public int PlayerExtraHealth = 150;
    public int PlayerExtraStamina = 8;

    [Header("Game Values")]
    public bool Paused;
    public int Round;
    public int PlayerCount = 1;
    public List<GameObject> GunGameObjects = new List<GameObject>();
    public List<GameObject> ZombieSpawnBarriers = new List<GameObject>();

    [Header("Player State")]
    public bool Player0IsUsingKeyboardOrMouse;
    public bool PlayerDead;

    [Header("Game References")]
    public GameObject Zombie;

    [Header("UI")]
    public GameObject PointsAdditionText;
    public GameObject SlotItemPrefab;
    public List<Sprite> SlotMachineGunSprites = new List<Sprite>();

    [Header("Slot Machine")]
    public List<GameObject> SlotMachineGuns = new List<GameObject>();

    [Header("Graphics")]
    public int CurrentResolutionIndex;

    private Light _directionalLight;
    private UniversalAdditionalLightData _lightData;

    public bool RoundMenuOpen { get; private set; }

    // Update the menu flag used to release the cursor during play.
    public void SetRoundMenuOpen(bool open)
    {
        RoundMenuOpen = open && !Paused && !PlayerDead;
    }

    // ROUND HEALTH
    // Use fixed health increases through round nine before switching to percentage growth.
    public int GetZombieHealth(int round)
    {
        if (round < 10)
            return 50 + (100 * round);

        return Mathf.RoundToInt(ZombieHealth * 1.1f);
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Debug.LogError("There is more than one GameManager in the scene.", this);
            enabled = false;
            return;
        }

        _instance = this;

        if (PlayerCount <= 0)
            PlayerCount = 1;

        GameObject directionalLightObject = GameObject.Find("Directional Light");
        if (directionalLightObject != null)
            _directionalLight = directionalLightObject.GetComponent<Light>();
    }

    private void Start()
    {
        LoadGraphicSettings();
        if (PlayerCount <= 0)
            PlayerCount = 1;

        ZombieHealth = GetZombieHealth(1);
    }

    // Pause game time and free the cursor for menus.
    private void Update()
    {
        if (Paused)
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
            return;
        }

        Time.timeScale = 1f;

        bool cursorFree = PlayerDead || RoundMenuOpen;
        Cursor.lockState = cursorFree
            ? CursorLockMode.Confined
            : CursorLockMode.Locked;
        Cursor.visible = cursorFree;
    }

    // Apply the saved graphics options.
    public void LoadGraphicSettings()
    {
        Screen.SetResolution(
            PlayerPrefs.GetInt("ResolutionWidth", 1920),
            PlayerPrefs.GetInt("ResolutionHeight", 1080),
            Screen.fullScreen
        );

        switch (PlayerPrefs.GetInt("FullScreenOption", 0))
        {
            case 0:
                Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
                break;
            case 1:
                Screen.fullScreenMode = FullScreenMode.ExclusiveFullScreen;
                break;
            case 2:
                Screen.fullScreenMode = FullScreenMode.Windowed;
                break;
        }

        QualitySettings.vSyncCount = Convert.ToBoolean(PlayerPrefs.GetInt("Vsync", 0)) ? 1 : 0;

        switch (PlayerPrefs.GetInt("AntiAliasing", 3))
        {
            case 0: QualitySettings.antiAliasing = 0; break;
            case 1: QualitySettings.antiAliasing = 2; break;
            case 2: QualitySettings.antiAliasing = 4; break;
            case 3: QualitySettings.antiAliasing = 8; break;
        }

        switch (PlayerPrefs.GetInt("Shadows", 2))
        {
            case 0:
                QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
                if (_directionalLight != null)
                    _directionalLight.shadows = LightShadows.None;
                break;
            case 1:
                QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                if (_directionalLight != null)
                    _directionalLight.shadows = LightShadows.Hard;
                break;
            case 2:
                QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                if (_directionalLight != null)
                    _directionalLight.shadows = LightShadows.Soft;
                break;
        }

        if (_directionalLight != null && _directionalLight.TryGetComponent(out _lightData))
        {
            switch (PlayerPrefs.GetInt("SoftShadows", 2))
            {
                case 0: _lightData.softShadowQuality = SoftShadowQuality.Low; break;
                case 1: _lightData.softShadowQuality = SoftShadowQuality.Medium; break;
                case 2: _lightData.softShadowQuality = SoftShadowQuality.High; break;
            }
        }

        switch (PlayerPrefs.GetInt("TextureQuality", 0))
        {
            case 0: QualitySettings.globalTextureMipmapLimit = 0; break;
            case 1: QualitySettings.globalTextureMipmapLimit = 1; break;
            case 2: QualitySettings.globalTextureMipmapLimit = 2; break;
            case 3: QualitySettings.globalTextureMipmapLimit = 3; break;
        }
    }
}