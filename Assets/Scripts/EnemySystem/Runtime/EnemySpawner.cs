using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Spawns enemies on the NavMesh around the player, working round the compass so they close in from every side,
// and only where the view camera cannot see them: outside its frustum or behind cover. Also keeps the corpses.
public class EnemySpawner : MonoBehaviour
{
    public const string EnemyLayerName = "Enemy";

    //Refs #=======================#
    public Movement movement;
    public Camera viewCamera;
    public Enemy enemyPrefab;

    //Config #=====================#
    public int sectors = 8;
    public int attemptsPerSector = 6;
    public float minDistance = 22f;
    public float maxDistance = 40f;
    public float navMeshSnapDistance = 2f;
    public float playerSnapDistance = 30f;           // lets a player on a roof or wall still be surrounded on the ground
    public LayerMask sightBlockers = 201;            // Default, Ground, Wall, Vault
    public float chestHeight = 1.2f;
    public float headHeight = 1.75f;
    public float frustumMargin = 0.1f;               // viewport units outside the screen that still count as seen
    public float stallTimeout = 3f;                  // s without a hidden point before a visible one is accepted
    public int maxCorpses = 16;

    //Runtime #====================#
    private readonly Queue<Enemy> corpses = new Queue<Enemy>();
    private Transform container;
    private Collider[] playerColliders = System.Array.Empty<Collider>();
    private NavMeshPath path;
    private int nextSector;
    private float stalledSince = -1f;

    private void Awake()
    {
        if (movement == null) movement = FindAnyObjectByType<Movement>();
        if (viewCamera == null && movement != null) viewCamera = movement.camera;
        if (movement != null) playerColliders = movement.GetComponents<Collider>();

        path = new NavMeshPath();
        container = new GameObject("Enemies").transform;

        //Walking enemies are kinematic and would kick the corpses around
        int enemyLayer = LayerMask.NameToLayer(EnemyLayerName);
        int corpseLayer = LayerMask.NameToLayer(EnemyRagdoll.CorpseLayerName);
        if (enemyLayer >= 0 && corpseLayer >= 0) Physics.IgnoreLayerCollision(enemyLayer, corpseLayer);
    }

    private void OnDestroy()
    {
        if (container != null) Destroy(container.gameObject);
    }

    public bool TrySpawn(out Enemy enemy)
    {
        enemy = null;
        if (enemyPrefab == null || movement == null) return false;
        if (!NavMesh.SamplePosition(movement.transform.position, out NavMeshHit playerPoint, playerSnapDistance, NavMesh.AllAreas)) return false;

        bool acceptVisible = stalledSince >= 0f && Time.time - stalledSince >= stallTimeout;
        if (!TryFindPoint(playerPoint.position, acceptVisible, out Vector3 point))
        {
            if (stalledSince < 0f) stalledSince = Time.time;
            return false;
        }

        stalledSince = -1f;
        enemy = Spawn(point);
        return true;
    }

    //A hidden point in the next sector that has one; failing that, and only when allowed, the farthest visible one
    private bool TryFindPoint(Vector3 playerPoint, bool acceptVisible, out Vector3 point)
    {
        point = default;
        float farthest = -1f;

        for (int s = 0; s < sectors; s++)
        {
            int sector = (nextSector + s) % sectors;
            for (int attempt = 0; attempt < attemptsPerSector; attempt++)
            {
                if (!TryCandidate(sector, playerPoint, out Vector3 candidate)) continue;

                bool hidden = IsHidden(candidate);
                if (!hidden && !acceptVisible) continue;
                if (!Reaches(candidate, playerPoint)) continue;

                if (hidden)
                {
                    nextSector = (sector + 1) % sectors;
                    point = candidate;
                    return true;
                }

                float distance = (candidate - playerPoint).sqrMagnitude;
                if (distance > farthest)
                {
                    farthest = distance;
                    point = candidate;
                }
            }
        }

        return farthest >= 0f;
    }

    private bool TryCandidate(int sector, Vector3 playerPoint, out Vector3 candidate)
    {
        float angle = (sector + Random.value) * (360f / sectors);
        Vector3 offset = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Random.Range(minDistance, maxDistance);

        bool found = NavMesh.SamplePosition(playerPoint + offset, out NavMeshHit hit, navMeshSnapDistance, NavMesh.AllAreas);
        candidate = hit.position;
        return found;
    }

    private bool IsHidden(Vector3 feet)
    {
        if (viewCamera == null) return true;
        return !IsSeen(feet + Vector3.up * headHeight) && !IsSeen(feet + Vector3.up * chestHeight);
    }

    private bool IsSeen(Vector3 point)
    {
        Vector3 viewport = viewCamera.WorldToViewportPoint(point);
        bool inFrustum = viewport.z > 0f
            && viewport.x > -frustumMargin && viewport.x < 1f + frustumMargin
            && viewport.y > -frustumMargin && viewport.y < 1f + frustumMargin;
        if (!inFrustum) return false;

        return !Physics.Linecast(viewCamera.transform.position, point, sightBlockers, QueryTriggerInteraction.Ignore);
    }

    private bool Reaches(Vector3 from, Vector3 to)
    {
        return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    private Enemy Spawn(Vector3 point)
    {
        Vector3 toPlayer = movement.transform.position - point;
        toPlayer.y = 0f;
        Quaternion rotation = toPlayer.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;

        Enemy enemy = Instantiate(enemyPrefab, point, rotation, container);
        enemy.Initialize(movement.transform, playerColliders);
        enemy.OnDied += KeepCorpse;
        return enemy;
    }

    private void KeepCorpse(Enemy enemy)
    {
        enemy.OnDied -= KeepCorpse;
        corpses.Enqueue(enemy);
        while (corpses.Count > Mathf.Max(0, maxCorpses))
        {
            Enemy oldest = corpses.Dequeue();
            if (oldest != null) Destroy(oldest.gameObject);
        }
    }
}
