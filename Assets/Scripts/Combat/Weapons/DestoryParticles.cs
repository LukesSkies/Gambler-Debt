/// Removes the particle object when its effect finishes playing.
/// Attach this to the ParticleSystem object that should disappear when playback ends.

using UnityEngine;

public class DestoryParticles : MonoBehaviour
{
    private ParticleSystem _particleSystem;
    void Awake()
    {
        _particleSystem = GetComponent<ParticleSystem>();
    }

    // Let Unity destroy the object on completion so the effect needs no separate timer.
    void Start()
    {
        var main = _particleSystem.main;
        main.stopAction = ParticleSystemStopAction.Destroy;
    }
}