// Detail photos of Interrogation_Garden in Play mode (batch): case file, suspects (face + half body), each piece of
// evidence (two angles + what the player sees when examining it), the bench, the tree spot, and garden details
// (pond, bridge, pavilion, willow, rockery). 1920x1080, rendered at 2x and scaled down.
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod DetailPhotos.Run
// Output: <WuzhuangCase>/_detail_photos/<yyyyMMdd_HHmm>/NN_name.jpg
// DETAILPHOTOS_EVIDENCE=1 (environment): evidence only (close-ups, examine views, bench, tree spot, two high overviews)
//   into <yyyyMMdd_HHmm>_evidence, plus labels.json (screen points of each piece in the overviews) and checks.txt
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class DetailPhotos
{
    const string Key = "DetailPhotos.active";
    static DetailPhotos() { EditorApplication.update += Tick; }
    static string outDir;
    static bool EvOnly => System.Environment.GetEnvironmentVariable("DETAILPHOTOS_EVIDENCE") == "1";
    static readonly System.Text.StringBuilder labels = new System.Text.StringBuilder(), checks = new System.Text.StringBuilder();

    public static void Run()
    {
        System.Environment.SetEnvironmentVariable("CASEFILE_KEEP", "1");
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait, shotNo; static Vector3 p0; static Quaternion r0; static bool init;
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
        var cam = Camera.main; var mgr = Object.FindAnyObjectByType<InterrogationManager>(); var em = EvidenceManager.Instance;
        var panel = Object.FindAnyObjectByType<CaseFilePanel>();
        if (!cam || !mgr || !em || !panel) return;
        var view = Object.FindAnyObjectByType<GardenView>();
        var sp = view && view.ActiveSplat ? view.ActiveSplat.GetComponent<GaussianSplatting.Runtime.GaussianSplatRenderer>() : null;
        if (sp && (sp.isLoading || sp.splatCount == 0)) return;
        if (!init)
        {
            init = true; p0 = cam.transform.position; r0 = cam.transform.rotation;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + (EvOnly ? "_evidence" : "")));
            Directory.CreateDirectory(outDir);
            Build(cam, mgr, em, panel);
        }
        if (wait > 0) { wait--; return; }
        step++;
        if (step >= plan.Count)
        {
            Debug.Log($"[DetailPhotos] {shotNo} photos in {outDir}");
            if (EvOnly) { File.WriteAllText(Path.Combine(outDir, "labels.json"), "[\n" + labels.ToString().TrimEnd(',', '\n', '\r') + "\n]\n"); File.WriteAllText(Path.Combine(outDir, "checks.txt"), checks.ToString()); }
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        try { plan[step](); } catch (System.Exception e) { Debug.LogError("[DetailPhotos] step " + step + ": " + e); }
    }

    static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    static Bounds BoundsOf(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.one * 0.3f);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static void Shot(Camera cam, string name, Vector3 eye, Vector3 look, float fov)
    {
        cam.fieldOfView = fov; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
        foreach (var bb in Object.FindObjectsByType<YBillboard>(FindObjectsSortMode.None)) bb.Face(cam);
        foreach (string ui in new[] { "EvidenceLabel", "EvidenceHint" }) { var g = GameObject.Find(ui); if (g) g.SetActive(false); }   // gaze label / hint toast
        Canvas.ForceUpdateCanvases();
        const int W = 1920, H = 1080;
        var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(W * 2, H * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = big; cam.Render(); cam.targetTexture = null;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 0) { sRGB = true });
        big.filterMode = FilterMode.Bilinear; Graphics.Blit(big, rt); RenderTexture.ReleaseTemporary(big);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        shotNo++;
        File.WriteAllBytes(Path.Combine(outDir, $"{shotNo:00}_{name}.jpg"), tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
        Debug.Log($"[DetailPhotos] {shotNo:00}_{name} eye {eye:F2} look {look:F2}");
    }

    static void SetCloseUp(EvidenceManager em, EvidenceItem it) =>
        typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(em, new object[] { it });

    static void Build(Camera cam, InterrogationManager mgr, EvidenceManager em, CaseFilePanel panel)
    {
        // 1. the opening case file, then close it
        // (flat-screen UI such as the case file and the notes is a screen overlay: it never shows in a camera render)
        plan.Add(() => { panel.Close(); wait = 15; });

        if (EvOnly) { EvidencePlan(cam, em); return; }
        // 2. suspects: half body and face, from in front of each
        var names = new[] { "wukong", "bajie", "sha_wujing" };
        for (int i = 0; i < mgr.characters.Length && i < 3; i++)
        {
            var ch = mgr.characters[i]; string n = names[i];
            plan.Add(() =>
            {
                Bounds b = BoundsOf(ch.transform); float h = b.size.y;
                Vector3 front = Flat(ch.transform.forward);
                Vector3 chest = new Vector3(b.center.x, b.min.y + h * 0.62f, b.center.z);
                Shot(cam, n + "_half_body", chest + front * (h * 1.25f + 0.4f) + Vector3.up * 0.05f, chest, 40f);
            });
            plan.Add(() =>
            {
                Bounds b = BoundsOf(ch.transform); float h = b.size.y;
                Vector3 front = Flat(ch.transform.forward);
                Vector3 face = new Vector3(b.center.x, b.max.y - h * 0.14f, b.center.z);
                Shot(cam, n + "_face", face + (Quaternion.Euler(0, -22, 0) * front) * (h * 0.55f + 0.3f), face, 32f);
            });
        }
        plan.Add(() =>
        {
            Vector3 c = Vector3.zero; foreach (var ch in mgr.characters) c += ch.transform.position; c /= mgr.characters.Length;
            Shot(cam, "three_suspects", p0, c + Vector3.up * 1.0f, 50f);
        });

        // 3. evidence: two close angles each, then the examine view (close-up + card) as the player sees it
        foreach (var it in em.items.OrderBy(i => i.id))
        {
            var item = it;
            foreach (float yaw in new[] { 30f, -60f })
                plan.Add(() =>
                {
                    Bounds b = BoundsOf(item.Model); float s = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    float dist = Mathf.Max(0.4f, s * 1.1f);
                    Vector3 dir = Quaternion.Euler(0, yaw, 0) * Flat(p0 - b.center);
                    Shot(cam, $"{item.id}_close_{(yaw > 0 ? "a" : "b")}", b.center + dir * dist + Vector3.up * dist * 0.7f, b.center, 38f);
                });
            plan.Add(() =>
            {
                // the close-up floats at eye height in front of the flat view direction, so look nearly level, as a player does
                Vector3 c = item.Center; Vector3 eye = c + Flat(p0 - c) * 1.1f; eye.y = 1.6f;
                Vector3 look = eye + Flat(c - eye) + Vector3.down * 0.3f;
                cam.fieldOfView = 60f; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                SetCloseUp(em, item);   // snaps the turning model and its card in front of this camera pose
                Shot(cam, item.id + "_examine_view", eye, look, 60f);
                SetCloseUp(em, null);
            });
        }

        // 4. the bench and the tree spot
        plan.Add(() =>
        {
            var bench = GameObject.Find("Stone bench (evidence from the rooms)");
            if (!bench) return;
            Vector3 c = bench.transform.position + Vector3.up * 0.45f;
            Shot(cam, "bench_detail", c + (Quaternion.Euler(0, 35, 0) * bench.transform.forward) * 1.3f + Vector3.up * 0.55f, c, 45f);
        });
        // lantern v3: the lantern where it lies, half under the fallen trunk, from a crouch and from standing height
        plan.Add(() =>
        {
            var l = em.items.FirstOrDefault(i => i.id == "lantern"); if (!l) return;
            Vector3 c = l.Center;
            Shot(cam, "lantern_by_trunk", c + (Quaternion.Euler(0, -35, 0) * Flat(p0 - c)) * 1.0f + Vector3.up * 0.5f, c, 50f);
        });
        plan.Add(() =>
        {
            var l = em.items.FirstOrDefault(i => i.id == "lantern"); if (!l) return;
            Vector3 c = l.Center; Vector3 eye = c + Flat(p0 - c) * 1.6f; eye.y = 1.6f;
            Shot(cam, "lantern_by_trunk_standing", eye, c, 55f);
        });
        plan.Add(() =>
        {
            var g = em.items.Where(i => i.id == "lantern" || i.id == "rake").ToArray(); if (g.Length == 0) return;
            Vector3 spot = g.Aggregate(Vector3.zero, (a, i) => a + i.Center) / g.Length;
            Shot(cam, "tree_spot_detail", spot + Flat(p0 - spot) * 1.4f + Vector3.up * 1.1f, spot, 50f);
        });

        // 5. garden details: anything whose name says what it is
        foreach (var (key, label, fov) in new[] { ("willow", "willow", 50f), ("rock", "rockery", 45f), ("pavilion", "pavilion", 55f), ("bridge", "bridge", 50f), ("lotus", "lotus", 40f), ("lantern post", "lamp", 40f), ("tree", "ginseng_tree", 60f) })
            plan.Add(() =>
            {
                var t = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .Where(x => x.name.ToLowerInvariant().Contains(key) && !x.GetComponentInParent<EvidenceItem>() && x.GetComponentInChildren<Renderer>())
                    .OrderByDescending(x => BoundsOf(x).size.magnitude).FirstOrDefault();
                if (!t) { Debug.Log($"[DetailPhotos] nothing named *{key}*"); return; }
                Bounds b = BoundsOf(t); float s = Mathf.Clamp(b.size.magnitude, 0.6f, 12f);
                Vector3 dir = Quaternion.Euler(0, 25, 0) * Flat(p0 - b.center);
                Vector3 eye = b.center + dir * s * 0.9f; eye.y = Mathf.Max(1.5f, b.center.y + s * 0.15f);
                Shot(cam, label + "_detail", eye, b.center, fov);
            });
        plan.Add(() => Shot(cam, "pond_from_bank", new Vector3(0.1f, 1.6f, -4.3f), new Vector3(3.6f, 0.6f, -7.6f), 50f));
        plan.Add(() => Shot(cam, "start_view", p0, p0 + r0 * Vector3.forward, 70f));
    }

    // ---- evidence only: what lies where, and does anything look wrong
    static void EvidencePlan(Camera cam, EvidenceManager em)
    {
        var bench = GameObject.Find("Stone bench (evidence from the rooms)");
        var treeT = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.gameObject.activeInHierarchy && (t.name == "ginseng_tree felled" || t.name == "fallen_tree")).FirstOrDefault();
        var pitT = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.gameObject.activeInHierarchy && (t.name == "ginseng_tree pit" || t.name == "tree_pit")).FirstOrDefault();
        var corridor = GameObject.Find("Corridor body");
        var loco = Object.FindAnyObjectByType<PlayerLocomotion>();
        plan.Add(() =>
        {
            // checks: floating / sunk, inside a blocker (cannot walk up to it), overlapping the fallen tree
            Bounds tb = treeT ? BoundsOf(treeT) : default;
            foreach (var it in em.items.OrderBy(i => i.id))
            {
                Bounds b = BoundsOf(it.Model);
                Vector3 down = b.center; float ground = 0f;
                foreach (var h in Physics.RaycastAll(new Vector3(b.center.x, b.min.y + 0.02f, b.center.z), Vector3.down, 3f)) if (!h.transform.IsChildOf(it.transform)) { ground = Mathf.Max(ground, h.point.y); }
                string under = bench && b.min.y > 0.5f ? $"bench top region (bench at {bench.transform.position:F2})" : "floor";
                string blk = "";
                if (loco) foreach (var v in loco.blockers) { float d = Vector2.Distance(new Vector2(v.x, v.z), new Vector2(b.center.x, b.center.z)); if (d < v.w) blk += $" inside blocker r{v.w:F2} at ({v.x:F2},{v.z:F2}) d{d:F2};"; }
                float nearestFree = float.MaxValue;
                if (loco) for (int a = 0; a < 16; a++) for (float r = 0.3f; r < 3f; r += 0.1f)
                {
                    Vector3 p = b.center + Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward * r; p.y = 0;
                    bool free = loco.blockers.All(v => Vector2.Distance(new Vector2(v.x, v.z), new Vector2(p.x, p.z)) >= v.w);
                    if (free) { nearestFree = Mathf.Min(nearestFree, r); break; }
                }
                bool treeOverlap = treeT && tb.Intersects(b);
                checks.AppendLine($"{it.id} \"{it.nameEn}\": centre {b.center:F2}, size {b.size:F2}, bottom y {b.min.y:F3} on {under}; renderers on {it.Model.GetComponentsInChildren<Renderer>().Count(r => r.enabled)}, active {it.gameObject.activeInHierarchy}; " +
                                  $"nearest walkable floor {(nearestFree < 99 ? nearestFree.ToString("F1") + " m" : "none within 3 m")};{(blk == "" ? " not inside a blocker" : blk)}; overlaps fallen-tree bounds {treeOverlap}");
            }
            if (bench) checks.AppendLine($"bench at {bench.transform.position:F2}, bounds {BoundsOf(bench.transform).size:F2}");
            if (treeT) checks.AppendLine($"fallen tree '{treeT.name}' bounds centre {tb.center:F2} size {tb.size:F2}");
            if (pitT) checks.AppendLine($"pit '{pitT.name}' at {pitT.position:F2}");
            if (corridor) checks.AppendLine($"corridor body bounds centre {BoundsOf(corridor.transform).center:F2}");
            checks.AppendLine($"player start {p0:F2}");
        });

        // close-ups and examine views (as DetailPhotos does)
        foreach (var it in em.items.OrderBy(i => i.id))
        {
            var item = it;
            foreach (float yaw in new[] { 30f, -60f })
                plan.Add(() =>
                {
                    Bounds b = BoundsOf(item.Model); float s = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    float dist = Mathf.Max(0.4f, s * 1.1f);
                    Vector3 dir = Quaternion.Euler(0, yaw, 0) * Flat(p0 - b.center);
                    Shot(cam, $"{item.id}_close_{(yaw > 0 ? "a" : "b")}", b.center + dir * dist + Vector3.up * dist * 0.7f, b.center, 38f);
                });
            plan.Add(() =>
            {
                Vector3 c = item.Center; Vector3 eye = c + Flat(p0 - c) * 1.1f; eye.y = 1.6f;
                Vector3 look = eye + Flat(c - eye) + Vector3.down * 0.3f;
                cam.fieldOfView = 60f; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                SetCloseUp(em, item);
                Shot(cam, item.id + "_examine_view", eye, look, 60f);
                SetCloseUp(em, null);
            });
        }
        plan.Add(() =>
        {
            if (!bench) return;
            Vector3 c = bench.transform.position + Vector3.up * 0.45f;
            Shot(cam, "bench_detail", c + (Quaternion.Euler(0, 35, 0) * bench.transform.forward) * 1.3f + Vector3.up * 0.55f, c, 45f);
        });
        // lantern v3: the lantern where it lies, half under the fallen trunk, from a crouch and from standing height
        plan.Add(() =>
        {
            var l = em.items.FirstOrDefault(i => i.id == "lantern"); if (!l) return;
            Vector3 c = l.Center;
            Shot(cam, "lantern_by_trunk", c + (Quaternion.Euler(0, -35, 0) * Flat(p0 - c)) * 1.0f + Vector3.up * 0.5f, c, 50f);
        });
        plan.Add(() =>
        {
            var l = em.items.FirstOrDefault(i => i.id == "lantern"); if (!l) return;
            Vector3 c = l.Center; Vector3 eye = c + Flat(p0 - c) * 1.6f; eye.y = 1.6f;
            Shot(cam, "lantern_by_trunk_standing", eye, c, 55f);
        });
        plan.Add(() =>
        {
            var g = em.items.Where(i => i.id == "lantern" || i.id == "rake").ToArray(); if (g.Length == 0) return;
            Vector3 spot = g.Aggregate(Vector3.zero, (a, i) => a + i.Center) / g.Length;
            Shot(cam, "tree_spot_detail", spot + Flat(p0 - spot) * 1.4f + Vector3.up * 1.1f, spot, 50f);
        });

        // two high overviews over everything (items, bench, tree, pit), with label points written to labels.json
        System.Action<string, float, float, float> Overview = (name, yawDeg, height, back) =>
        {
            var pts = em.items.Select(i => i.Center).ToList();
            if (bench) pts.Add(bench.transform.position);
            if (treeT) pts.Add(BoundsOf(treeT).center);
            Vector3 c = pts.Aggregate(Vector3.zero, (a, p) => a + p) / pts.Count; c.y = 0.3f;
            float span = pts.Max(p => Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(c.x, 0, c.z)));
            Vector3 dir = Quaternion.Euler(0, yawDeg, 0) * Flat(p0 - c);
            Vector3 eye = c + dir * (span * back + 2f) + Vector3.up * (span * height + 3f);
            Shot(cam, name, eye, c, 55f);
            var sb = new System.Text.StringBuilder();
            void Mark(string label, Vector3 w)
            {
                Vector3 sp = cam.WorldToViewportPoint(w);
                if (sp.z > 0) sb.Append($"{{\"label\":\"{label}\",\"x\":{sp.x * 1920f:F0},\"y\":{(1f - sp.y) * 1080f:F0}}},");
            }
            cam.fieldOfView = 55f; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(c - eye));
            foreach (var i in em.items) Mark(i.nameEn, i.Center);
            if (bench) Mark("stone bench", bench.transform.position + Vector3.up * 0.75f);
            if (treeT) Mark("fallen ginseng tree", BoundsOf(treeT).center);
            if (pitT) Mark("pit", pitT.position);
            if (corridor) { var cb = BoundsOf(corridor.transform); Mark("corridor", cb.center); }
            Mark("player start", new Vector3(p0.x, 0, p0.z));
            labels.Append($"{{\"file\":\"{shotNo:00}_{name}.jpg\",\"marks\":[{sb.ToString().TrimEnd(',')}]}},\n");
        };
        plan.Add(() => Overview("overview_high_a", 0f, 0.9f, 0.7f));
        plan.Add(() => Overview("overview_high_b", 70f, 1.3f, 0.35f));
    }
}
