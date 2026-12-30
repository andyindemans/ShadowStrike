using System;
using UnityEngine;

// Runs the wave loop once started: spawn a wave, wait until it is killed, cool down, spawn a bigger one.
// The HUD and the start button react through the events.
public class WaveManager : MonoBehaviour
{
    //Refs #=======================#
    public EnemySpawner spawner;
    public EnemyNavMesh navMesh;

    //Config #=====================#
    public int firstWaveEnemies = 4;
    public int enemiesAddedPerWave = 3;
    public int maxAlive = 24;
    public float spawnInterval = 0.5f;
    public float spawnRetryDelay = 0.25f;            // when no out-of-sight spawn point was found
    public float cooldown = 10f;                     // s between the last kill and the next wave
    public float navMeshRefreshInterval = 2f;

    //Events #=====================#
    public event Action<int, int> OnWaveStarted;     // (wave, enemies)
    public event Action<int> OnEnemiesLeftChanged;
    public event Action<int, float> OnWaveCleared;   // (wave, seconds until the next one)

    //Runtime #====================#
    private int toSpawn;
    private int alive;
    private float nextSpawnTime;
    private float nextWaveTime;
    private float nextRefreshTime;
    private bool coolingDown;

    public bool IsRunning { get; private set; }
    public int Wave { get; private set; }
    public int EnemiesLeft => toSpawn + alive;

    private void Awake()
    {
        if (spawner == null) spawner = GetComponent<EnemySpawner>();
        if (navMesh == null) navMesh = GetComponent<EnemyNavMesh>();
    }

    private void Update()
    {
        if (!IsRunning) return;

        RefreshNavMesh();

        if (coolingDown)
        {
            if (Time.time >= nextWaveTime) StartNextWave();
            return;
        }

        if (toSpawn > 0 && alive < maxAlive && Time.time >= nextSpawnTime) SpawnOne();
    }

    public bool StartWaves()
    {
        if (IsRunning || spawner == null) return false;

        IsRunning = true;
        StartNextWave();
        return true;
    }

    private void StartNextWave()
    {
        coolingDown = false;
        Wave++;
        toSpawn = Mathf.Max(1, firstWaveEnemies + (Wave - 1) * enemiesAddedPerWave);
        nextSpawnTime = Time.time;

        OnWaveStarted?.Invoke(Wave, toSpawn);
        OnEnemiesLeftChanged?.Invoke(EnemiesLeft);
    }

    private void SpawnOne()
    {
        if (!spawner.TrySpawn(out Enemy enemy))
        {
            nextSpawnTime = Time.time + spawnRetryDelay;
            return;
        }

        enemy.OnDied += HandleEnemyDied;
        toSpawn--;
        alive++;
        nextSpawnTime = Time.time + spawnInterval;
    }

    private void HandleEnemyDied(Enemy enemy)
    {
        enemy.OnDied -= HandleEnemyDied;
        alive--;
        OnEnemiesLeftChanged?.Invoke(EnemiesLeft);
        if (EnemiesLeft > 0) return;

        coolingDown = true;
        nextWaveTime = Time.time + cooldown;
        OnWaveCleared?.Invoke(Wave, cooldown);
    }

    private void RefreshNavMesh()
    {
        if (navMesh == null || Time.time < nextRefreshTime) return;
        nextRefreshTime = Time.time + navMeshRefreshInterval;
        navMesh.Refresh();
    }
}
