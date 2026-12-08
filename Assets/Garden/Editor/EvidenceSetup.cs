// Puts the evidence of the Wuzhuang case into the interrogation scene:
//   east side, by the corridor (the rooms) : a stone bench with what the apprentices found in the rooms -> golden striker, tunic
//   at the foot of the ginseng tree         : what was found there -> crushed lantern, Bajie's rake (a red herring)
// Adds EvidenceManager to the Interrogation object, turns on the evidence prompt files (useEvidence) for the three suspects,
// and adds PlayerLocomotion to the XR Origin (walking; blockers taken from the courtyard decorations).
// Tools > Garden > Add Evidence (open scene)   |   called by InterrogationGardenSetup.Build   |   batch: -executeMethod EvidenceSetup.BatchAdd
// Materials: Garden/PainterlyLit like the Jiangnan garden models (2026-12-07; was URP Lit with a metal/gloss map).
// Models: Assets/Garden/Evidence/Models/<id>.fbx (+ <id>_albedo.png, <id>_ms.png), made by ArtSource/evidence/build_evidence.py (Blender);
//   when an FBX is missing the item falls back to the old stand-in built from primitives.
// Running it again replaces the earlier evidence.
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WhoseStory;

public static class EvidenceSetup
{
    const string MatDir = "Assets/Garden/Evidence";
    const string ModelDir = "Assets/Garden/Evidence/Models";

    [MenuItem("Tools/Garden/Add Evidence (open scene)")]
    public static void Menu()
    {
        var log = new StringBuilder(); AddToOpenScene(log);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log(log.ToString());
    }

    public static void BatchAdd()
    {
        var log = new StringBuilder();
        try
        {
            var scene = EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
            AddToOpenScene(log);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendLine("saved " + InterrogationGardenSetup.ScenePath);
        }
        catch (System.Exception e) { log.AppendLine("ERROR " + e); }
        Debug.Log(log.ToString());
        EditorApplication.Exit(log.ToString().Contains("ERROR") ? 1 : 0);
    }

    public static void AddToOpenScene(StringBuilder log)
    {
        var old = GameObject.Find("Evidence"); if (old) Object.DestroyImmediate(old);
        var cam = Camera.main; if (!cam) throw new System.Exception("no main camera");
        Transform rig = cam.transform.parent != null && cam.transform.parent.parent != null ? cam.transform.parent.parent : cam.transform;
        Vector3 fh = Vector3.ProjectOnPlane(rig.forward, Vector3.up); if (fh.sqrMagnitude < 1e-4f) fh = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        fh.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fh).normalized;
        Vector3 feet = new Vector3(cam.transform.position.x, 0, cam.transform.position.z);

        Directory.CreateDirectory(MatDir);
        Material gold = Mat("Gold", new Color(0.95f, 0.74f, 0.26f), 0.9f, 0.65f), leaf = Mat("Leaf", new Color(0.30f, 0.55f, 0.20f), 0f, 0.35f),
                 stone = Mat("Stone", new Color(0.58f, 0.56f, 0.52f), 0f, 0.15f), cloth = Mat("Cloth", new Color(0.42f, 0.30f, 0.19f), 0f, 0.1f),
                 clothDark = Mat("ClothDark", new Color(0.26f, 0.18f, 0.11f), 0f, 0.1f), stain = Mat("Stain", new Color(0.50f, 0.68f, 0.50f), 0f, 0.55f),
                 red = Mat("Red", new Color(0.78f, 0.12f, 0.08f), 0f, 0.3f), dark = Mat("Dark", new Color(0.16f, 0.12f, 0.10f), 0.2f, 0.3f),
                 wood = Mat("Wood", new Color(0.50f, 0.35f, 0.20f), 0f, 0.2f), iron = Mat("Iron", new Color(0.32f, 0.32f, 0.34f), 0.7f, 0.4f),
                 earth = Mat("Earth", new Color(0.36f, 0.27f, 0.18f), 0f, 0.05f);

        var root = new GameObject("Evidence");

