using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;

namespace Assets.Scripts.Unity.UI
{
    public sealed class SettingsMenu : MonoBehaviour
    {
        private const string PreferenceKey = "AdvancedBlueprintTool.Settings";

        [Serializable]
        private sealed class Options
        {
            public bool borderless;
            public int width;
            public int height;
            public int quality;
            public bool simplified;
            public int wires;
            public float sensitivity;
            public float speed;
            public bool invert;
            public bool focus;
            public float focusDistance;

            public Options Copy() => (Options)MemberwiseClone();
        }

        private GameController game;
        private Options defaults;
        private RectTransform window;
        private GameObject displayPage;
        private GameObject controlsPage;
        private Button displayTab;
        private Button controlsTab;
        private TMP_Dropdown language;
        private TMP_Dropdown windowMode;
        private TMP_Dropdown resolution;
        private TMP_Dropdown quality;
        private TMP_Dropdown simplified;
        private TMP_Dropdown wiring;
        private Slider sensitivity;
        private Slider speed;
        private TMP_Dropdown invert;
        private TMP_Dropdown autoFocus;
        private Slider focusDistance;
        private TMP_Text status;
        private List<Vector2Int> resolutions;

        public bool IsOpen => window != null && window.gameObject.activeSelf;

        internal void Initialize(GameController controller, Transform parent, Action back)
        {
            game = controller;
            defaults = Capture();
            if (PlayerPrefs.HasKey(PreferenceKey))
            {
                Options saved = defaults.Copy();
                try
                {
                    JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(PreferenceKey), saved);
                    Apply(saved);
                }
                catch (ArgumentException)
                {
                    Debug.LogWarning("The saved blueprint tool settings could not be read.");
                }
            }
            Build(parent, back);
        }

        public void Open()
        {
            window.gameObject.SetActive(true);
            ShowOptions(Capture());
            language.SetValueWithoutNotify(EditorLanguage.IsEnglish ? 1 : 0);
            SelectPage(false);
            EditorLanguage.SetText(status, "");
        }

        public void Close() => window.gameObject.SetActive(false);

        private Options Capture() => new Options
        {
            borderless = Screen.fullScreenMode != FullScreenMode.Windowed,
            width = Screen.width,
            height = Screen.height,
            quality = QualitySettings.GetQualityLevel(),
            simplified = game.potatoMode,
            wires = (int)game.Connections.Mode,
            sensitivity = game.playerController.mouseSensitivity,
            speed = game.playerController.movementSpeed,
            invert = game.playerController.invertY,
            focus = game.playerController.snapToCreation,
            focusDistance = game.playerController.distanceToSnap
        };

        private void Apply(Options options)
        {
            if (options.width >= 640 && options.height >= 400 && options.width <= 8192 && options.height <= 8192)
            {
                FullScreenMode mode = options.borderless ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                if (Screen.fullScreenMode != mode || Screen.width != options.width || Screen.height != options.height)
                    Screen.SetResolution(options.width, options.height, mode);
            }
            if (options.quality >= 0 && options.quality < QualitySettings.names.Length &&
                QualitySettings.GetQualityLevel() != options.quality)
                QualitySettings.SetQualityLevel(options.quality, true);

            game.potatoMode = options.simplified;
            if (options.wires >= 0 && options.wires <= (int)ConnectionMode.Blueprint)
                game.Connections.SetMode((ConnectionMode)options.wires);
            PlayerController player = game.playerController;
            player.mouseSensitivity = Mathf.Clamp(options.sensitivity, 1f, 100f);
            player.movementSpeed = Mathf.Clamp(options.speed, 5f, 80f);
            player.invertY = options.invert;
            player.snapToCreation = options.focus;
            player.distanceToSnap = Mathf.Clamp(options.focusDistance, 5f, 160f);
        }

        private void Save()
        {
            Vector2Int size = resolutions[resolution.value];
            var options = new Options
            {
                borderless = windowMode.value == 1,
                width = size.x,
                height = size.y,
                quality = quality.value,
                simplified = simplified.value == 1,
                wires = wiring.value,
                sensitivity = sensitivity.value,
                speed = speed.value,
                invert = invert.value == 1,
                focus = autoFocus.value == 1,
                focusDistance = focusDistance.value
            };
            Apply(options);
            PlayerPrefs.SetString(PreferenceKey, JsonUtility.ToJson(options));
            PlayerPrefs.Save();
            EditorLanguage.SetText(status, "设置已保存");
        }

