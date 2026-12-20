/// Groups spawn points by map area and records which zones connect to it.
/// WaveSpawner searches occupied zones first. DoorTest controls whether individual points are enabled.

using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class SpawnZoneVolume : MonoBehaviour
{
    [Serializable]
    public sealed class ZoneConnection
    {
        [Tooltip("The neighbouring zone. You only need to link one direction; WaveSpawner treats this link as bidirectional.")]
        public SpawnZoneVolume adjacentZone;
    }

    [Header("Zone Volume")]
    [Tooltip("Assign a dedicated trigger collider that covers this room/area. Do not use the actual door collider here.")]
    [SerializeField] private Collider volumeCollider;

    [Header("Spawn Points In This Zone")]
    [Tooltip("Optional manual list. Points placed inside the zone volume are also discovered automatically, so this list does not have to be filled by hand.")]
    [SerializeField] private List<ZombieSpawnPoint> spawnPoints = new List<ZombieSpawnPoint>();
    [SerializeField] private bool autoDiscoverChildSpawnPoints = true;
    [SerializeField] private bool autoDiscoverSceneSpawnPointsInsideVolume = true;

    [Header("Adjacent Zones")]
    [Tooltip("Add neighbouring zones here. Door references do not belong here; doors control their own spawn points.")]
    [SerializeField] private List<ZoneConnection> adjacentZones = new List<ZoneConnection>();

    [Header("Runtime Debug")]
    [SerializeField] private int lastCollectedSpawnPointCount;
    [SerializeField] private int lastActiveSpawnPointCount;

    private readonly List<ZombieSpawnPoint> discoveredChildSpawnPoints = new List<ZombieSpawnPoint>();

    public IReadOnlyList<ZombieSpawnPoint> SpawnPoints => spawnPoints;
    public IReadOnlyList<ZoneConnection> AdjacentZones => adjacentZones;
    public Vector3 WorldCenter => volumeCollider != null ? volumeCollider.bounds.center : transform.position;
    public int LastCollectedSpawnPointCount => lastCollectedSpawnPointCount;
    public int LastActiveSpawnPointCount => lastActiveSpawnPointCount;

    private void Awake()
    {
        ResolveVolumeCollider();
        MigrateLegacySpawnPointAssignments();
        RefreshChildSpawnPointCache();

        if (volumeCollider == null)
        {
            Debug.LogError(
                $"{name}: SpawnZoneVolume needs a dedicated Collider. Create a child named 'ZoneVolume', add a BoxCollider, and assign it here.",
                this);
            return;
        }

        if (IsInteractionCollider(volumeCollider))
        {
            Debug.LogError(
                $"{name}: The assigned Zone Volume collider also has an interaction component. Use a separate child object named 'ZoneVolume' with its own BoxCollider so the door can still be targeted.",
                this);
            volumeCollider = null;
            return;
        }

        volumeCollider.isTrigger = true;
    }

    private void OnValidate()
    {
        EnsureLists();
        ResolveVolumeCollider();
    }

    // Refresh the cached spawn points when the zone hierarchy changes.
    private void OnTransformChildrenChanged()
    {
        RefreshChildSpawnPointCache();
    }

    private void EnsureLists()
    {
        if (spawnPoints == null)
            spawnPoints = new List<ZombieSpawnPoint>();
        if (adjacentZones == null)
            adjacentZones = new List<ZoneConnection>();
    }

    // Find the collider that defines this zone's boundary.
    private void ResolveVolumeCollider()
    {
        if (volumeCollider != null)
            return;

        Transform namedChild = FindChildRecursive(transform, "ZoneVolume");
        if (namedChild != null)
        {
            volumeCollider = namedChild.GetComponent<Collider>();
            if (volumeCollider == null)
                volumeCollider = namedChild.GetComponentInChildren<Collider>(true);
        }

        if (volumeCollider == null && !HasInteractionComponent(gameObject))
            volumeCollider = GetComponent<Collider>();
    }

    private static Transform FindChildRecursive(Transform parent, string childName)
    {
        if (parent == null)
            return null;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == childName)
                return child;

            Transform nested = FindChildRecursive(child, childName);
            if (nested != null)
                return nested;
        }

        return null;
    }

    // Exclude interaction targets when looking for the zone boundary.
    private static bool HasInteractionComponent(GameObject target)
    {
        return target.GetComponent<IInteractable>() != null ||
               target.GetComponent<IHoldInteractable>() != null ||
               target.GetComponent<DoorTest>() != null ||
               target.GetComponent<EnemySpawner>() != null;
    }

    private static bool IsInteractionCollider(Collider candidate)
    {
        if (candidate == null)
            return false;

        if (candidate.gameObject.name == "ZoneVolume")
            return false;

        return HasInteractionComponent(candidate.gameObject) ||
               candidate.GetComponentInParent<DoorTest>() != null ||
               candidate.GetComponentInParent<EnemySpawner>() != null ||
               candidate.GetComponentInParent<IInteractable>() != null ||
               candidate.GetComponentInParent<IHoldInteractable>() != null;
    }

    [ContextMenu("Migrate Legacy Spawn Point Zone References")]
    // Bring older spawn assignments into the zone's current list.
    private void MigrateLegacySpawnPointAssignments()
    {
        ZombieSpawnPoint[] scenePoints = FindObjectsByType<ZombieSpawnPoint>(FindObjectsSortMode.None);
        for (int i = 0; i < scenePoints.Length; i++)
        {
            ZombieSpawnPoint point = scenePoints[i];
            if (point == null || !point.WasAssignedToLegacyZone(this))
                continue;

            if (!spawnPoints.Contains(point))
                spawnPoints.Add(point);

            point.ClearLegacyZoneAssignment();
        }
    }

    // SPAWN POINT DISCOVERY
    // Keep only children whose nearest owning zone is this one.
    private void RefreshChildSpawnPointCache()
    {
        discoveredChildSpawnPoints.Clear();
        if (!autoDiscoverChildSpawnPoints)
            return;

        ZombieSpawnPoint[] children = GetComponentsInChildren<ZombieSpawnPoint>(true);
        for (int i = 0; i < children.Length; i++)
        {
            ZombieSpawnPoint point = children[i];
            if (point == null)
                continue;

            SpawnZoneVolume nearestOwner = point.GetComponentInParent<SpawnZoneVolume>();
            if (nearestOwner == this && !discoveredChildSpawnPoints.Contains(point))
                discoveredChildSpawnPoints.Add(point);
        }
    }

    // Gather assigned and discovered points while filtering duplicates and inactive entries.
    public void CollectSpawnPoints(
        List<ZombieSpawnPoint> destination,
        IReadOnlyList<ZombieSpawnPoint> scenePoints,
        bool activeOnly = true)
    {
        if (destination == null)
            return;

        EnsureLists();

        for (int i = 0; i < spawnPoints.Count; i++)
            AddPointIfEligible(spawnPoints[i], destination, activeOnly);

        if (autoDiscoverChildSpawnPoints)
        {
            for (int i = 0; i < discoveredChildSpawnPoints.Count; i++)
                AddPointIfEligible(discoveredChildSpawnPoints[i], destination, activeOnly);
        }

        if (autoDiscoverSceneSpawnPointsInsideVolume && volumeCollider != null && scenePoints != null)
        {
            for (int i = 0; i < scenePoints.Count; i++)
            {
                ZombieSpawnPoint point = scenePoints[i];
                if (point == null)
                    continue;

                Vector3 pointPosition = point.SpawnReferencePosition;
                if (ContainsPosition(pointPosition) || ContainsPosition(point.transform.position))
                    AddPointIfEligible(point, destination, activeOnly);
            }
        }

        lastCollectedSpawnPointCount = destination.Count;
        lastActiveSpawnPointCount = 0;
        for (int i = 0; i < destination.Count; i++)
        {
            ZombieSpawnPoint point = destination[i];
            if (point != null && point.isActiveAndEnabled && point.gameObject.activeInHierarchy && point.IsSpawnEnabled)
                lastActiveSpawnPointCount++;
        }
    }

    // Check ownership before adding a point to this zone.
    private static void AddPointIfEligible(
        ZombieSpawnPoint point,
        List<ZombieSpawnPoint> destination,
        bool activeOnly)
    {
        if (point == null || destination.Contains(point) || !point.gameObject.activeInHierarchy)
            return;

        if (activeOnly && (!point.isActiveAndEnabled || !point.IsSpawnEnabled))
            return;

        destination.Add(point);
    }

    // ZONE BOUNDARIES AND CONNECTIONS
    // Check whether the closest point on the volume matches the queried world position.
    public bool ContainsPosition(Vector3 worldPosition)
    {
        if (volumeCollider == null || !volumeCollider.enabled || !volumeCollider.gameObject.activeInHierarchy)
            return false;

        Vector3 closest = volumeCollider.ClosestPoint(worldPosition);
        return (closest - worldPosition).sqrMagnitude <= 0.0001f;
    }

    // Expose connected active zones when the spawner needs to extend its search.
    public void AddAdjacentZonesTo(HashSet<SpawnZoneVolume> destination)
    {
        if (destination == null || adjacentZones == null)
            return;

        for (int i = 0; i < adjacentZones.Count; i++)
        {
            ZoneConnection connection = adjacentZones[i];
            if (connection == null || connection.adjacentZone == null || connection.adjacentZone == this)
                continue;

            if (connection.adjacentZone.isActiveAndEnabled)
                destination.Add(connection.adjacentZone);
        }
    }

    public bool HasAdjacentZone(SpawnZoneVolume other)
    {
        if (other == null || adjacentZones == null)
            return false;

        for (int i = 0; i < adjacentZones.Count; i++)
        {
            ZoneConnection connection = adjacentZones[i];
            if (connection != null && connection.adjacentZone == other)
                return true;
        }

        return false;
    }
}