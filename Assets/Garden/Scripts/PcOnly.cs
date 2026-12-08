// Turns its GameObject off on Android (Quest standalone): used for effects that cost too much on the headset's GPU,
// such as the Bloom volume (look pass 5). The glowing fruit keep their halo meshes, so they still read as lit.
using UnityEngine;

public class PcOnly : MonoBehaviour
{
    void Awake() { if (Application.platform == RuntimePlatform.Android) gameObject.SetActive(false); }
}
