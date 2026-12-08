// Screenshots of the evidence in Interrogation_Garden (batch, Play mode, no paid API; only writes new files, deletes nothing):
//   close_<id>.jpg       each piece up close
//   bench_standing.jpg   the stone bench from standing eye height (1.6 m) in front of it
//   bench_side_sw/nw.jpg the bench from the courtyard corners (does it clip into the corridor?)
//   tree_standing.jpg    the spot under the ginseng tree from standing eye height
//   start_to_bench/tree  from the player's start position, looking at each place
//   close_bench          the stone table on its own; spawn_forward / spawn_wide: what the player sees at the start, as spawned
//   pond_edge            the Jiangnan pond from the bank by the west bridge, plus a walk test of the no-walk pond (log)
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod EvidenceCapture.BatchRun
// Output: <WuzhuangCase>/_backup_before_evidence_models/shots/ (or the folder in env EVIDENCE_SHOTS_DIR)
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class EvidenceCapture
{
    const string Key = "EvidenceCapture.active";
    static string Out
    {
        get
        {
            var env = System.Environment.GetEnvironmentVariable("EVIDENCE_SHOTS_DIR");
            return string.IsNullOrEmpty(env) ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_backup_before_evidence_models", "shots")) : env;
        }
    }
    static EvidenceCapture() { EditorApplication.update += Tick; }

    public static void BatchRun()
    {
        Directory.CreateDirectory(Out);
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step, wait; static Vector3 p0; static Quaternion r0; static bool init, done;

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
        var view = Object.FindAnyObjectByType<GardenView>(); var cam = Camera.main;
        if (!view || !cam) return;
        var sp = view.ActiveSplat ? view.ActiveSplat.GetComponent<GaussianSplatting.Runtime.GaussianSplatRenderer>() : null;
        if (sp && (sp.isLoading || sp.splatCount == 0)) return;
        if (!init)
        {
            init = true; p0 = cam.transform.position; r0 = cam.transform.rotation;
            Debug.Log($"evidence spawn: camera at {p0:F2}, facing {cam.transform.forward:F2} (yaw {r0.eulerAngles.y:F0})");
        }
        if (wait++ < 30) return;

        var items = Object.FindObjectsByType<EvidenceItem>(FindObjectsSortMode.None).OrderBy(i => i.id).ToArray();
        var benchGo = GameObject.Find("Stone bench (evidence from the rooms)");
        Transform bench = benchGo ? benchGo.transform : null;
        Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
        void Shot(string name, Vector3 eye, Vector3 look, float fov)
        {
            cam.fieldOfView = fov; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            foreach (var bb in Object.FindObjectsByType<YBillboard>(FindObjectsSortMode.None)) bb.Face(cam);
            Save(cam, Path.Combine(Out, name + ".jpg"));
            Debug.Log($"evidence shot: {name}.jpg eye {eye:F2} look {look:F2}");
        }

        int n = items.Length;
        if (step < n)
        {
            var it = items[step];
            var rs = it.Model.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(it.transform.position, Vector3.one * 0.2f);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float s = Mathf.Max(b.size.x, b.size.y, b.size.z);
            float dist = Mathf.Max(0.45f, s * 1.15f);
            Vector3 dir = Quaternion.Euler(0, 30, 0) * Flat(p0 - b.center);
            Shot("close_" + it.id, b.center + dir * dist + Vector3.up * dist * 0.75f, b.center, 40f);
        }
        else if (step == n && bench)
            Shot("bench_standing", bench.position + bench.forward * 1.3f + Vector3.up * 1.6f, bench.position + Vector3.up * 0.7f, 60f);
        else if (step == n + 1 && bench)
            Shot("bench_side_sw", bench.position + new Vector3(-1.6f, 1.3f, -1.6f), bench.position + Vector3.up * 0.55f, 55f);
        else if (step == n + 2 && bench)
            Shot("bench_side_nw", bench.position + new Vector3(-1.6f, 1.3f, 1.6f), bench.position + Vector3.up * 0.55f, 55f);
        else if (step == n + 3 || step == n + 5)
        {
            var ground = items.Where(i => i.id == "lantern" || i.id == "rake").ToArray();
            if (ground.Length > 0)
            {
                Vector3 spot = Vector3.zero; foreach (var g in ground) spot += g.transform.position; spot /= ground.Length;
                if (step == n + 3) Shot("tree_standing", spot + Flat(p0 - spot) * 1.5f + Vector3.up * 1.6f, spot, 60f);
                else Shot("start_to_tree", p0, spot, 60f);
            }
        }
        else if (step == n + 4 && bench)
            Shot("start_to_bench", p0, bench.position + Vector3.up * 0.7f, 60f);
        else if (step == n + 6 && bench)
        {
            Vector3 c = bench.position + Vector3.up * 0.4f;
            Vector3 d = Quaternion.Euler(0, 35, 0) * bench.forward;
            Shot("close_bench", c + d * 1.5f + Vector3.up * 0.7f, c, 45f);
        }
        else if (step == n + 7 || step == n + 8)
        {
            cam.transform.SetPositionAndRotation(p0, r0);
            Shot(step == n + 7 ? "spawn_forward" : "spawn_wide", p0, p0 + r0 * Vector3.forward, step == n + 7 ? 60f : 100f);
            if (bench)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, r0.eulerAngles.y, 0)) * (bench.position - p0);
                if (step == n + 7) Debug.Log($"evidence spawn: bench is {local.z:F1} m ahead and {Mathf.Abs(local.x):F1} m to the {(local.x < 0 ? "LEFT" : "RIGHT")}, {new Vector2(local.x, local.z).magnitude:F1} m away");
            }
        }
        else if (step == n + 9)
        {
            Shot("pond_edge", new Vector3(0.1f, 1.6f, -4.3f), new Vector3(3.6f, 0.6f, -7.6f), 60f);   // standing on the bank by the west bridge
            WalkTest();
        }
        else if (step == n + 10)
            Shot("willow_from_east", new Vector3(5.6f, 1.6f, -3.6f), new Vector3(1.3f, 1.8f, -9.5f), 60f);   // fixed willow card seen at an angle
        else if (step > n + 10)
        {
            done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        step++;
    }

    // the no-walk pond and the bridge corridors of PlayerLocomotion, checked on fixed points and on a walk along each bridge
    static void WalkTest()
    {
        var loco = Object.FindAnyObjectByType<PlayerLocomotion>();
        if (!loco) { Debug.Log("walk test: no PlayerLocomotion"); return; }
        foreach (var (nm, x, z) in new[] { ("pond centre", 3.65f, -6.75f), ("pavilion centre (walkable)", 3.95f, -7.9f), ("water S of pavilion", 3.95f, -9.2f), ("open water N", 3.6f, -5.0f),
                                           ("west bridge leg 1", 1.1f, -5.9f), ("west bridge leg 2", 2.02f, -6.9f), ("east bridge leg 3", 6.5f, -6.5f),
                                           ("bank N of pond", 3.6f, -3.6f), ("bench front", 4.9f, -0.6f), ("tree spot", -2.04f, -2.8f) })
            Debug.Log($"walk test: {nm} ({x:F2}, {z:F2}) walkable {loco.Walkable(new Vector3(x, 0, z))}");
        // walk along the west bridge, then try to step off it sideways into the water, and straight into the pond from the bank
        void Walk(string nm, Vector3 from, Vector3 dir, float metres)
        {
            Vector3 p = from; for (int i = 0; i < metres / 0.02f; i++) p = loco.Step(p, dir.normalized * 0.02f);
            Debug.Log($"walk test: {nm}: from {from:F2} -> {p:F2}");
        }
        Walk("along west bridge leg 1 (E)", new Vector3(0.2f, 0, -5.9f), Vector3.right, 1.5f);
        Walk("off west bridge leg 1 (S, into water)", new Vector3(1.1f, 0, -5.9f), Vector3.back, 1.5f);
        Walk("from bank N into pond (S)", new Vector3(3.6f, 0, -3.3f), Vector3.back, 3f);
        Walk("along west bridge leg 2", new Vector3(1.75f, 0, -5.9f), new Vector3(0.55f, 0, -2f), 2.07f);
        Walk("west leg 3 onto the pavilion (E)", new Vector3(2.3f, 0, -7.9f), Vector3.right, 1.8f);
        Walk("across the pavilion to the east bridge (E)", new Vector3(3.95f, 0, -7.9f), Vector3.right, 1.8f);
        Walk("off the pavilion into the water (S)", new Vector3(3.95f, 0, -7.9f), Vector3.back, 2f);
        // the 3D rockeries: walk at each from the front, the back side and both ends; report how far outside the stone's
        // footprint rectangle the head stopped (the body radius 0.25 + the 0.1 margin is expected, about 0.35 m)
        foreach (var name in new[] { "Jiangnan rockery card", "Jiangnan rock_s card" })
        {
            var t = GameObject.Find(name);
            if (!t || !EvidenceSetup.RockFootprint(t.transform, out var c, out var al, out float hl, out float hd)) { Debug.Log("walk test: no " + name); continue; }
            Vector3 side = Vector3.Cross(Vector3.up, al);
            foreach (var (tag, dir, half) in new[] { ("front", side, hd), ("back", -side, hd), ("end A", al, hl), ("end B", -al, hl) })
            {
                Vector3 p0 = c + dir * (half + 2f), p = p0;
                for (int i = 0; i < 150; i++) p = loco.Step(p, -dir * 0.02f);
                // distance from the head to the footprint rectangle (0 or less = inside it)
                Vector3 d = p - c; float u = Mathf.Abs(Vector3.Dot(d, al)) - hl, v = Mathf.Abs(Vector3.Dot(d, side)) - hd;
                float gap = u > 0 || v > 0 ? new Vector2(Mathf.Max(u, 0), Mathf.Max(v, 0)).magnitude : Mathf.Max(u, v);
                string start = loco.Walkable(p0) ? "" : " (start point not walkable: wall/pond)";
                Debug.Log($"walk test: {name} {tag}: from {p0:F2} stopped at {p:F2}, {gap:F2} m from the stone{start}{(gap < 0.05f ? "  <-- INSIDE" : "")}");
            }
        }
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
