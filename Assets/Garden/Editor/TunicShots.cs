// Tunic v2 shots (2026-12-07, Duwen picked the brown tunic with a jade-green damp stain). Batch Play mode, flat camera,
// no paid API. Writes only new jpgs <tag>_NN_name.jpg + <tag>_log.txt; deletes nothing.
//   set TUNIC_SHOTS_DIR=<folder>  TUNIC_SHOTS_TAG=before|after
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod TunicShots.Run
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class TunicShots
{
    const string Key = "TunicShots.active";
    static TunicShots() { EditorApplication.update += Tick; }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait = 60, shotNo; static bool init;
    static string outDir, tag; static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<System.Action> plan = new List<System.Action>();

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(0); }
            return;
        }
        Time.captureFramerate = 30;
        var cam = Camera.main; var em = EvidenceManager.Instance;
        if (!cam || !em || CaseFilePanel.IsOpen) return;
        if (!init)
        {
            init = true;
            outDir = System.Environment.GetEnvironmentVariable("TUNIC_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", "tunic"));
            tag = System.Environment.GetEnvironmentVariable("TUNIC_SHOTS_TAG"); if (string.IsNullOrEmpty(tag)) tag = "shot";
            Directory.CreateDirectory(outDir);
            Build(cam, em);
        }
        if (wait > 0) { wait--; return; }
        step++;
        if (step >= plan.Count)
        {
            File.WriteAllText(Path.Combine(outDir, tag + "_log.txt"), log.ToString());
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        try { plan[step](); } catch (System.Exception e) { log.AppendLine("step " + step + " threw " + e); Debug.LogError(e); }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    static Bounds BoundsOf(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
    static void SetCloseUp(EvidenceManager em, EvidenceItem it) =>
        typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(em, new object[] { it });

    static void Pose(Camera cam, Transform rig, Vector3 eye, Vector3 look, float fov)
    {
        cam.fieldOfView = fov;
        if (rig) rig.position += new Vector3(eye.x - cam.transform.position.x, 0, eye.z - cam.transform.position.z);
        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
    }

    static void Shot(Camera cam, string name)
    {
        foreach (var bb in Object.FindObjectsByType<YBillboard>(FindObjectsSortMode.None)) bb.Face(cam);
        Canvas.ForceUpdateCanvases();
        const int W = 1920, H = 1080;
        var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(W * 2, H * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = big; cam.Render(); cam.targetTexture = null;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 0) { sRGB = true });
        big.filterMode = FilterMode.Bilinear; Graphics.Blit(big, rt); RenderTexture.ReleaseTemporary(big);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        string file = $"{tag}_{++shotNo:00}_{name}.jpg";
        File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
        log.AppendLine($"{file}: eye {cam.transform.position:F2} fov {cam.fieldOfView:F0}");
    }

    static void Build(Camera cam, EvidenceManager em)
    {
        var rig = Object.FindAnyObjectByType<PlayerLocomotion>()?.transform;
        Vector3 p0 = cam.transform.position;
        var item = em.items.FirstOrDefault(i => i && i.id == "tunic");
        if (!item) { log.AppendLine("no tunic item"); return; }
        var bench = GameObject.Find("Stone bench (evidence from the rooms)")?.transform;
        var b = BoundsOf(item.Model);
        var tris = item.Model.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh ? f.sharedMesh.triangles.Length / 3 : 0);
        log.AppendLine($"tunic shots '{tag}', {System.DateTime.Now:yyyy-MM-dd HH:mm}; tunic bounds centre {b.center:F3} size {b.size:F3}; {tris} tris; descEn: {item.descEn} | descZh: {item.descZh} | note: {item.modelNote}");
        foreach (var r in item.Model.GetComponentsInChildren<Renderer>()) log.AppendLine($"  renderer {r.name} mat {r.sharedMaterial?.name} shader {r.sharedMaterial?.shader.name}");

        // 1-2: close-ups on the bench from two sides (camera only, no locomotion), 3: the bench from standing height
        Vector3 toCourt = Flat(p0 - b.center);
        plan.Add(() => { var c = BoundsOf(item.Model).center; Pose(cam, null, c + Quaternion.Euler(0, 25, 0) * toCourt * 0.42f + Vector3.up * 0.34f, c, 45f); Shot(cam, "tunic_close_a"); });
        plan.Add(() => { var c = BoundsOf(item.Model).center; Pose(cam, null, c + Quaternion.Euler(0, -60, 0) * toCourt * 0.36f + Vector3.up * 0.40f, c, 45f); Shot(cam, "tunic_close_b"); });
        if (bench) plan.Add(() => { Pose(cam, null, bench.position - bench.forward * 0f + Flat(p0 - bench.position) * 1.3f + Vector3.up * 1.6f, bench.position + Vector3.up * 0.7f, 60f); Shot(cam, "bench_standing"); });
        // 4: examine view, as the player gets it (stand in front, pick it up)
        Vector3 eye = Vector3.zero, look = Vector3.zero;
        plan.Add(() => { Vector3 c = item.Center; eye = c + toCourt * 1.1f; eye.y = 1.6f; look = eye + Flat(c - eye) + Vector3.down * 0.3f; Pose(cam, rig, eye, look, 60f); wait = 2; });
        plan.Add(() => { Pose(cam, rig, eye, look, 60f); SetCloseUp(em, item); wait = 20; });
        plan.Add(() => { Shot(cam, "tunic_examine"); SetCloseUp(em, null); wait = 1; });
        // tunic pose (2026-12-08): set TUNIC_SHOTS_YAWS=0,90,180,270 to try examineFaceYaw values (in memory only)
        var yaws = System.Environment.GetEnvironmentVariable("TUNIC_SHOTS_YAWS");
        if (!string.IsNullOrEmpty(yaws) && item.examineFaceUp)
        {
            float keep = item.examineFaceYaw;
            foreach (var s in yaws.Split(','))
            {
                if (!float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)) continue;
                plan.Add(() => { item.examineFaceYaw = y; Pose(cam, rig, eye, look, 60f); SetCloseUp(em, item); wait = 20; });
                plan.Add(() => { Shot(cam, $"tunic_examine_yaw{y:0}"); SetCloseUp(em, null); item.examineFaceYaw = keep; wait = 1; });
            }
        }
        // the stick turned it half round and back: the stain comes back toward the eyes (spin kept, sway stops)
        plan.Add(() => { Pose(cam, rig, eye, look, 60f); SetCloseUp(em, item); wait = 5; });
        plan.Add(() => { var f = typeof(EvidenceManager).GetField("spin", BindingFlags.NonPublic | BindingFlags.Instance); var m = typeof(EvidenceManager).GetField("manualTurn", BindingFlags.NonPublic | BindingFlags.Instance);
                         m.SetValue(em, true); f.SetValue(em, 120f); wait = 3; });
        plan.Add(() => { Shot(cam, "tunic_examine_turned120"); SetCloseUp(em, null); wait = 1; });
    }
}
