using System.Linq;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class ConnectionEditor
    {
        private readonly ConnectionView view;
        private readonly RectTransform panel;
        private readonly TMP_Text editCaption;
        private readonly TMP_Text status;
        private readonly TMP_Text shortcuts;
        private bool equipped;
        private bool pickedOnPress;
        private float legendBottom = -55;

        public bool IsEditing { get; private set; }
        public ChildScript Source { get; private set; }

        public ConnectionEditor(ConnectionView view, RectTransform parent)
        {
            this.view = view;
            panel = Rect(parent, "Connection Editor");
            var surface = panel.gameObject.AddComponent<Image>();
            surface.raycastTarget = false;
            PaintSurface(surface, Panel);

            Button edit = CreateButton(panel, "F  编辑连线", Toggle, primary: true);
            Place((RectTransform)edit.transform, Vector2.up, new Vector2(0.56f, 1), 12, -41, -4, -10);
            editCaption = edit.GetComponentInChildren<TMP_Text>();
            Button save = CreateButton(panel, "保存蓝图", () => GameController.Instance.blueprintMenu.SaveLoadedBlueprint());
            Place((RectTransform)save.transform, new Vector2(0.56f, 1), Vector2.one, 4, -41, -12, -10);
            status = Text(panel, "", 14, Ink);
            Place(status.rectTransform, Vector2.up, Vector2.one, 13, -66, -12, -45);
            shortcuts = Text(panel, "左键 连线   右键 断开   R 切换轴承旋向", 13, Muted);
            Place(shortcuts.rectTransform, Vector2.up, Vector2.one, 13, -87, -12, -66);
            ResetLayout();
            panel.gameObject.SetActive(false);
        }

        public void SetEquipped(bool active)
        {
            equipped = active;
            if (!active)
                Stop();
            panel.gameObject.SetActive(active);
        }

        public void SetLegendBottom(float bottom)
        {
            legendBottom = bottom;
            ResetLayout();
        }

        public void Toggle()
        {
            if (!equipped)
                return;
            if (IsEditing)
            {
                Stop();
                return;
            }
            if (BlueprintMenu.blueprintObject == null)
            {
                GameController.Instance.messageController.WarningMessage("请先加载一张蓝图。");
                return;
            }

            if (view.Mode == ConnectionMode.Hidden)
                view.SetMode(ConnectionMode.Blueprint);
            SelectionGizmo.Instance?.CancelSelection();
            IsEditing = true;
            ResetSelection();
            view.InvalidateFilter();
            ResetLayout();
            GameController.SetCursorState(false);
        }

        public void Stop()
        {
            if (IsEditing)
                view.InvalidateFilter();
            IsEditing = false;
            ResetSelection();
            ResetLayout();
        }

        public void ResetSelection()
        {
            pickedOnPress = false;
            SelectSource(null);
        }

        public void RefreshAfterHistory(UiText message)
        {
            if (IsEditing)
                SetStatus(message, true);
        }

        public void LeftClick(bool pressed)
        {
            ChildScript part = view.PickPart();
            if (pressed)
            {
                pickedOnPress = Source == null && part != null;
                if (pickedOnPress)
                    SelectSource(part);
                return;
            }

            bool choseSource = pickedOnPress && part == Source;
            pickedOnPress = false;
            if (part == null || choseSource)
                return;
            if (Source == null)
            {
                SelectSource(part);
                return;
            }

            bool success = BlueprintConnectionEditor.Connect(BlueprintMenu.blueprintObject, Source, part, out string message);
            Report(success, message, Source, part);
        }

        public void Disconnect()
        {
            ChildScript target = view.PickPart();
            if (target == null)
            {
                ResetSelection();
                return;
            }
            ChildScript source = ChooseSource(target, jointOnly: false);
            if (source == null)
                return;
            bool success = BlueprintConnectionEditor.Disconnect(BlueprintMenu.blueprintObject, source, target, out string message);
            Report(success, message, source, target);
        }

        public void Reverse()
        {
            ChildScript target = view.PickPart();
            if (target == null || !BlueprintConnections.IsBearing(target))
            {
                SetStatus("请对准已连接的轴承。", false);
                return;
            }
            ChildScript source = ChooseSource(target, jointOnly: true);
            if (source == null)
                return;
            bool success = BlueprintConnectionEditor.Reverse(BlueprintMenu.blueprintObject, source, target, out string message);
            Report(success, message, source, target);
        }

        private ChildScript ChooseSource(ChildScript target, bool jointOnly)
        {
            if (Source != null)
                return Source;
            BlueprintScript blueprint = BlueprintMenu.blueprintObject;
            if (blueprint == null)
                return null;

            var candidates = BlueprintConnections.Read(blueprint).Where(edge => edge.Target == target &&
                (!jointOnly || edge.Kind == BlueprintConnectionKind.Joint)).Select(edge => edge.Source).Distinct().ToArray();
            if (candidates.Length == 1)
                return candidates[0];
            SetStatus(candidates.Length == 0 ? "这个端点没有入线。" : "有多条入线，请先左键选择要编辑的起点。", false);
            return null;
        }

        private void SelectSource(ChildScript part)
        {
            if (Source != part)
            {
                Source = part;
                view.InvalidateFilter();
            }
            SetStatus(part == null ? (UiText)"左键选择起点，也可以拖到终点。"
                : Format($"起点 {Live(() => NameOf(part))} · 选择终点，右键空处可取消"), true);
        }

        private void Report(bool success, string message, ChildScript source, ChildScript target)
        {
            if (success)
                view.InvalidateGraph();
            SetStatus(success ? Format($"{(UiText)message} · {Live(() => NameOf(source))} → {Live(() => NameOf(target))}")
                : (UiText)message, success);
        }

        private static string NameOf(ChildScript part) =>
            (part == null ? Translate("零件") : part.DisplayName).Replace("\u200b", "");

        private void SetStatus(UiText message, bool valid)
        {
            SetText(status, message);
            status.color = valid ? Ink : Danger;
        }

        private void ResetLayout()
        {
            SetText(editCaption, IsEditing ? "F  完成编辑" : "F  编辑连线");
            status.gameObject.SetActive(IsEditing);
            shortcuts.gameObject.SetActive(IsEditing);
            float top = legendBottom - 5;
            Place(panel, Vector2.up, Vector2.up, 15, top - (IsEditing ? 94 : 51), 357, top);
        }
    }
}
