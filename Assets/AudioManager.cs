using System.Collections.Generic;
using UnityEngine;
using FMODUnity;
using FMOD.Studio;

public class AudioManager : MonoBehaviour
{
    [Header("Volume")]
    [Range(0,1)]
    public float MasterVolume = 1;
    [Range(0, 1)]
    public float MusicVolume = 1;
    [Range(0, 1)]
    public float GameplayVolume = 1;

    public Bus MasterBus;
    public Bus MusicBus;
    public Bus GameplayBus;

    private List<EventInstance> _eventInstances;

    public static AudioManager Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null)
        {
            Debug.LogError("Only one Audio Manager should be in the scene");
        }

        Instance = this;

        _eventInstances = new List<EventInstance>();

        MasterBus = RuntimeManager.GetBus("bus:/");
        MusicBus = RuntimeManager.GetBus("bus:/Music");
        GameplayBus = RuntimeManager.GetBus("bus:/Gameplay");
    }

    public void PlayOneShot(EventReference sound, Vector3 worldPos)
    {
        RuntimeManager.PlayOneShot(sound, worldPos);
    }

    public EventInstance CreateEventInstance(EventReference eventReferance)
    {
        EventInstance eventInstance = RuntimeManager.CreateInstance(eventReferance);
        _eventInstances.Add(eventInstance);
        return eventInstance;
    }

    public EventInstance CreateOneShotInstance(EventReference eventReferance)
    {
        EventInstance eventInstance = RuntimeManager.CreateInstance(eventReferance);
        _eventInstances.Add(eventInstance);
        return eventInstance;
    }

    public void SetAudioPaused(Bus audioBus, bool paused)
    {
        audioBus.setPaused(paused);
    }

    private void CleanUp()
    {
        foreach (EventInstance eventInstance in _eventInstances)
        {
            eventInstance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            eventInstance.release();
        }
    }

    private void OnDestroy()
    {
        CleanUp();

        if (Instance == this)
        {
            Instance = null;
        }
    }
}