        // ---- stone bench on the east side, under the corridor (the rooms), long side toward the courtyard
        // 2026-12-07: moved from (5.7, -0.6) to the foot of the east corridor (front at x 7.25), between the corridor lanterns
        // at z -2.4 and 0.8, so it really stands "under the east corridor" as the hint says
        Vector3 benchPos = new Vector3(6.5f, 0, -0.8f);
        var bench = new GameObject("Stone bench (evidence from the rooms)").transform; bench.SetParent(root.transform, false);
        bench.SetPositionAndRotation(benchPos, Quaternion.LookRotation(Vector3.left, Vector3.up));   // faces west, into the courtyard
        if (!UseModel(bench, "bench", log))   // carved stone table (top at 0.70 m); stand-in boxes when the FBX is missing
        {
            Part(bench, PrimitiveType.Cube, "top", new Vector3(0, 0.665f, 0), Vector3.zero, new Vector3(1.0f, 0.07f, 0.45f), stone);
            Part(bench, PrimitiveType.Cube, "leg L", new Vector3(-0.38f, 0.315f, 0), Vector3.zero, new Vector3(0.12f, 0.63f, 0.36f), stone);
            Part(bench, PrimitiveType.Cube, "leg R", new Vector3(0.38f, 0.315f, 0), Vector3.zero, new Vector3(0.12f, 0.63f, 0.36f), stone);
        }
        float top = 0.70f;

        var striker = Item(root.transform, "striker", "Golden striker", "金击子",
            "The golden striker. The apprentices keep it in their room to knock the fruit down. A fresh leaf from the ginseng tree is caught in its notch.",
            "金击子。童子平时把它放在自己房里，专门用来敲果子。叶槽里夹着一片新鲜的人参果树叶。",
            "the golden striker, with a fresh ginseng-tree leaf caught in its notch", 0.2f,
            bench.TransformPoint(new Vector3(-0.24f, top, 0.02f)), bench.rotation * Quaternion.Euler(0, 25, 0));
        {
            var m = striker.Find("Model");
            if (!UseModel(m, "striker", log)) {
            Part(m, PrimitiveType.Cylinder, "shaft", new Vector3(0, 0.014f, 0), new Vector3(0, 0, 90), new Vector3(0.024f, 0.16f, 0.024f), gold);
            Part(m, PrimitiveType.Cube, "head", new Vector3(0.17f, 0.022f, 0), Vector3.zero, new Vector3(0.05f, 0.04f, 0.045f), gold);
            Part(m, PrimitiveType.Cube, "notch", new Vector3(0.17f, 0.043f, 0), Vector3.zero, new Vector3(0.012f, 0.006f, 0.05f), dark);
            Part(m, PrimitiveType.Sphere, "leaf", new Vector3(0.19f, 0.046f, 0.035f), new Vector3(0, 35, 8), new Vector3(0.075f, 0.004f, 0.04f), leaf);
            }
        }

        var tunic = Item(root.transform, "tunic", "Tunic", "短褂",
            "A short brown tunic, found under the bedding in the disciples' room. On its front is a small, damp, jade-green stain, soaked into the cloth. It is sticky and smells faintly sweet.",
            "一件褐色短褂，在徒弟们房里的铺盖下找到。前襟有一小块淡淡的翡翠绿湿痕，渗进了布里，摸着发黏，闻着有一点甜。",
            "a short brown tunic found under the bedding in the disciples' room, with a small damp jade-green sticky stain soaked into its front", 0.2f,
            bench.TransformPoint(new Vector3(0.2f, top, 0f)), bench.rotation * Quaternion.Euler(0, -10, 0));
        {
            var m = tunic.Find("Model");
            if (!UseModel(m, "tunic", log)) {
            Part(m, PrimitiveType.Cube, "folded", new Vector3(0, 0.03f, 0), Vector3.zero, new Vector3(0.34f, 0.06f, 0.27f), cloth);
            Part(m, PrimitiveType.Cube, "collar", new Vector3(0, 0.032f, 0.12f), Vector3.zero, new Vector3(0.34f, 0.066f, 0.045f), clothDark);
            Part(m, PrimitiveType.Cube, "sash", new Vector3(-0.08f, 0.032f, 0), Vector3.zero, new Vector3(0.03f, 0.065f, 0.27f), clothDark);
            Part(m, PrimitiveType.Cylinder, "stain", new Vector3(0.08f, 0.061f, -0.04f), Vector3.zero, new Vector3(0.08f, 0.002f, 0.065f), stain);
            Part(m, PrimitiveType.Cylinder, "stain 2", new Vector3(0.11f, 0.061f, -0.01f), Vector3.zero, new Vector3(0.035f, 0.002f, 0.03f), stain);
            }
            // tunic pose (2026-12-08): picked up, it is held up front toward the eyes so the green stain faces the player
            var ti = tunic.GetComponent<EvidenceItem>(); ti.examineFaceUp = true; ti.examineFaceYaw = TunicFaceYaw; ti.examineFaceTilt = 12f;
        }

