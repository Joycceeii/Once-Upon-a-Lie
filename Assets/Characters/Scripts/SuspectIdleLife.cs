// Small idle movements for the suspects in the garden (owner 2026-12-07: "角色小动作", and the weapons in front of faces).
// Added to the line-up by EvidenceSetup (Assets/Garden/Editor). Everything is additive on top of the Animator pose, in LateUpdate
// before SuspectTells (120), so a tell (tail up, ear flap, grip freeze) still plays over it and the ears/tail follow the head.
//  - looks at the player (the main camera); glances at whoever of the others is speaking; now and then a glance aside
//  - breathing (chest), a slow weight shift (spine), per character:
//      wukong : restless, quick glances, a head cock now and then
//      bajie  : big slow belly breaths, sleepy sway, an occasional yawn (jaw + head back)
//      shaseng: steady, rare glances, a small nod
//  - weapon lean: the hand holding the rake / spade is turned so the shaft leans out and back, away from the face
// No Animator controller or clip is changed; disable the component to get the old pose back.
using UnityEngine;
using WhoseStory;

[DefaultExecutionOrder(115)]
public class SuspectIdleLife : MonoBehaviour
{
    public string who = "wukong";
    [Header("Look")]
    public float maxYaw = 50f, maxPitch = 22f, lookSpeed = 4f;
    public Vector2 glanceEvery = new Vector2(5f, 10f);
    [Header("Body")]
    public float breathDegrees = 1.2f, breathRate = 0.22f, swayDegrees = 1.2f, swayRate = 0.11f;
    [Header("Weapon")]
    public HumanBodyBones weaponHand = HumanBodyBones.LastBone;   // LastBone: none
    public float weaponOut = 9f, weaponBack = 5f;

    Animator anim; Transform head, neck, chest, spine, jaw, hand;
    float yaw, pitch, glanceT, glanceEnd, fidgetT, fidget, fidgetLen; Vector3 glanceDir; int fidgetKind;
    InterrogationCharacter self; InterrogationManager mgr;

    void Start()
    {
        anim = GetComponent<Animator>();
        if (!anim) { enabled = false; return; }
        head = anim.GetBoneTransform(HumanBodyBones.Head); neck = anim.GetBoneTransform(HumanBodyBones.Neck);
        chest = anim.GetBoneTransform(HumanBodyBones.Chest); if (!chest) chest = anim.GetBoneTransform(HumanBodyBones.Spine);
        spine = anim.GetBoneTransform(HumanBodyBones.Spine); jaw = anim.GetBoneTransform(HumanBodyBones.Jaw);
        if (weaponHand != HumanBodyBones.LastBone) hand = anim.GetBoneTransform(weaponHand);
        self = GetComponent<InterrogationCharacter>(); mgr = FindFirstObjectByType<InterrogationManager>();
        if (who == "wukong") { glanceEvery = new Vector2(2.5f, 5.5f); lookSpeed = 7f; }
        if (who == "bajie") { breathDegrees = 2.0f; breathRate = 0.16f; swayDegrees = 1.8f; lookSpeed = 2.5f; }
        if (who == "shaseng") { glanceEvery = new Vector2(9f, 16f); swayDegrees = 0.6f; lookSpeed = 3f; }
        float seed = (who.GetHashCode() & 0xffff) * 0.001f;
        glanceT = Time.time + Random.Range(glanceEvery.x, glanceEvery.y) + seed % 2f;
        fidgetT = Time.time + Random.Range(6f, 12f);
    }

    void Rot(Transform t, Vector3 worldAxis, float deg) { if (t) t.rotation = Quaternion.AngleAxis(deg, worldAxis) * t.rotation; }

    bool Speaking(InterrogationCharacter c) => c && c.IsSpeaking;

