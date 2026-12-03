using System;
using TMPro;
using Assets.Scripts.Localization;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;

namespace Assets.Scripts.Unity
{
    internal sealed class HotbarButton
    {
        public RectTransform RectTransform { get; }

        private readonly Button button;
        private readonly Image face;
        private readonly Image icon;
        private readonly TMP_Text caption;
        private readonly TMP_Text key;
        private readonly Image keyPlate;

        public HotbarButton(Transform parent, string name, Action click)
        {
            button = CreateButton(parent, "", click);
            button.name = name;
            RectTransform = (RectTransform)button.transform;
            PaintSlot(button.image, Border);
            RectTransform inside = Rect(RectTransform, "Slot Face");
            Fill(inside, 2f);
            inside.SetAsFirstSibling();
            face = inside.gameObject.AddComponent<Image>();
            PaintSlot(face, Panel);
            face.raycastTarget = false;

            caption = button.GetComponentInChildren<TMP_Text>();
            caption.fontSize = 13f;
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 10f;
            caption.fontSizeMax = 13f;
            Place(caption.rectTransform, Vector2.zero, Vector2.right, 3, 7, -3, 28);
            RectTransform art = Rect(RectTransform, "Tool Icon");
            Vector2 top = new Vector2(0.5f, 1f);
            Place(art, top, top, -20, -48, 20, -8);
            icon = art.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            RectTransform number = Rect(RectTransform, "Slot Number");
            Vector2 bottom = new Vector2(0.5f, 0f);
            Place(number, bottom, bottom, -12, -9, 12, 9);
            keyPlate = number.gameObject.AddComponent<Image>();
            PaintSurface(keyPlate, Well);
            keyPlate.raycastTarget = false;
            key = Label(number, "", 13, Ink);
            key.alignment = TextAlignmentOptions.Center;
            Fill(key.rectTransform);
        }

        public void Set(Sprite sprite, string name, bool selected, int shortcut)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            EditorLanguage.SetText(caption, name);
            caption.color = selected ? AccentInk : Ink;
            button.image.color = selected ? new Color32(255, 240, 179, 255) : Border;
            face.color = selected ? Accent : Panel;
            key.text = shortcut.ToString();
            keyPlate.color = selected ? new Color32(255, 174, 44, 255) : Well;
            key.color = selected ? AccentInk : Ink;
            RectTransform.gameObject.SetActive(true);
        }
    }
}
