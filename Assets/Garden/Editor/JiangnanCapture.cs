using System.Linq;
// Screenshots of the Jiangnan-garden look in Interrogation_Garden (batch, Play mode; only writes new files, deletes nothing):
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod JiangnanCapture.BatchRun
// Output: folder in env JIANGNAN_SHOTS_DIR (default <WuzhuangCase>/_backup_before_scene_look_20261205/shots_jiangnan).
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class JiangnanCapture
{
    const string Key = "JiangnanCapture.active";
    static string Out
    {
        get
        {
            var env = System.Environment.GetEnvironmentVariable("JIANGNAN_SHOTS_DIR");
            return string.IsNullOrEmpty(env) ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_backup_before_scene_look_20261205", "shots_jiangnan")) : env;
        }
    }
    static JiangnanCapture() { EditorApplication.update += Tick; }

    public static void BatchRun()
    {
        Directory.CreateDirectory(Out);
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step, wait; static Vector3 p0; static Quaternion r0; static bool init, done;

    // (name, eye, look-at, vertical fov); eye "spawn" = the player start
    static readonly (string, Vector3, Vector3, float)[] Shots =
    {
        ("spawn_wide", Vector3.zero, Vector3.zero, 100f),
        ("spawn_to_pond", Vector3.zero, new Vector3(3.6f, 0.6f, -7.2f), 70f),
        ("bank_to_pavilion", new Vector3(0.2f, 1.6f, -3.4f), new Vector3(4.0f, 1.2f, -8.0f), 65f),
        ("bridge_west", new Vector3(1.2f, 1.75f, -5.9f), new Vector3(4.0f, 1.3f, -7.9f), 70f),
        ("pond_from_east", new Vector3(6.4f, 1.6f, -2.2f), new Vector3(2.5f, 0.6f, -7.5f), 70f),
        ("pond_koi", new Vector3(1.0f, 1.6f, -4.4f), new Vector3(3.7f, 0.0f, -6.6f), 60f),   // look pass 8: koi, floating petals, ripples
        ("felled_tree", new Vector3(0.8f, 1.6f, -0.2f), new Vector3(-3.9f, 0.3f, -2.6f), 70f),   // look pass 9
        ("hall_steps", new Vector3(-2.5f, 1.6f, -0.6f), new Vector3(-7.4f, 0.6f, -3.4f), 70f),
        ("gate_props", new Vector3(-1.0f, 1.6f, -5.0f), new Vector3(-4.2f, 1.0f, -10.6f), 70f),
        ("pit_close", new Vector3(-1.3f, 1.3f, -2.5f), new Vector3(-2.6f, 0.0f, -3.7f), 65f),
        ("lantern_close", new Vector3(4.4f, 2.3f, -4.0f), new Vector3(6.75f, 2.4f, -5.3f), 60f),
        ("fruit_close", new Vector3(-3.4f, 1.3f, -0.7f), new Vector3(-5.0f, 0.3f, -2.4f), 65f),
        ("lantern_low", new Vector3(-3.55f, 0.55f, -1.45f), new Vector3(-4.14f, 0.12f, -2.19f), 60f),
        ("lantern_under_trunk", new Vector3(-3.2f, 1.5f, -1.2f), new Vector3(-4.14f, 0.1f, -2.19f), 60f),
        ("shelf_corner", new Vector3(3.4f, 1.6f, 1.2f), new Vector3(6.4f, 0.9f, 2.6f), 70f),
        ("pond_koi_close", new Vector3(2.4f, 1.6f, -4.5f), new Vector3(3.4f, 0.0f, -6.3f), 50f),
        ("rockery", new Vector3(-3.0f, 1.6f, -5.5f), new Vector3(-6.3f, 1.2f, -9.0f), 65f),
        ("hall_from_pond", new Vector3(5.5f, 1.6f, -3.0f), new Vector3(-8.0f, 2.0f, -2.8f), 75f),
        ("north_sky", new Vector3(0f, 1.6f, -4f), new Vector3(0f, 6f, 9f), 75f),
    };

    // frames before the first shot (JIANGNAN_WAIT): longer lets the koi swim off and ripples appear
    static int Warm => int.TryParse(System.Environment.GetEnvironmentVariable("JIANGNAN_WAIT"), out var w) ? w : 40;

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(0); }
            return;
        }
        Time.captureFramerate = 30;
        if (done) return;
        var cam = Camera.main; if (!cam) return;
        if (!init)
        {
            init = true; p0 = cam.transform.position; r0 = cam.transform.rotation;
            if (System.Environment.GetEnvironmentVariable("JIANGNAN_QUEST") == "1") { var b = GameObject.Find("PostFX (bloom, PC only)"); if (b) b.SetActive(false); }   // what the Quest shows (PcOnly)
            if (System.Environment.GetEnvironmentVariable("JIANGNAN_NOKOI") == "1") { var k = GameObject.Find("Pond life (koi, floating petals, ripples)"); if (k) k.SetActive(false); }   // "before" for look pass 8
        }
        if (wait++ < Warm) return;
        if (step >= Shots.Length) { done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return; }
        var (name, eye, look, fov) = Shots[step];
        if (eye == Vector3.zero) eye = p0;
        cam.fieldOfView = fov;
        cam.transform.SetPositionAndRotation(eye, look == Vector3.zero ? r0 : Quaternion.LookRotation(look - eye));
        foreach (var bb in Object.FindObjectsByType<YBillboard>(FindObjectsSortMode.None)) bb.Face(cam);
        Save(cam, Path.Combine(Out, name + ".jpg"));
        Debug.Log($"jiangnan shot: {name}.jpg  {ViewStats(cam)}");
        if (name == "pond_koi") foreach (var k in Object.FindObjectsByType<KoiSwim>(FindObjectsSortMode.None)) foreach (var f in k.fish)   // look pass 8 check
            Debug.Log($"koi: {f.name} at {f.transform.position} scale {f.transform.lossyScale} visible {f.isVisible} shader {f.sharedMaterial.shader.name} supported {f.sharedMaterial.shader.isSupported} tex {f.sharedMaterial.GetTexture("_BaseMap")} bounds {f.bounds}");
        if (name == "pond_koi" && System.Environment.GetEnvironmentVariable("JIANGNAN_KOIDBG") == "1")
        {
            foreach (var k in Object.FindObjectsByType<KoiSwim>(FindObjectsSortMode.None)) { k.enabled = false; foreach (var f in k.fish) f.transform.position += Vector3.up * 0.4f; }
            Save(cam, Path.Combine(Out, "pond_koi_dbg.jpg"));
        }
        step++;
    }

    // what this view draws (UnityStats is empty in batch mode): renderers in the frustum, their triangles and draw calls
    // (one per sub-mesh per pass-relevant material), transparent ones separately, live particles
    static string ViewStats(Camera cam)
    {
        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
        int rends = 0, draws = 0, transp = 0, parts = 0; long tris = 0; var top = new System.Collections.Generic.List<(long, string)>(); var mats = new System.Collections.Generic.HashSet<Material>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
            if (r is ParticleSystemRenderer) { var ps = r.GetComponent<ParticleSystem>(); if (ps) parts += ps.particleCount; draws++; continue; }
            Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (!m) continue;
            rends++; draws += m.subMeshCount;
            long t0 = 0; for (int i = 0; i < m.subMeshCount; i++) t0 += m.GetIndexCount(i) / 3;
            tris += t0; top.Add((t0, r.name + (r.transform.parent ? " < " + r.transform.parent.name : "")));
            foreach (var mt in r.sharedMaterials) if (mt) { mats.Add(mt); if (mt.renderQueue >= 2501) transp++; }
        }
        return $"view: {rends} renderers, {tris / 1000f:F1}k tris, ~{draws} draw calls, {mats.Count} materials, {transp} transparent, {parts} particles; biggest: " + string.Join(", ", top.OrderByDescending(x => x.Item1).Take(6).Select(x => $"{x.Item2} {x.Item1 / 1000f:F1}k"));
    }

    static void Save(Camera cam, string path)
    {
        const int W = 1920, H = 1080;
        var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(W * 2, H * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = big; cam.Render(); cam.targetTexture = null;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 0) { sRGB = true });
        big.filterMode = FilterMode.Bilinear; Graphics.Blit(big, rt); RenderTexture.ReleaseTemporary(big);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(path, tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
    }
}
