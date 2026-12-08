// Opens the garden case scene in the editor: Unity.exe -projectPath <WuzhuangCase> -executeMethod OpenInterrogationGarden.Open
// (also Tools > Garden > Open Interrogation_Garden)
using UnityEditor;
using UnityEditor.SceneManagement;

public static class OpenInterrogationGarden
{
    [MenuItem("Tools/Garden/Open Interrogation_Garden")]
    public static void Open() => EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
}
