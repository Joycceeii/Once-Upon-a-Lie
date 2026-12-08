// Walking around the Wuzhuang courtyard (on the XR Origin; added by EvidenceSetup).
//  Headset: left stick = smooth move in the direction you look (flat), right stick left/right = snap turn 45 deg
//           (the left stick scrolls the notes instead while they are open)
//  Flat screen: W A S D (or the arrow keys are kept for switching suspects) moves; turning stays on the right mouse button
//  (not while a piece of evidence is held: W A S D turn that piece then, EvidenceManager.HoldingOnDesktop)
//  Stays inside the courtyard walls and walks around blockers (suspects, trees, furniture), circles on the ground.
//  No-walk areas (the pond) are polygons on the ground; walk corridors (the two zigzag bridges) and walk areas (the
//  water pavilion's platform) are exempt from them. A step that would end in a no-walk area slides along it (x or z alone) or is not taken.
//  Off while the case file, the accusation or the typed-question box is up.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using WhoseStory;

public class PlayerLocomotion : MonoBehaviour
{
    public float speed = 1.4f, snapAngle = 45f;
    [Tooltip("walkable rectangle on the ground: x min, x max, z min, z max")]
    public Vector4 bounds = new Vector4(-8.1f, 6.8f, -10.1f, 8.5f);
    [Tooltip("x, z = centre on the ground, w = radius (y unused)")]
    public List<Vector4> blockers = new List<Vector4>();
    public float bodyRadius = 0.25f;
    [Tooltip("no-walk areas: each a closed polygon on the ground (x, z), given as one flat list; noWalkCounts = points per polygon")]
    public List<Vector2> noWalkPoints = new List<Vector2>();
    public List<int> noWalkCounts = new List<int>();
    [Tooltip("walkable corridors through the no-walk areas (bridges): segment a.x, a.z, b.x, b.z")]
    public List<Vector4> corridors = new List<Vector4>();
    public float corridorHalfWidth = 0.3f;
    [Tooltip("walkable round areas inside the no-walk areas (the water pavilion's platform): x, z = centre, w = radius (y unused)")]
    public List<Vector4> walkAreas = new List<Vector4>();

    InputAction move, turn; bool turnReady = true;
    Transform cam;
    InterrogationManager manager;

    void Start()
    {
        cam = Camera.main ? Camera.main.transform : null;
        manager = FindFirstObjectByType<InterrogationManager>();
        move = new InputAction("Move", InputActionType.Value);
        move.AddBinding("<XRController>{LeftHand}/primary2DAxis");
        move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        move.Enable();
        turn = new InputAction("SnapTurn", InputActionType.Value);
        turn.AddBinding("<XRController>{RightHand}/primary2DAxis");
        turn.Enable();
    }

    void OnDestroy() { move?.Dispose(); turn?.Dispose(); }

    bool Locked =>
        CaseFilePanel.IsOpen || AccusationController.Active || DesktopMode.Typing ||
        EvidenceManager.HoldingOnDesktop ||   // flat screen: W A S D turn the held piece then
        (InterrogationSidebar.Instance && InterrogationSidebar.Instance.Expanded && !DesktopMode.IsDesktop);   // left stick scrolls the notes

    void Update()
    {
        if (!cam) { cam = Camera.main ? Camera.main.transform : null; if (!cam) return; }
        if (Locked) { turnReady = true; return; }

        // snap turn about the head (not while a piece of evidence is held: the right stick turns that piece)
        float tx = EvidenceManager.HoldingWithController ? 0f : turn.ReadValue<Vector2>().x;
        if (Mathf.Abs(tx) < 0.3f) turnReady = true;
        else if (turnReady && Mathf.Abs(tx) > 0.7f)
        {
            turnReady = false;
            transform.RotateAround(new Vector3(cam.position.x, 0, cam.position.z), Vector3.up, Mathf.Sign(tx) * snapAngle);
        }

        Vector2 v = move.ReadValue<Vector2>();
        if (v.sqrMagnitude < 0.04f) return;
        v = Vector2.ClampMagnitude(v, 1f);
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(cam.up, Vector3.up);
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        Vector3 step = (fwd * v.y + right * v.x) * speed * Time.deltaTime;

        // the head is what must stay clear (room-scale: the head can be away from the origin)
        Vector3 head = new Vector3(cam.position.x, 0, cam.position.z);
        transform.position += Step(head, step) - head;
    }

    Vector3 Resolve(Vector3 p)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var b in AllBlockers())
            {
                Vector3 c = new Vector3(b.x, 0, b.z); float r = b.w + bodyRadius;
                Vector3 d = p - c; d.y = 0; float m = d.magnitude;
                if (m < r) p = c + (m > 1e-3f ? d / m : Vector3.forward) * r;
            }
            p.x = Mathf.Clamp(p.x, bounds.x, bounds.y); p.z = Mathf.Clamp(p.z, bounds.z, bounds.w);
        }
        return p;
    }

    // where the head ends up after trying to move by `step` from `head`
    public Vector3 Step(Vector3 head, Vector3 step)
    {
        Vector3 to = Resolve(head + step);
        if (!Walkable(to) && Walkable(head))   // (if the head is already in a no-walk area, let it walk out)
        {
            Vector3 a = Resolve(head + new Vector3(step.x, 0, 0)), b = Resolve(head + new Vector3(0, 0, step.z));
            bool wa = Walkable(a), wb = Walkable(b);
            to = wa && wb ? ((a - head).sqrMagnitude >= (b - head).sqrMagnitude ? a : b) : wa ? a : wb ? b : head;
        }
        return to;
    }

    public bool Walkable(Vector3 p)
    {
        if (!InNoWalk(p.x, p.z)) return true;
        foreach (var w in walkAreas)
            if ((p.x - w.x) * (p.x - w.x) + (p.z - w.z) * (p.z - w.z) <= w.w * w.w) return true;
        foreach (var c in corridors)
        {
            Vector2 a = new Vector2(c.x, c.y), d = new Vector2(c.z, c.w) - a, q = new Vector2(p.x, p.z);
            float t = Mathf.Clamp01(Vector2.Dot(q - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
            if ((q - (a + d * t)).sqrMagnitude <= corridorHalfWidth * corridorHalfWidth) return true;
        }
        return false;
    }

    bool InNoWalk(float x, float z)
    {
        int k0 = 0;
        foreach (int n in noWalkCounts)
        {
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = noWalkPoints[k0 + i], b = noWalkPoints[k0 + j];
                if ((a.y > z) != (b.y > z) && x < (b.x - a.x) * (z - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            if (inside) return true;
            k0 += n;
        }
        return false;
    }

    IEnumerable<Vector4> AllBlockers()
    {
        foreach (var b in blockers) yield return b;
        if (manager && manager.characters != null)
            foreach (var c in manager.characters) if (c) { var q = c.transform.position; yield return new Vector4(q.x, 0, q.z, 0.45f); }
    }
}
