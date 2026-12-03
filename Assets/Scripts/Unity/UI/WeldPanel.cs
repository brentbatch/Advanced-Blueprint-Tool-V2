using System;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Model.BlueprintObject;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class WeldPanel : IDisposable
    {
        private readonly BlueprintEditor editor;
        private readonly SelectionGizmo selection;
        private readonly WeldView view = new WeldView();
        private readonly RectTransform panel;
        private readonly RectTransform header;
        private readonly RectTransform content;
        private readonly ScrollRect scroll;
        private readonly TMP_Text name;
        private readonly TMP_Text description;
        private readonly TMP_Text empty;
        private readonly PartPreview preview;
        private bool equipped;

        public WeldPanel(Transform owner, BlueprintEditor editor)
        {
            this.editor = editor;
            selection = SelectionGizmo.Instance;
            RectTransform canvas = Rect(owner, "Weld Relations Canvas");
            CreateOverlay(canvas, 5, interactive: true);
            panel = Rect(canvas, "Weld Relations Panel");
            Place(panel, Vector2.right, Vector2.one, -386, 153, -16, -76);
            PaintSurface(panel.gameObject.AddComponent<Image>(), Border);
            RectTransform body = Rect(panel, "Weld Relations Surface");
            Fill(body, 1f);
            PaintSurface(body.gameObject.AddComponent<Image>(), Panel);

            TMP_Text heading = Label(body, "焊接关系", 23, Ink);
            Place(heading.rectTransform, Vector2.up, Vector2.one, 15, -54, -60, -9);
            Button close = CreateButton(body, "×", Close);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one, -47, -47, -12, -12);

            header = Rect(body, "Weld Selected Part");
            Place(header, Vector2.up, Vector2.one, 12, -128, -12, -57);
            PaintSurface(header.gameObject.AddComponent<Image>(), Surface);
            RectTransform imageRect = Rect(header, "Selected Part Thumbnail");
            Place(imageRect, Vector2.zero, Vector2.up, 5, 5, 66, -5);
            var image = imageRect.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            preview = new PartPreview(owner, image, 108, 108);
            name = Label(header, "", 18, Ink);
            Place(name.rectTransform, Vector2.up, Vector2.one, 76, -37, -8, -7);
            description = Label(header, "", 13, Muted);
            Place(description.rectTransform, Vector2.zero, Vector2.right, 76, 8, -8, 35);

            empty = Text(body, "", 15, Muted);
            Place(empty.rectTransform, Vector2.up, Vector2.one, 19, -116, -19, -61);

            RectTransform scrollRoot = Rect(body, "Weld Groups");
            Place(scrollRoot, Vector2.zero, Vector2.one, 12, 13, -12, -138);
            scroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 26;
            RectTransform viewport = Rect(scrollRoot, "Viewport");
            Place(viewport, Vector2.zero, Vector2.one, 0, 0, -12, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            scroll.viewport = viewport;
            scroll.verticalScrollbar = VerticalScrollbar(scrollRoot);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            content = Rect(viewport, "Bodies");
            Place(content, Vector2.up, Vector2.one, 0, 0, 0, 0);
            content.pivot = Vector2.up;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 4;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;

            panel.gameObject.SetActive(false);
            selection.SelectionChanged += ShowSelection;
        }

        public void SetEquipped(bool active)
        {
            equipped = active;
            if (active)
                ShowSelection(selection.selectionFilter.SingleSelectedObject);
            else
                Close();
        }

        public void Refresh()
        {
            if (equipped && panel.gameObject.activeSelf)
                ShowSelection(selection.selectionFilter.SingleSelectedObject);
        }

        private void ShowSelection(GameObject target)
        {
            if (!equipped)
                return;

            ChildScript part = target != null && target.activeInHierarchy ? target.GetComponentInParent<ChildScript>() : null;
            panel.gameObject.SetActive(true);
            header.gameObject.SetActive(part != null);
            scroll.gameObject.SetActive(part != null);
            empty.gameObject.SetActive(part == null);
            view.Clear();
            preview.Clear();
            foreach (Transform child in content)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }

            if (part == null)
            {
                SetText(empty, editor.HasPartChoices ? "点击缩略图，查看其中一个零件的焊接关系。"
                    : "准星对准零件或关节后，按左键查看焊接关系。");
                return;
            }

            SetText(name, Live(() => part.DisplayName));
            (int x, int y, int z) = part.GetBlueprintPosition();
            SetText(description, Format($"位置  {x}, {y}, {z}"));
            preview.Show(part);
            view.Show(part, content, editor);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            scroll.verticalNormalizedPosition = 1f;
        }

        private void Close()
        {
            view.Clear();
            preview.Clear();
            if (panel != null)
                panel.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (selection != null)
                selection.SelectionChanged -= ShowSelection;
            Close();
            preview.Dispose();
        }
    }
}
