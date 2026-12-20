/// Runs the older round spawn timer and tracks active enemies by movement type.
/// WaveSpawner disables this timer in adaptive waves but still uses the counters updated by EnemyHealth.

using System.Collections.Generic;
using UnityEngine;

public class ZombieSpawner : MonoBehaviour
{
    private static ZombieSpawner _instance;
    public static ZombieSpawner Instance
    {
        get
        {
            if (_instance == null)
            {
                Debug.LogError("Need Zombie Spawner in the scene :(");
            }
            return _instance;
        }
    }

    private enum TypeOfZombies
    {
        Walker,
        Runner
    }

    public bool StartZombieSpawer;
    public int CurrentZombieCount;
    public int CurrentWalkingZombieCount;
    public int CurrentJoggingZombieCount;
    public int CurrentRunningZombieCount;
    public int RoundZombieCount;
    public int RoundZombieWalkingCount;
    public int RoundZombieJoggingCount;
    public int RoundZombieRunningCount;
    public float ZombieSpawnerTimer;
    public List<GameObject> ActiveSpawners = new List<GameObject>();
    [SerializeField] private List<GameObject> _activeSpawnersCheck = new List<GameObject>();

    private void Awake()
    {
        _instance = this;
    }

    void Start()
    {
        ZombieSpawnerTimer = 0;
        _activeSpawnersCheck = ActiveSpawners;
    }

    // Wait for the round interval and check the player count's active limit before trying a spawn.
    void Update()
    {
        if (StartZombieSpawer)
        {
            ZombieSpawnerTimer += Time.deltaTime;
            if (ZombieSpawnerTimer >= RoundSystem.Instance.ZombieSpawnRate)
            {
                ZombieSpawnerTimer = 0;
                if (CurrentZombieCount == RoundSystem.Instance.MaxZombieCount[GameManager.Instance.PlayerCount - 1] ||
                    CurrentZombieCount == RoundZombieCount)
                {
                    Debug.Log("Spawner stopping. Current Zombie Count= " + CurrentZombieCount + " Max Zombies Count = " + RoundSystem.Instance.MaxZombieCount[GameManager.Instance.PlayerCount - 1] + ", Max Round Zombie Count = " + RoundZombieCount);
                    StartZombieSpawer = false;

                }
                else
                {
                    SpawnZombie();
                }
            }
        }

        if (CurrentZombieCount < RoundZombieCount)
        {
            StartZombieSpawer = true;
        }

        if (RoundZombieCount <= 0)
        {
            RoundSystem.Instance.NewRound();
        }
    }

    // Pick a free spawn point and use the remaining walker, jogger and runner counts to choose its
    // speed.
    private void SpawnZombie()
    {
        while (_activeSpawnersCheck.Count > 0)
        {
            int randomSpawn = Random.Range(0, _activeSpawnersCheck.Count);
            Debug.Log(_activeSpawnersCheck[randomSpawn]);
            ZombieSpawnPoint spawnPoint = _activeSpawnersCheck[randomSpawn].GetComponent<ZombieSpawnPoint>();

            if (spawnPoint.CheckIfEnemyCanSpawn())
            {
                CurrentZombieCount++;

                if (RoundZombieRunningCount == RoundZombieCount)
                {
                    spawnPoint.SpawnZombie(true);
                    CurrentRunningZombieCount++;
                }

                else if (RoundZombieJoggingCount == 0)
                {
                    spawnPoint.SpawnZombie();
                    CurrentWalkingZombieCount++;
                }

                else
                {
                    int randomZombieType = Random.Range(0, 3);
                    switch (randomZombieType)
                    {
                        case 0:
                            if (CurrentRunningZombieCount == RoundZombieRunningCount)
                            {
                                if (CurrentWalkingZombieCount == RoundZombieWalkingCount && RoundZombieJoggingCount != 0)
                                {
                                    spawnPoint.SpawnZombie(true, true);
                                    CurrentJoggingZombieCount++;
                                }
                                else
                                {
                                    spawnPoint.SpawnZombie();
                                    CurrentWalkingZombieCount++;
                                }
                            }

                            else
                            {
                                spawnPoint.SpawnZombie(true);
                                CurrentRunningZombieCount++;
                            }
                            break;
                        case 1:
                            if (CurrentWalkingZombieCount == RoundZombieWalkingCount)
                            {
                                if (CurrentRunningZombieCount == RoundZombieRunningCount && CurrentJoggingZombieCount != RoundZombieJoggingCount)
                                {
                                    spawnPoint.SpawnZombie(true, true);
                                    CurrentJoggingZombieCount++;
                                }
                                else
                                {
                                    spawnPoint.SpawnZombie(true);
                                    CurrentRunningZombieCount++;
                                }
                            }

                            else
                            {
                                spawnPoint.SpawnZombie();
                                CurrentWalkingZombieCount++;
                            }
                            break;

                        case 2:
                            if (CurrentJoggingZombieCount == RoundZombieJoggingCount)
                            {
                                if (CurrentWalkingZombieCount == RoundZombieWalkingCount && CurrentRunningZombieCount != RoundZombieRunningCount)
                                {
                                    spawnPoint.SpawnZombie(true);
                                    CurrentRunningZombieCount++;
                                }
                                else
                                {
                                    spawnPoint.SpawnZombie();
                                    CurrentWalkingZombieCount++;
                                }
                            }

                            else
                            {
                                spawnPoint.SpawnZombie(true, true);
                                CurrentJoggingZombieCount++;
                            }
                            break;
                    }
                }
                _activeSpawnersCheck = ActiveSpawners;
                return;
            }

            _activeSpawnersCheck.RemoveAt(randomSpawn);
        }
    }
}