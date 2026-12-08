// Koi in the Jiangnan pond (look pass 8, 2026-12-07). Scene art only: LavishSetup builds the fish cards and the ripple
// particle system and fills in this component. Each fish follows its own smooth closed loop inside the pond outline
// (two sine terms per axis, kept within ~60% of the pond radius), turns to face where it is going, and now and then
// noses up to the surface, which sends out a ripple ring. Fish 1 trails fish 0 as a pair. A few rings also rise from
// fish the player cannot see. Cost: 5 small cards, one particle system with at most ~16 live rings.
using UnityEngine;

public class KoiSwim : MonoBehaviour
{
    public Vector3 centre = new Vector3(3.65f, 0, -6.75f);
    public Vector2 radii = new Vector2(2.45f, 2.55f);
    public Vector3 loopCentre = new Vector3(3.7f, 0, -6.1f);   // the open water is north of the pavilion
    public Vector2 loopSize = new Vector2(1.7f, 1.0f);           // half extents of the loops before they are kept in the pond
    public Vector3 pavilion = new Vector3(3.95f, 0, -7.9f);
    public float pavilionRadius = 1.45f, rim = 0.78f;           // keep out of the pavilion base, inside 78% of the pond outline
    public float y = 0.036f;
    public Renderer[] fish;
    public ParticleSystem ripples;
    public int seed = 7;

    struct Path { public float cx, cz, a1, a2, b1, b2, w2, p1, p2, q1, q2, rate, s, lag; public float nextRise; }
    Path[] paths;
    MaterialPropertyBlock mpb;
    static readonly int SwimId = Shader.PropertyToID("_Swim"), PhaseId = Shader.PropertyToID("_Phase");
    float nextStray;

    void Awake()
    {
        var rng = new System.Random(seed);
        float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        paths = new Path[fish.Length];
        for (int i = 0; i < fish.Length; i++)
        {
            var p = new Path
            {
                cx = R(-0.45f, 0.45f), cz = R(-0.25f, 0.25f),   // each fish its own loop, so they do not bunch
                a1 = R(0.38f, 0.48f), a2 = R(0.08f, 0.14f), b1 = R(0.36f, 0.46f), b2 = R(0.08f, 0.14f),
                w2 = rng.Next(2, 4), p1 = R(0, 6.28f), p2 = R(0, 6.28f), q1 = R(0, 6.28f), q2 = R(0, 6.28f),
                rate = R(0.075f, 0.1f) * (rng.Next(2) == 0 ? -1 : 1), s = R(0, 6.28f), nextRise = R(2, 9)
            };
            if (i == 1 && fish.Length > 1) { p = paths[0]; p.lag = 0.28f; p.nextRise = R(4, 10); }   // the pair
            paths[i] = p;
        }
        mpb = new MaterialPropertyBlock();
        nextStray = R(3, 6);
        Step(0);
    }

    Vector3 At(in Path p, float s)
    {
        float x = p.a1 * Mathf.Sin(s + p.p1) + p.a2 * Mathf.Sin(p.w2 * s + p.p2);
        float z = p.b1 * Mathf.Cos(s + p.q1) + p.b2 * Mathf.Cos(p.w2 * s + p.q2);
        return Keep(new Vector3(loopCentre.x + p.cx + loopSize.x * x / 0.6f, y, loopCentre.z + p.cz + loopSize.y * z / 0.6f));
    }

    // the pond outline of ArtSource/jiangnan/build_jiangnan.py (pond_r): pull a point inside 'rim' of it, then out of the pavilion
    Vector3 Keep(Vector3 q)
    {
        float dx = (q.x - centre.x) / radii.x, dz = (q.z - centre.z) / radii.y, th = Mathf.Atan2(dz, dx);
        float pr = 1f + 0.10f * Mathf.Sin(2 * th + 0.7f) + 0.06f * Mathf.Sin(3 * th + 2.1f) + 0.04f * Mathf.Sin(5 * th + 0.3f);
        float rho = Mathf.Sqrt(dx * dx + dz * dz) / pr;
        if (rho > rim) { float k = rim / rho; q.x = centre.x + (q.x - centre.x) * k; q.z = centre.z + (q.z - centre.z) * k; }
        var d = new Vector2(q.x - pavilion.x, q.z - pavilion.z);
        if (d.magnitude < pavilionRadius) { d = d.normalized * pavilionRadius; q.x = pavilion.x + d.x; q.z = pavilion.z + d.y; }
        return q;
    }

    void Update() { Step(Time.deltaTime); }

    void Step(float dt)
    {
        float t = Time.time;
        for (int i = 0; i < fish.Length; i++)
        {
            ref var p = ref paths[i];
            // speed breathes: a fish glides, then gives a few strokes (the body wave follows the speed)
            float surge = 0.65f + 0.35f * Mathf.Sin(t * 0.37f + i * 1.9f) + 0.15f * Mathf.Sin(t * 1.3f + i);
            if (i == 1 && fish.Length > 1) p.s = paths[0].s; else p.s += p.rate * surge * dt;
            float s = p.s - Mathf.Sign(p.rate) * p.lag;
            Vector3 pos = At(p, s), ahead = At(p, s + Mathf.Sign(p.rate) * 0.02f);
            if (i == 1) { var side = Vector3.Cross(Vector3.up, ahead - pos).normalized; pos = Keep(pos + side * 0.22f); ahead = Keep(ahead + side * 0.22f); }
            var tr = fish[i].transform;
            tr.position = pos;
            var dir = ahead - pos; dir.y = 0;
            if (dir.sqrMagnitude > 1e-8) tr.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            fish[i].GetPropertyBlock(mpb);
            mpb.SetFloat(SwimId, Mathf.Clamp01(surge)); mpb.SetFloat(PhaseId, i * 2.1f);
            fish[i].SetPropertyBlock(mpb);
            if (ripples && dt > 0 && t > p.nextRise)
            {
                Ring(pos + tr.forward * tr.localScale.z * 0.55f, 1f);   // just past the nose
                p.nextRise = t + 5f + 6f * Hash(t + i);
            }
        }
        if (ripples && dt > 0 && t > nextStray)   // a fish out of sight rising somewhere else in the pond
        {
            float a = Hash(t) * 6.28f, k = Mathf.Sqrt(Hash(t + 3.1f)) * 0.6f;
            Ring(Keep(new Vector3(loopCentre.x + loopSize.x * k * Mathf.Cos(a), y, loopCentre.z + loopSize.y * k * Mathf.Sin(a))), 0.7f);
            nextStray = t + 3f + 4f * Hash(t + 7.7f);
        }
    }

    void Ring(Vector3 at, float strength)
    {
        var e = new ParticleSystem.EmitParams { position = at, applyShapeToPosition = false, startSize = 0.42f * strength };
        ripples.Emit(e, 1);
        e.startSize = 0.28f * strength; e.startLifetime = 2.4f;   // a second, smaller ring inside the first
        ripples.Emit(e, 1);
    }

    static float Hash(float x) { x = Mathf.Sin(x * 12.9898f) * 43758.5453f; return x - Mathf.Floor(x); }
}
