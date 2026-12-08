// Editor check of the model choice: which model answers, what happens when a model's key is missing (no API call is made).
//   Unity -batchmode -quit -projectPath <WuzhuangCase> -executeMethod ModelCheck.Run
// Report: _models/courtyard_atlas/model_check.txt
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using WhoseStory;

public static class ModelCheck
{
    public static void Run()
    {
        var sb = new StringBuilder();
        var settings = AssetDatabase.LoadAssetAtPath<OpenAiSettings>("Assets/WhoseStory/OpenAiSettings.asset");
        string old = PlayerPrefs.GetString("WhoseStory.ChatModel", "");
        foreach (string choice in new[] { "", "openai gpt-5.4-mini", "minimax MiniMax-M3", "qwen qwen-plus" })
        {
            PlayerPrefs.SetString("WhoseStory.ChatModel", choice);
            Reset(settings);
            sb.AppendLine($"saved choice '{choice}': uses {settings.ActiveProvider.id} {settings.ActiveModel}, note '{settings.FallbackNote}', choice index {settings.ChoiceIndex}");
        }
        PlayerPrefs.SetString("WhoseStory.ChatModel", ""); Reset(settings);
        for (int i = 0; i < 4; i++) { settings.CycleModel(); sb.AppendLine($"press {i + 1}: {settings.ActiveProvider.id} {settings.ActiveModel} (saved '{PlayerPrefs.GetString("WhoseStory.ChatModel", "")}')"); }
        foreach (var p in OpenAiSettings.Providers) sb.AppendLine($"key file for {p.id}: {(OpenAiSettings.FindKeyFile(p) != null ? "found" : "missing")}");
        if (old.Length > 0) PlayerPrefs.SetString("WhoseStory.ChatModel", old); else PlayerPrefs.DeleteKey("WhoseStory.ChatModel");
        PlayerPrefs.Save(); Reset(settings);
        File.WriteAllText(Path.Combine(GardenSetup.AtlasDir, "model_check.txt"), sb.ToString(), Encoding.UTF8);
        EditorApplication.Exit(0);
    }

    static void Reset(OpenAiSettings s)
    {
        var f = typeof(OpenAiSettings).GetField("choiceRead", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        f.SetValue(s, false);
    }
}
