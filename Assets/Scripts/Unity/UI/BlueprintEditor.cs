using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Operations;
using Assets.Scripts.Util;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using BlueprintData = Assets.Scripts.Model.Data.BlueprintData;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class BlueprintEditor
    {
        private readonly GameController game;
        private readonly BodyIsolation isolation = new();
        private readonly BlueprintListDialog dialog;
        private readonly PartChoicePopup choices;
        private readonly RectTransform banner;
        private readonly TMP_Text bannerText;
        private readonly Button bannerButton;
        private readonly TMP_Text bannerButtonText;
        private ChildScript weldStart;
        private bool weldPreviousCursor;

        private static BlueprintScript Current => BlueprintMenu.blueprintObject;
        public bool HasDialog => dialog.IsOpen;
        public bool HasPartChoices => choices.IsOpen;
        public bool IsPickingWeld => weldStart != null;

        private Ray ViewRay => new Ray(game.playerController.transform.position, game.playerController.transform.forward);

        public BlueprintEditor(GameController game)
        {
            this.game = game;
            dialog = new BlueprintListDialog(game.transform);
            choices = new PartChoicePopup(game.transform);
            RectTransform canvas = Rect(game.transform, "Blueprint Mode Canvas");
            CreateOverlay(canvas, 6, interactive: true);
            banner = Rect(canvas, "Blueprint Mode");
            var top = new Vector2(0.5f, 1f);
            Place(banner, top, top, -223, -53, 223, -15);
            PaintSurface(banner.gameObject.AddComponent<Image>(), Well);
            bannerText = Label(banner, "", 14, Ink);
            Place(bannerText.rectTransform, Vector2.zero, Vector2.one, 13, 4, -100, -4);
            bannerButton = CreateButton(banner, "", () =>
            {
                if (IsPickingWeld)
                    CancelWeld();
                else
                    ClearIsolation();
            });
            Place((RectTransform)bannerButton.transform, Vector2.right, Vector2.one, -94, 5, -5, -5);
            bannerButtonText = bannerButton.GetComponentInChildren<TMP_Text>();
            UpdateBanner();
        }

        public bool Allows(ChildScript part) => isolation.Allows(part);

        public void Inspect()
        {
            List<ChildScript> parts = PartPicking.InFrontCell(ViewRay, Current);
            HidePartChoices();
            if (parts.Count == 0)
                SelectionGizmo.Instance.CancelSelection();
            else if (parts.Count == 1)
                Select(parts[0]);
            else
                SelectCell(parts, InspectSelection);
        }

        public bool SelectOverlaps(Action<SelectionFilter> apply)
        {
            List<ChildScript> parts = PartPicking.InFrontCell(ViewRay, Current);
            if (parts.Count < 2)
                return false;
            SelectCell(parts, apply);
            return true;
        }

        private void SelectCell(List<ChildScript> parts, Action<SelectionFilter> apply)
        {
            ShowPartChoices(parts, part => apply(SelectionFilter.FromGameObject(part.gameObject)));
            apply(SelectionFilter.FromGameObjects(parts.Select(part => part.gameObject).ToList()));
        }

        private void ShowPartChoices(List<ChildScript> parts, Action<ChildScript> selected, bool weldTarget = false)
        {
            BlueprintScript owner = Current;
            choices.Show(owner, parts, part =>
            {
                if (owner == Current && Allows(part))
                    selected(part);
            }, weldTarget);
        }

        public void HidePartChoices() => choices.Hide();

        public void UpdatePartChoiceHint() => choices.UpdateHint();

        public void Dispose() => choices.Dispose();

        public void Isolate(BodyScript body, ChildScript representative)
        {
            if (Current == null || body == null || !Current.Bodies.Contains(body))
                return;

            HidePartChoices();
            isolation.Show(Current, body);
            game.Connections.Editor.ResetSelection();
            game.Connections.InvalidateFilter();
            ChildScript focus = representative ?? body.Childs.FirstOrDefault();
            if (focus != null)
            {
                Bounds bounds = SelectionFilter.GetPickingBounds(focus.gameObject);
                foreach (ChildScript part in body.Childs)
                    bounds.Encapsulate(SelectionFilter.GetPickingBounds(part.gameObject));
                game.playerController.FrameBounds(bounds);
                Select(focus);
            }
            UpdateBanner();
        }

        public void ClearIsolation()
        {
            if (isolation.Body == null)
                return;
            isolation.Clear();
            game.Connections.InvalidateFilter();
            UpdateBanner();
        }

        public void BeginWeld(ChildScript from)
        {
            if (Current == null || BodyScript.Of(from) == null || !Current.Bodies.Contains(from.Body))
                return;

            HidePartChoices();
            ClearIsolation();
            weldStart = from;
            weldPreviousCursor = GameController.IsCursorVisible;
            UpdateBanner();
            GameController.SetCursorState(false);
        }

        public void PickWeldTarget()
        {
            List<ChildScript> parts = PartPicking.InFrontCell(ViewRay, Current);
            parts.RemoveAll(part => BodyScript.Of(part) == null);
            if (parts.Count == 0)
            {
                game.messageController.WarningMessage("请对准要焊接的第二个零件。");
                return;
            }
            if (parts.Count == 1)
                ConfirmWeld(parts[0]);
            else
                ShowPartChoices(parts, ConfirmWeld, weldTarget: true);
        }

        private void ConfirmWeld(ChildScript target)
        {
            BlueprintScript owner = Current;
            BlueprintWeld edit = BlueprintWeld.Prepare(owner, weldStart, target, out UiText error);
            if (edit == null)
            {
                game.messageController.WarningMessage(error, 4);
                return;
            }

            CancelWeld();
            GameController.SetCursorState(true);
            UiText detail = Format($"将两个整体焊成一个整体，共 {edit.FirstCount + edit.SecondCount} 个零件。");
            if (edit.RemovedJointCount > 0)
                detail = Format($"{detail}\n将移除两者之间的 {edit.RemovedJointCount} 个关节和 {edit.RemovedWireCount} 条控制连线。");
            game.messageController.YesNoMessage(detail, () =>
            {
                if (owner != Current)
                    return;
                OperationInvoker.DoOperation(edit, "焊接整体");
                game.RefreshWeld("已焊接两个整体");
            }, noAction: null);
        }

        public void CancelWeld()
        {
            if (!IsPickingWeld)
                return;
            HidePartChoices();
            weldStart = null;
            UpdateBanner();
            GameController.SetCursorState(weldPreviousCursor);
        }

        public bool TryDismiss()
        {
            if (HasDialog)
                dialog.Dismiss();
            else if (IsPickingWeld && HasPartChoices)
                HidePartChoices();
            else if (IsPickingWeld && !GameController.IsCursorVisible)
                CancelWeld();
            else
                return false;
            return true;
        }

        public void Reset(bool restoreCursor = true)
        {
            dialog.Hide(restoreCursor);
            choices.Hide(restoreCursor);
            if (restoreCursor)
                CancelWeld();
            else
                weldStart = null;
            isolation.Clear();
            UpdateBanner();
        }

        public void ShowCheck(UiText title, IReadOnlyList<BlueprintIssue> issues, BlueprintScript live = null, Action save = null)
        {
            HidePartChoices();
            ChildScript[] parts = live?.Bodies.SelectMany(body => body.Childs).ToArray();
            var rows = new List<BlueprintListDialog.Row>(issues.Count);
            foreach (BlueprintIssue issue in issues)
            {
                ChildScript part = null;
                if (live != null && issue.Index >= 0)
                    part = issue.IsJoint ? live.Joints.ElementAtOrDefault(issue.Index) : parts.ElementAtOrDefault(issue.Index);
                UiText label = part == null ? issue.Kind : Format($"{issue.Kind} · {Live(() => part.DisplayName)}");
                rows.Add(new BlueprintListDialog.Row(label, issue.Detail, "定位", part == null ? null : () => Focus(live, part)));
            }
            UiText summary = issues.Count == 0 ? (UiText)"检查通过。"
                : live == null ? Format($"发现 {issues.Count} 项问题。载入蓝图后可定位相关零件。")
                : Format($"发现 {issues.Count} 项问题。点击「定位」查看相关零件。");
            dialog.Show(title, summary, rows, onContinue: save);
        }

        private void Focus(BlueprintScript owner, ChildScript part)
        {
            if (owner != Current || part == null)
                return;
            game.blueprintMenu.CloseLibrary();
            ClearIsolation();
            game.playerController.FrameBounds(SelectionFilter.GetPickingBounds(part.gameObject));
            Select(part);
        }

        private static void Select(ChildScript part) => InspectSelection(SelectionFilter.FromGameObject(part.gameObject));

        private static void InspectSelection(SelectionFilter filter)
        {
            GameController.SetCursorState(true);
            SelectionGizmo.Instance.SetSelection(filter);
        }

        private void UpdateBanner()
        {
            if (banner == null)
                return;
            banner.gameObject.SetActive(IsPickingWeld || isolation.Body != null);
            if (IsPickingWeld)
            {
                SetText(bannerText, "点击要焊接的第二个零件 · Esc 取消");
                SetText(bannerButtonText, "取消");
            }
            else if (isolation.Body != null && Current != null)
            {
                SetText(bannerText, Format($"仅显示整体 {Current.Bodies.IndexOf(isolation.Body) + 1} · {isolation.Body.Childs.Count} 个零件"));
                SetText(bannerButtonText, "显示全部");
            }
        }
    }
}
