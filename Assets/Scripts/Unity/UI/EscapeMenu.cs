using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Unity
{
    public class EscapeMenu : MonoBehaviour
    {
        internal const string UpstreamReleaseUrl = "https://github.com/brentbatch/Advanced-Blueprint-Tool-V2/releases/tag/v2.0.12";

        public Canvas canvas { get; private set; }
        public TMP_Text versionText;

        public void Awake()
        {
            canvas = gameObject.GetComponent<Canvas>();
            canvas.enabled = false;

            Transform menu = gameObject.transform.Find("Menu");

            Button backbtn = menu.Find("Back").GetComponent<Button>();
            backbtn.onClick.AddListener(Toggle);

            Button helpBtn = menu.Find("Help").GetComponent<Button>();
            helpBtn.GetComponentInChildren<TMP_Text>().text = "BrentBatch | GitHub";
            helpBtn.onClick.AddListener(Help);

            Button settingsBtn = menu.Find("Settings").GetComponent<Button>();
            settingsBtn.onClick.AddListener(Settings);

            Button quitBtn = menu.Find("Quit").GetComponent<Button>();
            quitBtn.onClick.AddListener(Quit);

            versionText.text = "v"+Application.version;
        }

        public void Toggle()
        {
            canvas.enabled = !canvas.enabled;
            GameController.CursorFocusUI(canvas.enabled);
        }

        public void Help()
        {
            Application.OpenURL(UpstreamReleaseUrl);
        }

        public void Settings()
        {

        }

        public void Quit()
        {
            Application.Quit();
            #if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
            #endif
        }
    }
}