        private void ShowOptions(Options options)
        {
            Vector2Int current = new Vector2Int(Mathf.Max(options.width, 640), Mathf.Max(options.height, 400));
            resolutions = Screen.resolutions.Select(size => new Vector2Int(size.width, size.height))
                .Where(size => size.x >= 800 && size.y >= 450)
                .Concat(new[] { new Vector2Int(960, 600), new Vector2Int(1280, 720), new Vector2Int(1280, 800), current })
                .Distinct().OrderBy(size => size.x).ThenBy(size => size.y).ToList();
            resolution.ClearOptions();
            resolution.AddOptions(resolutions.Select(size => $"{size.x} × {size.y}").ToList());
            resolution.SetValueWithoutNotify(resolutions.IndexOf(current));
            windowMode.SetValueWithoutNotify(options.borderless ? 1 : 0);
            quality.SetValueWithoutNotify(options.quality);
            simplified.SetValueWithoutNotify(options.simplified ? 1 : 0);
            wiring.SetValueWithoutNotify(options.wires);
            sensitivity.value = options.sensitivity;
            speed.value = options.speed;
            invert.SetValueWithoutNotify(options.invert ? 1 : 0);
            autoFocus.SetValueWithoutNotify(options.focus ? 1 : 0);
            focusDistance.value = options.focusDistance;
        }

        private void SelectPage(bool display)
        {
            displayPage.SetActive(display);
            controlsPage.SetActive(!display);
            SelectTab(displayTab, display);
            SelectTab(controlsTab, !display);
        }

        private void Build(Transform parent, Action back)
        {
            RectTransform frame = Frame(parent, "Settings Window", 1128f, 667f);
            window = (RectTransform)frame.parent;
            HeaderStripe(frame);
            TMP_Text heading = Label(frame, "设置", 34, Ink);
            Place(heading.rectTransform, Vector2.up, Vector2.one, 25, -78, -315, -22);

            TMP_Text languageLabel = Label(frame, "语言", 16, Ink);
            Place(languageLabel.rectTransform, Vector2.up, Vector2.up, 239, -65, 326, -27);
            language = CreateDropdown(frame, new List<string> { "简体中文", "English" }, EditorLanguage.IsEnglish ? 1 : 0);
            language.name = "Language";
            Place((RectTransform)language.transform, Vector2.up, Vector2.up, 325, -65, 492, -27);
            language.onValueChanged.AddListener(choice => EditorLanguage.Select(choice == 1));

            controlsTab = CreateButton(frame, "控制", () => SelectPage(false));
            displayTab = CreateButton(frame, "显示与图形", () => SelectPage(true));
            Place((RectTransform)controlsTab.transform, Vector2.up, Vector2.up, 23, -122, 158, -78);
            Place((RectTransform)displayTab.transform, Vector2.up, Vector2.up, 163, -122, 313, -78);

            RectTransform page = Rect(frame, "Display Settings");
            Place(page, Vector2.zero, Vector2.one, 23, 72, -23, -121);
            PaintSurface(page.gameObject.AddComponent<Image>(), Well);
            displayPage = page.gameObject;
            RectTransform windowControls = Column(page, "显示", false);
            RectTransform graphics = Column(page, "图形", true);
            windowMode = Option(windowControls, 0, "窗口模式", "窗口", "无边框全屏");
            resolution = Option(windowControls, 1, "分辨率", "当前");
            quality = Option(graphics, 0, "图形质量", QualitySettings.names.Select(QualityName).ToArray());
            simplified = Option(graphics, 1, "简化零件贴图", "关闭", "开启");
            TMP_Text note = Label(graphics, "载入蓝图时生效", 13, Muted);
            Place(note.rectTransform, Vector2.up, Vector2.one, 19, -137, -18, -116);
            wiring = Option(windowControls, 2, "连线显示", "隐藏", "所选零件", "整张蓝图");

            page = Rect(frame, "Control Settings");
            Place(page, Vector2.zero, Vector2.one, 23, 72, -23, -121);
            PaintSurface(page.gameObject.AddComponent<Image>(), Well);
            controlsPage = page.gameObject;
            RectTransform camera = Column(page, "镜头与定位", false);
            sensitivity = Range(camera, 0, "鼠标灵敏度", 1, 100);
            speed = Range(camera, 1, "镜头移动速度", 5, 80);
            invert = Option(camera, 2, "反转垂直视角", "关闭", "开启");
            autoFocus = Option(camera, 3, "载入后定位蓝图", "关闭", "开启");
            focusDistance = Range(camera, 4, "定位距离", 5, 160);
            RectTransform shortcuts = Column(page, "快捷键", true);
            Shortcut(shortcuts, 0, "切换工具组", "Tab");
            Shortcut(shortcuts, 1, "选择当前组的功能", "1–6");
            Shortcut(shortcuts, 2, "上一个或下一个功能", "滚轮");
            Shortcut(shortcuts, 3, "交互或执行功能", "E");
            Shortcut(shortcuts, 4, "释放鼠标", "C");
            Shortcut(shortcuts, 5, "移动镜头", "W A S D");
            Shortcut(shortcuts, 6, "回到视口或菜单", "Esc");
            Shortcut(shortcuts, 7, "撤销 / 重做", "Ctrl+Z / Ctrl+Y");

            Button reset = CreateButton(frame, "恢复默认", () =>
            {
                ShowOptions(defaults);
                EditorLanguage.SetText(status, "点应用保存默认设置");
            });
            Place((RectTransform)reset.transform, Vector2.one, Vector2.one, -143, -65, -23, -27);

            status = Label(frame, "", 14, Muted);
            Place(status.rectTransform, Vector2.zero, Vector2.right, 23, 18, -255, 57);
            Button backButton = CreateButton(frame, "返回", back);
            Button apply = CreateButton(frame, "应用", Save, primary: true);
            Place((RectTransform)backButton.transform, Vector2.right, Vector2.right, -143, 17, -23, 56);
            Place((RectTransform)apply.transform, Vector2.one, Vector2.one, -270, -65, -151, -27);
            window.gameObject.SetActive(false);
        }

