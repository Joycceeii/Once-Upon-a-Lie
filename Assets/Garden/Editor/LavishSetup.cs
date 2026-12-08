// Look pass 5 (2026-12-07, Duwen approved the "lavish scenery" plan): light and atmosphere over the courtyard.
//  - the ginseng tree's fruit glow gold (Garden/GlowCard, HDR; Bloom in the post volume turns it into a halo)
//  - golden sun shafts onto the tree and a few through the court (Garden/SoftFX axis billboards: keep their slant, never edge-on)
//  - spirit motes rising from the canopy, peach petals drifting down, a low mist band over the pond
// VR budget (Quest default): ~170 particles at most, 8 soft cards, all unlit; everything fades out near the eye.
// Called by GardenSetup.BuildContent after the lights. Scene-art only: nothing here is used by gameplay.
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class LavishSetup
{
    const string Dir = "Assets/Garden/Lavish";
    static readonly Vector3 Ginseng = new Vector3(-2.4f, 0, -3.4f), Peach = new Vector3(-4.5f, 0, 3.6f), Pond = new Vector3(3.65f, 0, -6.75f);

    public static void Add(Light sun, StringBuilder log)
    {
        var root = new GameObject("Lavish FX (look pass 5)");

        // ---- ginseng tree: glowing fruit
        var felled = GameObject.Find("ginseng_tree felled");   // look pass 9: the tree lies on the ground (Props3DSetup)
        var card = felled ? null : GameObject.Find("ginseng_tree card A");
        Vector3 glowAt = Ginseng + Vector3.up * 4.2f, auraAt = Ginseng + new Vector3(0, 0.35f, 0);
        if (felled)
        {
            FallenFruit(root, felled, log);
            glowAt = Props3DSetup.CanopyCentre + Vector3.up * 1.2f; auraAt = Props3DSetup.CanopyCentre + Vector3.up * 0.3f;
        }
        else if (card)
        {
            var r = card.GetComponent<MeshRenderer>(); var old = r.sharedMaterial;
            var m = Mat("Garden_GinsengGlow", "Garden/GlowCard");
            m.SetTexture("_BaseMap", old.GetTexture("_BaseMap"));
            m.SetTexture("_GlowMask", Tex("Assets/Garden/Generated/jm_ginseng_tree_glow.png", false, TextureWrapMode.Clamp));
            m.SetColor("_GlowColor", new Color(3.4f, 2.5f, 1.1f)); m.SetFloat("_Pulse", 0.3f); m.SetFloat("_PulseSpeed", 1.1f);
            m.SetFloat("_Cutoff", 0.45f); EditorUtility.SetDirty(m);
            r.sharedMaterial = m;
            FruitHalos(card, moteMat());
        }
        else log.AppendLine("lavish: ERROR? ginseng card not found (glow skipped)");

        // ---- light shafts. Not the real sun's direction (it is behind the player at spawn, so true shafts would point at the
        // eye): painted-style rays slanting in from behind the hall roof, toward the player, as in the key art.
        Vector3 src = new Vector3(-0.5f, 1.0f, 0.55f).normalized;
        var shaftTex = Tex($"{Dir}/shaft.png", true, TextureWrapMode.Clamp);
        var gold = SoftMat("Garden_FX_ShaftGold", shaftTex, new Color(1f, 0.8f, 0.45f) * 0.6f, 0, true, new Vector2(1.2f, 3.5f));
        var warm = SoftMat("Garden_FX_ShaftWarm", shaftTex, new Color(1f, 0.84f, 0.6f) * 0.4f, 0, true, new Vector2(1.2f, 3.5f));
        gold.SetFloat("_Shimmer", 0.35f); warm.SetFloat("_Shimmer", 0.25f);
        Vector3 shaftAt = felled ? Props3DSetup.CanopyCentre - Props3DSetup.FallDir * 1.2f : Ginseng;   // look pass 9: onto the fallen crown
        Shaft(root, "Light shaft (ginseng) A", shaftAt + new Vector3(0.3f, 1.2f, 0.2f), src, 10f, 2.6f, gold);
        Shaft(root, "Light shaft (ginseng) B", shaftAt + new Vector3(1.0f, 0.4f, 1.0f), src, 9f, 1.3f, gold);
        var spots = new[] { new Vector3(-6.0f, 0, 0.9f), new Vector3(-5.6f, 0, -6.2f), new Vector3(-3.6f, 0, 1.6f), new Vector3(-0.6f, 0, -0.4f), new Vector3(1.6f, 0, 2.6f) };
        for (int i = 0; i < spots.Length; i++) Shaft(root, $"Light shaft (court) {i + 1}", spots[i], src, 9f, 0.75f + 0.3f * (i % 2), warm);
        // golden mist curling round the foot of the ginseng tree
        var aura = SoftMat("Garden_FX_TreeAura", Tex($"{Dir}/mist.png", true, TextureWrapMode.Repeat), new Color(1.3f, 1.05f, 0.6f, 0.5f), 0.3f, true, new Vector2(1.0f, 3f));
        aura.SetVector("_Scroll", new Vector4(0.02f, 0, 0, 0));
        Card(root, "Ginseng aura", auraAt, Vector3.up, 3.4f, 0.8f, aura);

        // ---- pond mist: two long low bands, slowly drifting
        var mist = SoftMat("Garden_FX_PondMist", Tex($"{Dir}/mist.png", true, TextureWrapMode.Repeat), new Color(1f, 0.95f, 0.88f, 0.22f), 0.5f, true, new Vector2(1.5f, 4f));   // look pass 6: thinner and lower (it washed out the bridges)
        mist.SetVector("_Scroll", new Vector4(0.012f, 0, 0, 0));
        Card(root, "Pond mist A", Pond + new Vector3(-0.4f, 0.24f, 0.6f), Vector3.up, 4.6f, 0.5f, mist);
        Card(root, "Pond mist B", Pond + new Vector3(0.5f, 0.2f, -0.7f), Vector3.up, 3.8f, 0.42f, mist);

        // ---- spirit motes rising out of the canopy (additive, HDR so Bloom catches them)
        var moteM = SoftMat("Garden_FX_Mote", Tex($"{Dir}/mote.png", true, TextureWrapMode.Clamp), new Color(2.6f, 2.0f, 1.0f), 0, false, new Vector2(0.3f, 1.2f));
        {
            var ps = Particles(root, "Spirit motes (ginseng)", glowAt, moteM, 60, 7f, 6f, 9f, new Vector2(0.05f, 0.1f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = felled ? 1.6f : 2.4f;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f); v.y = new ParticleSystem.MinMaxCurve(0.08f, 0.22f); v.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            var n = ps.noise; n.enabled = true; n.strength = 0.12f; n.frequency = 0.4f; n.scrollSpeed = 0.15f;
            Fade(ps, 0.15f, 0.8f, 1f);
        }
        // ---- peach petals drifting down from the peach tree, carried east by a breeze
        var petalM = SoftMat("Garden_FX_Petal", Tex($"{Dir}/petal.png", true, TextureWrapMode.Clamp), new Color(1f, 0.93f, 0.95f), 1, false, new Vector2(0.25f, 0.8f));
        {
            var ps = Particles(root, "Peach petals", Peach + new Vector3(0.6f, 4.6f, 0), petalM, 120, 8.5f, 13f, 15f, new Vector2(0.06f, 0.095f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(4.2f, 1.2f, 4.2f);
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(0.08f, 0.22f); v.y = new ParticleSystem.MinMaxCurve(-0.42f, -0.28f); v.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.06f);
            var n = ps.noise; n.enabled = true; n.strength = 0.35f; n.frequency = 0.6f; n.scrollSpeed = 0.3f;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            var main = ps.main; main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var col = ps.collision; col.enabled = false;
            Fade(ps, 0.05f, 0.9f, 1f);
        }
        Lanterns(root, log);
        Banners(root, log);
        PondLife(root, log);
        Fireflies(root, log);
        log.AppendLine("lavish: glow fruit, 7 light shafts, tree aura, 2 mist bands, 60 motes, 120 petals");
    }

    // one mesh of soft additive halos just in front of the card (child: turns with its YBillboard), one per glowing fruit
    // (ArtSource/jiangnan/lavish_textures.py -> fruit_halos.json: uv centre, radius in u). HDR, so Bloom picks them up too.
    static Material moteMat() => SoftMat("Garden_FX_FruitHalo", Tex($"{Dir}/mote.png", true, TextureWrapMode.Clamp), new Color(1.2f, 0.9f, 0.42f), 0, false, new Vector2(0.4f, 1.5f));
    [System.Serializable] class Halos { public float[] v; }
    static void FruitHalos(GameObject card, Material m)
    {
        var json = System.IO.File.ReadAllText($"{Dir}/fruit_halos.json").Replace("[", "").Replace("]", "");
        var f = System.Array.ConvertAll(json.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries), x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture));
        Vector3 sc = card.transform.localScale; float w = sc.x, h = sc.y;
        var verts = new System.Collections.Generic.List<Vector3>(); var uvs = new System.Collections.Generic.List<Vector2>(); var tris = new System.Collections.Generic.List<int>();
        for (int i = 0; i + 2 < f.Length; i += 3)
        {
            float u = f[i] - 0.5f, v = f[i + 1] - 0.5f, rad = f[i + 2] * w * 3.2f;   // halo radius in metres
            float hx = rad / w, hy = rad / h; int b = verts.Count;
            verts.Add(new Vector3(u - hx, v - hy, 0)); verts.Add(new Vector3(u + hx, v - hy, 0)); verts.Add(new Vector3(u + hx, v + hy, 0)); verts.Add(new Vector3(u - hx, v + hy, 0));
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            tris.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        }
        var mesh = new Mesh { name = "Fruit halos" }; mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        var nr = new Vector3[verts.Count]; for (int i = 0; i < nr.Length; i++) nr[i] = Vector3.back; mesh.normals = nr; mesh.RecalculateBounds();
        const string mp = "Assets/Garden/Lavish/fruit_halos.asset";
        AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
        var go = new GameObject("Fruit halos"); go.transform.SetParent(card.transform, false);
        go.transform.localPosition = new Vector3(0, 0, -0.04f);   // a hair toward the viewer (the card's front faces -Z)
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    // look pass 6: hexagonal palace lanterns (ArtSource/jiangnan/build_jiangnan.py lantern, pivot = top hook) under the
    // hall eave and along the east corridor, glowing silk panels (GlowCard + lantern_glow.png) and a soft halo card each.
    static void Lanterns(GameObject root, StringBuilder log)
    {
        const string J = "Assets/Garden/Jiangnan";
        // 2026-12-07 (Duwen: the lanterns looked crude): a Seed3D carved-rosewood palace lantern with painted silk panels
        // (Props3D/palace_lantern.fbx, 1.15 m, pivot at the bottom; glow mask = the cream silk, from its albedo) when present
        const string P3 = "Assets/Garden/Props3D";
        bool ai = AssetDatabase.LoadAssetAtPath<GameObject>($"{P3}/palace_lantern.fbx") != null;
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(ai ? $"{P3}/palace_lantern.fbx" : $"{J}/lantern.fbx");
        if (!src) { log.AppendLine("lavish: no lantern.fbx"); return; }
        var m = Mat("Garden_Lantern", "Garden/GlowCard");
        m.SetTexture("_BaseMap", Tex(ai ? $"{P3}/palace_lantern_albedo.png" : $"{J}/lantern_albedo.png", true, TextureWrapMode.Clamp));
        m.SetTexture("_GlowMask", Tex(ai ? $"{P3}/palace_lantern_glow.png" : $"{J}/lantern_glow.png", false, TextureWrapMode.Clamp));
        m.SetColor("_GlowColor", ai ? new Color(1.45f, 1.12f, 0.72f) : new Color(2.1f, 1.5f, 0.85f)); m.SetFloat("_Pulse", 0.08f);   // AI lantern: keep its painting readable m.SetFloat("_PulseSpeed", 2.3f); m.SetFloat("_Cutoff", 0f);
        EditorUtility.SetDirty(m);
        var halo = SoftMat("Garden_FX_LanternHalo", Tex($"{Dir}/mote.png", true, TextureWrapMode.Clamp), new Color(1.0f, 0.62f, 0.3f) * 0.55f, 0, true, new Vector2(0.4f, 1.2f));
        const float X0 = -8.7f, X1 = 7.25f, Z0 = -10.6f, Z1 = 9.0f, HallZ = -2.8f;
        var spots = new System.Collections.Generic.List<Vector3> { new Vector3(X0 + 0.5f, 3.3f, HallZ - 1.75f), new Vector3(X0 + 0.5f, 3.3f, HallZ + 1.75f) };
        float runZ = Z1 - Z0;
        for (int i = 0; i < 6; i++) spots.Add(new Vector3(X1 - 0.5f, 3.0f, Z0 + 1.7f + i * (runZ - 3.4f) / 5f));
        int n = 0;
        foreach (var top in spots)
        {
            var go = (GameObject)Object.Instantiate(src); go.name = $"Palace lantern {++n}";
            go.transform.SetParent(root.transform, false); go.transform.position = ai ? top + Vector3.down * 1.15f : top; go.transform.rotation = Quaternion.Euler(0, 15 * n, 0);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
            var h = Quad(root, $"Palace lantern {n} halo", halo);
            h.transform.position = top + Vector3.down * 0.62f; h.transform.localScale = new Vector3(1.1f, 1.1f, 1);
        }
        log.AppendLine($"lavish: {n} palace lanterns");
    }

    // look pass 7 (Duwen): two Taoist silk banners (幡) hanging from the hall eave over the outer bays (Seedream painting,
    // ArtSource/jiangnan/gen_cards.py banner, keyed with key_bg.py). Unlit alpha-clip cards, both sides drawn.
    static void Banners(GameObject root, StringBuilder log)
    {
        var tex = Tex($"{Dir}/banner.png", true, TextureWrapMode.Clamp);
        var m = Mat("Garden_Banner", "Universal Render Pipeline/Unlit");
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(0.95f, 0.93f, 0.9f));
        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 0);
        m.renderQueue = (int)RenderQueue.AlphaTest; EditorUtility.SetDirty(m);
        const float X0 = -8.7f, HallZ = -2.8f, H = 2.5f, W = H * 608f / 2048f;
        foreach (float dz in new[] { -3.55f, 3.55f })
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = $"Hall banner {(dz < 0 ? "S" : "N")}";
            Object.DestroyImmediate(q.GetComponent<Collider>()); q.transform.SetParent(root.transform, false);
            q.transform.position = new Vector3(X0 + 0.3f, 3.35f - H / 2, HallZ + dz);
            q.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);   // front (-Z) toward the courtyard
            q.transform.localScale = new Vector3(W, H, 1);
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }
        log.AppendLine("lavish: 2 hall banners");
    }

    // look pass 8 (Duwen: "池塘的水可以有点什么不"): koi swimming among the lotus pads, peach petals floating on the water,
    // and ripple rings where a fish noses up. The water shader is opaque, so the fish are painted cards (Seedream sheet,
    // ArtSource/jiangnan/koi_slice.py) a hair above it, tinted and see-through (Garden/Koi); pads, bridges and the
    // pavilion base sit higher and hide them as they pass under. KoiSwim.cs moves them at runtime.
    static void PondLife(GameObject root, StringBuilder log)
    {
        var go = new GameObject("Pond life (koi, floating petals, ripples)"); go.transform.SetParent(root.transform, false);
        // a 2 x 12 strip, x = side, z = length (head at +z, uv.y = 1), so the vertex wave can bend the body
        var mesh = new Mesh { name = "Koi strip" };
        var v = new System.Collections.Generic.List<Vector3>(); var uv = new System.Collections.Generic.List<Vector2>(); var tr = new System.Collections.Generic.List<int>();
        const int rows = 12;
        for (int j = 0; j <= rows; j++) for (int k = 0; k <= 1; k++) { v.Add(new Vector3(k - 0.5f, 0, j / (float)rows - 0.5f)); uv.Add(new Vector2(k, j / (float)rows)); }
        for (int j = 0; j < rows; j++) { int b = j * 2; tr.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 }); }
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tr, 0);
        var nr = new Vector3[v.Count]; for (int i = 0; i < nr.Length; i++) nr[i] = Vector3.up; mesh.normals = nr;
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(1.6f, 0.2f, 1.2f));   // room for the tail swing
        const string mp = "Assets/Garden/Lavish/koi_strip.asset";
        AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);

        var fish = new Renderer[5];
        float[] len = { 0.56f, 0.5f, 0.54f, 0.46f, 0.6f };
        for (int i = 0; i < 5; i++)
        {
            var m = Mat($"Garden_Koi_{i}", "Garden/Koi");
            m.SetTexture("_BaseMap", Tex($"{Dir}/koi_{i}.png", true, TextureWrapMode.Clamp)); EditorUtility.SetDirty(m);
            var f = new GameObject($"Koi {i + 1}"); f.transform.SetParent(go.transform, false);
            f.transform.localScale = new Vector3(len[i] * 0.5f, 1, len[i]);
            f.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = f.AddComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            fish[i] = r;
        }

        // ripple rings, emitted by KoiSwim only: flat on the water, widening and fading
        var ringM = SoftMat("Garden_FX_Ripple", Tex($"{Dir}/ripple.png", true, TextureWrapMode.Clamp), new Color(0.95f, 0.93f, 0.85f) * 0.55f, 0.35f, false, new Vector2(0.3f, 1.0f));
        var ps = Particles(go, "Ripples", Pond, ringM, 24, 0, 3.2f, 3.2f, new Vector2(0.5f, 0.5f));
        { var main = ps.main; main.prewarm = false; var em = ps.emission; em.enabled = false; var sh = ps.shape; sh.enabled = false; }
        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.4f, 0, 3f), new Keyframe(1, 2.2f, 0.6f, 0)));
        Fade(ps, 0.08f, 0.35f, 1f);
        var pr = ps.GetComponent<ParticleSystemRenderer>(); pr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; pr.maxParticleSize = 5f;

        // peach petals adrift on the water (horizontal, so they lie flat), drifting slowly
        var petalM = SoftMat("Garden_FX_PetalFloat", Tex($"{Dir}/petal.png", true, TextureWrapMode.Clamp), new Color(1f, 0.93f, 0.95f), 1, false, new Vector2(0.25f, 0.8f));
        var pp = Particles(go, "Floating petals", Pond + new Vector3(0, 0.05f, 0), petalM, 48, 1.4f, 28f, 36f, new Vector2(0.06f, 0.09f));
        { var sh = pp.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 1.75f; sh.rotation = new Vector3(90, 0, 0); sh.radiusThickness = 1; }
        { var vel = pp.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
          vel.x = new ParticleSystem.MinMaxCurve(-0.012f, 0.02f); vel.y = new ParticleSystem.MinMaxCurve(0, 0); vel.z = new ParticleSystem.MinMaxCurve(-0.015f, 0.012f); }
        { var main = pp.main; main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2); }
        { var rot = pp.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f); }
        Fade(pp, 0.05f, 0.9f, 1f);
        pp.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;

        var swim = go.AddComponent<KoiSwim>();
        swim.centre = Pond; swim.radii = new Vector2(2.45f, 2.55f); swim.fish = fish; swim.ripples = ps;
        log.AppendLine("lavish: pond life: 5 koi, 48 floating petals, ripple rings");
    }

    // look pass 9: the felled tree has dropped its fruit. Painted fruit (Seedream sheet, ArtSource/jiangnan/fruit_slice.py)
    // as small glowing cards that turn to face the player: a few still in the crown, the rest scattered on the ground
    // around it, each with a soft halo (HDR, Bloom on PC; the halo alone carries the glow on Quest).
    static void FallenFruit(GameObject root, GameObject tree, StringBuilder log)
    {
        var halo = moteMat();
        var mats = new Material[6];
        for (int i = 0; i < 6; i++)
        {
            var m = Mat($"Garden_FruitGlow_{i}", "Garden/GlowCard");
            m.SetTexture("_BaseMap", Tex($"{Dir}/fruit_{i}.png", true, TextureWrapMode.Clamp));
            m.SetTexture("_GlowMask", Tex($"{Dir}/glow_full.png", false, TextureWrapMode.Clamp));   // the whole fruit glows (RGB: a grey PNG imports as Alpha8)
            m.SetColor("_GlowColor", new Color(1.5f, 1.2f, 0.7f)); m.SetFloat("_Pulse", 0.25f); m.SetFloat("_PulseSpeed", 1.1f + 0.13f * i);
            m.SetFloat("_Cutoff", 0.4f); EditorUtility.SetDirty(m); mats[i] = m;
        }
        Vector3 f = Props3DSetup.FallDir, side = Vector3.Cross(Vector3.up, f), c = Props3DSetup.CanopyCentre, r = Props3DSetup.RootBall;
        // (along the fall from the root ball, sideways, height): crown fruit first, then ground fruit
        var spots = new[] {
            c + side * 0.5f + Vector3.up * 0.85f, c - side * 0.6f + f * 0.4f + Vector3.up * 0.6f, c + f * 0.9f + Vector3.up * 0.45f,
            c + side * 1.4f + f * -0.3f, c - side * 1.3f + f * 0.2f, r + side * 1.1f + f * 0.9f, r - side * 1.0f + f * 1.3f,
            c + f * 1.7f + side * 0.6f, c - side * 0.4f - f * 0.9f };
        int n = 0;
        // 2026-12-07 (Duwen: the felled tree looked rough, and the fruit must stay): a Seed3D fruit model (a curled, sleeping
        // white baby, Props3D/ginseng_fruit.fbx) instead of the flat cards, lit from inside a little (GlowCard, mask
        // glow_soft.png ~40%) so the face and limbs still read; a smaller halo each.
        var fruit3d = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Garden/Props3D/ginseng_fruit.fbx");
        if (fruit3d)
        {
            var fm = Mat("Garden_FruitGlow_3d", "Garden/GlowCard");
            fm.SetTexture("_BaseMap", Tex("Assets/Garden/Props3D/ginseng_fruit_albedo.png", true, TextureWrapMode.Clamp));
            fm.SetTexture("_GlowMask", Tex("Assets/Garden/Props3D/glow_soft.png", false, TextureWrapMode.Clamp));
            fm.SetColor("_GlowColor", new Color(1.2f, 1.08f, 0.85f)); fm.SetFloat("_Pulse", 0.3f); fm.SetFloat("_PulseSpeed", 1.2f);
            fm.SetFloat("_Cutoff", 0f); EditorUtility.SetDirty(fm);
            var rnd = new System.Random(11);
            foreach (var p in spots)
            {
                bool hanging = p.y > 0.3f; float k = hanging ? 1.25f : 1.15f;   // model is 0.26 m tall: ~0.3 m fruit
                var go = (GameObject)Object.Instantiate(fruit3d); go.name = $"Fallen fruit {++n}";
                go.transform.SetParent(root.transform, false); go.transform.localScale = Vector3.one * k;
                float yaw = (float)rnd.NextDouble() * 360f;
                // on the ground it lies on its side; in the crown it hangs upright
                go.transform.rotation = hanging ? Quaternion.Euler(0, yaw, 0) : Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, 78f);
                go.transform.position = hanging ? p : new Vector3(p.x, 0.10f, p.z);
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>()) { mr.sharedMaterial = fm; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }
                var h = Quad(root, $"Fallen fruit {n} halo", halo);
                h.transform.position = go.transform.position + Vector3.up * 0.12f; h.transform.localScale = new Vector3(0.45f, 0.45f, 1);
                h.AddComponent<YBillboard>();
            }
            log.AppendLine($"lavish: felled tree, {n} glowing 3D fruit");
            return;
        }
        foreach (var p in spots)
        {
            float s = p.y > 0.3f ? 0.34f : 0.3f; Vector3 at = new Vector3(p.x, Mathf.Max(p.y, s * 0.42f), p.z);   // big enough to read as fruit from the path
            var q = Quad(root, $"Fallen fruit {++n}", mats[n % 6]);
            q.transform.position = at; q.transform.localScale = new Vector3(s, s, 1);
            q.AddComponent<YBillboard>();
            var h = Quad(root, $"Fallen fruit {n} halo", halo);
            h.transform.position = at + Vector3.up * 0.02f; h.transform.localScale = new Vector3(s * 2.3f, s * 2.3f, 1);
            h.AddComponent<YBillboard>();
        }
        log.AppendLine($"lavish: felled tree, {n} glowing fruit");
    }

    // look pass 9: fireflies at dusk round the pond, the willow and the bamboo (blinking yellow-green points, additive)
    static void Fireflies(GameObject root, StringBuilder log)
    {
        var m = SoftMat("Garden_FX_Firefly", Tex($"{Dir}/mote.png", true, TextureWrapMode.Clamp), new Color(2.2f, 2.4f, 0.9f), 0, false, new Vector2(0.3f, 1.0f));
        var spots = new[] { (Pond + new Vector3(-0.4f, 0.9f, 0.6f), 2.6f, 28), (new Vector3(1.3f, 1.4f, -9.2f), 1.4f, 10), (new Vector3(-7.4f, 1.2f, 7.6f), 1.5f, 10), (new Vector3(5.9f, 1.2f, 7.8f), 1.5f, 10) };
        int i = 0, total = 0;
        foreach (var (at, rad, max) in spots)
        {
            var ps = Particles(root, $"Fireflies {++i}", at, m, max, max / 6f, 4f, 7f, new Vector2(0.035f, 0.06f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = rad; sh.scale = new Vector3(1, 0.35f, 1);
            var n = ps.noise; n.enabled = true; n.strength = 0.25f; n.frequency = 0.5f; n.scrollSpeed = 0.2f;
            var col = ps.colorOverLifetime; col.enabled = true; var g = new Gradient();   // two slow blinks per life
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0.1f, 0.35f), new GradientAlphaKey(0.05f, 0.5f), new GradientAlphaKey(1, 0.65f), new GradientAlphaKey(0, 0.9f), new GradientAlphaKey(0, 1) });
            col.color = g; total += max;
        }
        log.AppendLine($"lavish: fireflies, {total} at most");
    }

    static void Shaft(GameObject root, string name, Vector3 foot, Vector3 toSun, float len, float width, Material m)
    {
        // axis billboard: local Y (scaled to len) points to the sun, the foot of the shaft sits on 'foot'
        var q = Quad(root, name, m);
        q.transform.position = foot + toSun * (len * 0.5f);
        q.transform.rotation = Quaternion.FromToRotation(Vector3.up, toSun);
        q.transform.localScale = new Vector3(width, len, 1);
    }
    static void Card(GameObject root, string name, Vector3 centre, Vector3 axis, float w, float h, Material m)
    {
        var q = Quad(root, name, m);
        q.transform.position = centre; q.transform.rotation = Quaternion.FromToRotation(Vector3.up, axis);
        q.transform.localScale = new Vector3(w, h, 1);
    }
    static GameObject Quad(GameObject root, string name, Material m)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = name;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(root.transform, false);
        var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.allowOcclusionWhenDynamic = false;
        r.localBounds = new Bounds(Vector3.zero, Vector3.one);   // the vertex shader turns it about its Y axis: give the culling box depth
        return q;
    }

    static ParticleSystem Particles(GameObject root, string name, Vector3 at, Material m, int max, float rate, float lifeMin, float lifeMax, Vector2 size)
    {
        var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.position = at;
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main; main.loop = true; main.prewarm = true; main.maxParticles = max;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = Color.white;
        var em = ps.emission; em.rateOverTime = rate;
        var pr = go.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = m; pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false; pr.minParticleSize = 0; pr.maxParticleSize = 0.5f;
        ps.Play();
        return ps;
    }
    static void Fade(ParticleSystem ps, float inT, float outT, float peak)
    {
        var col = ps.colorOverLifetime; col.enabled = true; var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(peak, inT), new GradientAlphaKey(peak, outT), new GradientAlphaKey(0, 1) });
        col.color = g;
    }

    static Material Mat(string name, string shader)
    {
        string p = $"{Dir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, p); }
        m.shader = Shader.Find(shader); return m;
    }
    static Material SoftMat(string name, Texture2D tex, Color c, float opacity, bool axis, Vector2 nearFade)
    {
        var m = Mat(name, "Garden/SoftFX");
        m.SetTexture("_BaseMap", tex); m.SetColor("_Color", c); m.SetFloat("_Opacity", opacity);
        m.SetFloat("_AxisBillboard", axis ? 1 : 0); m.SetVector("_NearFade", new Vector4(nearFade.x, nearFade.y, 0, 0));
        m.SetVector("_Scroll", Vector4.zero); m.SetFloat("_Shimmer", 0);
        m.renderQueue = (int)RenderQueue.Transparent; EditorUtility.SetDirty(m); return m;
    }
    static Texture2D Tex(string path, bool alpha, TextureWrapMode wrap)
    {
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti)
        {
            ti.sRGBTexture = alpha; ti.alphaIsTransparency = alpha; ti.wrapMode = wrap; ti.mipmapEnabled = true;
            if (!alpha) ti.alphaSource = TextureImporterAlphaSource.None;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
