using System;
using System.Collections.Generic;
using Assets.Scripts.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class BlueprintListDialog
    {
        internal readonly struct Row
        {
            public UiText Title { get; }
            public UiText Detail { get; }
            public string Button { get; }
            public Action Click { get; }

            public Row(UiText title, UiText detail, string button, Action click)
            {
                Title = title;
                Detail = detail;
                Button = button;
                Click = click;
            }
        }

        private const int RowsPerPage = 7;
        private readonly RectTransform root;
        private readonly RectTransform frame;
        private readonly RectTransform list;
        private readonly TMP_Text title;
        private readonly TMP_Text detail;
        private readonly TMP_Text pageNumber;
        private readonly Button previous;
        private readonly Button next;
        private readonly Button continueButton;
        private IReadOnlyList<Row> rows;
        private Action canceled;
        private Action continued;
        private int page;
        private bool previousCursor;

        public bool IsOpen => root != null && root.gameObject.activeSelf;

        public BlueprintListDialog(Transform parent)
        {
            RectTransform canvas = Rect(parent, "Blueprint Dialog Canvas");
            CreateOverlay(canvas, 18, interactive: true);
            root = Rect(canvas, "Blueprint Dialog");
            Fill(root);
            Backdrop(root, Dismiss);
            frame = Frame(root, "Blueprint Dialog Frame", 640, 500);
            title = Label(frame, "", 25, Ink);
            Place(title.rectTransform, Vector2.up, Vector2.one, 20, -57, -58, -16);
            detail = Label(frame, "", 14, Muted);
            Place(detail.rectTransform, Vector2.up, Vector2.one, 20, -94, -20, -61);
            Button close = CreateButton(frame, "×", Dismiss);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one, -47, -49, -14, -16);
            list = Rect(frame, "Results");
            Fill(list);

            previous = CreateButton(frame, "上页", () => ChangePage(-1));
            Place((RectTransform)previous.transform, Vector2.zero, Vector2.zero, 20, 16, 90, 51);
            next = CreateButton(frame, "下页", () => ChangePage(1));
            Place((RectTransform)next.transform, Vector2.zero, Vector2.zero, 180, 16, 250, 51);
            pageNumber = Label(frame, "", 14, Muted);
            pageNumber.alignment = TextAlignmentOptions.Center;
            Place(pageNumber.rectTransform, Vector2.zero, Vector2.zero, 92, 16, 178, 51);
            continueButton = CreateButton(frame, "仍然保存", () => Run(continued), primary: true);
            Place((RectTransform)continueButton.transform, Vector2.right, Vector2.right, -158, 16, -20, 51);
            root.gameObject.SetActive(false);
        }

        public void Show(UiText heading, UiText summary, IReadOnlyList<Row> items, Action onCancel = null, Action onContinue = null)
        {
            if (!IsOpen)
                previousCursor = GameController.IsCursorVisible;
            SetText(title, heading);
            SetText(detail, summary);
            rows = items;
            canceled = onCancel;
            continued = onContinue;
            page = 0;
            continueButton.gameObject.SetActive(continued != null);
            root.gameObject.SetActive(true);
            GameController.SetCursorState(true);
            Rebuild();
        }

        public void Dismiss() => Run(canceled);

        private void Run(Action action)
        {
            Hide();
            action?.Invoke();
        }

        public void Hide(bool restoreCursor = true)
        {
            if (!IsOpen)
                return;
            root.gameObject.SetActive(false);
            rows = null;
            canceled = continued = null;
            if (restoreCursor)
                GameController.SetCursorState(previousCursor);
        }

        private void ChangePage(int offset)
        {
            page += offset;
            Rebuild();
        }

        private void Rebuild()
        {
            foreach (Transform child in list)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            int pages = (rows.Count + RowsPerPage - 1) / RowsPerPage;
            bool paginate = pages > 1;
            previous.gameObject.SetActive(paginate);
            next.gameObject.SetActive(paginate);
            pageNumber.gameObject.SetActive(paginate);
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;
            pageNumber.text = $"{page + 1} / {pages}";

            int first = page * RowsPerPage;
            for (int i = 0; i < RowsPerPage && first + i < rows.Count; i++)
            {
                Row data = rows[first + i];
                RectTransform item = Rect(list, "Result");
                float top = -98 - i * 49;
                Place(item, Vector2.up, Vector2.one, 20, top - 44, -20, top);
                var image = item.gameObject.AddComponent<Image>();
                PaintSurface(image, Surface);
                float inset = data.Click == null ? -12 : -82;
                TMP_Text label = Label(item, data.Title, 15, Ink);
                Place(label.rectTransform, Vector2.zero, Vector2.right, 10, 19, inset, 43);
                TMP_Text sub = Label(item, data.Detail, 12.5f, Muted);
                Place(sub.rectTransform, Vector2.zero, Vector2.right, 10, 1, inset, 21);
                if (data.Click != null)
                {
                    Button button = CreateButton(item, data.Button, () => Run(data.Click));
                    Place((RectTransform)button.transform, Vector2.right, Vector2.one, -73, 6, -6, -6);
                }
            }
        }
    }
}
