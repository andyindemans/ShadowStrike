using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Bakes the NavMesh enemies walk on from the scene's colliders, off the main thread: once at load and again on a
// Refresh after something broke, so paths follow what is still standing (a breached wall opens up). Nothing is baked
// in the editor.
public class EnemyNavMesh : MonoBehaviour
{
    //Refs #=======================#
    public Movement movement;

    //Config #=====================#
    public Vector3 center = new Vector3(0f, 2f, 0f);         // world space
    public Vector3 size = new Vector3(200f, 5f, 200f);
    public LayerMask geometryMask = 201;                     // Default, Ground, Wall, Vault
    public float agentRadius = 0.35f;
    public float agentHeight = 1.85f;
    public float agentClimb = 0.4f;
    public float agentSlope = 45f;

    //Runtime #====================#
    private readonly List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
    private readonly List<NavMeshBuildMarkup> markups = new List<NavMeshBuildMarkup>();
    private NavMeshData data;
    private NavMeshDataInstance instance;
    private NavMeshBuildSettings settings;
    private AsyncOperation bake;
    private bool outdated = true;

    private void Awake()
    {
        if (movement == null) movement = FindAnyObjectByType<Movement>();
    }

    private void Start()
    {
        //The player stands on the geometry layers, so it is cut out of the bake by hierarchy instead
        if (movement != null) markups.Add(new NavMeshBuildMarkup { root = movement.transform, ignoreFromBuild = true });

        settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = agentRadius;
        settings.agentHeight = agentHeight;
        settings.agentClimb = agentClimb;
        settings.agentSlope = agentSlope;

        data = new NavMeshData(settings.agentTypeID);
        instance = NavMesh.AddNavMeshData(data);
        Destruction.OnStructureChanged += MarkOutdated;
        Refresh();
    }

    private void OnDestroy()
    {
        Destruction.OnStructureChanged -= MarkOutdated;
        if (instance.valid) instance.Remove();
    }

    private void MarkOutdated() => outdated = true;

    public void Refresh()
    {
        if (!outdated || data == null || (bake != null && !bake.isDone)) return;

        outdated = false;
        var bounds = new Bounds(center, size);
        NavMeshBuilder.CollectSources(bounds, geometryMask, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
        bake = NavMeshBuilder.UpdateNavMeshDataAsync(data, settings, sources, bounds);
    }
}
