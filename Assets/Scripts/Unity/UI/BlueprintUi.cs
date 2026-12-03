using System;
using System.Collections.Generic;
using TMPro;
using Assets.Scripts.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Unity.UI
{
    internal static class BlueprintUi
    {
        public static readonly Color32 Panel = new Color32(38, 41, 43, 255);
        public static readonly Color32 Well = new Color32(29, 32, 34, 255);
        public static readonly Color32 Surface = new Color32(56, 61, 63, 255);
        public static readonly Color32 Border = new Color32(83, 89, 91, 255);
        public static readonly Color32 Ink = new Color32(248, 245, 232, 255);
        public static readonly Color32 Muted = new Color32(183, 187, 185, 255);
        public static readonly Color32 Accent = new Color32(255, 198, 59, 255);
        public static readonly Color32 AccentInk = new Color32(43, 34, 20, 255);
        public static readonly Color32 Danger = new Color32(255, 143, 112, 255);
        public static readonly Color32 LibraryPanel = new Color32(36, 61, 74, 255);
        public static readonly Color32 LibraryTile = new Color32(45, 72, 85, 255);
        public static readonly Color32 LibraryBorder = new Color32(77, 103, 114, 255);

        private static Sprite rounded;
        private static Sprite angledSlot;
        private static Sprite stripePattern;
        private static Sprite tabShape;
        private static Texture2D gridTexture;

        public static void CreateOverlay(RectTransform root, int order, bool interactive = false)
        {
            var canvas = root.gameObject.AddComponent<Canvas>();
            ConfigureOverlay(canvas, order);
            if (interactive)
                root.gameObject.AddComponent<GraphicRaycaster>();
        }

        public static void ConfigureOverlay(Canvas canvas, int order)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal;
            var scaler = canvas.GetComponent<CanvasScaler>() ?? canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 800);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        public static void PaintSurface(Image image, Color color)
        {
            if (rounded == null)
                rounded = CreateRoundedSprite(false);
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.color = color;
        }

        public static void PaintSlot(Image image, Color color)
        {
            if (angledSlot == null)
                angledSlot = CreateRoundedSprite(true);
            image.sprite = angledSlot;
            image.type = Image.Type.Sliced;
            image.color = color;
        }

        private static Sprite CreateRoundedSprite(bool oppositeCorners)
        {
            const int size = 32;
            float radius = oppositeCorners ? 11f : 7f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "Blueprint UI surface";
            texture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, radius - Mathf.Min(x + 0.5f, size - x - 0.5f));
                    float dy = Mathf.Max(0f, radius - Mathf.Min(y + 0.5f, size - y - 0.5f));
                    bool cutCorner = !oppositeCorners || (x < size / 2) == (y < size / 2);
                    float coverage = cutCorner ? Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy)) : 1f;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(coverage * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, 100f, 0,
                SpriteMeshType.FullRect, Vector4.one * (radius + 1f));
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        public static void Place(RectTransform rect, Vector2 minAnchor, Vector2 maxAnchor,
            float left, float bottom, float right, float top)
        {
            rect.anchorMin = minAnchor;
            rect.anchorMax = maxAnchor;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        public static void Fill(RectTransform rect, float inset = 0) =>
            Place(rect, Vector2.zero, Vector2.one, inset, inset, -inset, -inset);

        public static RectTransform Backdrop(Transform parent, Action dismiss = null)
        {
            RectTransform cover = Rect(parent, "Backdrop");
            Fill(cover);
            var shade = cover.gameObject.AddComponent<Image>();
            shade.color = new Color32(16, 19, 19, 178);
            if (dismiss != null)
            {
                var button = cover.gameObject.AddComponent<Button>();
                button.targetGraphic = shade;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => dismiss());
            }
            return cover;
        }

        public static RectTransform Frame(Transform parent, string name, float width, float height)
        {
            RectTransform outer = Rect(parent, name);
            outer.sizeDelta = new Vector2(width, height);
            PaintSurface(outer.gameObject.AddComponent<Image>(), Border);
            RectTransform inner = Rect(outer, "Frame Surface");
            Fill(inner, 1.5f);
            PaintSurface(inner.gameObject.AddComponent<Image>(), Panel);
            return inner;
        }

        public static void HeaderStripe(Transform parent, float inset = 0)
        {
            if (stripePattern == null)
            {
                const int width = 16;
                var texture = new Texture2D(width, width, TextureFormat.RGBA32, false);
                texture.name = "Workshop stripe";
                texture.wrapMode = TextureWrapMode.Repeat;
                var data = new Color32[width * width];
                for (int y = 0; y < width; y++)
                    for (int x = 0; x < width; x++)
                        data[x + y * width] = new Color32(255, 255, 255, (byte)((x + y) % width < 6 ? 255 : 15));
                texture.SetPixels32(data);
                texture.Apply(false, true);
                stripePattern = Sprite.Create(texture, new Rect(0, 0, width, width), Vector2.one * 0.5f);
            }
            RectTransform rail = Rect(parent, "Header Stripe");
            Place(rail, Vector2.up, Vector2.one, 10 + inset, -12, -10 - inset, -4);
            Image image = rail.gameObject.AddComponent<Image>();
            image.sprite = stripePattern;
            image.type = Image.Type.Tiled;
            image.color = new Color32(255, 198, 59, 153);
            image.raycastTarget = false;
        }

        public static void SelectTab(Button tab, bool active)
        {
            if (tabShape == null)
            {
                const int width = 48;
                const int height = 26;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.name = "Blueprint UI tab";
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                {
                    float inset = 2f + 6f * y / (height - 1f);
                    for (int x = 0; x < width; x++)
                    {
                        float distance = Mathf.Min(x + 0.5f, width - x - 0.5f);
                        pixels[x + y * width] = new Color32(255, 255, 255,
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(distance - inset) * 255f));
                    }
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                tabShape = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f, 100f, 0,
                    SpriteMeshType.FullRect, new Vector4(12f, 12f, 12f, 12f));
            }
            tab.image.sprite = tabShape;
            tab.image.type = Image.Type.Sliced;
            tab.image.color = active ? Accent : Surface;
            tab.GetComponentInChildren<TMP_Text>().color = active ? AccentInk : Ink;
        }

        public static void AddKeyCap(Transform parent, string key)
        {
            PaintSurface(parent.gameObject.AddComponent<Image>(), Well);
            RectTransform face = Rect(parent, "Key Face");
            Fill(face, 2.5f);
            PaintSurface(face.gameObject.AddComponent<Image>(), Accent);
            TMP_Text keyLabel = Label(face, key, 13f, AccentInk);
            keyLabel.alignment = TextAlignmentOptions.Center;
            Fill(keyLabel.rectTransform, 1f);
            foreach (Image image in parent.GetComponentsInChildren<Image>())
                image.raycastTarget = false;
        }

        public static void AddBlueprintGrid(Transform parent)
        {
            if (gridTexture == null)
            {
                const int size = 384;
                gridTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                gridTexture.name = "Blueprint preview grid";
                gridTexture.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    float level = (float)y / size;
                    for (int x = 0; x < size; x++)
                    {
                        float column = (x - size / 2f) / (1.1f - 0.31f * level);
                        float grid = (y % 20 == 0 || Mathf.Abs(Mathf.Repeat(column, 20f) - 10f) < 0.55f) ? 0.2f : 0f;
                        Color background = Color.Lerp(new Color32(19, 51, 70, 255), new Color32(34, 82, 108, 255), level);
                        pixels[x + y * size] = Color.Lerp(background, new Color32(102, 148, 165, 255), grid);
                    }
                }
                gridTexture.SetPixels32(pixels);
                gridTexture.Apply(false, true);
            }
            RectTransform backgroundRect = Rect(parent, "Blueprint Grid");
            Fill(backgroundRect, 2f);
            RawImage backgroundImage = backgroundRect.gameObject.AddComponent<RawImage>();
            backgroundImage.texture = gridTexture;
            backgroundImage.raycastTarget = false;
        }

        public static TextMeshProUGUI Label(Transform parent, UiText value, float size, Color color)
        {
            var label = (TextMeshProUGUI)Text(parent, value, size, color);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
        }

        public static TMP_Text Text(Transform parent, UiText value, float size, Color color)
        {
            var label = Rect(parent, "Label").gameObject.AddComponent<TextMeshProUGUI>();
            label.fontSize = size;
            label.color = color;
            EditorLanguage.SetText(label, value);
            label.richText = false;
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        public static Button CreateButton(Transform parent, UiText caption, Action click, bool primary = false)
        {
            var rect = Rect(parent, caption.Source);
            Image image = rect.gameObject.AddComponent<Image>();
            PaintSurface(image, primary ? Accent : Surface);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            StyleInteraction(button);

            TMP_Text text = Text(rect, caption, 15, primary ? AccentInk : Ink);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(text.rectTransform, 3);
            return button;
        }

        public static TMP_InputField CreateInput(Transform parent, string value, bool multiline = false)
        {
            var field = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources())
                .GetComponent<TMP_InputField>();
            field.transform.SetParent(parent, false);
            field.gameObject.layer = parent.gameObject.layer;
            field.textComponent.fontSize = multiline ? 14 : 15;
            field.textComponent.richText = false;
            field.textComponent.color = Ink;
            field.textComponent.alignment = multiline ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            field.textComponent.overflowMode = TextOverflowModes.Overflow;
            if (field.placeholder is TMP_Text placeholder)
            {
                placeholder.fontStyle = FontStyles.Normal;
                placeholder.color = Muted;
            }
            PaintSurface((Image)field.targetGraphic, Surface);
            StyleInteraction(field);
            field.richText = false;
            field.customCaretColor = true;
            field.caretColor = Accent;
            field.selectionColor = new Color32(132, 99, 31, 255);
            field.lineType = multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            field.pointSize = multiline ? 14 : 15;
            field.text = value;
            return field;
        }

        public static Slider CreateSlider(Transform parent, float min, float max)
        {
            GameObject root = DefaultControls.CreateSlider(new DefaultControls.Resources());
            root.transform.SetParent(parent, false);
            var slider = root.GetComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            PaintSurface(root.transform.Find("Background").GetComponent<Image>(), Border);
            PaintSurface(slider.fillRect.GetComponent<Image>(), Accent);
            PaintSurface(slider.handleRect.GetComponent<Image>(), Accent);
            StyleInteraction(slider);
            return slider;
        }

        public static TMP_Dropdown CreateDropdown(Transform parent, List<string> choices, int value) =>
            CreateDropdown(parent, choices.ConvertAll(choice => (UiText)choice), value);

        public static TMP_Dropdown CreateDropdown(Transform parent, IReadOnlyList<UiText> choices, int value)
        {
            var dropdown = TMP_DefaultControls.CreateDropdown(new TMP_DefaultControls.Resources())
                .GetComponent<TMP_Dropdown>();
            dropdown.transform.SetParent(parent, false);
            dropdown.gameObject.layer = parent.gameObject.layer;
            dropdown.alphaFadeSpeed = 0.09f;

            PaintSurface((Image)dropdown.targetGraphic, Surface);
            StyleInteraction(dropdown);
            StyleOptionText(dropdown.captionText);
            Place(dropdown.captionText.rectTransform, Vector2.zero, Vector2.one, 10, 1, -26, -1);
            dropdown.transform.Find("Arrow").gameObject.SetActive(false);
            AddChevron(dropdown.transform);

            RectTransform template = dropdown.template;
            template.anchoredPosition = new Vector2(0f, -5f);
            template.sizeDelta = new Vector2(0f, Mathf.Min(choices.Count, 6) * 32f + 8f);
            PaintSurface(template.GetComponent<Image>(), Border);
            var templateScroll = template.GetComponent<ScrollRect>();
            templateScroll.scrollSensitivity = 24f;
            templateScroll.viewport.GetComponent<Image>().color = Color.white;

            StyleOptionText(dropdown.itemText);
            Place(dropdown.itemText.rectTransform, Vector2.zero, Vector2.one, 24, 0, -6, 0);
            Toggle toggle = dropdown.itemText.GetComponentInParent<Toggle>(true);
            ((RectTransform)toggle.transform).sizeDelta = new Vector2(0f, 32f);
            ((RectTransform)toggle.transform.parent).sizeDelta = new Vector2(0f, 40f);
            StyleInteraction(toggle);
            PaintSurface((Image)toggle.targetGraphic, Surface);
            Fill((RectTransform)toggle.targetGraphic.transform, 2f);

            var check = (Image)toggle.graphic;
            PaintSurface(check, Accent);
            check.raycastTarget = false;
            Place((RectTransform)check.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), 10, -4, 18, 4);

            Scrollbar scrollbar = templateScroll.verticalScrollbar;
            PaintSurface(scrollbar.GetComponent<Image>(), Panel);
            PaintSurface((Image)scrollbar.targetGraphic, Muted);
            dropdown.ClearOptions();
            var options = new List<TMP_Dropdown.OptionData>(choices.Count);
            foreach (UiText choice in choices)
                options.Add(new TMP_Dropdown.OptionData(choice.ToString()));
            dropdown.AddOptions(options);
            EditorLanguage.Bind(dropdown, () =>
            {
                for (int index = 0; index < options.Count; index++)
                    options[index].text = choices[index].ToString();
                dropdown.RefreshShownValue();
            });
            dropdown.SetValueWithoutNotify(value);
            return dropdown;
        }

        private static void AddChevron(Transform parent)
        {
            RectTransform chevron = Rect(parent, "Chevron");
            Vector2 rightMiddle = new Vector2(1f, 0.5f);
            Place(chevron, rightMiddle, rightMiddle, -24, -7, -8, 7);
            AddChevronStroke(chevron, -2.5f, -45f);
            AddChevronStroke(chevron, 2.5f, 45f);
        }

        private static void AddChevronStroke(RectTransform chevron, float x, float angle)
        {
            RectTransform stroke = Rect(chevron, "Stroke");
            Vector2 middle = Vector2.one * 0.5f;
            Place(stroke, middle, middle, x - 3.8f, -0.9f, x + 3.8f, 0.9f);
            stroke.localRotation = Quaternion.Euler(0f, 0f, angle);
            Image image = stroke.gameObject.AddComponent<Image>();
            image.color = Accent;
            image.raycastTarget = false;
        }

        private static void StyleOptionText(TMP_Text label)
        {
            label.fontSize = 15f;
            label.color = Ink;
            label.richText = false;
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static void StyleInteraction(Selectable selectable)
        {
            ColorBlock colors = selectable.colors;
            colors.normalColor = new Color(0.89f, 0.89f, 0.89f);
            colors.highlightedColor = Color.white;
            colors.selectedColor = new Color(0.96f, 1f, 0.98f);
            colors.pressedColor = new Color(0.76f, 0.88f, 0.87f);
            colors.disabledColor = new Color(0.66f, 0.66f, 0.66f, 0.48f);
            colors.colorMultiplier = 1.12f;
            colors.fadeDuration = 0.08f;
            selectable.colors = colors;
        }

        public static Scrollbar VerticalScrollbar(Transform parent)
        {
            RectTransform track = Rect(parent, "Scrollbar");
            Place(track, Vector2.right, Vector2.one, -8, 0, 0, 0);
            PaintSurface(track.gameObject.AddComponent<Image>(), Panel);

            RectTransform area = Rect(track, "Sliding Area");
            Fill(area, 1);
            RectTransform grip = Rect(area, "Handle");
            Fill(grip);
            Image handle = grip.gameObject.AddComponent<Image>();
            PaintSurface(handle, Accent);

            Scrollbar scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = grip;
            scrollbar.targetGraphic = handle;
            return scrollbar;
        }
    }
}
