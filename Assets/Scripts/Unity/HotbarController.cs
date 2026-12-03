using System;
using System.Collections.Generic;
using Assets.Scripts.Tool;
using Assets.Scripts.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;

namespace Assets.Scripts.Unity
{
    public class HotbarController : MonoBehaviour
    {
        private static readonly Key[] NumberKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
            Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
        };

        private readonly List<Image> tools = new List<Image>();
        private readonly List<HotbarButton> functions = new List<HotbarButton>();
        private ToolController toolController;
        private RectTransform functionRow;
        private RectTransform toolColumn;
        private TMP_Text titleText;
        private TMP_Text descriptionText;
        private TMP_Text numberHint;
        private TMP_Text escapeHint;
        private bool initialized;
        private static bool EditorBusy => GameController.Instance.messageController.HasDialog ||
            (GameController.Instance.EditorTools is { } editor && (editor.HasDialog || editor.IsPickingWeld));

        private void Start()
        {
            GameController game = GameController.Instance;
            toolController = game.toolController;
            Build();

            InputActions inputActions = game.inputActions;
            inputActions.Enable();
            inputActions.Game.MouseScroll.performed += Scroll;
            foreach (AbstractTool tool in toolController.ToolList)
                tool.OnStart();

            SelectTool(0);
            initialized = true;
        }

        private void Scroll(InputAction.CallbackContext context)
        {
            float direction = context.ReadValue<Vector2>().y;
            if (!initialized || EditorBusy || GameController.IsCursorVisible || Mathf.Approximately(direction, 0f))
                return;

            AbstractTool tool = toolController.selectedTool;
            SelectFunction(Mathf.Clamp(tool.SelectedToolIndex + (direction > 0f ? -1 : 1), 0, tool.functions.Count - 1));
        }

        internal void SelectTool(int index)
        {
            AbstractTool next = toolController.ToolList[index];
            if (EditorBusy || toolController.selectedTool == next)
                return;

            GameController.Instance.EditorTools?.HidePartChoices();
            toolController.selectedTool?.OnUnEquip();
            toolController.selectedTool = next;
            SetHelpVisible(next, false);
            next.OnEquip();
            SelectFunction(0);
        }

        internal void SelectFunction(int index)
        {
            AbstractTool tool = toolController.selectedTool;
            if (EditorBusy || index < 0 || index >= tool.functions.Count || index == tool.SelectedToolIndex)
                return;

            GameController.Instance.EditorTools?.HidePartChoices();
            tool.SelectToolFunction(index);
            Refresh();
        }

        internal void SetHelpVisible(AbstractTool source, bool visible)
        {
            if (source != toolController.selectedTool)
                return;
            titleText.enabled = !visible;
            descriptionText.enabled = visible;
        }

        internal void UpdateCursorHint(bool visible)
        {
            if (escapeHint != null)
                EditorLanguage.SetText(escapeHint, visible ? "聚焦" : "菜单");
        }

