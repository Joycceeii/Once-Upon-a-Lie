// Before / after screenshots of the evidence examine view (2026-12-07, Duwen: the crushed lantern looked stuck in the
// fallen tree's crown, the opening hint toast half under the card). Batch Play mode, flat-screen camera; the hint toast is
// left as the game shows it (shots are taken in the first seconds, while it is still up).
//   set EXAMINE_SHOTS_DIR=<folder>  EXAMINE_SHOTS_TAG=before|after
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod ExamineFixShots.Run
// Writes only new jpgs (<tag>_NN_name.jpg) and <tag>_log.txt in that folder; deletes nothing.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class ExamineFixShots
{
    const string Key = "ExamineFixShots.active";
    static ExamineFixShots() { EditorApplication.update += Tick; }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait = 45, shotNo; static bool init;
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
            outDir = System.Environment.GetEnvironmentVariable("EXAMINE_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + "_examine"));
            tag = System.Environment.GetEnvironmentVariable("EXAMINE_SHOTS_TAG"); if (string.IsNullOrEmpty(tag)) tag = "shot";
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
        File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToJPG(90)); Object.DestroyImmediate(tex);
        var toast = GameObject.Find("EvidenceHint");
        var pg = GameObject.Find("EvidencePanel");
        if (pg) { var pr = pg.GetComponent<Renderer>(); log.AppendLine($"  panel pos {pg.transform.position:F2} scale {pg.transform.lossyScale:F2} vp {cam.WorldToViewportPoint(pg.transform.position):F2} enabled {pr.enabled} visible-bounds {pr.bounds.size:F2} queue {pr.sharedMaterial.renderQueue} size {pr.sharedMaterial.GetVector("_Size"):F2} col {pr.sharedMaterial.GetColor("_Color")} mode {pr.sharedMaterial.GetFloat("_Mode")}"); }
        else log.AppendLine("  no active EvidencePanel");
        log.AppendLine($"{file}: t={Time.timeSinceLevelLoad:F1}s eye {cam.transform.position:F2} fov {cam.fieldOfView:F0}, hint toast {(toast && toast.activeSelf ? "SHOWN" : "hidden")}");
    }

    static void Build(Camera cam, EvidenceManager em)
    {
        var rig = Object.FindAnyObjectByType<PlayerLocomotion>()?.transform;
        Vector3 p0 = cam.transform.position;
        var tree = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t => t.gameObject.activeInHierarchy && (t.name == "ginseng_tree felled" || t.name == "fallen_tree"));
        Vector3 crown = tree ? BoundsOf(tree).center : p0;
        log.AppendLine($"examine shots '{tag}', {System.DateTime.Now:yyyy-MM-dd HH:mm}; player start {p0:F2}; fallen tree {(tree ? tree.name : "none")} bounds centre {crown:F2}");

        void Add(string id, string name, System.Func<Vector3, Vector3> eyeOf, float fov)
        {
            var item = em.items.FirstOrDefault(i => i && i.id == id); if (!item) { log.AppendLine("no item " + id); return; }
            Vector3 eye = Vector3.zero, look = Vector3.zero;
            plan.Add(() =>
            {
                Vector3 c = item.Center; eye = eyeOf(c); eye.y = 1.6f;
                look = eye + Flat(c - eye) + Vector3.down * 0.3f;
                Pose(cam, rig, eye, look, fov); wait = 2;   // a few frames so the hint toast follows the head there
            });
            plan.Add(() =>
            {
                Pose(cam, rig, eye, look, fov);
                SetCloseUp(em, item);
                Shot(cam, name);
                if (System.Environment.GetEnvironmentVariable("EXAMINE_DEBUG") == "1" && name.StartsWith("lantern_open"))
                {
                    var pg = GameObject.Find("EvidencePanel"); var dg = GameObject.Find("EvidenceDim");
                    log.AppendLine($"  after render: panel isVisible {pg.GetComponent<Renderer>().isVisible}, dim isVisible {dg.GetComponent<Renderer>().isVisible}, layer {pg.layer} mask {cam.cullingMask}");
                    dg.SetActive(false); Shot(cam, name + "_nodim");
                    pg.transform.SetPositionAndRotation(cam.transform.position + cam.transform.forward * 0.4f, cam.transform.rotation);
                    Shot(cam, name + "_panel_ahead");
                    pg.GetComponent<Renderer>().sharedMaterial = dg.GetComponent<Renderer>().sharedMaterial; Shot(cam, name + "_panel_dimmat");
                }
                SetCloseUp(em, null); wait = 1;
            });
        }
        // the lantern where Duwen stood: in the fallen crown, then from the open side, then a headset-wide view
        Add("lantern", "lantern_in_crown", c => c + Flat(crown - c) * 0.9f, 60f);
        Add("lantern", "lantern_in_crown_wide95", c => c + Flat(crown - c) * 0.9f, 95f);
        Add("lantern", "lantern_open_side", c => c + Flat(p0 - c) * 1.1f, 60f);
        Add("rake", "rake", c => c + Flat(p0 - c) * 1.1f, 60f);
        Add("striker", "striker", c => c + Flat(p0 - c) * 1.1f, 60f);
        Add("tunic", "tunic", c => c + Flat(p0 - c) * 1.1f, 60f);
    }
}
