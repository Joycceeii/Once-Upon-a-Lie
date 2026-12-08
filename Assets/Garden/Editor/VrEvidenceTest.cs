// Evidence with VR controllers, tested in batch Play mode with simulated input (2026-12-07):
// two XRI simulated controllers (XRSimulatedController, the device the XR Device Simulator uses) and a keyboard are
// driven by queued input events; each step checks EvidenceManager / InterrogationManager / PlayerLocomotion state and
// writes PASS / FAIL lines, plus screenshots of what the player sees.
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod VrEvidenceTest.Run
// Output: <WuzhuangCase>/_detail_photos/<yyyyMMdd_HHmm>_vr_controls/ (results.txt + NN_name.jpg). Writes nothing else;
// no question is ever recorded or sent (the interrogation is held in its "waiting" state while talk buttons are tested).
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using WhoseStory;

[InitializeOnLoad]
public static class VrEvidenceTest
{
    const string Key = "VrEvidenceTest.active";
    static VrEvidenceTest() { EditorApplication.update += Tick; }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait = 40, shotNo, pass, fail; static bool init;
    static string outDir; static readonly System.Text.StringBuilder res = new System.Text.StringBuilder();
    static readonly List<System.Action> plan = new List<System.Action>();
    static XRSimulatedController left, right; static Keyboard kb;
    static XRSimulatedControllerState ls, rs;
    static InputSettings.EditorInputBehaviorInPlayMode oldBehaviour; static InputSettings.BackgroundBehavior oldBg;

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(fail == 0 ? 0 : 1); }
            return;
        }
        Time.captureFramerate = 30;
        var cam = Camera.main; var em = EvidenceManager.Instance; var mgr = Object.FindAnyObjectByType<InterrogationManager>();
        if (!cam || !em || !mgr || CaseFilePanel.IsOpen) return;
        if (!init)
        {
            init = true;
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + "_vr_controls"));
            Directory.CreateDirectory(outDir);
            Build(cam, em, mgr);
        }
        if (wait > 0) { wait--; return; }
        step++;
        if (step >= plan.Count)
        {
            res.AppendLine($"\n{pass} passed, {fail} failed");
            File.WriteAllText(Path.Combine(outDir, "results.txt"), res.ToString());
            Debug.Log("[VrEvidenceTest]\n" + res);
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        try { plan[step](); } catch (System.Exception e) { Check("step " + step + " threw " + e.Message, false); Debug.LogError(e); }
    }

    // ---- helpers
    static void Check(string what, bool ok) { if (ok) pass++; else fail++; res.AppendLine((ok ? "PASS  " : "FAIL  ") + what); Debug.Log("[VrEvidenceTest] " + (ok ? "PASS " : "FAIL ") + what); }
    static T Get<T>(object o, string f) => (T)o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
    static void SetF(object o, string f, object v) => o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, v);
    static bool TalkHeld(InterrogationManager m) => (bool)typeof(InterrogationManager).GetMethod("TalkHeld", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(m, null);
    static void Send() { if (left != null) InputSystem.QueueStateEvent(left, ls); if (right != null) InputSystem.QueueStateEvent(right, rs); }
    static void Press(UnityEngine.InputSystem.Key k, bool down) => InputSystem.QueueStateEvent(kb, down ? new KeyboardState(k) : new KeyboardState());
    static void Btn(ref XRSimulatedControllerState s, ControllerButton b, bool on) { s = s.WithButton(b, on); if (b == ControllerButton.TriggerButton) s.trigger = on ? 1 : 0; if (b == ControllerButton.GripButton) s.grip = on ? 1 : 0; }
    static void Aim(ref XRSimulatedControllerState s, Transform space, Vector3 world, Vector3 at)
    {
        s.devicePosition = space.InverseTransformPoint(world);
        s.deviceRotation = Quaternion.Inverse(space.rotation) * Quaternion.LookRotation(at - world);
        s.isTracked = true; s.trackingState = 3;
    }

    static void Shot(Camera cam, string name)
    {
        Canvas.ForceUpdateCanvases();
        const int W = 1920, H = 1080;
        var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(W * 2, H * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = big; cam.Render(); cam.targetTexture = null;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 0) { sRGB = true });
        Graphics.Blit(big, rt); RenderTexture.ReleaseTemporary(big);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(outDir, $"{++shotNo:00}_{name}.jpg"), tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
    }

    static void Build(Camera cam, EvidenceManager em, InterrogationManager mgr)
    {
        EvidenceItem lantern = null; foreach (var it in em.items) if (it && it.id == "lantern") lantern = it;
        var rig = Object.FindAnyObjectByType<PlayerLocomotion>().transform;
        var space = cam.transform.parent;
        var sidebar = InterrogationSidebar.Instance;
        bool lang0 = GameLanguage.Chinese;
        Vector3 c = lantern.Center;
        Vector3 toP = rig.position - c; toP.y = 0; toP.Normalize();
        Vector3 Eye() => cam.transform.position;
        Vector3 HandR() => Eye() + cam.transform.right * 0.22f - Vector3.up * 0.35f + cam.transform.forward * 0.25f;
        Vector3 HandL() => Eye() - cam.transform.right * 0.22f - Vector3.up * 0.35f + cam.transform.forward * 0.25f;

        plan.Add(() =>
        {
            res.AppendLine($"VR controller test, {System.DateTime.Now:yyyy-MM-dd HH:mm}, lantern at {c:F2}");
            oldBehaviour = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            oldBg = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;   // batch mode never has focus
            SetF(mgr, "waiting", true);   // never record or send a question in this test
            // stand 1.3 m from the lantern, looking 30 deg above it (head gaze off it: only the ray may pick it)
            Vector3 stand = c + toP * 1.3f; stand.y = 0; rig.position += stand - new Vector3(Eye().x, 0, Eye().z);
            cam.transform.rotation = Quaternion.LookRotation(Quaternion.AngleAxis(-18f, Vector3.Cross(Vector3.up, c - Eye())) * (c - Eye()));
            Check("no controllers yet: desktop texts", Get<bool>(em, "desktop"));
            left = InputSystem.AddDevice<XRSimulatedController>("SimLeft"); InputSystem.SetDeviceUsage(left, UnityEngine.InputSystem.CommonUsages.LeftHand);
            right = InputSystem.AddDevice<XRSimulatedController>("SimRight"); InputSystem.SetDeviceUsage(right, UnityEngine.InputSystem.CommonUsages.RightHand);
            kb = InputSystem.AddDevice<Keyboard>("TestKeyboard");
            ls = default; rs = default;
            Aim(ref rs, space, HandR(), c);                       // right hand points at the lantern
            Aim(ref ls, space, HandL(), HandL() + Vector3.down);  // left hand points at the floor
            Send(); wait = 3;
        });
        plan.Add(() =>
        {
            Check("controllers present: VR texts", !Get<bool>(em, "desktop"));
            Check("head gaze is off the lantern (only the ray can pick it)", Get<EvidenceItem>(em, "gazed") != lantern);
            Check("right ray points at the lantern", Get<EvidenceItem>(em, "pointed") == lantern);
            var label = GameObject.Find("EvidenceLabel"); var ring = GameObject.Find("EvidenceRing");
            Check("floating prompt over it says grip / trigger", label && label.activeSelf && label.GetComponentInChildren<UnityEngine.UI.Text>().text is string lt && (lt.Contains("rigger") || lt.Contains("扳机")));
            Check("highlight ring under it", ring && ring.activeSelf);
            Check("it is brightened (property block)", lantern.Model.GetComponentInChildren<Renderer>().HasPropertyBlock());
            Check("right ray drawn", GameObject.Find("Evidence pointer RightHand").transform.GetChild(0).gameObject.activeSelf);
            Shot(cam, "point_at_lantern");
            Btn(ref rs, ControllerButton.TriggerButton, true); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("trigger on the pointed lantern picks it up", em.Current == lantern);
            Check("that trigger press does not start a question", EvidenceManager.TalkBlocked && !TalkHeld(mgr));
            var card = GameObject.Find("EvidenceCard"); string t = card ? card.GetComponentInChildren<UnityEngine.UI.Text>().text : "";
            Check("card hint shows controller buttons (A / X, B / Y, right stick)", t.Contains("<b>A</b>") && t.Contains("<b>B</b>") && (t.Contains("stick") || t.Contains("摇杆")));
            var dim = Get<GameObject>(em, "dimGo"); var panel = Get<GameObject>(em, "panelGo"); var hint = GameObject.Find("EvidenceHint");
            Check("close-up backdrop shown (view dimmed, panel behind model and card)", dim && dim.activeSelf && panel && panel.activeSelf);
            Check("opening hint toast not shown over the close-up", !(hint && hint.activeSelf));
            cam.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up));
            wait = 3;
        });
        plan.Add(() => { Shot(cam, "examine_vr_card"); Btn(ref rs, ControllerButton.TriggerButton, false); Send(); wait = 2; });
        // every piece, turned all the way round and tipped both ways: no vertex of the model may land on the card
        plan.Add(() =>
        {
            var up = typeof(EvidenceManager).GetMethod("UpdateCloseUp", BindingFlags.NonPublic | BindingFlags.Instance);
            var close = typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance);
            var held = em.Current;
            foreach (var it in em.items)
            {
                close.Invoke(em, new object[] { it });
                var holder = Get<Transform>(em, "holder"); var card = (RectTransform)GameObject.Find("EvidenceCard").transform;
                float tilt0 = Get<float>(em, "tilt"); int hits = 0, n = 0; float worst = float.MinValue;
                foreach (float tl in new[] { -30f, tilt0, 85f })
                    for (float sp = 0; sp < 360; sp += 15)
                    {
                        SetF(em, "spin", sp); SetF(em, "tilt", tl); SetF(em, "manualTurn", true); SetF(em, "snap", true);
                        up.Invoke(em, new object[] { cam.transform });
                        var cs = new Vector3[4]; card.GetWorldCorners(cs);
                        float cl = float.MaxValue, cb = float.MaxValue, ct = float.MinValue;
                        foreach (var w in cs) { var q = cam.WorldToScreenPoint(w); cl = Mathf.Min(cl, q.x); cb = Mathf.Min(cb, q.y); ct = Mathf.Max(ct, q.y); }
                        foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
                        {
                            var m4 = mf.transform.localToWorldMatrix; var vs = mf.sharedMesh.vertices;
                            for (int vi = 0; vi < vs.Length; vi += 7)
                            {
                                var q = cam.WorldToScreenPoint(m4.MultiplyPoint3x4(vs[vi])); n++;
                                if (q.y >= cb && q.y <= ct) { worst = Mathf.Max(worst, q.x - cl); if (q.x > cl) hits++; }
                            }
                        }
                    }
                Check($"{it.id}: turned 360 deg at 3 tips, model never on the card (closest {-worst:F0} px left of it, {n} vertex samples)", hits == 0);
                SetF(em, "tilt", tilt0); SetF(em, "manualTurn", false);
            }
            close.Invoke(em, new object[] { held }); wait = 2;
        });
        float spin0 = 0, yaw0 = 0;
        plan.Add(() =>
        {
            Check("trigger released: talk free again", !EvidenceManager.TalkBlocked);
            spin0 = Get<float>(em, "spin"); yaw0 = rig.eulerAngles.y;
            rs.primary2DAxis = new Vector2(1f, 0.4f); Send(); wait = 20;
        });
        plan.Add(() =>
        {
            float d = Mathf.DeltaAngle(spin0, Get<float>(em, "spin"));
            Check($"right stick turns the held piece ({d:F0} deg in 20 frames)", Mathf.Abs(d) > 40f && Get<bool>(em, "manualTurn"));
            Check("no snap turn while holding", Mathf.Abs(Mathf.DeltaAngle(yaw0, rig.eulerAngles.y)) < 0.1f);
            Shot(cam, "turned_with_stick");
            rs.primary2DAxis = Vector2.zero; Btn(ref rs, ControllerButton.PrimaryButton, true); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("A held while holding: push to talk (shows the piece)", TalkHeld(mgr));
            Btn(ref rs, ControllerButton.PrimaryButton, false); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("A released: not talking", !TalkHeld(mgr));
            Btn(ref rs, ControllerButton.SecondaryButton, true); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("B puts it down", em.Current == null);
            Check("backdrop gone when put down", !Get<GameObject>(em, "dimGo").activeSelf && !Get<GameObject>(em, "panelGo").activeSelf);
            Check("B did not switch the language", GameLanguage.Chinese == lang0);
            Btn(ref rs, ControllerButton.SecondaryButton, false);
            Aim(ref rs, space, HandR(), HandR() + Vector3.down);   // both hands at the floor now
            Send(); wait = 2;
        });
        plan.Add(() =>
        {
            cam.transform.rotation = Quaternion.LookRotation(c - Eye());   // look at it (head gaze only)
            wait = 2;
        });
        plan.Add(() =>
        {
            Check("looking at it (no ray on it): gazed", Get<EvidenceItem>(em, "gazed") == lantern && Get<EvidenceItem>(em, "pointed") == null);
            Btn(ref ls, ControllerButton.GripButton, true); Send(); wait = 2;
        });
        plan.Add(() => { Check("left grip picks up the piece looked at", em.Current == lantern); Btn(ref ls, ControllerButton.GripButton, false); Send(); wait = 2; });
        plan.Add(() => { Btn(ref ls, ControllerButton.GripButton, true); Send(); wait = 2; });
        plan.Add(() => { Check("grip again puts it down", em.Current == null); Btn(ref ls, ControllerButton.GripButton, false); Send(); wait = 2; });
        bool exp0 = false;
        plan.Add(() => { Btn(ref rs, ControllerButton.GripButton, true); Send(); wait = 2; });
        plan.Add(() =>
        {
            Check("right grip picks it up", em.Current == lantern);
            Btn(ref rs, ControllerButton.GripButton, false); exp0 = sidebar && sidebar.Expanded;
            Btn(ref ls, ControllerButton.SecondaryButton, true); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("Y puts it down", em.Current == null);
            Check("Y did not open / close the notes", !sidebar || sidebar.Expanded == exp0);
            Btn(ref ls, ControllerButton.SecondaryButton, false); Send(); wait = 2;
        });
        plan.Add(() => { yaw0 = rig.eulerAngles.y; rs.primary2DAxis = new Vector2(1f, 0f); Send(); wait = 3; });
        plan.Add(() =>
        {
            Check($"not holding: right stick snap-turns as before ({Mathf.DeltaAngle(yaw0, rig.eulerAngles.y):F0} deg)", Mathf.Abs(Mathf.DeltaAngle(yaw0, rig.eulerAngles.y)) > 40f);
            rs.primary2DAxis = Vector2.zero; Send(); wait = 3;
        });
        plan.Add(() =>
        {
            cam.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) + Vector3.up * 0.3f);   // look away from everything
            Btn(ref rs, ControllerButton.TriggerButton, true); Send(); wait = 2;
        });
        plan.Add(() =>
        {
            Check("trigger with nothing pointed: push to talk as before", TalkHeld(mgr) && em.Current == null);
            Btn(ref rs, ControllerButton.TriggerButton, false); Send(); wait = 2;
        });
        // ---- keyboard and mouse: controllers removed
        plan.Add(() => { InputSystem.RemoveDevice(left); InputSystem.RemoveDevice(right); left = right = null; cam.transform.rotation = Quaternion.LookRotation(c - Eye()); wait = 3; });
        plan.Add(() =>
        {
            Check("controllers removed: desktop texts", Get<bool>(em, "desktop"));
            var label = GameObject.Find("EvidenceLabel");
            Check("desktop prompt says click / E", label && label.activeSelf && label.GetComponentInChildren<UnityEngine.UI.Text>().text.Contains("E"));
            Press(UnityEngine.InputSystem.Key.E, true); wait = 2;
        });
        plan.Add(() =>
        {
            Check("E picks up the piece looked at", em.Current == lantern);
            var card = GameObject.Find("EvidenceCard"); string t = card ? card.GetComponentInChildren<UnityEngine.UI.Text>().text : "";
            Check("desktop card hint: Space / Enter, E or click", t.Contains("Space") || t.Contains("空格"));
            cam.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up));
            Press(UnityEngine.InputSystem.Key.E, false); wait = 3;
        });
        // ---- keyboard rotation of the held piece (2026-12-08): arrows and W A S D turn / tip it; walking and the suspect switch wait
        var dm = Object.FindAnyObjectByType<DesktopMode>();
        bool dmLive = dm && Get<bool>(dm, "desktop") && Get<Transform>(dm, "yawT");
        int tgt0 = 0; Vector3 pos0 = Vector3.zero; float tilt0 = 0;
        System.Action<UnityEngine.InputSystem.Key, int> Hold = (k, frames) =>
        {
            spin0 = Get<float>(em, "spin"); tilt0 = Get<float>(em, "tilt"); pos0 = rig.position; tgt0 = dmLive ? Get<int>(dm, "target") : 0;
            Press(k, true); wait = frames;
        };
        System.Func<bool> Stayed = () => (rig.position - pos0).sqrMagnitude < 1e-6f;
        plan.Add(() =>
        {
            Shot(cam, "examine_desktop_card");
            var card = GameObject.Find("EvidenceCard"); string t = card ? card.GetComponentInChildren<UnityEngine.UI.Text>().text : "";
            Check("desktop card hint names the turn keys (A / D, arrows, W / S)", (t.Contains("Left") || t.Contains("左右方向键")) && (t.Contains("Up") || t.Contains("上下方向键")) && t.Contains("<b>A</b>") && t.Contains("<b>W</b>"));
            Check("EvidenceManager.HoldingOnDesktop while holding on desktop", EvidenceManager.HoldingOnDesktop && !EvidenceManager.HoldingWithController);
            Hold(UnityEngine.InputSystem.Key.RightArrow, 20);
        });
        plan.Add(() =>
        {
            float d = Mathf.DeltaAngle(spin0, Get<float>(em, "spin"));
            Check($"Right arrow turns the held piece ({d:F0} deg in 20 frames, stick would give {EvidenceManager.TurnSpeed * 20f / 30f:F0})", d > 40f && Get<bool>(em, "manualTurn"));
            Check(dmLive ? "Right arrow did not switch suspect while holding" : "Right arrow suspect switch (DesktopMode not live in this run, skipped)", !dmLive || Get<int>(dm, "target") == tgt0);
            Hold(UnityEngine.InputSystem.Key.LeftArrow, 20);
        });
        plan.Add(() =>
        {
            float d = Mathf.DeltaAngle(spin0, Get<float>(em, "spin"));
            Check($"Left arrow turns it back ({d:F0} deg)", d < -40f);
            Check(dmLive ? "Left arrow did not switch suspect while holding" : "Left arrow suspect switch (skipped)", !dmLive || Get<int>(dm, "target") == tgt0);
            Hold(UnityEngine.InputSystem.Key.UpArrow, 12);
        });
        plan.Add(() =>
        {
            float d = Get<float>(em, "tilt") - tilt0;
            Check($"Up arrow tips it (tilt {tilt0:F0} -> {Get<float>(em, "tilt"):F0}, same sign as stick up)", d < -15f || Get<float>(em, "tilt") <= -29.9f);
            Hold(UnityEngine.InputSystem.Key.DownArrow, 12);
        });
        plan.Add(() =>
        {
            float d = Get<float>(em, "tilt") - tilt0;
            Check($"Down arrow tips it the other way (tilt {tilt0:F0} -> {Get<float>(em, "tilt"):F0})", d > 15f || Get<float>(em, "tilt") >= 84.9f);
            Hold(UnityEngine.InputSystem.Key.D, 20);
        });
        plan.Add(() =>
        {
            Check($"D turns the held piece ({Mathf.DeltaAngle(spin0, Get<float>(em, "spin")):F0} deg)", Mathf.DeltaAngle(spin0, Get<float>(em, "spin")) > 40f);
            Check("D does not walk while holding", Stayed());
            Hold(UnityEngine.InputSystem.Key.A, 20);
        });
        plan.Add(() =>
        {
            Check($"A turns it the other way ({Mathf.DeltaAngle(spin0, Get<float>(em, "spin")):F0} deg)", Mathf.DeltaAngle(spin0, Get<float>(em, "spin")) < -40f);
            Check("A does not walk while holding", Stayed());
            Hold(UnityEngine.InputSystem.Key.W, 12);
        });
        plan.Add(() =>
        {
            Check($"W tips it (tilt {tilt0:F0} -> {Get<float>(em, "tilt"):F0})", Get<float>(em, "tilt") - tilt0 < -15f || Get<float>(em, "tilt") <= -29.9f);
            Check("W does not walk while holding", Stayed());
            Hold(UnityEngine.InputSystem.Key.S, 12);
        });
        plan.Add(() =>
        {
            Check($"S tips it back (tilt {tilt0:F0} -> {Get<float>(em, "tilt"):F0})", Get<float>(em, "tilt") - tilt0 > 15f || Get<float>(em, "tilt") >= 84.9f);
            Check("S does not walk while holding", Stayed());
            Check("still holding the lantern after all turn keys (none of them puts it down)", em.Current == lantern);
            Press(UnityEngine.InputSystem.Key.D, false); wait = 2;
        });
        plan.Add(() =>
        {
            float a = Get<float>(em, "spin"); spin0 = a; wait = 6;
        });
        plan.Add(() =>
        {
            Check("keys released: the piece stays where it was turned (no auto-spin after a manual turn)", Mathf.Abs(Mathf.DeltaAngle(spin0, Get<float>(em, "spin"))) < 0.5f);
            Shot(cam, "turned_with_keys");
            Press(UnityEngine.InputSystem.Key.Space, true); wait = 2;
        });
        plan.Add(() => { Check("Space while holding: push to talk", TalkHeld(mgr)); Press(UnityEngine.InputSystem.Key.Space, false); wait = 2; });
        plan.Add(() => { Check("Space released", !TalkHeld(mgr)); Press(UnityEngine.InputSystem.Key.E, true); wait = 2; });
        plan.Add(() => { Check("E puts it down", em.Current == null); Press(UnityEngine.InputSystem.Key.E, false); wait = 2; });
        plan.Add(() => { Check("put down: HoldingOnDesktop off", !EvidenceManager.HoldingOnDesktop); Hold(UnityEngine.InputSystem.Key.S, 10); });
        plan.Add(() =>
        {
            Check($"not holding: S walks again ({(rig.position - pos0).magnitude:F2} m)", !Stayed());
            Hold(UnityEngine.InputSystem.Key.RightArrow, 2);
        });
        plan.Add(() =>
        {
            Check(dmLive ? "not holding: Right arrow switches suspect as before" : "not holding: arrow suspect switch (skipped)", !dmLive || Get<int>(dm, "target") != tgt0);
            Press(UnityEngine.InputSystem.Key.RightArrow, false); wait = 30;
        });
        // the tunic keeps its face-up starting pose, then turns with the keys
        EvidenceItem tunic = null; foreach (var it in em.items) if (it && it.id == "tunic") tunic = it;
        var closeM = typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance);
        plan.Add(() =>
        {
            closeM.Invoke(em, new object[] { tunic });
            Check($"tunic picked up: face-up start pose (tilt {Get<float>(em, "tilt"):F0} = {tunic.examineFaceTilt:F0}, no manual turn)", Get<bool>(em, "faceUp") && Mathf.Abs(Get<float>(em, "tilt") - tunic.examineFaceTilt) < 0.01f && !Get<bool>(em, "manualTurn"));
            wait = 3;
        });
        plan.Add(() =>
        {
            GameLanguage.Set(true); wait = 3;
        });
        plan.Add(() => { Shot(cam, "tunic_desktop_card_zh"); GameLanguage.Set(false); wait = 3; });
        plan.Add(() => { Shot(cam, "tunic_desktop_card_en"); Hold(UnityEngine.InputSystem.Key.RightArrow, 15); });
        plan.Add(() =>
        {
            Check($"tunic: Right arrow turns it ({Mathf.DeltaAngle(spin0, Get<float>(em, "spin")):F0} deg)", Get<bool>(em, "manualTurn") && Mathf.DeltaAngle(spin0, Get<float>(em, "spin")) > 25f);
            Press(UnityEngine.InputSystem.Key.RightArrow, false); wait = 2;
        });
        plan.Add(() => { Shot(cam, "tunic_turned_with_keys"); closeM.Invoke(em, new object[] { null }); wait = 2; });
        plan.Add(() =>
        {
            if (GameLanguage.Chinese != lang0) GameLanguage.Set(lang0);
            InputSystem.RemoveDevice(kb);
            InputSystem.settings.editorInputBehaviorInPlayMode = oldBehaviour; InputSystem.settings.backgroundBehavior = oldBg;
            SetF(mgr, "waiting", false);
        });
    }
}