    void LateUpdate()
    {
        if (!head) return;
        float now = Time.time, dt = Time.deltaTime;
        Vector3 up = transform.up, right = transform.right, fwd = transform.forward;

        // ---- where to look
        Vector3 eyes = head.position + up * 0.06f;
        Vector3 target = Camera.main ? Camera.main.transform.position : eyes + fwd;
        bool talking = Speaking(self);
        if (!talking && mgr != null && mgr.characters != null)
            foreach (var c in mgr.characters) if (c && c != self && Speaking(c)) { var a = c.GetComponent<Animator>(); var h = a ? a.GetBoneTransform(HumanBodyBones.Head) : null; target = h ? h.position : c.transform.position + Vector3.up * 1.2f; }
        if (!talking && now > glanceT)
        {
            glanceEnd = now + Random.Range(0.8f, who == "wukong" ? 1.2f : 1.8f);
            glanceT = glanceEnd + Random.Range(glanceEvery.x, glanceEvery.y);
            float side = Random.value < 0.5f ? -1f : 1f;
            glanceDir = Quaternion.AngleAxis(side * Random.Range(25f, 45f), up) * Quaternion.AngleAxis(Random.Range(-4f, 10f), right) * fwd;
        }
        Vector3 dir = (!talking && now < glanceEnd) ? glanceDir : (target - eyes).normalized;
        Vector3 local = transform.InverseTransformDirection(dir);
        float wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxYaw, maxYaw);
        float wantPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -maxPitch, maxPitch);   // + = down
        float k = 1f - Mathf.Exp(-lookSpeed * dt);
        yaw = Mathf.Lerp(yaw, wantYaw, k); pitch = Mathf.Lerp(pitch, wantPitch, k);

        // ---- fidgets
        if (!talking && now > fidgetT && fidget <= 0f)
        {
            fidgetKind = who == "bajie" ? (Random.value < 0.5f ? 1 : 2) : who == "wukong" ? 3 : 4;
            fidgetLen = fidgetKind == 1 ? 2.2f : 1.4f; fidget = fidgetLen;
            fidgetT = now + fidgetLen + Random.Range(who == "wukong" ? 6f : 9f, who == "shaseng" ? 20f : 15f);
        }
        float f = 0f;
        if (fidget > 0f) { fidget -= dt; f = Mathf.Sin(Mathf.Clamp01(1f - fidget / fidgetLen) * Mathf.PI); }

        // ---- body: breath + weight shift
        float breath = Mathf.Sin(now * breathRate * 2f * Mathf.PI);
        float sway = Mathf.Sin(now * swayRate * 2f * Mathf.PI + 1.3f);
        Rot(chest, right, -breathDegrees * breath);
        Rot(spine, fwd, swayDegrees * sway);

        // ---- head and neck (split 40 / 60), plus the fidget
        float extraPitch = 0f, extraRoll = 0f, jawOpen = 0f;
        if (fidgetKind == 1) { extraPitch = -14f * f; jawOpen = 16f * f; }            // bajie: yawn, head back
        if (fidgetKind == 2) { extraRoll = 6f * f; extraPitch = 6f * f; }              // bajie: drowsy head droop
        if (fidgetKind == 3) { extraRoll = 14f * f; }                                  // wukong: head cock
        if (fidgetKind == 4) { extraPitch = 9f * Mathf.Sin(f * Mathf.PI); }            // shaseng: small nod
        Rot(neck, up, yaw * 0.4f); Rot(head, up, yaw * 0.6f);
        Rot(neck, right, pitch * 0.35f); Rot(head, right, pitch * 0.65f + extraPitch);
        Rot(head, fwd, extraRoll);
        if (jaw && jawOpen > 0f) Rot(jaw, right, jawOpen);

        // ---- weapon lean: turn the hand about its own position so the shaft's top goes out to the side and back
        if (hand)
        {
            Vector3 sideOut = weaponHand == HumanBodyBones.LeftHand ? -right : right;
            Vector3 lean = (up * Mathf.Cos(weaponOut * Mathf.Deg2Rad) + sideOut * Mathf.Sin(weaponOut * Mathf.Deg2Rad)).normalized;
            lean = (lean * Mathf.Cos(weaponBack * Mathf.Deg2Rad) - fwd * Mathf.Sin(weaponBack * Mathf.Deg2Rad)).normalized;
            hand.rotation = Quaternion.FromToRotation(up, lean) * hand.rotation;
        }
    }
}