        private static RectTransform Column(RectTransform page, string caption, bool right)
        {
            RectTransform column = Rect(page, caption);
            Place(column, new Vector2(right ? 0.5f : 0f, 0f), new Vector2(right ? 1f : 0.5f, 1f),
                14, 14, -14, -13);
            TMP_Text title = Label(column, caption, 16, Muted);
            Place(title.rectTransform, Vector2.up, Vector2.one, 18, -36, -18, -2);
            RectTransform content = Rect(column, "Rows");
            Place(content, Vector2.zero, Vector2.one, 0, 0, 0, -40);
            return content;
        }

        private static void Shortcut(RectTransform page, int index, string caption, string key)
        {
            RectTransform holder = Row(page, index, caption);
            RectTransform cap = Rect(holder, "Key");
            Place(cap, Vector2.zero, Vector2.one, 0, 4, 0, -4);
            AddKeyCap(cap, key);
            cap.GetComponentInChildren<TMP_Text>().fontSize = 16f;
        }

        private static string QualityName(string name) => name switch
        {
            "Low" => "低",
            "Medium" => "中",
            "High" => "高",
            _ => name
        };

        private static RectTransform Row(RectTransform page, int index, string caption)
        {
            RectTransform row = Rect(page, caption);
            float top = 52f * index;
            Place(row, Vector2.up, Vector2.one, 18, -top - 50, -18, -top);
            TMP_Text title = Label(row, caption, 16, Ink);
            Place(title.rectTransform, Vector2.zero, new Vector2(0.49f, 1f), 0, 0, -6, 0);
            RectTransform line = Rect(row, "Divider");
            Place(line, Vector2.up, Vector2.one, 0, -1, 0, 0);
            Image divider = line.gameObject.AddComponent<Image>();
            divider.color = Border;
            divider.raycastTarget = false;
            RectTransform control = Rect(row, "Control");
            Place(control, new Vector2(0.52f, 0f), Vector2.one, 0, 5, 0, -5);
            return control;
        }

        private static TMP_Dropdown Option(RectTransform page, int index, string caption, params string[] choices)
        {
            TMP_Dropdown field = CreateDropdown(Row(page, index, caption), new List<string>(choices), 0);
            Fill((RectTransform)field.transform);
            return field;
        }

        private static Slider Range(RectTransform page, int index, string caption, int min, int max)
        {
            RectTransform control = Row(page, index, caption);
            Slider slider = CreateSlider(control, min, max);
            Fill((RectTransform)slider.transform, 1f);
            ((RectTransform)slider.transform).offsetMax = new Vector2(-49f, -8f);
            ((RectTransform)slider.transform).offsetMin = new Vector2(0f, 8f);
            TMP_Text value = Label(control, "", 16, Accent);
            value.alignment = TextAlignmentOptions.MidlineRight;
            Place(value.rectTransform, Vector2.right, Vector2.one, -46, 0, 0, 0);
            slider.onValueChanged.AddListener(number => value.text = number.ToString("0"));
            value.text = slider.value.ToString("0");
            return slider;
        }
    }
}
