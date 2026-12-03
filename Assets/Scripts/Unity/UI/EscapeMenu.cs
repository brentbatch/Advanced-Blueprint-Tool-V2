using Assets.Scripts.Unity.UI;
using TMPro;
using UnityEngine;
using static Assets.Scripts.Unity.UI.BlueprintUi;

namespace Assets.Scripts.Unity
{
    public class EscapeMenu : MonoBehaviour
    {
        internal const string UpstreamReleaseUrl = "https://github.com/brentbatch/Advanced-Blueprint-Tool-V2/releases/tag/v2.0.12";

        public Canvas canvas { get; private set; }
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        internal Transform MenuRoot => root;

        private RectTransform root;
        private GameObject pausePanel;
        private SettingsMenu settings;

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
            ConfigureOverlay(canvas, 100);
            foreach (Transform legacy in transform)
                legacy.gameObject.SetActive(false);

            root = Rect(transform, "Pause Menu");
            Fill(root);
            Backdrop(root);
            RectTransform frame = Frame(root, "Pause Frame", 450, 447);
            pausePanel = frame.parent.gameObject;
            HeaderStripe(frame);

            TMP_Text title = Label(frame, Application.productName, 27, Ink);
            Place(title.rectTransform, Vector2.up, Vector2.one, 25, -79, -95, -25);
            TMP_Text version = Label(frame, "v" + Application.version, 13, Muted);
            version.alignment = TextAlignmentOptions.MidlineRight;
            Place(version.rectTransform, Vector2.one, Vector2.one, -92, -78, -26, -26);

            AddPauseButton(frame, "继续编辑", Toggle, 97, 52, primary: true);
            AddPauseButton(frame, "设置", Settings, 159, 50);
            var author = AddPauseButton(frame, "原作者", Help, 219, 74);
            TMP_Text label = author.GetComponentInChildren<TMP_Text>();
            Place(label.rectTransform, Vector2.up, Vector2.one, 10, -44, -10, -4);
            TMP_Text release = Label(author.transform, "BrentBatch · GitHub", 14, Muted);
            release.alignment = TextAlignmentOptions.Center;
            Place(release.rectTransform, Vector2.zero, Vector2.right, 10, 7, -10, 31);
            var quit = AddPauseButton(frame, "退出工具", Quit, 304, 48);
            quit.GetComponentInChildren<TMP_Text>().color = Danger;
            Vector2 bottom = new Vector2(0.5f, 0f);
            RectTransform key = Rect(frame, "Escape Shortcut");
            Place(key, bottom, bottom, -59, 26, -28, 51);
            AddKeyCap(key, "Esc");
            TMP_Text hint = Label(frame, "返回编辑", 14, Ink);
            Place(hint.rectTransform, bottom, bottom, -21, 23, 76, 54);

            root.gameObject.SetActive(false);
        }

        private static UnityEngine.UI.Button AddPauseButton(RectTransform frame, string caption,
            System.Action click, float top, float height, bool primary = false)
        {
            var button = CreateButton(frame, caption, click, primary);
            button.GetComponentInChildren<TMP_Text>().fontSize = 21;
            Place((RectTransform)button.transform, Vector2.up, Vector2.one, 24, -top - height, -24, -top);
            return button;
        }

        internal void AttachSettings(SettingsMenu settingsMenu) => settings = settingsMenu;

        public void Toggle()
        {
            if (settings != null && settings.IsOpen)
            {
                BackToPause();
                return;
            }

            bool open = !IsOpen;
            root.gameObject.SetActive(open);
            pausePanel.SetActive(true);
            GameController.CursorFocusUI(open);
        }

        public void Help() => Application.OpenURL(UpstreamReleaseUrl);

        public void Settings()
        {
            if (settings == null)
                return;

            pausePanel.SetActive(false);
            settings.Open();
        }

        internal void BackToPause()
        {
            settings.Close();
            pausePanel.SetActive(true);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
