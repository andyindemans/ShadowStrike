using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

// A town of copies of the DevRoom house, to see what the destructible walls cost at map scale. The scene is never saved.
// From the command line: Unity -batchmode -projectPath <path> -executeMethod PerfTown.Measure -perfLabel <name> [-perfQuality <level>]
public static class PerfTown
{
    private const string ScenePath = "Assets/Scenes/DevRoom.unity";
    private const string BombPath = "Assets/WeaponAssets/Tactical/Prefabs/StickyBomb.prefab";
    private const string RunningKey = "PerfTown.Running";
    private const string LabelKey = "PerfTown.Label";
    private const string OutputFolder = "Logs/PerfTown";

    private const int Columns = 5;
    private const int Rows = 4;
    private const float Spacing = 14f;
    private const int WarmupFrames = 40;
    private const int MeasuredFrames = 150;
    private const int BombFrames = 90;
    private const int Bombs = 6;                     // the first one only warms the code up

    private static readonly Rect House = new Rect(-32f, 14.5f, 9.5f, 9.5f);     // xz in DevRoom
    private static readonly Vector3 TownOffset = new Vector3(37f, 0f, -88f);

    private static IEnumerator run;
    private static int lastFrame;

    private struct View
    {
        public string name;
        public Vector3 position;
        public Vector3 target;
    }

    private static readonly View[] Views =
    {
        new View { name = "Edge", position = new Vector3(-5f, 1.9f, -79f), target = new Vector3(40f, 1.5f, -45f) },
        new View { name = "Street", position = new Vector3(2f, 1.9f, -62.5f), target = new Vector3(70f, 1.5f, -62.5f) },
        new View { name = "Inside", position = new Vector3(24f, 1.9f, -53f), target = new Vector3(26f, 1.5f, -62f) },
        new View { name = "Above", position = new Vector3(-8f, 14f, -84f), target = new Vector3(35f, 0f, -48f) },
    };

