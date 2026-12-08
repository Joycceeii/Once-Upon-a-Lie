// One piece of evidence in the Wuzhuang garden (built by EvidenceSetup: Tools > Garden > Add Evidence).
// The visible model is the child named "Model"; EvidenceManager handles looking at it, examining it and showing it to a suspect.
//   nameEn / nameZh, descEn / descZh : what the player reads in the close-up (only what can be seen, no conclusions)
//   modelNote                        : English words put in front of the question when the player shows it to a suspect
//   radius                           : rough size in metres (how far off-centre the gaze may be and still pick it)
using UnityEngine;

public class EvidenceItem : MonoBehaviour
{
    public string id = "striker";
    public string nameEn = "Golden striker", nameZh = "金击子";
    [TextArea(2, 5)] public string descEn = "", descZh = "";
    [TextArea(1, 3)] public string modelNote = "";
    public float radius = 0.2f;
    /// <summary>close-up starts with the model's long axis (local X) across the view instead of keeping its pose on the
    /// ground, and is shown this much bigger (lantern v2: its long tassel made the drum read small and end-on)</summary>
    public bool examineSideOn = false;
    public float examineScale = 1f;
    /// <summary>close-up holds the piece up like a page: the model's top (local +Y, the side that faces up where it lies)
    /// turned toward the eyes, first turned examineFaceYaw degrees about its own up so the right edge is at the top.
    /// It sways a little instead of turning round by itself; the right stick still turns and tips it.
    /// (tunic 2026-12-08: the jade-green stain on its front was seen side-on)</summary>
    public bool examineFaceUp = false;
    public float examineFaceYaw = 0f;
    public float examineFaceTilt = 12f;

    /// <summary>examined at least once this round</summary>
    public bool Found { get; set; }

    public string DisplayName => WhoseStory.GameLanguage.T(nameEn, nameZh);
    public string Description => WhoseStory.GameLanguage.T(descEn, descZh);

    public Transform Model { get { var m = transform.Find("Model"); return m ? m : transform; } }

    /// <summary>centre of the model's bounds (the gaze aims here)</summary>
    public Vector3 Center
    {
        get
        {
            var rs = Model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return transform.position;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }
    }
}
