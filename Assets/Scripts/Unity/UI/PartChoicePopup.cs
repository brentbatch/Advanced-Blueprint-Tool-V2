using System;
using System.Collections.Generic;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class PartChoicePopup : IDisposable
    {
        private const int CardsPerPage = 4;
        private const float RowHeight = 52f;
        private const float RowSpacing = 4f;
        private readonly RectTransform panel;
        private readonly TMP_Text heading;
        private readonly TMP_Text hint;
        private readonly RectTransform pagination;
        private readonly TMP_Text pageLabel;
        private readonly Button previous;
        private readonly Button next;
        private readonly Card[] cards = new Card[CardsPerPage];
        private BlueprintScript owner;
        private IReadOnlyList<ChildScript> parts;
        private Action<ChildScript> onSelect;
        private bool weldTarget;
        private bool restoreAim;
        private int page;

        private sealed class Card
        {
            public Button Button;
            public TMP_Text Title;
            public TMP_Text Detail;
            public RawImage Image;
            public PartPreview Preview;
        }

        public bool IsOpen => panel != null && panel.gameObject.activeSelf;

        public PartChoicePopup(Transform owner)
        {
            RectTransform canvas = Rect(owner, "Part Choice Canvas");
            CreateOverlay(canvas, 8, interactive: true);
            panel = Rect(canvas, "Part Choice Popup");
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = Vector2.one;
            panel.anchoredPosition = new Vector2(-27f, 75f);
            PaintSurface(panel.gameObject.AddComponent<Image>(), Border);
            RectTransform surface = Rect(panel, "Surface");
            Fill(surface, 1f);
            PaintSurface(surface.gameObject.AddComponent<Image>(), Panel);

            heading = Label(surface, "", 16, Ink);
            Place(heading.rectTransform, Vector2.up, Vector2.one, 11, -31, -42, -5);
            hint = Label(surface, "", 12, Muted);
            Place(hint.rectTransform, Vector2.up, Vector2.one, 11, -49, -10, -30);
            Button close = CreateButton(surface, "×", () => Hide());
            Place((RectTransform)close.transform, Vector2.one, Vector2.one, -33, -31, -7, -6);

            for (int i = 0; i < cards.Length; i++)
            {
                int slot = i;
                Button button = CreateButton(surface, "", () => Choose(slot));
                button.name = $"Part Card {i + 1}";
                float top = -53 - i * (RowHeight + RowSpacing);
                Place((RectTransform)button.transform, Vector2.up, Vector2.one, 7, top - RowHeight, -7, top);

                RectTransform preview = Rect(button.transform, "Thumbnail");
                Place(preview, Vector2.up, Vector2.up, 5, -48, 49, -4);
                var image = preview.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                image.enabled = false;
                TMP_Text title = button.GetComponentInChildren<TMP_Text>();
                title.alignment = TextAlignmentOptions.MidlineLeft;
                title.fontSize = 14;
                Place(title.rectTransform, Vector2.up, Vector2.one, 56, -28, -8, -4);
                TMP_Text detail = Label(button.transform, "", 11, Muted);
                Place(detail.rectTransform, Vector2.up, Vector2.one, 56, -48, -8, -27);
                cards[i] = new Card { Button = button, Title = title, Detail = detail, Image = image };
            }

            pagination = Rect(surface, "Pages");
            Place(pagination, Vector2.zero, Vector2.right, 7, 6, -7, 30);
            previous = CreateButton(pagination, "上页", () => ChangePage(-1));
            Place((RectTransform)previous.transform, Vector2.zero, Vector2.up, 0, 0, 56, 0);
            next = CreateButton(pagination, "下页", () => ChangePage(1));
            Place((RectTransform)next.transform, Vector2.right, Vector2.one, -56, 0, 0, 0);
            pageLabel = Label(pagination, "", 12, Muted);
            pageLabel.alignment = TextAlignmentOptions.Center;
            Fill(pageLabel.rectTransform, 1f);
            panel.gameObject.SetActive(false);
        }

        public void Show(BlueprintScript blueprint, IReadOnlyList<ChildScript> candidates, Action<ChildScript> select,
            bool weldTarget = false)
        {
            Hide();
            owner = blueprint;
            parts = candidates;
            onSelect = select;
            this.weldTarget = weldTarget;
            page = 0;
            panel.gameObject.SetActive(true);
            if (weldTarget && !GameController.IsCursorVisible)
            {
                restoreAim = true;
                GameController.SetCursorState(true);
            }
            SetText(heading, weldTarget ? (UiText)"选择焊接目标" : Format($"已选中同格 {parts.Count} 个零件"));
            UpdateHint();
            ShowPage();
        }

        public void UpdateHint()
        {
            if (IsOpen)
                SetText(hint, weldTarget ? "点击要焊接的零件" : GameController.IsCursorVisible
                    ? "点击卡片可单选" : "按 C 释放鼠标后可单选");
        }

        private void ShowPage()
        {
            int first = page * CardsPerPage;
            int shown = Mathf.Min(cards.Length, parts.Count - first);
            int pages = (parts.Count + CardsPerPage - 1) / CardsPerPage;
            bool paginated = pages > 1;
            panel.sizeDelta = new Vector2(280f, 51f + shown * (RowHeight + RowSpacing) + (paginated ? 31f : 4f));
            pagination.gameObject.SetActive(paginated);
            pageLabel.text = $"{page + 1} / {pages}";
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;

            for (int i = 0; i < cards.Length; i++)
            {
                Card card = cards[i];
                card.Button.gameObject.SetActive(i < shown);
                if (i >= shown)
                {
                    card.Preview?.Clear();
                    continue;
                }

                ChildScript part = parts[first + i];
                SetText(card.Title, Live(() => part.DisplayName));
                SetText(card.Detail, part is JointScript joint ? Format($"关节 ID {joint.Id}")
                    : Format($"整体 {owner.Bodies.IndexOf(part.Body) + 1} · 零件 {part.shapeIdx + 1}"));
                card.Preview ??= new PartPreview(panel, card.Image, 96, 96);
                card.Preview.Show(part);
            }
        }

        private void ChangePage(int step)
        {
            page += step;
            ShowPage();
        }

        private void Choose(int slot)
        {
            if (!IsOpen)
                return;
            ChildScript part = parts[page * CardsPerPage + slot];
            Action<ChildScript> select = onSelect;
            Hide();
            if (part != null && part.gameObject.activeInHierarchy)
                select(part);
        }

        public void Hide(bool restoreCursor = true)
        {
            if (!IsOpen)
                return;

            panel.gameObject.SetActive(false);
            foreach (Card card in cards)
                card.Preview?.Clear();
            parts = null;
            onSelect = null;
            owner = null;
            if (restoreAim && restoreCursor)
                GameController.SetCursorState(false);
            restoreAim = false;
        }

        public void Dispose()
        {
            Hide(restoreCursor: false);
            foreach (Card card in cards)
                card.Preview?.Dispose();
        }
    }
}