    [MenuItem("ShadowStrike/Performance/Build Test Town")]
    public static void Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        List<GameObject> parts = HouseParts();
        var town = new GameObject("PerfTown").transform;
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                Vector3 offset = TownOffset + new Vector3(column * Spacing, 0f, row * Spacing);
                foreach (GameObject part in parts)
                {
                    GameObject copy = Object.Instantiate(part, part.transform.position + offset, part.transform.rotation, town);
                    copy.name = part.name;
                }
            }
        }
        Debug.Log($"PerfTown: {Columns * Rows} houses of {parts.Count} walls, {town.GetComponentsInChildren<MeshRenderer>().Length} renderers. Do not save this scene over DevRoom.");
    }

    [MenuItem("ShadowStrike/Performance/Measure Test Town")]
    public static void Measure()
    {
        Build();
        SessionState.SetBool(RunningKey, true);
        SessionState.SetString(LabelKey, Argument("-perfLabel") ?? "run");
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Resume()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(RunningKey, false)) return;
            SessionState.EraseBool(RunningKey);
            run = Run(SessionState.GetString(LabelKey, "run"));
            EditorApplication.update += Step;
        };
    }

    private static void Step()
    {
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;

        bool more = false;
        try
        {
            more = run.MoveNext();
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
        if (more) return;

        EditorApplication.update -= Step;
        if (Application.isBatchMode) EditorApplication.Exit(0);
        else EditorApplication.ExitPlaymode();
    }

    private static IEnumerator Run(string label)
    {
        Directory.CreateDirectory(OutputFolder);
        int level = System.Array.IndexOf(QualitySettings.names, Argument("-perfQuality"));
        if (level >= 0) QualitySettings.SetQualityLevel(level);
        var report = new StringBuilder();
        report.AppendLine($"PerfTown '{label}', quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}");

        Random.InitState(1);
        Camera main = Camera.main;
        main.enabled = false;
        var camera = new GameObject("PerfCamera").AddComponent<Camera>();
        camera.CopyFrom(main);
        camera.enabled = false;
        var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.DefaultHDR) { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing) };
        camera.targetTexture = target;

        ProfilerRecorder singleDraws = Recorder(ProfilerCategory.Render, "Standard Draw Calls Count");
        ProfilerRecorder instancedDraws = Recorder(ProfilerCategory.Render, "Standard Instanced Draw Calls Count");
        ProfilerRecorder setPasses = Recorder(ProfilerCategory.Render, "SetPass Calls Count");
        ProfilerRecorder triangles = Recorder(ProfilerCategory.Render, "Triangles Count");
        ProfilerRecorder shadowCasters = Recorder(ProfilerCategory.Render, "Shadow Casters Count");
        ProfilerRecorder lateUpdates = Recorder(ProfilerCategory.Scripts, "LateBehaviourUpdate");
        ProfilerRecorder meshMemory = Recorder(ProfilerCategory.Memory, "Mesh Memory");

        report.AppendLine("view      draw calls   set pass   shadows   triangles   submit ms   finished ms (avg / p95)");
        var submit = new List<double>();
        var finished = new List<double>();
        foreach (View view in Views)
        {
            camera.transform.position = view.position;
            camera.transform.LookAt(view.target);
            submit.Clear();
            finished.Clear();

            //The counters only see cameras the frame loop draws, the stopwatch only the ones drawn by hand
            camera.enabled = true;
            for (int frame = 0; frame < WarmupFrames; frame++) yield return null;
            long draws = singleDraws.LastValue + instancedDraws.LastValue;
            string counts = $"{view.name,-8} {draws,11} {setPasses.LastValue,10} {shadowCasters.LastValue,9} {triangles.LastValue * 1e-6,9:0.00} M";
            camera.enabled = false;

            for (int frame = 0; frame < MeasuredFrames; frame++)
            {
                Draw(camera, target, out double submitted, out double done);
                yield return null;
                submit.Add(submitted);
                finished.Add(done);
            }
            report.AppendLine($"{counts} {submit.Average(),11:0.00} {finished.Average(),11:0.00} / {Percentile(finished, 0.95),0:0.00}");
            Save(target, $"{OutputFolder}/{label}_{view.name}.png");
        }

        report.AppendLine($"mesh memory {meshMemory.LastValue / 1048576.0:0.0} MB, all LateUpdates {lateUpdates.LastValue * 1e-6:0.000} ms");

        var navMesh = Object.FindAnyObjectByType<EnemyNavMesh>();
        if (navMesh != null)
        {
            for (int i = 0; i < 300; i++) yield return null;
            Stopwatch watch = Stopwatch.StartNew();
            navMesh.Refresh();
            report.AppendLine($"NavMesh refresh without damage {watch.Elapsed.TotalMilliseconds:0.00} ms on the main thread");
        }

        IEnumerator bombs = DropBombs(report, camera, target);
        while (bombs.MoveNext()) yield return null;
        Save(target, $"{OutputFolder}/{label}_Bombed.png");

        File.WriteAllText($"{OutputFolder}/{label}.txt", report.ToString());
        Debug.Log(report.ToString());
    }

    // Each bomb goes off on the outer face of a wall nothing has hit yet
    private static IEnumerator DropBombs(StringBuilder report, Camera camera, RenderTexture target)
    {
        var bomb = AssetDatabase.LoadAssetAtPath<GameObject>(BombPath);
        BrickWall[] walls = GameObject.Find("PerfTown").GetComponentsInChildren<BrickWall>()
            .Where(w => w.openings == null || w.openings.Length == 0).ToArray();

        report.AppendLine("bomb      detonate ms   slowest script frame ms after it");
        for (int i = 0; i < Bombs; i++)
        {
            BrickWall wall = walls[i * (walls.Length / Bombs)];
            Vector3 face = wall.transform.TransformPoint(new Vector3(0f, 1.2f, -0.07f));
            camera.transform.position = wall.transform.TransformPoint(new Vector3(1.5f, 1.6f, -4f));
            camera.transform.LookAt(face);
            for (int frame = 0; frame < 20; frame++)
            {
                Draw(camera, target, out _, out _);
                yield return null;
            }

            var charge = Object.Instantiate(bomb, face, Quaternion.LookRotation(wall.transform.up, -wall.transform.forward)).GetComponent<StickyBomb>();
            charge.Hold();
            Stopwatch watch = Stopwatch.StartNew();
            charge.Detonate();
            double detonate = watch.Elapsed.TotalMilliseconds;

            double slowest = 0;
            watch.Restart();
            for (int frame = 0; frame < BombFrames; frame++)
            {
                yield return null;
                slowest = System.Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
                Draw(camera, target, out _, out _);
                watch.Restart();
            }
            report.AppendLine($"{(i == 0 ? "warm-up" : i.ToString()),-8} {detonate,12:0.00} {slowest,14:0.00}");
        }
    }

    private static void Draw(Camera camera, RenderTexture target, out double submitted, out double finished)
    {
        Stopwatch watch = Stopwatch.StartNew();
        camera.Render();
        submitted = watch.Elapsed.TotalMilliseconds;
        AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
        finished = watch.Elapsed.TotalMilliseconds;
    }

    private static void Save(RenderTexture target, string path)
    {
        RenderTexture flat = RenderTexture.GetTemporary(target.width, target.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(target, flat);
        var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        RenderTexture.active = flat;
        picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes(path, picture.EncodeToPNG());
        Object.DestroyImmediate(picture);
        RenderTexture.ReleaseTemporary(flat);
    }

    private static List<GameObject> HouseParts()
    {
        var parts = new List<GameObject>();
        IEnumerable<Component> walls = Object.FindObjectsByType<BrickWall>().Cast<Component>()
            .Concat(Object.FindObjectsByType<DrywallPanel>());
        foreach (Component wall in walls)
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(wall.gameObject);
            if (root == null || parts.Contains(root)) continue;
            Vector3 position = root.transform.position;
            if (House.Contains(new Vector2(position.x, position.z))) parts.Add(root);
        }
        parts.RemoveAll(part => parts.Any(other => other != part && part.transform.IsChildOf(other.transform)));
        return parts;
    }

    private static ProfilerRecorder Recorder(ProfilerCategory category, string name) => ProfilerRecorder.StartNew(category, name);

    private static double Percentile(List<double> values, double share)
    {
        List<double> sorted = values.OrderBy(v => v).ToList();
        return sorted[(int)(share * (sorted.Count - 1))];
    }

    private static string Argument(string name)
    {
        string[] arguments = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(arguments, name);
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }
}