        // ---- the ginseng tree as the story has it (owner 2026-12-07): torn from the earth. GardenSetup's standing tree card
        // (-2.4, 0, -3.4), its fruit glow and its shadow caster are hidden; a pit of torn earth stays where it stood and the
        // tree (Seed3D model, root ball at its -X end) lies toward the south, crown toward the south wall.
        Vector3 tree = new Vector3(-2.4f, 0, -3.4f);
        Vector3 fallDir = new Vector3(-0.15f, 0, -1f).normalized;
        var felledBlockers = new System.Collections.Generic.List<Vector4>();
        bool felled = FellTree(root.transform, tree, fallDir, felledBlockers, log);
        Vector3 toPlayer = Vector3.ProjectOnPlane(feet - tree, Vector3.up).normalized;
        Vector3 spot = tree + toPlayer * 0.7f;
        Quaternion spotRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(feet - spot, Vector3.up).normalized, Vector3.up);
        // felled: the lantern lies under the trunk (on its side toward the player), the rake by the pit on the player's side
        Vector3 side = Vector3.Cross(Vector3.up, fallDir); if (Vector3.Dot(side, toPlayer) < 0) side = -side;
        Vector3 lanternAt = felled ? tree + fallDir * 2.2f + side * 0.35f : spot + Vector3.Cross(Vector3.up, spotRot * Vector3.forward) * 0.35f;
        Vector3 rakeAt = felled ? tree + toPlayer * 1.55f + side * 0.3f : spot - Vector3.Cross(Vector3.up, spotRot * Vector3.forward) * 0.45f + spotRot * Vector3.forward * 0.5f;
        // the courtyard's felled tree (Props3DSetup: model +X along the fall, root ball at the -X end over the pit): the lantern
        // lies half under the trunk, on the side toward the player; the rake lies by the roots but 1.7 m out from the root
        // ball, to one side of the root ball, so the close-up (in front of the player's eyes) is not seen against it
        Quaternion lanternRot = spotRot * Quaternion.Euler(0, 30, 0);
        var courtTree = GameObject.Find("ginseng_tree felled");
        if (!felled && courtTree)
        {
            Vector3 fd = Vector3.ProjectOnPlane(courtTree.transform.right, Vector3.up).normalized;
            var cmf = courtTree.GetComponentInChildren<MeshFilter>();
            float clen = cmf && cmf.sharedMesh ? cmf.sharedMesh.bounds.size.x * Mathf.Abs(cmf.transform.lossyScale.x) : 4.4f;
            Vector3 rootEnd = courtTree.transform.position - fd * clen * 0.5f; rootEnd.y = 0;
            Vector3 cside = Vector3.Cross(Vector3.up, fd); if (Vector3.Dot(cside, Vector3.ProjectOnPlane(feet - rootEnd, Vector3.up)) < 0) cside = -cside;
            lanternAt = rootEnd + fd * (clen * 0.45f) + cside * 0.22f;
            // lantern v3: the trunk bends, so its centre line is not the model's axis: measure the trunk's edge from the mesh
            if (cmf && cmf.sharedMesh)
            {
                var tm = cmf.transform.localToWorldMatrix; var vs = cmf.sharedMesh.vertices;
                // the trunk's body lies 0.45-0.9 m up here (propped on its roots and crown); its player-side edge at 48 % of
                // the length is about 0.6 m to the player's side of the model's axis (measured 2026-12-07 from a top-down
                // height map of the mesh). The lantern's centre goes just inside that edge: hook end under the trunk.
                float along0 = clen * 0.48f, edge = float.MinValue; int cnt = 0;
                foreach (var lv in vs)
                {
                    Vector3 w = tm.MultiplyPoint3x4(lv);
                    if (w.y < 0.3f || w.y > 1.1f || Mathf.Abs(Vector3.Dot(w - rootEnd, fd) - along0) > 0.1f) continue;
                    float d = Vector3.Dot(w - rootEnd, cside);
                    if (d < -0.3f || d > 1.0f) continue;
                    edge = Mathf.Max(edge, d); cnt++;
                }
                if (cnt < 20) edge = 0.6f;
                lanternAt = rootEnd + fd * along0 + cside * (edge + 0.05f); lanternAt.y = 0;   // ray-tested: hook half under the trunk, tassel half out, all of it visible from standing eye height
                log.AppendLine($"lantern v3: trunk edge {edge:F2} m to the player's side ({cnt} verts) -> lantern {lanternAt:F2}");
            }
            // lantern v3: long axis (model X) across the trunk, so its hook end lies under the trunk and the tassel end
            // spreads out toward the player; a slight skew so it does not look placed
            lanternRot = Quaternion.LookRotation(Vector3.Cross(cside, Vector3.up), Vector3.up) * Quaternion.Euler(0, 12, 0);
            rakeAt = rootEnd + cside * 1.3f - fd * 1.3f;   // off the line from the player to the root ball
            log.AppendLine($"evidence by the courtyard's felled tree: {clen:F1} m toward {fd:F2}, root end {rootEnd:F2}, lantern {lanternAt:F2}, rake {rakeAt:F2}");
        }

        var lantern = Item(root.transform, "lantern", "Crushed lantern", "压扁的灯笼",
            "A red lantern, crushed flat. The apprentices say that near midnight, when they went to count the fruit, they hung it on a low branch of the ginseng tree and never took it down. It was found under the trunk and branches of the fallen ginseng tree.",
            "一盏压扁的红灯笼。童子说，快到半夜他们去数果子的时候，把它挂在了果树的矮枝上，之后就没再取下来。它是在倒下的果树树干和枝叶底下找到的。",
            "a red lantern crushed flat, found by the fallen ginseng tree", 0.25f,   // modelNote: only what is seen (who hung it and when stays in the suspects' own knowledge; Bajie repeated it as fact)
            lanternAt, lanternRot);
        { var li = lantern.GetComponent<EvidenceItem>(); li.examineSideOn = true; li.examineScale = 1.25f; }   // lantern v2: drum, cap and tassel side by side
        {
            var m = lantern.Find("Model");
            if (!UseModel(m, "lantern", log)) {
            Part(m, PrimitiveType.Sphere, "body", new Vector3(0, 0.06f, 0), new Vector3(0, 0, 8), new Vector3(0.34f, 0.12f, 0.30f), red);
            Part(m, PrimitiveType.Cylinder, "cap", new Vector3(0.13f, 0.08f, 0), new Vector3(0, 0, 70), new Vector3(0.13f, 0.012f, 0.13f), dark);
            Part(m, PrimitiveType.Cylinder, "base", new Vector3(-0.14f, 0.05f, 0.01f), new Vector3(0, 0, 105), new Vector3(0.12f, 0.012f, 0.12f), dark);
            Part(m, PrimitiveType.Cylinder, "tassel", new Vector3(-0.24f, 0.02f, 0.03f), new Vector3(0, 0, 80), new Vector3(0.012f, 0.06f, 0.012f), red);
            }
        }

        var rake = Item(root.transform, "rake", "Nine-toothed rake", "九齿钉耙",
            "A nine-toothed rake, found lying by the roots of the fallen ginseng tree. Dry earth and bits of leaf cling to its teeth.",
            "一把九齿钉耙，倒在被拔起的人参果树根旁。耙齿上沾着干土和碎叶。",
            "Bajie's nine-toothed rake, found by the roots of the fallen ginseng tree, with dry earth and bits of leaf on its teeth", 0.45f,
            rakeAt, spotRot * Quaternion.Euler(0, -70, 0));
        {
            var m = rake.Find("Model");
            if (!UseModel(m, "rake", log)) {
            Part(m, PrimitiveType.Cylinder, "handle", new Vector3(0, 0.03f, 0), new Vector3(0, 0, 90), new Vector3(0.035f, 0.75f, 0.035f), wood);
            Part(m, PrimitiveType.Cube, "head", new Vector3(0.77f, 0.04f, 0), Vector3.zero, new Vector3(0.06f, 0.06f, 0.42f), iron);
            for (int i = 0; i < 9; i++)
            {
                float z = -0.18f + i * 0.045f;
                Part(m, PrimitiveType.Cylinder, $"tooth {i + 1}", new Vector3(0.84f, 0.03f, z), new Vector3(0, 0, 90), new Vector3(0.014f, 0.06f, 0.014f), iron);
            }
            Part(m, PrimitiveType.Cube, "earth", new Vector3(0.86f, 0.035f, 0.02f), Vector3.zero, new Vector3(0.05f, 0.02f, 0.3f), earth);
            Part(m, PrimitiveType.Sphere, "leaf bit", new Vector3(0.88f, 0.05f, -0.08f), new Vector3(0, 20, 0), new Vector3(0.04f, 0.004f, 0.025f), leaf);
            }
        }

        // ---- the manager on the Interrogation object, and the evidence prompt files for the suspects
        var host = GameObject.Find("Interrogation") ?? root;
        var em = host.GetComponent<EvidenceManager>(); if (!em) em = host.AddComponent<EvidenceManager>();
        em.items = root.GetComponentsInChildren<EvidenceItem>();
        em.hintEn = "Qingfeng and Mingyue searched the temple. What they found in the rooms lies on the stone bench under the east corridor; what lay by the fallen ginseng tree is still where it was. Walk over and look.";
        em.hintZh = "清风、明月把观里搜了一遍：各房里找到的东西放在东边廊下的石案上，倒下的人参果树旁的东西还留在原处。走过去看看吧。";
        EditorUtility.SetDirty(em);

        // ---- walking: PlayerLocomotion on the XR Origin; blockers = standing decorations, trees, the bench
        var loco = rig.GetComponent<PlayerLocomotion>(); if (!loco) loco = rig.gameObject.AddComponent<PlayerLocomotion>();
        loco.blockers.Clear();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            string nm = t.name;
            bool deco = (nm.StartsWith("deco ") || nm.StartsWith("deco3d ")) && !nm.EndsWith(" tree") && !nm.Contains("plaque") && !nm.Contains("couplet") && !nm.Contains("window")
                        && !nm.Contains("table_set_");
            bool treeCard = nm == "ginseng_tree card A" || nm == "peach_tree card A";
            if (!deco && !treeCard) continue;
            if (deco && t.parent != null && (t.parent.name.StartsWith("deco ") || t.parent.name.StartsWith("deco3d "))) continue;   // parts of one piece
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float rad = treeCard ? 0.45f : Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 0.25f, 0.9f);
            Vector3 c = treeCard ? t.position : b.center;
            loco.blockers.Add(new Vector4(c.x, 0, c.z, rad));
        }
        loco.blockers.Add(new Vector4(benchPos.x, 0, benchPos.z, 0.55f));
        loco.blockers.AddRange(felledBlockers);   // the pit and the fallen trunk
        // suspects' idle life (owner 2026-12-07 "角色小动作"): look at the player / the speaker, breathing, fidgets, weapon lean
        var lineup = GameObject.Find("Suspects (line-up)");
        if (lineup)
            foreach (Transform ch in lineup.transform)
            {
                string k = ch.name.ToLower().Contains("wukong") ? "wukong" : ch.name.ToLower().Contains("bajie") ? "bajie" : ch.name.ToLower().Contains("shaseng") ? "shaseng" : null;
                if (k == null) continue;
                var life = ch.GetComponent<SuspectIdleLife>(); if (!life) life = ch.gameObject.AddComponent<SuspectIdleLife>();
                life.who = k;
                life.weaponHand = k == "bajie" ? HumanBodyBones.LeftHand : k == "shaseng" ? HumanBodyBones.RightHand : HumanBodyBones.LastBone;
                log.AppendLine($"idle life: {k} ({ch.name})");
            }
        else log.AppendLine("idle life: no line-up found");
        { var amb = new GameObject("Garden ambience"); amb.transform.SetParent(root.transform, false); amb.AddComponent<GardenAmbience>(); }   // birds, breeze, pond water (StreamingAssets files)
        // Jiangnan garden (JiangnanSetup / ArtSource/jiangnan/build_jiangnan.py): painted rockery and willow cards block,
        // the pond water is a no-walk area; the two zigzag bridges (corridors) and the water pavilion's platform are walkable
        // (2026-12-07: the courtyard thread made the rockeries 3D models, names kept): each rockery blocks with a chain of
        // circles along its long axis, radius half its depth + 0.1 m, spaced at most one radius apart, so the ends and both
        // long sides stop the player at the stone without blocking a big round area. The willow trunk keeps 0.4 m.
        var willow = GameObject.Find("Jiangnan willow card");
        if (willow) loco.blockers.Add(new Vector4(willow.transform.position.x, 0, willow.transform.position.z, 0.4f));
        else log.AppendLine("walking: no Jiangnan willow card");
        foreach (var name in new[] { "Jiangnan rockery card", "Jiangnan rock_s card" })
        {
            var t = GameObject.Find(name); if (!t) { log.AppendLine("walking: no " + name); continue; }
            if (!RockFootprint(t.transform, out var c, out var along, out float halfLen, out float halfDepth)) { log.AppendLine("walking: no mesh on " + name); continue; }
            float r = halfDepth + 0.1f, span = Mathf.Max(0, halfLen - halfDepth);
            int nc = Mathf.Max(1, Mathf.CeilToInt(2 * span / r) + 1);
            for (int i = 0; i < nc; i++)
            {
                Vector3 p = c + along * (nc == 1 ? 0 : Mathf.Lerp(-span, span, i / (float)(nc - 1)));
                loco.blockers.Add(new Vector4(p.x, 0, p.z, r));
            }
            log.AppendLine($"walking: {name} {2 * halfLen:F2} x {2 * halfDepth:F2} m -> {nc} blocker circles r {r:F2}");
        }
        loco.noWalkPoints.Clear(); loco.noWalkCounts.Clear(); loco.corridors.Clear(); loco.walkAreas.Clear();
        if (GameObject.Find("Jiangnan garden"))
        {
            const int segs = 48;
            for (int k = 0; k < segs; k++) loco.noWalkPoints.Add(PondPoint(2 * Mathf.PI * k / segs, 1.1f));   // rim stones + a little room
            loco.noWalkCounts.Add(segs);
            foreach (var br in Bridges)
                for (int i = 0; i + 1 < br.Length; i++) loco.corridors.Add(new Vector4(br[i].x, br[i].y, br[i + 1].x, br[i + 1].y));
            loco.corridorHalfWidth = 0.3f;   // deck 0.95 m between the balustrades
            // the water pavilion's platform is walkable (both bridges lead onto it): hexagon, half-width PavApo across the
            // flats; the head keeps about a body radius from the edge and the corner columns (column circle 1.3 x 0.78 m)
            loco.walkAreas.Add(new Vector4(3.95f, 0, -7.9f, PavApo - 0.25f));
        }
        EditorUtility.SetDirty(loco);
        log.AppendLine($"walking: PlayerLocomotion on {rig.name}, {loco.blockers.Count} blockers, {loco.noWalkCounts.Count} no-walk area(s), {loco.corridors.Count} bridge legs, {loco.walkAreas.Count} walkable platform(s)");
        int n = 0;
        foreach (var c in Object.FindObjectsByType<InterrogationCharacter>(FindObjectsSortMode.None)) { c.useEvidence = true; EditorUtility.SetDirty(c); n++; }
        log.AppendLine($"evidence: bench at {benchPos:F2}, ground spot at {spot:F2}, {em.items.Length} pieces, evidence prompts on for {n} suspects");
    }

    // the uprooted ginseng tree: hides the standing tree card (its fruit halos are its children) and its shadow caster,
    // lowers the spirit motes to the pit, puts the pit and the fallen tree (Models/tree_pit.fbx, fallen_tree.fbx) in place.
    // False (the standing tree stays) when the models are missing.
    static bool FellTree(Transform parent, Vector3 at, Vector3 fallDir, System.Collections.Generic.List<Vector4> blockers, StringBuilder log)
    {
        // the courtyard look pass (Props3DSetup.FelledTree, run by GardenSetup before this) may already have laid the tree
        // down with its own models: then that one stands, and the evidence keeps its old spots by the pit rim
        if (GameObject.Find("ginseng_tree felled")) { log.AppendLine("felled tree: the courtyard's felled tree is in the scene, mine is not added"); return false; }
        var treeFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/fallen_tree.fbx");
        var pitFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/tree_pit.fbx");
        if (!treeFbx || !pitFbx) { log.AppendLine("felled tree: models missing, the standing tree stays"); return false; }
        foreach (var name in new[] { "ginseng_tree card A", "ginseng_tree shadow caster (invisible)" })
        {
            var g = GameObject.Find(name); if (g) g.SetActive(false); else log.AppendLine("felled tree: no " + name);
        }
        var motes = GameObject.Find("Spirit motes (ginseng)");
        if (motes) motes.transform.position = at + Vector3.up * 0.3f;   // the tree's spirit now rises out of the torn earth
        var root = new GameObject("Felled ginseng tree").transform; root.SetParent(parent, false);
        GameObject Place(GameObject fbx, string id, Vector3 pos, Quaternion rot, bool shadow)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root);
            go.name = id; go.transform.SetPositionAndRotation(pos, rot);
            var mat = ModelMat(id);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; }
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }
        Place(pitFbx, "tree_pit", at, Quaternion.Euler(0, 37, 0), false);
        // root ball (model -X end) over the pit, the trunk along fallDir
        var tr = Place(treeFbx, "fallen_tree", at, Quaternion.FromToRotation(Vector3.right, fallDir), true);   // the one shadow caster, as the standing tree was
        float len = 6.5f;   // the model's own length (local X), not the world box, which grows with the turn
        var mf = tr.GetComponentInChildren<MeshFilter>();
        if (mf && mf.sharedMesh) len = mf.sharedMesh.bounds.size.x * mf.transform.lossyScale.x;
        // pivot is the bottom centre: move the root end back over the pit, and settle it a little into the torn earth
        tr.transform.position = at + fallDir * (len * 0.5f - 0.6f) + Vector3.down * 0.15f;
        blockers.Add(new Vector4(at.x, 0, at.z, 1.05f));   // the pit
        for (float d = 1.2f; d < len - 0.3f; d += 0.6f)
        {
            Vector3 p = at + fallDir * d;
            blockers.Add(new Vector4(p.x, 0, p.z, d < len * 0.45f ? 0.45f : 1.2f));   // trunk, then the crown
        }
        log.AppendLine($"felled tree: pit at {at:F2}, tree {len:F1} m toward {fallDir:F2}, {blockers.Count} blocker circles");
        return true;
    }

    // ground footprint of a model (all its meshes, world space) as a rectangle: centre, long axis, half length, half depth.
    // The axes are the object's own X/Z (the rockeries are modelled along them); the longer one is the long axis.
    public static bool RockFootprint(Transform t, out Vector3 centre, out Vector3 along, out float halfLen, out float halfDepth)
    {
        Vector3 ax = Vector3.ProjectOnPlane(t.right, Vector3.up).normalized, az = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; bool any = false;
        foreach (var mf in t.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            foreach (var v in mf.sharedMesh.vertices)
            {
                Vector3 w = mf.transform.TransformPoint(v) - t.position;
                float a = Vector3.Dot(w, ax), b = Vector3.Dot(w, az);
                x0 = Mathf.Min(x0, a); x1 = Mathf.Max(x1, a); z0 = Mathf.Min(z0, b); z1 = Mathf.Max(z1, b); any = true;
            }
        }
        centre = t.position; along = ax; halfLen = halfDepth = 0;
        if (!any) return false;
        Vector3 c = t.position + ax * (x0 + x1) / 2 + az * (z0 + z1) / 2; c.y = 0; centre = c;
        float hx = (x1 - x0) / 2, hz = (z1 - z0) / 2;
        if (hx >= hz) { along = ax; halfLen = hx; halfDepth = hz; } else { along = az; halfLen = hz; halfDepth = hx; }
        return true;
    }

    // pond outline and bridges, copied from ArtSource/jiangnan/build_jiangnan.py (POND_C, pond_r, POND_RX/RZ, PAV_C, PAV_S, BRIDGES)
    static Vector2 PondPoint(float th, float k)
    {
        float r = (1f + 0.10f * Mathf.Sin(2 * th + 0.7f) + 0.06f * Mathf.Sin(3 * th + 2.1f) + 0.04f * Mathf.Sin(5 * th + 0.3f)) * k;
        return new Vector2(3.65f + 2.45f * r * Mathf.Cos(th), -6.75f + 2.55f * r * Mathf.Sin(th));
    }
    static readonly float PavApo = 1.78f * 0.78f * Mathf.Cos(Mathf.PI / 6);
    static Vector2[][] Bridges => new[] {
        new[] { new Vector2(0.45f, -5.9f), new Vector2(1.75f, -5.9f), new Vector2(2.3f, -7.9f), new Vector2(3.95f - PavApo + 0.05f, -7.9f) },
        new[] { new Vector2(3.95f + PavApo - 0.05f, -7.9f), new Vector2(5.55f, -7.9f), new Vector2(6.1f, -6.5f), new Vector2(7.0f, -6.5f) } };

    static Transform Item(Transform parent, string id, string nameEn, string nameZh, string descEn, string descZh, string note, float radius, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject("Evidence: " + id);
        go.transform.SetParent(parent, false); go.transform.SetPositionAndRotation(pos, rot);
        var it = go.AddComponent<EvidenceItem>();
        it.id = id; it.nameEn = nameEn; it.nameZh = nameZh; it.descEn = descEn; it.descZh = descZh; it.modelNote = note; it.radius = radius;
        var model = new GameObject("Model"); model.transform.SetParent(go.transform, false);
        return go.transform;
    }

    // The Blender model for one item, under its "Model" child: pivot at the bottom centre, long axis along local X,
    // so it lies on the bench top / the ground exactly where the stand-in did. False when the FBX is not there.
    /// <summary>tunic close-up: degrees the folded tunic is turned about its own up before it is stood up toward the eyes
    /// (picked from TunicShots' yaw variants so the collar is at the top)</summary>
    public const float TunicFaceYaw = 0f;

    static bool UseModel(Transform model, string id, StringBuilder log)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{id}.fbx");
        if (!asset) { log.AppendLine($"evidence model {id}: no FBX, using the stand-in"); return false; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, model);
        go.name = id + " model";
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        var mat = ModelMat(id);
        int tris = 0; Bounds b = default; bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;   // the ginseng tree stays the only shadow caster
            var mf = r.GetComponent<MeshFilter>(); if (mf && mf.sharedMesh) tris += mf.sharedMesh.triangles.Length / 3;
            if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
        }
        foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        var mf0 = go.GetComponentInChildren<MeshFilter>();
        Bounds lb = mf0 && mf0.sharedMesh ? mf0.sharedMesh.bounds : default;
        Vector3 ls = Vector3.Scale(lb.size, mf0 ? mf0.transform.lossyScale : Vector3.one);
        string rot = mf0 ? mf0.transform.localEulerAngles.ToString("F0") : "-";
        log.AppendLine($"evidence model {id}: {tris} tris, mesh size x {ls.x:F3} y {ls.y:F3} z {ls.z:F3} (node rotation {rot}), bottom at y {b.min.y:F3}");
        return true;
    }

    static Material ModelMat(string id)
    {
        var albedo = Tex($"{ModelDir}/{id}_albedo.png", true);
        var ms = Tex($"{ModelDir}/{id}_ms.png", false);
        string path = $"{ModelDir}/Evidence_{id}_Model.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Painterly();
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        if (albedo) m.SetTexture("_BaseMap", albedo);
        PainterlySettings(m, Color.white, id == "bench");
        // the golden striker: PainterlyLit's optional painted highlight, masked by the metal map (R: gold 1, leaf 0),
        // so the gold catches a soft glint and a warm rim and the leaf stays matt green
        // lantern v2 (2026-12-07): its gold cap, ring and tassel get a softer glint from the same metal mask; torn silk is
        // single-sheet in places, so it is drawn two-sided
        bool lanternGold = id == "lantern" && ms;
        bool gold = (id == "striker" || lanternGold) && ms;
        m.SetTexture("_GlintMask", gold ? ms : Texture2D.whiteTexture);
        m.SetFloat("_Glint", gold ? (lanternGold ? 0.3f : 0.45f) : 0f); m.SetFloat("_GlintPow", 20f); m.SetColor("_GlintColor", new Color(1f, 0.93f, 0.72f));
        m.SetFloat("_Rim", gold ? (lanternGold ? 0.12f : 0.2f) : 0f);
        m.SetFloat("_Cull", id == "lantern" ? 0f : 2f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Tex(string path, bool srgb)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!ti) return null;
        if (ti.sRGBTexture != srgb || ti.maxTextureSize > 1024 || ti.textureCompression != TextureImporterCompression.CompressedHQ)
        {
            ti.sRGBTexture = srgb; ti.maxTextureSize = 1024; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static void Part(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localEuler, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(type); g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos; g.transform.localRotation = Quaternion.Euler(localEuler); g.transform.localScale = scale;
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;   // the ginseng tree stays the only shadow caster
    }

    static Material Mat(string name, Color c, float metallic, float smooth)
    {
        string path = $"{MatDir}/Evidence_{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var sh = Painterly();
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh; m.SetTexture("_BaseMap", Texture2D.whiteTexture);
        PainterlySettings(m, c, false);   // metallic / smooth are not used by PainterlyLit
        EditorUtility.SetDirty(m);
        return m;
    }

    // same shader as the Jiangnan garden models (JiangnanSetup.ModelMat), so the evidence looks hand-painted like the rest.
    // Small props: a lighter shade colour and less brush mottling than the garden, so the leaf on the striker and the
    // jade-green stain on the tunic stay clear in the shade of the corridor. The bench takes the garden's own values.
    static Shader Painterly() => Shader.Find("Garden/PainterlyLit") ?? Shader.Find("Universal Render Pipeline/Lit");
    static void PainterlySettings(Material m, Color tint, bool garden)
    {
        m.SetColor("_BaseColor", garden ? tint * 0.95f : tint);
        // neutral lit colour and little of the sun's gold: the scene's warm grade already warms these lit props (the
        // paving next to them is an unlit card that only gets the grade), so the garden's warm values turned them tan/orange
        m.SetColor("_LitColor", new Color(0.97f, 0.97f, 1.0f));
        m.SetColor("_ShadeColor", garden ? new Color(0.62f, 0.63f, 0.74f) : new Color(0.74f, 0.74f, 0.82f));
        m.SetFloat("_SunTint", 0.1f); m.SetFloat("_Wrap", garden ? 0.35f : 0.5f); m.SetFloat("_Soft", 0.45f);
        m.SetFloat("_Brush", garden ? 0.08f : 0.04f); m.SetFloat("_Cull", 2f);
    }
}
