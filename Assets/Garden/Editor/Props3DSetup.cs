// Look pass 9 (2026-12-07, Duwen "123456都做吧"): AI-generated 3D models for the courtyard props and the felled ginseng tree.
// Models: ArtSource/jiangnan/gen_props3d.py (Seedream reference -> Seed3D) -> props3d_to_fbx.py (Blender clean-up, 6-16k tris)
// -> Assets/Garden/Props3D/<id>.fbx + <id>_albedo.png. All drawn with Garden/PainterlyLit like the other garden models.
//  - GardenSetup.Card asks ForCard() first: stone lanterns, stone lions, incense burner, bonsai, stone table set.
//  - GardenSetup replaces the standing ginseng-tree card with FelledTree(): the story has Wukong push the tree over, so
//    it lies on the ground away from the player, roots torn up over a pit at the old trunk position (-2.4, -3.4).
//    The evidence (EvidenceSetup: crushed lantern, rake) stays where it was, 0.7 m from the old trunk toward the player,
//    which is now the near rim of the pit "among the roots".
// Walking: EvidenceSetup builds the PlayerLocomotion blockers from object names. The root ball keeps the old card's
// name ("ginseng_tree card A", 0.45 m blocker at its position); the trunk adds a chain of hidden "deco fallen trunk n"
// boxes, whose renderer bounds EvidenceSetup turns into blocker circles like any other floor decoration.
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class Props3DSetup
{
    const string Dir = "Assets/Garden/Props3D";
    public static bool Off => System.Environment.GetEnvironmentVariable("PROPS3D_OFF") == "1";   // old look, for before/after shots

    // Card key (GardenSetup decorations) -> model id, and a turn about Y so the model's front faces the player
    static readonly System.Collections.Generic.Dictionary<string, string> CardModel = new()
    {
        { "stone_lantern_a", "stone_lantern" }, { "stone_lantern_c", "stone_lantern" }, { "stone_lion", "stone_lion" },
        { "incense_burner", "incense_burner" }, { "bonsai_blue", "bonsai_pine" }, { "bonsai_celadon", "bonsai_maple" },
        { "bonsai_pair_low", "bonsai_maple" }, { "table_set", "stone_table" }, { "lantern_red", "red_lantern" }, { "shelf", "curio_shelf" }, { "bamboo", "bamboo" },
    };
    const float FrontYaw = 180f;   // Seed3D front (the reference picture's view) after props3d_to_fbx.py's export

    public static bool Has(string id) => !Off && System.IO.File.Exists($"{Dir}/{id}.fbx");

    public static GameObject ForCard(GameObject root, string key, Vector3 at, Vector3 toCam, bool mirror, Vector3? facing, float lift = 0f)
    {
        if (!CardModel.TryGetValue(key, out var id) || !Has(id)) return null;
        Vector3 front = facing ?? toCam;
        if (lift > 0f)   // a hanging piece (the gate lanterns): the card's lift is the height of its bottom
            at += Vector3.up * lift;
        var go = Place(root, id, $"deco3d {key}", at, Quaternion.LookRotation(front, Vector3.up) * Quaternion.Euler(0, FrontYaw, 0), false);
        if (go && mirror) { var s = go.transform.localScale; s.x = -s.x; go.transform.localScale = s; }
        return go;
    }

    public static GameObject Place(GameObject root, string id, string name, Vector3 at, Quaternion rot, bool castShadow)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{id}.fbx");
        if (!src) return null;
        var m = Mat(id);   // first: a texture reimport after instancing would reset the instance's overrides
        var go = (GameObject)Object.Instantiate(src); go.name = name;
        go.transform.SetParent(root.transform, false); go.transform.SetPositionAndRotation(at, rot);
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = m; r.receiveShadows = true;
            r.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
        return go;
    }

    static Material Mat(string id)
    {
        string tp = $"{Dir}/{id}_albedo.png";
        var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
        if (ti && (ti.maxTextureSize != 1024 || ti.textureCompression != TextureImporterCompression.CompressedHQ || !ti.sRGBTexture))
        { ti.sRGBTexture = true; ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport(); }
        string mp = $"{Dir}/Props3D_{id}.mat";
        var sh = Shader.Find("Garden/PainterlyLit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); }
        m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
        // the evidence props' values (EvidenceSetup.PainterlySettings, garden variant): neutral lit colour, little sun gold
        m.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.95f)); m.SetColor("_LitColor", new Color(0.97f, 0.97f, 1.0f));
        m.SetColor("_ShadeColor", new Color(0.62f, 0.63f, 0.74f)); m.SetFloat("_SunTint", 0.1f); m.SetFloat("_Wrap", 0.35f);
        m.SetFloat("_Soft", 0.45f); m.SetFloat("_Brush", 0.06f); m.SetFloat("_Cull", id.StartsWith("fallen_tree") ? 0f : 2f); m.SetFloat("_Cutoff", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---- the felled ginseng tree ---------------------------------------------------------------------------------
    // The model lies along its local X. Which end is the crown is measured from the model itself (CrownSign: where the
    // green-textured vertices are), so the FBX axis conversion cannot put the root ball at the wrong end.
    public static Vector3 FallDir, CanopyCentre, RootBall;   // for LavishSetup (fruit, motes, aura)
    // 2026-12-07 (Duwen: the felled tree looked rough): the second Seed3D tree, a solid soil root ball and 60k tris, when present
    public static string TreeId => System.Environment.GetEnvironmentVariable("PROPS3D_TREE") is string e && e.Length > 0 && Has(e) ? e : Has("fallen_tree3") ? "fallen_tree3" : Has("fallen_tree2_b") ? "fallen_tree2_b" : "fallen_tree";

    public static bool FelledTree(GameObject root, Vector3 trunk, Vector3 camPos, System.Text.StringBuilder log)
    {
        if (!Has(TreeId)) return false;
        Vector3 away = trunk - camPos; away.y = 0; away.Normalize();
        // falls across the player's view (to the north-west), so from the start position the whole length shows: root ball,
        // trunk and crown with its fruit. Falling straight away showed only the root plate, end-on, like a wheel.
        // The stone table set that stood on this line now stands under the peach tree (GardenSetup).
        FallDir = Quaternion.Euler(0, 90, 0) * away;
        // the crater: Seed3D (tree_pit2, 即梦 reference) when present; the code-built mound only as a fallback
        // 2026-12-08 (Duwen: "坑是浮着的 不是很精美" - it sat on the paving like a thick dish): the pit sinks 0.15 m so its
        // flat outer apron (0.16-0.17 m in the model) ends flush with the paving and its torn rim stands ~0.1 m proud; the
        // paving gets a hole (UnlitShadowReceiver _HOLE) inside the rim, so the crater floor shows 0.15 m below the floor.
        const float PitSink = 0.15f;
        Vector3 pitAt = trunk + away * 0.35f;
        var pit = Has("tree_pit2") ? Place(root, "tree_pit2", "ginseng_tree pit", pitAt + Vector3.down * PitSink, Quaternion.LookRotation(away, Vector3.up), false)
                                   : Mound(root, "ginseng_tree pit", pitAt);
        // the paving the roots tore up round the pit's edge (Seed3D heaved_slabs_b, 即梦 reference), on the player's side and
        // the far side, not along the fallen trunk; no walk blockers of their own (the pit already blocks)
        if (Has("heaved_slabs_b"))
        {
            var spots = new[] { (Quaternion.Euler(0, 35, 0) * -away, 1.05f, 0.95f), (Quaternion.Euler(0, -50, 0) * -away, 1.0f, 0.85f), (-FallDir, 1.1f, 1.0f) };
            int ns = 0;
            foreach (var (dir, rr, sc) in spots)
            {
                var g = Place(root, "heaved_slabs_b", $"ginseng_tree pit slabs {++ns}", pitAt + dir * rr + Vector3.down * 0.02f, Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(0, 15 * ns, 0), false);
                if (g) g.transform.localScale = Vector3.one * sc * 0.8f;
            }
        }
        var pave = AssetDatabase.LoadAssetAtPath<Material>("Assets/Garden/Garden_Paving.mat");
        if (pave)
        {
            bool hole = Has("tree_pit2") && pit;
            if (hole)
            {
                const float Side = 2.6f;
                pave.SetVector("_Hole", new Vector4(pitAt.x, pitAt.z, Side, 0f));
                pave.SetTexture("_HoleTex", HoleMask(pit, pitAt, Side, log, out var rimLine));   // from the untouched model
                FlattenApron(pit, pitAt, rimLine, log);
                pave.EnableKeyword("_HOLE");
            }
            else pave.DisableKeyword("_HOLE");
            EditorUtility.SetDirty(pave);
        }

        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{TreeId}.fbx");
        var b = MeshBounds(src);   // local bounds of the model (pivot at the bottom centre)
        const float Len = 4.4f;   // the model is 5.5 m (props3d_to_fbx.py); shorter so the crown stays clear of the hall steps
        float k = Len / b.size.x, len = Len;
        // the model's +X (or -X) end is the root ball: put that end over the far half of the pit
        Vector3 rootEnd = trunk + away * 0.55f;
        float crown = CrownSign(src);
        Quaternion rot = Quaternion.LookRotation(Vector3.Cross(FallDir * crown, Vector3.up), Vector3.up);   // local crown end -> FallDir
        Vector3 centre = rootEnd + FallDir * (len * 0.5f);
        var tree = Place(root, TreeId, "ginseng_tree felled", centre, rot, true);
        if (!tree) return false;
        tree.transform.localScale = Vector3.one * k;
        BendOverLantern(tree, rootEnd, FallDir, log);

        // the root ball keeps the standing card's name: EvidenceSetup and LavishSetup look the tree up by it
        RootBall = rootEnd + FallDir * 0.35f; CanopyCentre = rootEnd + FallDir * (len * 0.7f);
        var rb = new GameObject("ginseng_tree card A"); rb.transform.SetParent(root.transform, false); rb.transform.position = RootBall;
        // trunk blockers: hidden boxes along the trunk (EvidenceSetup turns their bounds into 0.25-0.9 m circles)
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        int n = 0;
        for (float s = 0.9f; s < len * 0.95f; s += 0.75f)
        {
            float w = s < len * 0.55f ? 0.6f : 1.3f;   // trunk, then the wider crown
            var g = new GameObject($"deco fallen trunk {++n}"); g.transform.SetParent(root.transform, false);
            g.transform.position = rootEnd + FallDir * s + Vector3.up * 0.3f; g.transform.localScale = new Vector3(w, 0.6f, w);
            g.AddComponent<MeshFilter>().sharedMesh = cube;
            var r = g.AddComponent<MeshRenderer>(); r.enabled = false; r.shadowCastingMode = ShadowCastingMode.Off;
        }
        // crown blockers (2026-12-07: the player could walk into the leaves; Duwen stood inside the crown and found it eerie):
        // the ground under the whole model, in 0.6 m cells, each cell the model's vertices fall in gets a hidden 0.9 m box
        // (EvidenceSetup: a 0.45 m walk circle). Cells near the evidence lantern under the trunk stay open so it can be reached.
        var keepClear = LanternSpot;
        const float Cell = 0.6f, Clear = 0.75f;
        var occ = new System.Collections.Generic.Dictionary<Vector2Int, int>();
        foreach (var mf in tree.GetComponentsInChildren<MeshFilter>())
        {
            var vs = mf.sharedMesh.vertices; var m = mf.transform.localToWorldMatrix;
            for (int i = 0; i < vs.Length; i += 2)
            {
                var w = m.MultiplyPoint3x4(vs[i]); if (w.y > 2.2f) continue;   // only what stands in the way at body height
                var key = new Vector2Int(Mathf.FloorToInt(w.x / Cell), Mathf.FloorToInt(w.z / Cell));
                occ[key] = occ.TryGetValue(key, out var c0) ? c0 + 1 : 1;
            }
        }
        int nc = 0, skipped = 0;
        foreach (var kv in occ)
        {
            if (kv.Value < 12) continue;   // stray twigs
            var at = new Vector3((kv.Key.x + 0.5f) * Cell, 0.3f, (kv.Key.y + 0.5f) * Cell);
            if (Vector3.Distance(new Vector3(at.x, 0, at.z), keepClear) < Clear) { skipped++; continue; }
            if (Vector3.Distance(new Vector3(at.x, 0, at.z), new Vector3(RootBall.x, 0, RootBall.z)) < 0.5f) continue;   // the root-ball card has its own
            var g = new GameObject($"deco fallen crown {++nc}"); g.transform.SetParent(root.transform, false);
            g.transform.position = at; g.transform.localScale = new Vector3(0.9f, 0.6f, 0.9f);
            g.AddComponent<MeshFilter>().sharedMesh = cube;
            var r = g.AddComponent<MeshRenderer>(); r.enabled = false; r.shadowCastingMode = ShadowCastingMode.Off;
        }
        // check: open standing spots 0.3-0.5 m from the lantern, outside every hidden box's walk circle (EvidenceSetup's radius rule)
        var circles = new System.Collections.Generic.List<Vector4>();
        foreach (Transform t in root.transform)
            if (t.name.StartsWith("deco fallen ")) { var e = t.localScale * 0.5f; circles.Add(new Vector4(t.position.x, 0, t.position.z, Mathf.Clamp(Mathf.Max(e.x, e.z), 0.25f, 0.9f))); }
        int open = 0;
        for (int a = 0; a < 24; a++)
            foreach (float d in new[] { 0.3f, 0.5f })
            {
                var q = keepClear + Quaternion.Euler(0, a * 15f, 0) * Vector3.forward * d; bool free = true;
                foreach (var c in circles) if (Vector2.Distance(new Vector2(q.x, q.z), new Vector2(c.x, c.z)) < c.w + 0.15f) { free = false; break; }
                if (free) open++;
            }
        log.AppendLine($"felled tree crown: {nc} walk blockers, {skipped} cells left open by the evidence lantern; {open}/48 standing spots free 0.3-0.5 m from it");
        log.AppendLine($"felled ginseng tree: {len:F1} m along ({FallDir.x:F2}, {FallDir.z:F2}), root ball {RootBall:F2}, pit {(pit ? "yes" : "MISSING")}, {n} trunk blockers");
        return true;
    }

    // The torn-up earth round the old trunk. The Seed3D pit, decimated and flattened, broke into loose flakes with the floor
    // showing through (it read as torn paper close up), so this is a plain mound mesh instead: an irregular outline about
    // 2 m across, a low heaped rim (at most ~12 cm) and a shallow middle, with a painted soil texture (soil_pit.py) mapped
    // over the whole patch (damp dark middle, drier rim, clods, pebbles). Its edge sits 5 mm under the floor.
    static GameObject Mound(GameObject root, string name, Vector3 at)
    {
        const int Rings = 14, Segs = 64; const float R = 1.05f;
        string mp = $"{Dir}/tree_pit_mound.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
        if (!mesh) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, mp); }
        mesh.Clear();
        var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>();
        var tri = new System.Collections.Generic.List<int>();
        float Edge(float th) => R * (1f + 0.10f * Mathf.Sin(3 * th + 0.8f) + 0.06f * Mathf.Sin(5 * th + 2.3f) + 0.04f * Mathf.Sin(9 * th + 1.1f));
        float H(float t, float th)
        {
            float rim = Mathf.Exp(-Mathf.Pow((t - 0.62f) / 0.2f, 2)) * (0.10f + 0.025f * Mathf.Sin(4 * th + 0.5f));
            float mid = 0.035f * (1f - Mathf.SmoothStep(0f, 0.5f, t));
            float lump = 0.012f * Mathf.Sin(7 * th + t * 9f) * Mathf.Sin(t * Mathf.PI);
            return Mathf.Lerp(rim + mid + lump, -0.005f, Mathf.SmoothStep(0.85f, 1f, t));
        }
        v.Add(new Vector3(0, H(0, 0), 0)); uv.Add(new Vector2(0.5f, 0.5f));
        for (int i = 1; i <= Rings; i++)
            for (int j = 0; j < Segs; j++)
            {
                float th = j * Mathf.PI * 2 / Segs, t = (float)i / Rings, e = Edge(th), rr = t * e;
                var p = new Vector3(Mathf.Cos(th) * rr, H(t, th), Mathf.Sin(th) * rr);
                v.Add(p); uv.Add(new Vector2(0.5f + p.x / (2.4f * R), 0.5f + p.z / (2.4f * R)));
            }
        for (int j = 0; j < Segs; j++) { tri.Add(0); tri.Add(1 + (j + 1) % Segs); tri.Add(1 + j); }
        for (int i = 1; i < Rings; i++)
            for (int j = 0; j < Segs; j++)
            {
                int a = 1 + (i - 1) * Segs + j, b = 1 + (i - 1) * Segs + (j + 1) % Segs, c = a + Segs, d = b + Segs;
                tri.Add(a); tri.Add(b); tri.Add(c); tri.Add(b); tri.Add(d); tri.Add(c);
            }
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);

        string tp = $"{Dir}/soil_pit_albedo.png";
        AssetDatabase.ImportAsset(tp);
        var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
        if (ti && (ti.maxTextureSize != 1024 || ti.wrapMode != TextureWrapMode.Clamp))
        { ti.sRGBTexture = true; ti.maxTextureSize = 1024; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport(); }
        string matp = $"{Dir}/Props3D_tree_pit_mound.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(matp);
        if (!m) { m = new Material(Shader.Find("Garden/PainterlyLit")); AssetDatabase.CreateAsset(m, matp); }
        m.shader = Shader.Find("Garden/PainterlyLit");
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
        m.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.95f)); m.SetColor("_LitColor", new Color(0.97f, 0.97f, 1.0f));
        m.SetColor("_ShadeColor", new Color(0.62f, 0.63f, 0.74f)); m.SetFloat("_SunTint", 0.1f); m.SetFloat("_Wrap", 0.35f);
        m.SetFloat("_Soft", 0.45f); m.SetFloat("_Brush", 0.06f); m.SetFloat("_Cull", 2f); m.SetFloat("_Cutoff", 0f);
        EditorUtility.SetDirty(m);

        var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.position = at;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.receiveShadows = true; r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    // 2026-12-08 (Duwen, via the evidence thread): the trunk stood ~0.45 m clear of the crushed lantern under it, so it did not
    // look crushed. The AI model's trunk is bent down over the lantern: every vertex is lowered by a smooth weight along the
    // trunk (Gaussian, sigma 0.8 m, centred where the lantern lies across it), so the whole section sinks as one piece and the
    // underside lands on the lantern's top (0.16 m; the lantern is 0.18 m tall). Nothing goes below the paving. The bent
    // copy is Props3D/fallen_tree_bent.asset (rewritten each build); the evidence thread places the lantern from this mesh.
    static readonly Vector3 LanternSpot = new Vector3(-4.14f, 0, -2.19f);   // EvidenceSetup's crushed lantern, 2026-12-08
    const float LanternTop = 0.16f;
    static void BendOverLantern(GameObject tree, Vector3 rootEnd, Vector3 fall, System.Text.StringBuilder log)
    {
        var mf = tree.GetComponentInChildren<MeshFilter>(); if (!mf) return;
        var src = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix; var w2l = l2w.inverse;
        var vs = src.vertices; var wv = new Vector3[vs.Length];
        for (int i = 0; i < vs.Length; i++) wv[i] = l2w.MultiplyPoint3x4(vs[i]);
        // the trunk's underside over the lantern: lowest point above knee height... within 0.3 m of the spot
        // per 8 cm cell over the lantern's footprint (r 0.3 m): the lowest vertex above knee height; the underside is the
        // median of those cells (a single stray root strand dipping low must not set it; the first try measured one, 0.24 m)
        var cellMin = new System.Collections.Generic.Dictionary<Vector2Int, float>(); int nu = 0;
        foreach (var w in wv)
        {
            var d = new Vector2(w.x - LanternSpot.x, w.z - LanternSpot.z);
            if (w.y <= 0.2f || d.magnitude >= 0.3f) continue;
            var key = new Vector2Int(Mathf.FloorToInt(d.x / 0.08f), Mathf.FloorToInt(d.y / 0.08f)); nu++;
            cellMin[key] = cellMin.TryGetValue(key, out var y0) ? Mathf.Min(y0, w.y) : w.y;
        }
        var mins = new System.Collections.Generic.List<float>(cellMin.Values); mins.Sort();
        float under = mins.Count > 0 ? mins[mins.Count / 2] : float.MaxValue;
        if (nu == 0 || under <= LanternTop + 0.02f) { log.AppendLine($"trunk over the lantern: nothing to lower ({nu} verts, underside {under:F2})"); return; }
        float drop = under - LanternTop, along0 = Vector3.Dot(LanternSpot - rootEnd, fall);
        var outV = new Vector3[vs.Length];
        for (int i = 0; i < vs.Length; i++)
        {
            var w = wv[i]; float a = Vector3.Dot(w - rootEnd, fall) - along0;
            float wt = Mathf.Exp(-a * a / (2f * 0.8f * 0.8f));
            float floor = Vector2.Distance(new Vector2(w.x, w.z), new Vector2(LanternSpot.x, LanternSpot.z)) < 0.3f ? LanternTop - 0.04f : 0.01f;   // press into the silk a little, never swallow it
            w.y = Mathf.Max(w.y - drop * wt, Mathf.Min(w.y, floor));
            outV[i] = w2l.MultiplyPoint3x4(w);
        }
        const string mp = Dir + "/fallen_tree_bent.asset";
        var bent = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
        if (!bent) { bent = Object.Instantiate(src); AssetDatabase.CreateAsset(bent, mp); }
        else EditorUtility.CopySerialized(src, bent);
        bent.name = "fallen_tree_bent"; bent.vertices = outV; bent.RecalculateBounds(); EditorUtility.SetDirty(bent);
        mf.sharedMesh = bent;
        log.AppendLine($"trunk over the lantern: underside (median of {mins.Count} cells) {under:F2} m -> {LanternTop:F2} m (lowered {drop:F2} m, {nu} verts measured)");
    }

    // 2026-12-08 (Duwen: "压平吧"): the pit's outer apron ended 1-2 cm proud of the paving. Outside the torn rim's crest
    // (highest point in each of 96 angular bins), the earth is eased down so the outer edge ends 1 cm under the paving: the
    // soil now meets the stones in a line where it slopes through the floor. The crest, the rim and the crater are untouched.
    // The flattened copy is Props3D/tree_pit_flat.asset (rewritten each build).
    static void FlattenApron(GameObject pit, Vector3 c, float[] rimLine, System.Text.StringBuilder log)
    {
        var mf = pit.GetComponentInChildren<MeshFilter>(); if (!mf) return;
        const int Bins = 96; const float Edge = -0.022f;
        var src = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix; var w2l = l2w.inverse;
        var vs = src.vertices; var wv = new Vector3[vs.Length];
        var crestY = new float[Bins]; var crestR = new float[Bins]; var outR = new float[Bins];
        for (int a = 0; a < Bins; a++) crestY[a] = float.MinValue;
        int Bin(Vector2 d) => (Mathf.FloorToInt((Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) + 1f) * Bins)) % Bins;
        float outAll = 0f;
        for (int i = 0; i < vs.Length; i++)
        {
            var w = wv[i] = l2w.MultiplyPoint3x4(vs[i]); var d = new Vector2(w.x - c.x, w.z - c.z); int a = Bin(d); float r = d.magnitude;
            outR[a] = Mathf.Max(outR[a], r); outAll = Mathf.Max(outAll, r);
        }
        // the crest is looked for only on the inner 70% (a pebble or root lying out on the apron is not the rim)
        for (int i = 0; i < vs.Length; i++)
        {
            var w = wv[i]; var d = new Vector2(w.x - c.x, w.z - c.z); int a = Bin(d); float r = d.magnitude;
            if (r < outAll * 0.7f && w.y > crestY[a]) { crestY[a] = w.y; crestR[a] = r; }
        }
        // smooth the crest radius over neighbours so the easing does not step between bins
        var cr = new float[Bins];
        for (int a = 0; a < Bins; a++) cr[a] = (crestR[(a + Bins - 1) % Bins] + 2 * crestR[a] + crestR[(a + 1) % Bins]) / 4f;
        float before = float.MinValue, after = float.MinValue; var outV = new Vector3[vs.Length];
        for (int i = 0; i < vs.Length; i++)
        {
            var w = wv[i]; var d = new Vector2(w.x - c.x, w.z - c.z); int a = Bin(d); float r = d.magnitude;
            float r0 = Mathf.Max(cr[a] + 0.04f, rimLine[a] + 0.12f), r1 = Mathf.Max(outR[a] - 0.02f, r0 + 0.05f);
            if (r > r0)
            {
                if (r > outR[a] - 0.15f) before = Mathf.Max(before, w.y);
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r0, r1, r));
                w.y = Mathf.Lerp(w.y, Mathf.Min(w.y, Edge), t);
                if (r > outR[a] - 0.15f) after = Mathf.Max(after, w.y);
            }
            outV[i] = w2l.MultiplyPoint3x4(w);
        }
        const string mp = Dir + "/tree_pit_flat.asset";
        var flat = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
        if (!flat) { flat = Object.Instantiate(src); AssetDatabase.CreateAsset(flat, mp); }
        else EditorUtility.CopySerialized(src, flat);
        flat.name = "tree_pit_flat"; flat.vertices = outV; flat.RecalculateBounds(); EditorUtility.SetDirty(flat);
        mf.sharedMesh = flat;
        log.AppendLine($"pit apron flattened: outer 15 cm max height {before:F3} -> {after:F3} m (paving -0.012)");
    }

    // The paving's hole under the sunk pit, baked from the pit mesh itself: in 96 angular bins round the pit centre, walking
    // outward, the hole ends where the model's surface first rises above the paving (y > 0.005). Inside that line the paving
    // is clipped so the crater shows; outside it the rim and apron cover the floor edge. Saved as Props3D/tree_pit_hole.png.
    static Texture2D HoleMask(GameObject pit, Vector3 c, float side, System.Text.StringBuilder log, out float[] rimLine)
    {
        const int Bins = 96, RSteps = 60, N = 128; const float RMax = 1.2f;
        var top = new float[Bins, RSteps];
        for (int a = 0; a < Bins; a++) for (int r = 0; r < RSteps; r++) top[a, r] = float.MinValue;
        foreach (var mf in pit.GetComponentsInChildren<MeshFilter>())
        {
            var m = mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices)
            {
                var w = m.MultiplyPoint3x4(v); var d = new Vector2(w.x - c.x, w.z - c.z);
                int ri = Mathf.FloorToInt(d.magnitude / RMax * RSteps); if (ri >= RSteps) continue;
                int ai = (Mathf.FloorToInt((Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) + 1f) * Bins)) % Bins;
                top[ai, ri] = Mathf.Max(top[ai, ri], w.y);
            }
        }
        var edge = new float[Bins];
        for (int a = 0; a < Bins; a++)
        {
            edge[a] = 0.5f;
            for (int r = RSteps / 5; r < RSteps; r++) if (top[a, r] > 0.005f) { edge[a] = (r + 0.5f) / RSteps * RMax; break; }
        }
        var sm = new float[Bins];   // smooth the outline a little (bins with few vertices are noisy)
        for (int a = 0; a < Bins; a++) sm[a] = (edge[(a + Bins - 1) % Bins] + 2 * edge[a] + edge[(a + 1) % Bins]) / 4f;
        rimLine = sm;
        var tex = new Texture2D(N, N, TextureFormat.RGB24, false, true);
        var px = new Color32[N * N]; float mn = 9, mx = 0;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var d = new Vector2(((x + 0.5f) / N - 0.5f) * side, ((y + 0.5f) / N - 0.5f) * side);
                float t = (Mathf.Atan2(d.y, d.x) / (2 * Mathf.PI) + 1f) * Bins; int a0 = Mathf.FloorToInt(t) % Bins; float f = t - Mathf.Floor(t);
                float e = Mathf.Lerp(sm[a0], sm[(a0 + 1) % Bins], f) - 0.02f;   // 2 cm inside the line: no sliver under the rim
                byte b = d.magnitude < e ? (byte)255 : (byte)0; px[y * N + x] = new Color32(b, b, b, 255);
            }
        foreach (var e in sm) { mn = Mathf.Min(mn, e); mx = Mathf.Max(mx, e); }
        tex.SetPixels32(px); tex.Apply();
        string p = Dir + "/tree_pit_hole.png";
        System.IO.File.WriteAllBytes(p, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(p);
        var ti = (TextureImporter)AssetImporter.GetAtPath(p);
        ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear;
        ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
        log.AppendLine($"paving hole under the pit: rim line {mn:F2}-{mx:F2} m from the centre");
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    // +1 if the leafy crown is toward the model's local +X (prefab root space), -1 if toward -X
    static float CrownSign(GameObject src)
    {
        var mf = src.GetComponentInChildren<MeshFilter>(); var mesh = mf.sharedMesh;
        var tex = new Texture2D(2, 2); tex.LoadImage(System.IO.File.ReadAllBytes($"{Dir}/{TreeId}_albedo.png"));
        var vs = mesh.vertices; var uv = mesh.uv; double gx = 0, ox = 0; int gn = 0, on = 0;
        for (int i = 0; i < vs.Length; i += 3)
        {
            var c = tex.GetPixelBilinear(uv[i].x, uv[i].y);
            float x = src.transform.InverseTransformPoint(mf.transform.TransformPoint(vs[i])).x;
            if (c.g > c.r * 1.1f && c.g > c.b * 1.2f) { gx += x; gn++; } else { ox += x; on++; }
        }
        Object.DestroyImmediate(tex);
        return gn == 0 || on == 0 ? 1f : (gx / gn > ox / on ? 1f : -1f);
    }

    static Bounds MeshBounds(GameObject src)
    {
        var mf = src.GetComponentInChildren<MeshFilter>(); var mb = mf.sharedMesh.bounds;
        // the FBX node may carry a rotation/scale: measure in the prefab root's space
        var t = mf.transform; Bounds b = new Bounds(src.transform.InverseTransformPoint(t.TransformPoint(mb.center)), Vector3.zero);
        foreach (var sx in new[] { -1, 1 }) foreach (var sy in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
            b.Encapsulate(src.transform.InverseTransformPoint(t.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3(sx, sy, sz)))));
        return b;
    }
}