        private void Update()
        {
            if (!initialized)
                return;
            toolController.selectedTool?.OnUpdate();

            Keyboard keyboard = Keyboard.current;
            GameController game = GameController.Instance;
            GameObject focused = EventSystem.current?.currentSelectedGameObject;
            if (keyboard == null || EditorBusy || game.escapeMenu.IsOpen || game.blueprintMenu.IsOpen ||
                focused?.GetComponentInParent<TMP_InputField>()?.isFocused == true ||
                focused?.GetComponentInParent<InputField>()?.isFocused == true ||
                focused?.GetComponentInParent<TMP_Dropdown>()?.IsExpanded == true)
                return;

            bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            if (control && (keyboard.zKey.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame))
            {
                if (ColorPicker.done)
                    game.ReplayHistory(redo: keyboard.yKey.wasPressedThisFrame);
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
                HandleSelectionKey(Key.Tab);

            int count = Mathf.Min(NumberKeys.Length, toolController.selectedTool.functions.Count);
            for (int i = 0; i < count; i++)
            {
                if (!keyboard[NumberKeys[i]].wasPressedThisFrame)
                    continue;
                HandleSelectionKey(NumberKeys[i]);
                break;
            }
        }

        private void HandleSelectionKey(Key key)
        {
            if (key == Key.Tab)
            {
                var groups = toolController.ToolList;
                int current = groups.IndexOf(toolController.selectedTool);
                SelectTool((current + 1) % groups.Count);
            }
            else
                SelectFunction(Array.IndexOf(NumberKeys, key));
        }

        private void FixedUpdate()
        {
            if (initialized)
                toolController.selectedTool?.OnFixedUpdate();
        }

        private void FunctionClicked(int index)
        {
            AbstractTool tool = toolController.selectedTool;
            if (EditorBusy || index >= tool.functions.Count)
                return;
            bool activate = index == tool.SelectedToolIndex || tool.functions[index].ActivateOnClick;
            SelectFunction(index);
            if (activate)
                tool.OnHotBarFunctionClick();
        }

        private void Refresh()
        {
            AbstractTool tool = toolController.selectedTool;
            int toolIndex = toolController.ToolList.IndexOf(tool);
            int functionIndex = tool.SelectedToolIndex;
            ToolFunction active = tool.selectedToolFunction;
            EditorLanguage.SetText(titleText, active?.title ?? tool.DisplayName);
            EditorLanguage.SetText(descriptionText, active?.description ?? tool.DisplayDescription);

            for (int i = 0; i < tools.Count; i++)
                tools[i].color = i == toolIndex ? Accent : Border;

            List<ToolFunction> items = tool.functions;
            for (int i = functions.Count; i < items.Count; i++)
            {
                int index = i;
                functions.Add(new HotbarButton(functionRow, $"Function {i + 1}", () => FunctionClicked(index)));
            }
            for (int i = 0; i < functions.Count; i++)
            {
                if (i >= items.Count)
                {
                    functions[i].RectTransform.gameObject.SetActive(false);
                    continue;
                }
                functions[i].Set(items[i].sprite, items[i].title, i == functionIndex, i + 1);
            }

            float width = items.Count * 95f;
            functionRow.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            functionRow.anchoredPosition = new Vector2(19f, 94f);
            toolColumn.anchoredPosition = new Vector2(-width * 0.5f - 2f, 94f);
            numberHint.text = $"1–{items.Count}";
        }

        private void Build()
        {
            ConfigureOverlay(GetComponent<Canvas>(), 0);
            foreach (Transform legacy in transform)
                legacy.gameObject.SetActive(false);

            RectTransform root = Rect(transform, "Editor Hotbar");
            Fill(root);
            titleText = Label(root, "", 20, Ink);
            titleText.name = "Active Tool Title";
            descriptionText = Label(root, "", 16, Ink);
            descriptionText.name = "Active Tool Description";
            foreach (TMP_Text text in new[] { titleText, descriptionText })
            {
                text.alignment = TextAlignmentOptions.Center;
                text.outlineColor = new Color32(24, 26, 28, 220);
                text.outlineWidth = 0.13f;
                Place(text.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), -276, 137, 276, 167);
            }
            toolColumn = Rect(root, "Tool Groups");
            Vector2 bottomCenter = new Vector2(0.5f, 0f);
            Place(toolColumn, bottomCenter, bottomCenter, -33, 60, 0, 128);
            PaintSurface(toolColumn.gameObject.AddComponent<Image>(), Well);
            for (int i = 0; i < toolController.ToolList.Count; i++)
            {
                int index = i;
                Button group = CreateButton(toolColumn, "", () => SelectTool(index));
                group.name = toolController.ToolList[i].DisplayName;
                Place((RectTransform)group.transform, Vector2.up, Vector2.one, 7, -29 - 27 * i, -7, -10 - 27 * i);
                tools.Add(group.image);
            }
            functionRow = Rect(root, "Functions");
            Place(functionRow, bottomCenter, bottomCenter, -100, 57, 100, 131);
            var layout = functionRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlHeight = layout.childControlWidth = true;

            RectTransform hintStrip = Rect(root, "Keyboard Hints");
            Place(hintStrip, bottomCenter, bottomCenter, -359, 11, 359, 38);
            AddHint(hintStrip, 0f, 31f, "Tab", "切换工具");
            numberHint = AddHint(hintStrip, 116f, 34f, "1–3", "选功能").Key;
            AddHint(hintStrip, 222f, 22f, "E", "交互");
            AddHint(hintStrip, 293f, 22f, "C", "释放鼠标");
            escapeHint = AddHint(hintStrip, 399f, 32f, "Esc", "").Caption;
            UpdateCursorHint(GameController.IsCursorVisible);
            AddHint(hintStrip, 490f, 60f, "Ctrl+Z", "撤销");
            AddHint(hintStrip, 611f, 60f, "Ctrl+Y", "重做");
        }

        private static (TMP_Text Key, TMP_Text Caption) AddHint(Transform parent, float left, float keyWidth,
            string key, string caption)
        {
            RectTransform cap = Rect(parent, "Shortcut " + key);
            Place(cap, Vector2.zero, Vector2.up, left, 0, left + keyWidth, 0);
            AddKeyCap(cap, key);
            TMP_Text label = Label(parent, caption, 14f, Ink);
            label.outlineColor = new Color32(24, 26, 28, 220);
            label.outlineWidth = 0.14f;
            Place(label.rectTransform, Vector2.zero, Vector2.up, left + keyWidth + 7f, 0, left + keyWidth + 85f, 0);
            return (cap.GetComponentInChildren<TMP_Text>(), label);
        }
    }
}
