/// Keeps the gateway's list of enemies up to date as they enter and leave its trigger.
/// The list belongs to EnemySpawner. Only colliders tagged EnemyBase affect occupancy.

using System.Collections.Generic;
using UnityEngine;

public class EnemyInsideSpawnerCheck : MonoBehaviour
{
    public List<Transform> _zombiesInSpawner;

    // Use the root spawner's list so other scripts see changes immediately.
    private void Start()
    {
        _zombiesInSpawner = transform.root.GetComponent<EnemySpawner>().ZombiesInSpawner;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.tag == "EnemyBase")
        {
            _zombiesInSpawner.Add(other.transform);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.tag == "EnemyBase")
        {
            _zombiesInSpawner.Remove(other.transform);
        }
    }
}