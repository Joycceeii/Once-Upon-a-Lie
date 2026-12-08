// The game's display / dialogue language (English or Simplified Chinese), shared by every panel and the suspects.
//  - remembered in PlayerPrefs between runs
//  - command line "-lang zh" / "-lang en" (or env WHOSESTORY_LANG) sets it for this run only, without saving (used by checks)
//  - Changed fires after every switch; subscribers must unsubscribe in OnDestroy (the event outlives scene reloads)
using System;
using UnityEngine;

namespace WhoseStory
{
    public static class GameLanguage
    {
        const string PrefKey = "WhoseStory.Language";
        static bool loaded, chinese, temporary;

        public static event Action Changed;

        public static bool Chinese { get { Load(); return chinese; } }

        /// <summary>pick the English or the Chinese string for the current language</summary>
        public static string T(string en, string zh) => Chinese ? zh : en;

        public static void Set(bool zh)
        {
            Load();
            if (zh == chinese) return;
            chinese = zh;
            if (!temporary) { PlayerPrefs.SetInt(PrefKey, zh ? 1 : 0); PlayerPrefs.Save(); }
            Debug.Log($"[WhoseStory] language: {(zh ? "中文" : "English")}");
            Changed?.Invoke();
        }

        public static void Toggle() => Set(!Chinese);

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            chinese = PlayerPrefs.GetInt(PrefKey, 0) == 1;
            string forced = Environment.GetEnvironmentVariable("WHOSESTORY_LANG");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-lang") forced = args[i + 1];
            if (forced == "zh" || forced == "en") { chinese = forced == "zh"; temporary = true; }
        }
    }
}
