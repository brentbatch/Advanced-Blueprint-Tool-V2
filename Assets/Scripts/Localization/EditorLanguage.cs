using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;

namespace Assets.Scripts.Localization
{
    internal readonly struct UiText
    {
        private readonly string source;
        private readonly object[] arguments;
        private readonly Func<string> value;

        public string Source => source ?? "";
        internal bool UpdatesWithLanguage => value != null || arguments != null || EditorLanguage.HasTranslation(Source);

        internal UiText(string source, object[] arguments = null, Func<string> value = null)
        {
            this.source = source;
            this.arguments = arguments;
            this.value = value;
        }

        public static implicit operator UiText(string source) => new UiText(source);

        public override string ToString()
        {
            if (value != null)
                return value() ?? "";
            string translated = EditorLanguage.Translate(Source);
            return arguments == null ? translated : string.Format(CultureInfo.InvariantCulture, translated, arguments);
        }
    }

    internal static class EditorLanguage
    {
        private const string Preference = "AdvancedBlueprintTool.Language";
        private static Dictionary<string, string> english;

        public static bool IsEnglish { get; private set; }
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadPreference()
        {
            IsEnglish = PlayerPrefs.GetString(Preference, "zh-Hans") == "en";
        }

        public static void Select(bool useEnglish)
        {
            if (useEnglish == IsEnglish)
                return;
            IsEnglish = useEnglish;
            PlayerPrefs.SetString(Preference, useEnglish ? "en" : "zh-Hans");
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private static Dictionary<string, string> English
        {
            get
            {
                if (english != null)
                    return english;
                TextAsset catalog = Resources.Load<TextAsset>("Localization/English");
                english = catalog == null ? new Dictionary<string, string>() :
                    JsonConvert.DeserializeObject<Dictionary<string, string>>(catalog.text) ?? new Dictionary<string, string>();
                return english;
            }
        }

        public static string Translate(string source) =>
            IsEnglish && !string.IsNullOrEmpty(source) && English.TryGetValue(source, out string translated) ? translated : source;

        internal static bool HasTranslation(string source) => !string.IsNullOrEmpty(source) && English.ContainsKey(source);

        public static UiText Format(FormattableString text) => new UiText(text.Format, text.GetArguments());

        public static UiText Live(Func<string> value) => new UiText("", value: value);

        public static void SetText(TMP_Text label, UiText text)
        {
            LanguageBinding binding = label.GetComponent<LanguageBinding>();
            if (binding == null && !text.UpdatesWithLanguage)
            {
                label.text = text.ToString();
                return;
            }
            (binding ?? label.gameObject.AddComponent<LanguageBinding>()).Set(() => label.text = text.ToString());
        }

        public static void Bind(Behaviour control, Action refresh)
        {
            var binding = control.GetComponent<LanguageBinding>() ?? control.gameObject.AddComponent<LanguageBinding>();
            binding.Set(refresh);
        }
    }
}
