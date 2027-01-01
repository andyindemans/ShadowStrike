#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

// Frame time, draw calls and triangles on screen, toggled with F3. In the editor and development builds only.
public class PerfOverlay : MonoBehaviour
{
    private const float RefreshInterval = 0.5f;      // s

    //Runtime #====================#
    private readonly StringBuilder text = new StringBuilder(256);
    private ProfilerRecorder mainThread;
    private ProfilerRecorder renderThread;
    private ProfilerRecorder singleDraws;
    private ProfilerRecorder instancedDraws;
    private ProfilerRecorder instances;
    private ProfilerRecorder setPasses;
    private ProfilerRecorder triangles;
    private ProfilerRecorder shadowCasters;
    private GUIStyle style;
    private bool visible;
    private float nextRefresh;
    private float slowest;
    private float elapsed;
    private int frames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var host = new GameObject("PerfOverlay");
        DontDestroyOnLoad(host);
        host.AddComponent<PerfOverlay>();
    }

    private void OnDestroy() => StopRecording();

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame) Toggle();
        if (!visible) return;

        float delta = Time.unscaledDeltaTime;
        elapsed += delta;
        slowest = Mathf.Max(slowest, delta);
        frames++;
        if (Time.unscaledTime < nextRefresh) return;

        Write(elapsed / frames);
        nextRefresh = Time.unscaledTime + RefreshInterval;
        elapsed = 0f;
        slowest = 0f;
        frames = 0;
    }

    private void OnGUI()
    {
        if (!visible || Event.current.type != EventType.Repaint) return;

        style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 16, padding = new RectOffset(10, 10, 8, 8) };
        var content = new GUIContent(text.ToString());
        Vector2 size = style.CalcSize(content);
        style.Draw(new Rect(12f, 12f, size.x, size.y), content, false, false, false, false);
    }

    private void Toggle()
    {
        visible = !visible;
        StopRecording();
        if (!visible) return;

        mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
        renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Render Thread Frame Time");
        singleDraws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Draw Calls Count");
        instancedDraws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Instanced Draw Calls Count");
        instances = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Instanced Instances Count");
        setPasses = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        shadowCasters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
        nextRefresh = 0f;
    }

    private void StopRecording()
    {
        mainThread.Dispose();
        renderThread.Dispose();
        singleDraws.Dispose();
        instancedDraws.Dispose();
        instances.Dispose();
        setPasses.Dispose();
        triangles.Dispose();
        shadowCasters.Dispose();
    }

    private void Write(float average)
    {
        text.Clear();
        text.AppendFormat("{0:0} fps   {1:0.0} ms   slowest {2:0.0} ms\n", 1f / average, average * 1000f, slowest * 1000f);
        text.AppendFormat("main thread {0:0.0} ms   render thread {1:0.0} ms\n", mainThread.LastValue * 1e-6, renderThread.LastValue * 1e-6);
        text.AppendFormat("draw calls {0}   set pass {1}\n", singleDraws.LastValue + instancedDraws.LastValue, setPasses.LastValue);
        text.AppendFormat("instanced: {0} objects in {1} calls\n", instances.LastValue, instancedDraws.LastValue);
        text.AppendFormat("triangles {0:0.00} M   shadow casters {1}", triangles.LastValue * 1e-6, shadowCasters.LastValue);
    }
}
#endif
