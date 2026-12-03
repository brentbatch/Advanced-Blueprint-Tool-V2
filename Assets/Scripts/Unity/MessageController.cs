using System;
using System.Collections;
using Assets.Scripts.Localization;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity
{
    public class MessageController : MonoBehaviour
    {
        [SerializeField] private GameObject BackGroundPanel;
        [SerializeField] private GameObject WarningMessagePanel;

        [SerializeField] private GameObject OkMessagePanel;
        [SerializeField] private GameObject OkCancelMessagePanel;
        [SerializeField] private GameObject YesNoMessagePanel;

        private Action OnOkMessageOk;
        private Action OnOkCancelMessageOk;
        private Action OnOkCancelMessageCancel;
        private Action OnYesNoMessageYes;
        private Action OnYesNoMessageNo;
        internal bool HasDialog => BackGroundPanel.activeSelf;
        

        private void Awake()
        {
            BackGroundPanel.SetActive(false);
            WarningMessagePanel.SetActive(false);
            OkMessagePanel.SetActive(false);
            OkCancelMessagePanel.SetActive(false);
            YesNoMessagePanel.SetActive(false);

            if (BackGroundPanel.TryGetComponent(out Image dimmer))
                dimmer.color = new Color32(16, 19, 19, 178);
            Skin(WarningMessagePanel);
            Skin(OkMessagePanel);
            Skin(OkCancelMessagePanel);
            Skin(YesNoMessagePanel);

            var btn = OkMessagePanel.transform.Find("Button").GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                OkMessagePanel.SetActive(false);
                BackGroundPanel.SetActive(false);
                OnOkMessageOk?.Invoke();
            });

            btn = OkCancelMessagePanel.transform.Find("Panel").Find("OkButton").GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                OkCancelMessagePanel.SetActive(false);
                BackGroundPanel.SetActive(false);
                OnOkCancelMessageOk?.Invoke();
            });
            btn = OkCancelMessagePanel.transform.Find("Panel").Find("CancelButton").GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                OkCancelMessagePanel.SetActive(false);
                BackGroundPanel.SetActive(false);
                OnOkCancelMessageCancel?.Invoke();
            });

            btn = YesNoMessagePanel.transform.Find("Panel").Find("YesButton").GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                YesNoMessagePanel.SetActive(false);
                BackGroundPanel.SetActive(false);
                OnYesNoMessageYes?.Invoke();
            });
            btn = YesNoMessagePanel.transform.Find("Panel").Find("NoButton").GetComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                YesNoMessagePanel.SetActive(false);
                BackGroundPanel.SetActive(false);
                OnYesNoMessageNo?.Invoke();
            });
        }

        private static void Skin(GameObject dialog)
        {
            if (dialog.TryGetComponent(out Image background))
                PaintSurface(background, Panel);
            foreach (TMP_Text text in dialog.GetComponentsInChildren<TMP_Text>(true))
            {
                text.color = Ink;
                text.richText = false;
            }
            foreach (Button button in dialog.GetComponentsInChildren<Button>(true))
            {
                bool primary = button.name == "YesButton" || button.name == "OkButton" || button.name == "Button";
                PaintSurface(button.image, primary ? Accent : Surface);
                TMP_Text caption = button.GetComponentInChildren<TMP_Text>(true);
                if (caption != null)
                {
                    SetText(caption, primary ? "确定" : "取消");
                    caption.color = primary ? AccentInk : Ink;
                }
            }
        }

        internal bool TryDismiss()
        {
            if (!HasDialog)
                return false;
            if (YesNoMessagePanel.activeSelf)
                YesNoMessagePanel.transform.Find("Panel/NoButton").GetComponent<Button>().onClick.Invoke();
            else if (OkCancelMessagePanel.activeSelf)
                OkCancelMessagePanel.transform.Find("Panel/CancelButton").GetComponent<Button>().onClick.Invoke();
            else if (OkMessagePanel.activeSelf)
                OkMessagePanel.transform.Find("Button").GetComponent<Button>().onClick.Invoke();
            return true;
        }

        private Coroutine fadeCoroutine;
        public void WarningMessage(string message) => WarningMessage(message, 2); // unity editor doesn't like optional parameters
        public void WarningMessage(string message, float fade) => WarningMessage((UiText)message, fade);

        internal void WarningMessage(UiText message, float fade = 2)
        {
            var TMPText = WarningMessagePanel.transform.Find("Text").GetComponent<TMP_Text>();
            SetText(TMPText, message);
            if (fadeCoroutine != null) StopCoroutine(fadeCoroutine);
            TMPText.color = Ink;
            fadeCoroutine = StartCoroutine(FadeAfter(fade));
            WarningMessagePanel.SetActive(true);
        }

        IEnumerator FadeAfter(float fadeTime)
        {
            yield return new WaitForSeconds(fadeTime);
            var text = WarningMessagePanel.transform.Find("Text").GetComponent<TMP_Text>();
            var color = text.color;
            while (color.a > 0f)
            {
                color.a = Mathf.Max(0, color.a - 5f * Time.unscaledDeltaTime);
                text.color = color;
                yield return null;
            }
            WarningMessagePanel.SetActive(false);
        }

        public void OkMessage(string message) => OkMessage(message, null);
        public void OkMessage(string message, Action okAction)
        {
            OnOkMessageOk = okAction;
            SetText(OkMessagePanel.transform.Find("Text").GetComponent<TMP_Text>(), message);
            OkMessagePanel.SetActive(true);
            BackGroundPanel.SetActive(true);
        }

        public void OkCancelMessage(string message) => OkCancelMessage(message, null, null);
        public void OkCancelMessage(string message, Action okAction, Action cancelAction)
        {
            OnOkCancelMessageOk = okAction;
            OnOkCancelMessageCancel = cancelAction;

            SetText(OkCancelMessagePanel.transform.Find("Text").GetComponent<TMP_Text>(), message);
            OkCancelMessagePanel.SetActive(true);
            BackGroundPanel.SetActive(true);

        }

        public void YesNoMessage(string message) => YesNoMessage(message, null, null);
        public void YesNoMessage(string message, Action yesAction, Action noAction) =>
            YesNoMessage((UiText)message, yesAction, noAction);

        internal void YesNoMessage(UiText message, Action yesAction, Action noAction)
        {
            OnYesNoMessageYes = yesAction;
            OnYesNoMessageNo = noAction;

            SetText(YesNoMessagePanel.transform.Find("Text").GetComponent<TMP_Text>(), message);
            YesNoMessagePanel.SetActive(true);
            BackGroundPanel.SetActive(true);
        }
    }
}
