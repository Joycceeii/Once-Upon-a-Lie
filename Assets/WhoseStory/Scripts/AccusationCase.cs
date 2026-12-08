using UnityEngine;

namespace WhoseStory
{
    // Put this in a scene to give AccusationController a case file (StreamingAssets/WhoseStory/<caseFile>, JSON):
    // a multi-step accusation with its own questions, answers, endings and "what really happened".
    // Scenes without it (the mirror case, Interrogation.unity) keep the original accusation unchanged.
    public class AccusationCase : MonoBehaviour
    {
        public string caseFile = "wuzhuang_case.json";
    }
}
