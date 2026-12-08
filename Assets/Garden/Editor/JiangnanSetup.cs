// Jiangnan-garden pieces for the Wuzhuang courtyard (look pass 2026-12-05, Duwen: "山水楼亭, 很江南"):
// a pond with rim stones, painted water and lotus in the south-east, a hexagonal water pavilion reached by two zigzag
// bridges, a Taihu rockery in the south-west corner, a small rockery and a weeping willow on the banks.
// Models: Assets/Garden/Jiangnan/<id>.fbx + <id>_albedo.png, made by ArtSource/jiangnan/build_jiangnan.py (Blender).
// Called by GardenSetup.BuildContent; positions must match PAV_C / BRIDGES / POND_C in the Blender script.
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class JiangnanSetup
{
    const string Dir = "Assets/Garden/Jiangnan";

    public static void Add(StringBuilder log)
    {
        var root = new GameObject("Jiangnan garden");
        int tris = 0;
        // courtyard-space pieces (pivot = world origin)
        tris += Place(root, "pond", Vector3.zero, 0, 1, true, false);
        tris += Place(root, "bridge", Vector3.zero, 0, 1, true, false);
        tris += Place(root, "lotus", Vector3.zero, 0, 1, false, false);
        tris += AiLotus(root);
        tris += Place(root, "water", Vector3.zero, 0, 1, false, false, WaterMat());
        // free-standing pieces
        tris += Place(root, "pavilion", new Vector3(3.95f, 0, -7.9f), 30f, 0.78f, true, false);   // open sides face the two bridges (W, E)
        // rockeries: hand-painted Taihu stones (low-poly models read as blocky, flat cards as flat; Duwen 2026-12-07).
        // look pass 4 (Duwen: real 3D): the same paintings puffed into rounded solids with real holes
        // (ArtSource/jiangnan/inflate_prep.py + build_jiangnan.py rockery_3d / rock_s_3d), front turned to the courtyard
        // centre. Names kept as "... card": EvidenceSetup finds them by name for the walk blockers.
        tris += InflatedStone(root, "rockery", new Vector3(-6.3f, 0, -9.0f), new Vector3(0, 0, 0));
        tris += InflatedStone(root, "rock_s", new Vector3(6.4f, 0, -4.3f), new Vector3(0, 0, 0));
        // willow (the first 3D strand model read as stiff plastic, the painted card as flat; Duwen 2026-12-07)
        // look pass 4 (Duwen: real 3D): bark trunk and boughs + 150 hanging strand cards cut from a painted sheet
        // (build_jiangnan.py willow_trunk / willow_leaves); leans out over the pond. The trunk keeps the old card's name
        // ("Jiangnan willow card"): EvidenceSetup puts its walk blocker there.
        tris += Place(root, "willow_trunk", new Vector3(1.3f, 0, -9.5f), -45f, 1f, true, false);
        { var tr = root.transform.Find("Jiangnan willow_trunk"); if (tr) { tr.name = "Jiangnan willow card"; PrefabUtility.RecordPrefabInstancePropertyModifications(tr.gameObject); } }
        tris += Place(root, "willow_leaves", new Vector3(1.3f, 0, -9.5f), -45f, 1f, true, true, StrandMat());
        log.AppendLine($"jiangnan garden: pond, water, lotus, 2 bridges, water pavilion, 2 rockeries, willow; {tris} tris");
    }

    // 2026-12-07 (Duwen: every small piece is 即梦 + AI 3D): the lotus flowers and buds are Seed3D models (Props3D/lotus_flower,
    // lotus_bud, from gen_props3d.py) standing in the water at the flower spots build_jiangnan.py writes (lotus_flowers.json),
    // plus buds by a few pads (lotus_pads.json). Blender (x, y) -> Unity (x, z).
    static int AiLotus(GameObject root)
    {
        if (!Props3DSetup.Has("lotus_flower")) return 0;
        const string A = "ArtSource/jiangnan";
        float[] Nums(string f) => System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(f), @"-?\d+(\.\d+)?")
            .Cast<System.Text.RegularExpressions.Match>().Select(m => float.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var fl = Nums($"{A}/lotus_flowers.json"); var pads = Nums($"{A}/lotus_pads.json");
        int n = 0;
        var rnd = new System.Random(5);
        for (int i = 0; i + 2 < fl.Length; i += 3)
        {
            var go = Props3DSetup.Place(root, "lotus_flower", $"Lotus flower {++n}", new Vector3(fl[i], 0.0f, fl[i + 1]), Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0), false);
            if (go) go.transform.localScale = Vector3.one * (0.9f + 0.2f * (float)rnd.NextDouble());
        }
        int b = 0;
        for (int i = 0; i + 2 < pads.Length && Props3DSetup.Has("lotus_bud"); i += 3)
        {
            int k = i / 3; if (k % 4 != 1 || b >= 4) continue;   // a bud beside every fourth pad, at most four
            float r = pads[i + 2];
            var at = new Vector3(pads[i] + r * 0.9f, 0.0f, pads[i + 1] - r * 0.4f);
            var go = Props3DSetup.Place(root, "lotus_bud", $"Lotus bud {++b}", at, Quaternion.Euler(0, (float)rnd.NextDouble() * 360, 0), false);
            if (go) go.transform.localScale = Vector3.one * (0.8f + 0.25f * (float)rnd.NextDouble());
        }
        return n * 6000 + b * 5400;
    }

    static int Place(GameObject root, string id, Vector3 pos, float yaw, float scale, bool castShadow, bool twoSided, Material mat = null)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{id}.fbx");
        if (!asset) { Debug.LogWarning("jiangnan: missing " + id); return 0; }
        mat ??= ModelMat(id, twoSided);   // first: a texture reimport after instancing would reset the instance's overrides
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.name = "Jiangnan " + id;
        go.transform.SetParent(root.transform, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
        go.transform.localScale = Vector3.one * scale;
        int tris = 0;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadow ? (twoSided ? ShadowCastingMode.TwoSided : ShadowCastingMode.On) : ShadowCastingMode.Off;
            r.receiveShadows = true;
            var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) tris += mf.sharedMesh.triangles.Length / 3;
        }
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        return tris;
    }

    static Material StrandMat()
    {
        string tp = $"{Dir}/willow_strands.png";   // gen_cards.py willow_strands -> key_bg.py (8 strands, willow_strands.json)
        var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.npotScale = TextureImporterNPOTScale.None;
        ti.SaveAndReimport();
        string mp = $"{Dir}/Jiangnan_willow_strands.mat";
        var sh = Shader.Find("Garden/PainterlyLit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); }
        m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); m.SetColor("_BaseColor", new Color(1.1f, 1.1f, 1.05f));
        m.SetColor("_LitColor", new Color(1.04f, 1.0f, 0.94f)); m.SetColor("_ShadeColor", new Color(0.88f, 0.90f, 0.92f));   // thin leaves: light comes through
        m.SetFloat("_Wrap", 1f); m.SetFloat("_Soft", 0.6f); m.SetFloat("_Brush", 0f); m.SetFloat("_SunTint", 0.2f);
        m.SetFloat("_Cutoff", 0.45f); m.SetFloat("_Cull", 0f); m.renderQueue = (int)RenderQueue.AlphaTest;
        // look pass 9: the strands sway in the breeze (PainterlyLit _Wind: 12 cm at the tips, hanging from ~4.3 m)
        m.SetVector("_Wind", new Vector4(0.12f, 1.1f, 2.8f, 4.3f)); m.SetVector("_WindDir", new Vector4(0.8f, 0, 0.5f, 0));
        EditorUtility.SetDirty(m);
        return m;
    }

    static int InflatedStone(GameObject root, string key, Vector3 at, Vector3 faceFrom)
    {
        string tp = $"Assets/Garden/Generated/jm_{key}.png";
        var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.npotScale = TextureImporterNPOTScale.None;
        ti.SaveAndReimport();
        string mp = $"{Dir}/Jiangnan_{key}_3d.mat";
        var sh = Shader.Find("Garden/PainterlyLit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); }
        m.shader = sh;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp)); m.SetColor("_BaseColor", Color.white);
        // the painting already has its light and shade: only a gentle extra form shading from the real sun
        m.SetColor("_LitColor", new Color(1.04f, 1.0f, 0.96f)); m.SetColor("_ShadeColor", new Color(0.80f, 0.80f, 0.88f));
        m.SetFloat("_Wrap", 0.6f); m.SetFloat("_Soft", 0.6f); m.SetFloat("_Brush", 0.02f); m.SetFloat("_SunTint", 0.2f);
        m.SetFloat("_Cutoff", 0.45f); m.SetFloat("_Cull", 0f); m.renderQueue = (int)RenderQueue.AlphaTest;
        EditorUtility.SetDirty(m);
        Vector3 d = faceFrom - at; d.y = 0; d.Normalize();
        float yaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;   // the painting's front is the model's -Z
        int tris = Place(root, key + "_3d", at, yaw, 1f, true, true, m);
        var go = root.transform.Find("Jiangnan " + key + "_3d"); if (go) { go.name = $"Jiangnan {key} card"; PrefabUtility.RecordPrefabInstancePropertyModifications(go.gameObject); }
        return tris;
    }

    // a painted card standing on the ground at `at`, turning about Y to face the camera like the courtyard trees
    // faceFrom: where the card is seen from (fixed orientation); null = YBillboard, turns to the camera
    static void PaintedCard(GameObject root, string key, Vector3 at, float height, Vector3? faceFrom = null)
    {
        string tp = $"Assets/Garden/Generated/jm_{key}.png";   // ArtSource/jiangnan: gen_cards.py <key> -> key_bg.py
        var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
        if (!ti) { Debug.LogWarning("jiangnan: missing " + tp); return; }
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.npotScale = TextureImporterNPOTScale.None;
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
        string mp = $"{Dir}/Jiangnan_{key}_card.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, mp); }
        m.shader = Shader.Find("Universal Render Pipeline/Unlit");   // same as the other tree cards: the grade does the look
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f); m.renderQueue = (int)RenderQueue.AlphaTest;
        EditorUtility.SetDirty(m);
        float w = height * tex.width / tex.height;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = $"Jiangnan {key} card";
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(root.transform, false);
        q.transform.position = at + Vector3.up * (height / 2 - 0.03f);   // sunk a little: no gap under the ground line
        q.transform.localScale = new Vector3(w, height, 1);
        var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        if (faceFrom is Vector3 from)
        {
            Vector3 d = at - from; d.y = 0;   // Quad front faces -forward: look from the viewer to the card
            q.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }
        else q.AddComponent<YBillboard>();
    }

    static Material ModelMat(string id, bool twoSided)
    {
        string tp = $"{Dir}/{id}_albedo.png";
        var ti = AssetImporter.GetAtPath(tp) as TextureImporter;
        if (ti && (ti.maxTextureSize != 2048 || ti.textureCompression != TextureImporterCompression.CompressedHQ))
        { ti.maxTextureSize = 2048;   // look pass 3: painted texture swatches (256 px each)
          ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport(); }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
        string path = $"{Dir}/Jiangnan_{id}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Shader.Find("Garden/PainterlyLit");   // look pass 3: warm light / cool violet shade ramp + brush mottling, like the painted cards
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.95f));
        m.SetColor("_LitColor", new Color(1.02f, 0.98f, 0.92f)); m.SetColor("_ShadeColor", new Color(0.62f, 0.63f, 0.74f)); m.SetFloat("_SunTint", 0.3f);
        m.SetFloat("_Wrap", 0.35f); m.SetFloat("_Soft", 0.45f); m.SetFloat("_Brush", 0.08f);
        m.SetFloat("_Cull", twoSided ? 0f : 2f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D WaterTex(string path, bool srgb)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!ti) { Debug.LogWarning("jiangnan: missing " + path); return null; }
        ti.textureType = TextureImporterType.Default; ti.sRGBTexture = srgb; ti.alphaIsTransparency = srgb;
        ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.maxTextureSize = 512;
        ti.textureCompression = TextureImporterCompression.Uncompressed;   // smooth gradients: no block artefacts in the foam
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material WaterMat()
    {
        string path = $"{Dir}/Jiangnan_water.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Garden/StylizedWater")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Garden/StylizedWater");
        // set every time: a material made earlier keeps its old values when the shader defaults change
        m.SetColor("_Deep", new Color(0.14f, 0.27f, 0.29f)); m.SetColor("_Shallow", new Color(0.26f, 0.42f, 0.40f));
        m.SetColor("_Sky", new Color(0.93f, 0.84f, 0.66f)); m.SetColor("_Stroke", new Color(0.97f, 0.93f, 0.82f));
        m.SetFloat("_StrokeAmount", 0.35f); m.SetFloat("_Speed", 0.25f);
        // look pass 4: baked depth/foam/ripple and painted-reflection maps (ArtSource/jiangnan/water_maps.py, same rect)
        m.SetColor("_Shallow", new Color(0.36f, 0.50f, 0.44f)); m.SetColor("_Foam", new Color(0.90f, 0.90f, 0.84f));
        m.SetFloat("_FoamAmount", 0.7f); m.SetFloat("_ReflAmount", 0.8f);
        m.SetTexture("_Maps", WaterTex($"{Dir}/water_maps.png", false)); m.SetTexture("_Refl", WaterTex($"{Dir}/water_refl.png", true));
        m.SetVector("_MapRect", new Vector4(0.5f, -10f, 6.4f, 0));
        EditorUtility.SetDirty(m);
        return m;
    }
}
