using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Model.Game;
using Assets.Scripts.Operations;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class PartInspector : MonoBehaviour
    {
        private enum Page { Parameters, Json }

        private static readonly Color32 Error = new Color32(255, 177, 156, 255);

        private readonly List<(PartParameter Field, string Original, Func<string> Read)> bindings =
            new List<(PartParameter, string, Func<string>)>();
        private SelectionGizmo selection;
        private ChildScript selected;
        private bool suspended;
        private bool wasVisible;
        private JObject draft;
        private JObject appliedController;
        private string appliedPaint;
        private string draftPaint;
        private string rawInitial;
        private Page page;
        private Vector3 lastPosition;
        private Quaternion lastRotation;
        private Vector3 lastScale;
        private float nextPreviewRender;

        private RectTransform panel;
        private RectTransform form;
        private ScrollRect scroll;
        private TMP_InputField raw;
        private TMP_InputField paint;
        private Button fieldsTab;
        private Button rawTab;
        private Button resetButton;
        private Button applyButton;
        private TMP_Dropdown wireMode;
        private ConnectionView wires;
        private TMP_Text partName;
        private TMP_Text summary;
        private TMP_Text status;
        private PartPreview preview;

        private void Awake()
        {
            wires = GameController.Instance.Connections;
            Build();
            wires.ModeChanged += ShowConnectionMode;
            selection = SelectionGizmo.Instance;
            if (selection != null)
                selection.SelectionChanged += Select;
        }

        private void OnDestroy()
        {
            if (selection != null)
                selection.SelectionChanged -= Select;
            if (wires != null)
                wires.ModeChanged -= ShowConnectionMode;
            preview?.Dispose();
        }

        private void LateUpdate()
        {
            if (!panel.gameObject.activeSelf)
                return;
            if (selected == null)
            {
                Select(null);
                return;
            }

            Transform part = selected.transform;
            bool rotatedOrScaled = part.rotation != lastRotation || part.lossyScale != lastScale;
            if (rotatedOrScaled || part.position != lastPosition)
                RefreshSummary();
            if (rotatedOrScaled)
                preview.Show(selected);
            else if (Time.unscaledTime >= nextPreviewRender)
            {
                preview.Render();
                nextPreviewRender = Time.unscaledTime + 0.6f;
            }
        }

        private void Select(GameObject target)
        {
            if (suspended)
                return;
            selected = target == null ? null : target.GetComponentInParent<ChildScript>();
            if (selected == null || selected.shape == null || !selected.gameObject.activeInHierarchy)
            {
                selected = null;
                preview.Clear();
                panel.gameObject.SetActive(false);
                return;
            }

            page = Page.Parameters;
            panel.gameObject.SetActive(true);
            RefreshSummary();
            preview.Show(selected);
            ResetDraft();
        }

        internal void SetWeldToolActive(bool active)
        {
            suspended = active;
            if (active)
            {
                wasVisible = panel.gameObject.activeSelf;
                panel.gameObject.SetActive(false);
                return;
            }

            GameObject target = selection.selectionFilter.SingleSelectedObject;
            if (wasVisible && selected != null && selected.gameObject == target && target.activeInHierarchy)
            {
                panel.gameObject.SetActive(true);
                RefreshAfterHistory("已更新零件参数");
            }
            else
                Select(target);
        }

        private void RefreshSummary()
        {
            ChildScript part = selected;
            SetText(partName, Live(() => part.DisplayName));

            (int x, int y, int z) = selected.GetBlueprintPosition();
            (int xAxis, int zAxis) = selected.GetBlueprintRotation();
            Vector3 size = selected.GetComponent<BoxCollider>().size;
            UiText source = selected.shape.mod?.Description?.Name is string modName ? Live(() => modName) :
                (UiText)(selected.shape.mod == null ? "原版" : "模组");
            UiText savedState = default;
            if (selected.Controller?["active"] is JValue active &&
                active.Type is JTokenType.Boolean or JTokenType.Integer or JTokenType.Float)
                savedState = Format($"\n保存状态  {(UiText)(active.Value<double>() != 0 ? "开" : "关")}");

            SetText(summary, Format($"已选中 · {source}{savedState}\n位置  {x}, {y}, {z}\n朝向  X {AxisName(xAxis)}　Z {AxisName(zAxis)}\n尺寸  {size.x:g} × {size.z:g} × {size.y:g}"));
            lastPosition = selected.transform.position;
            lastRotation = selected.transform.rotation;
            lastScale = selected.transform.lossyScale;
        }

        private static string AxisName(int axis) => Math.Abs(axis) is < 1 or > 3
            ? "—"
            : (axis < 0 ? "−" : "+") + "XYZ"[Math.Abs(axis) - 1];

        private void ResetDraft()
        {
            appliedController = selected.Controller;
            appliedPaint = selected.GetColorStr();
            draft = (JObject)appliedController?.DeepClone() ?? new JObject();
            draftPaint = appliedPaint;
            ShowDraft();
            RefreshFooter();
        }

        internal void RefreshAfterHistory(UiText historyStatus)
        {
            if (selected == null || !panel.gameObject.activeSelf)
                return;
            if (!selected.gameObject.activeInHierarchy)
            {
                selection.CancelSelection();
                return;
            }
            if (ReferenceEquals(appliedController, selected.Controller) && appliedPaint == selected.GetColorStr())
                return;
            ResetDraft();
            preview.Show(selected);
            RefreshSummary();
            SetStatus(historyStatus);
        }

        private void SetMode(Page next)
        {
            if (page == next || !Stage())
                return;

            page = next;
            ShowDraft();
            RefreshFooter();
        }

        private bool Stage()
        {
            if (selected == null)
                return false;

            try
            {
                if (page == Page.Json)
                {
                    JObject result;
                    using (var textReader = new StringReader(raw.text))
                    using (var reader = new JsonTextReader(textReader) { DateParseHandling = DateParseHandling.None })
                    {
                        result = JObject.Load(reader, new JsonLoadSettings
                        {
                            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                        });
                        if (reader.Read())
                            throw new JsonReaderException("对象后还有多余内容。");
                    }
                    draft = result;
                }
                else
                {
                    var updates = new List<(PartParameter Field, JToken Value)>();
                    foreach (var binding in bindings)
                    {
                        string value = binding.Read();
                        if (value != binding.Original)
                            updates.Add((binding.Field, binding.Field.Parse(value)));
                    }

                    string paintValue = paint.text.Trim().TrimStart('#').ToLowerInvariant();
                    if (paintValue.Length != 6 || !paintValue.All(Uri.IsHexDigit))
                        throw new FormatException("外观颜色需要 6 位十六进制值，例如 34A9BC。");

                    foreach (var update in updates)
                        update.Field.Write(update.Value);
                    draftPaint = paintValue;
                }
                return true;
            }
            catch (JsonException error)
            {
                SetStatus("JSON 无法读取。请检查对象、逗号与引号。", true);
                Debug.LogWarning("Part parameter JSON was rejected: " + error.GetType().Name);
                return false;
            }
            catch (FormatException error)
            {
                SetStatus(error is PartParameterException localized ? localized.Text : (UiText)error.Message, true);
                return false;
            }
        }

        private bool HasChanges() =>
            (selected.Controller == null ? draft.HasValues : !JToken.DeepEquals(selected.Controller, draft)) ||
            draftPaint != selected.GetColorStr();

        private bool Apply()
        {
            if (!Stage())
                return false;

            JToken existingId = selected.Controller?["id"];
            if (existingId != null && !JToken.DeepEquals(existingId, draft["id"]))
            {
                SetStatus("零件 ID 用于连线，请保留原有 ID。", true);
                return false;
            }

            if (!HasChanges())
            {
                SetStatus("当前参数已应用");
                return true;
            }

            if (draft.HasValues && existingId == null)
            {
                BlueprintScript blueprint = selected.GetComponentInParent<BlueprintScript>();
                if (blueprint == null)
                {
                    SetStatus("找不到这个零件所属的蓝图。", true);
                    return false;
                }
                draft["id"] = BlueprintConnections.AllocateId(BlueprintConnections.UsedIds(blueprint));
            }

            ChildScript part = selected;
            bool controllerChanged = (draft.HasValues || part.Controller != null) && !JToken.DeepEquals(part.Controller, draft);
            string beforePaint = part.GetColorStr();
            string afterPaint = draftPaint;
            bool paintChanged = beforePaint != afterPaint;
            JObject beforeController = controllerChanged ? (JObject)part.Controller?.DeepClone() : null;
            JObject afterController = controllerChanged ? (JObject)draft.DeepClone() : null;

            void Restore(JObject controller, string color)
            {
                if (paintChanged)
                    part.SetColor(color);
                if (controllerChanged)
                    part.Controller = (JObject)controller?.DeepClone();
            }

            OperationInvoker.DoOperation(new GenericOperation(
                () => Restore(afterController, afterPaint),
                () => Restore(beforeController, beforePaint)), "修改零件参数");
            if (controllerChanged)
                wires.InvalidateGraph();

            RefreshSummary();
            preview.Render();
            ResetDraft();
            SetStatus("已应用到当前蓝图");
            return true;
        }

        private void Save()
        {
            if (Apply())
                GameController.Instance.blueprintMenu.SaveLoadedBlueprint();
        }

        private void ShowDraft()
        {
            raw.gameObject.SetActive(page == Page.Json);
            scroll.gameObject.SetActive(page != Page.Json);
            HighlightTab(fieldsTab, page == Page.Parameters);
            HighlightTab(rawTab, page == Page.Json);
            if (page == Page.Json)
            {
                rawInitial = draft.ToString(Formatting.Indented);
                raw.SetTextWithoutNotify(rawInitial);
                raw.caretPosition = 0;
                return;
            }

            bindings.Clear();
            for (int i = form.childCount - 1; i >= 0; i--)
            {
                GameObject child = form.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            var part = (selected.shape as Part)?.partData;
            IReadOnlyList<PartParameter> fields = PartParameters.GetFields(draft, part);
            foreach (var group in fields.GroupBy(field => field.Group))
            {
                AddGroup(group.Key);
                foreach (PartParameter field in group)
                    AddField(field);
            }

            AddGroup("外观");
            paint = CreateInput(AddRow("零件颜色（HEX）"), draftPaint);
            Fill((RectTransform)paint.transform);
            AddPaintSwatch();

            AddGroup("零件信息");
            BlockData block = (selected.shape as Block)?.blockData;
            string uuid = part?.Uuid ?? block?.Uuid ?? "";
            AddIdentifier(uuid);
            if (draft["id"] is JValue id)
                AddDetail("连线 ID", id.ToString());
            string material = part?.PhysicsMaterial ?? block?.PhysicsMaterial;
            if (!string.IsNullOrWhiteSpace(material))
                AddDetail("物理材质", material);
            Ratings ratings = part?.Ratings ?? block?.Ratings;
            if (ratings != null)
            {
                AddDetail("耐久评级", ratings.Durability.ToString(CultureInfo.InvariantCulture));
                AddDetail("浮力评级", ratings.Buoyancy.ToString(CultureInfo.InvariantCulture));
                if (ratings.Friction.HasValue)
                    AddDetail("摩擦评级", ratings.Friction.Value.ToString("G", CultureInfo.InvariantCulture));
                if (ratings.Density.HasValue)
                    AddDetail("重量评级", ratings.Density.Value.ToString("G", CultureInfo.InvariantCulture));
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(form);
            scroll.verticalNormalizedPosition = 1f;
        }

        private void AddGroup(UiText label)
        {
            RectTransform row = Rect(form, "Group " + label.Source);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
            TMP_Text header = Text(row, label, 14, Accent);
            Place(header.rectTransform, Vector2.zero, Vector2.one, 8, 0, -8, 0);
            AddDivider(row, 1f);
        }

        private void AddDetail(string label, string value)
        {
            TMP_Text detail = Text(AddRow(label), value, 14, Muted);
            Fill(detail.rectTransform, 4);
        }

        private RectTransform AddRow(UiText label)
        {
            RectTransform row = Rect(form, label.Source);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;

            TMP_Text caption = Text(row, label, 15, Ink);
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 11f;
            caption.fontSizeMax = 15f;
            Place(caption.rectTransform, Vector2.zero, new Vector2(0.52f, 1), 8, 0, -7, 0);
            RectTransform input = Rect(row, "Value");
            Place(input, new Vector2(0.52f, 0), Vector2.one, 0, 2, -4, -2);
            return input;
        }

        private void AddField(PartParameter field)
        {
            RectTransform holder = AddRow(field.Label);
            string original = field.InputText;
            if (field.Options != null)
            {
                var choices = new List<UiText>(field.Options);
                if (!int.TryParse(original, out int option) || option < 0 || option >= choices.Count)
                {
                    option = choices.Count;
                    choices.Add(Format($"原始值 {original}"));
                }
                TMP_Dropdown dropdown = CreateDropdown(holder, choices, option);
                Fill((RectTransform)dropdown.transform);
                bindings.Add((field, original, () => dropdown.value < field.Options.Length
                    ? dropdown.value.ToString(CultureInfo.InvariantCulture) : original));
                dropdown.onValueChanged.AddListener(_ => RefreshFooter());
                return;
            }

            TMP_InputField input = CreateInput(holder, original);
            Fill((RectTransform)input.transform);
            bindings.Add((field, original, () => input.text));
            input.onValueChanged.AddListener(_ => RefreshFooter());
        }

        private void AddPaintSwatch()
        {
            RectTransform swatch = Rect(paint.transform, "Color Swatch");
            Place(swatch, Vector2.right, Vector2.one, -30, 7, -8, -7);
            Image image = swatch.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            paint.textViewport.offsetMax = new Vector2(-37, -7);
            void PreviewPaint(string value)
            {
                PaintSurface(image, ColorUtility.TryParseHtmlString("#" + value.Trim().TrimStart('#'), out Color color)
                    ? color : Border);
            }
            PreviewPaint(draftPaint);
            paint.onValueChanged.AddListener(value =>
            {
                PreviewPaint(value);
                RefreshFooter();
            });
        }

        private void AddIdentifier(string uuid)
        {
            RectTransform row = Rect(form, "零件 UUID");
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
            TMP_Text label = Text(row, "零件 UUID", 14, Ink);
            Place(label.rectTransform, Vector2.up, Vector2.one, 8, -24, -4, -2);
            TMP_InputField field = CreateInput(row, uuid);
            field.readOnly = true;
            field.pointSize = 13f;
            Place((RectTransform)field.transform, Vector2.zero, Vector2.right, 6, 2, -4, 30);
        }

        private void RefreshFooter()
        {
            if (selected == null)
                return;

            bool changedHere = page == Page.Json ? raw.text != rawInitial :
                paint.text.Trim().TrimStart('#').ToLowerInvariant() != draftPaint ||
                    bindings.Any(binding => binding.Read() != binding.Original);
            bool pending = changedHere || HasChanges();
            resetButton.interactable = applyButton.interactable = pending;
            SetStatus(pending ? "有待应用的修改" : GameController.IsCursorVisible ? "可直接保存到当前蓝图" : "按 C 释放鼠标编辑");
        }

        private void ShowConnectionMode(ConnectionMode mode) => wireMode.SetValueWithoutNotify((int)mode);

        private static void HighlightTab(Button button, bool active)
        {
            button.image.color = active ? Border : Surface;
            button.GetComponentInChildren<TMP_Text>().color = active ? Accent : Muted;
        }

        private static void AddDivider(RectTransform owner, float bottom)
        {
            RectTransform divider = Rect(owner, "Divider");
            Place(divider, Vector2.zero, Vector2.right, 6, bottom, -4, bottom + 1f);
            Image image = divider.gameObject.AddComponent<Image>();
            image.color = new Color32(64, 90, 95, 136);
            image.raycastTarget = false;
        }

        private void SetStatus(UiText message, bool error = false)
        {
            SetText(status, message);
            status.color = error ? Error : Muted;
        }

        private void Build()
        {
            RectTransform canvasRoot = Rect(transform, "Part Inspector Canvas");
            canvasRoot.gameObject.layer = LayerMask.NameToLayer("UI");
            CreateOverlay(canvasRoot, 5, interactive: true);

            panel = Rect(canvasRoot, "Part Inspector");
            Place(panel, Vector2.right, Vector2.one, -426, 100, -16, -79);
            PaintSurface(panel.gameObject.AddComponent<Image>(), Border);
            RectTransform panelFill = Rect(panel, "Panel Surface");
            Fill(panelFill, 1f);
            Image background = panelFill.gameObject.AddComponent<Image>();
            PaintSurface(background, Panel);
            background.raycastTarget = false;

            TMP_Text heading = Text(panel, "零件参数", 14, Accent);
            Place(heading.rectTransform, Vector2.up, Vector2.one, 17, -35, -55, -12);
            partName = Text(panel, "", 24, Ink);
            partName.textWrappingMode = TextWrappingModes.NoWrap;
            partName.enableAutoSizing = true;
            partName.fontSizeMin = 16;
            partName.fontSizeMax = 24;
            Place(partName.rectTransform, Vector2.up, Vector2.one, 17, -75, -55, -33);
            Button close = CreateButton(panel, "×", () => Select(null));
            Place((RectTransform)close.transform, Vector2.one, Vector2.one, -48, -48, -16, -16);

            RectTransform partCard = Rect(panel, "Selected Part Card");
            Place(partCard, Vector2.up, Vector2.one, 16, -184, -16, -76);
            PaintSurface(partCard.gameObject.AddComponent<Image>(), Surface);

            RectTransform imageFrame = Rect(panel, "Preview Frame");
            Place(imageFrame, Vector2.up, Vector2.up, 21, -179, 158, -81);
            PaintSurface(imageFrame.gameObject.AddComponent<Image>(), Panel);
            RectTransform previewRect = Rect(imageFrame, "Part Model");
            Fill(previewRect, 3f);
            var image = previewRect.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            preview = new PartPreview(transform, image);

            summary = Text(panel, "", 14, Muted);
            summary.alignment = TextAlignmentOptions.MidlineLeft;
            Place(summary.rectTransform, Vector2.up, Vector2.one, 173, -182, -22, -78);

            RectTransform wireSetting = Rect(panel, "Connection Display");
            Place(wireSetting, Vector2.up, Vector2.one, 16, -225, -16, -192);
            TMP_Text wireLabel = Text(wireSetting, "连线视图", 15, Ink);
            Place(wireLabel.rectTransform, Vector2.zero, new Vector2(0.52f, 1f), 8, 0, -8, 0);
            wireMode = CreateDropdown(wireSetting, new List<string> { "隐藏", "所选零件", "整张蓝图" }, (int)wires.Mode);
            Place((RectTransform)wireMode.transform, new Vector2(0.52f, 0), Vector2.one, 0, 0, 0, 0);
            wireMode.onValueChanged.AddListener(value => wires.SetMode((ConnectionMode)value));

            RectTransform tabs = Rect(panel, "Inspector Tabs");
            Place(tabs, Vector2.up, Vector2.one, 16, -266, -16, -235);
            var tabLayout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabLayout.spacing = 6;
            tabLayout.childControlWidth = tabLayout.childControlHeight = true;
            fieldsTab = CreateButton(tabs, "参数", () => SetMode(Page.Parameters));
            rawTab = CreateButton(tabs, "控制器 JSON", () => SetMode(Page.Json));

            RectTransform scrollRoot = Rect(panel, "Parameter List");
            Place(scrollRoot, Vector2.zero, Vector2.one, 16, 80, -16, -274);
            scroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 27;

            RectTransform viewport = Rect(scrollRoot, "Viewport");
            Place(viewport, Vector2.zero, Vector2.one, 0, 0, -12, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            scroll.viewport = viewport;
            scroll.verticalScrollbar = VerticalScrollbar(scrollRoot);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            form = Rect(viewport, "Fields");
            form.anchorMin = Vector2.up;
            form.anchorMax = Vector2.one;
            form.pivot = Vector2.up;
            form.offsetMin = Vector2.zero;
            form.offsetMax = Vector2.zero;
            var layout = form.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 4;
            form.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = form;

            raw = CreateInput(panel, "", true);
            raw.name = "Controller JSON";
            Place((RectTransform)raw.transform, Vector2.zero, Vector2.one, 16, 80, -16, -274);
            raw.verticalScrollbar = VerticalScrollbar(raw.transform);
            raw.textViewport.offsetMax = new Vector2(-16, -7);
            raw.onValueChanged.AddListener(_ => RefreshFooter());

            status = Text(panel, "", 13, Muted);
            status.enableAutoSizing = true;
            status.fontSizeMin = 10f;
            status.fontSizeMax = 13f;
            Place(status.rectTransform, Vector2.zero, Vector2.right, 17, 46, -17, 72);
            AddDivider(panel, 75f);

            RectTransform actions = Rect(panel, "Actions");
            Place(actions, Vector2.zero, Vector2.right, 16, 12, -16, 44);
            var buttons = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            buttons.spacing = 6;
            buttons.childControlWidth = buttons.childControlHeight = true;
            resetButton = CreateButton(actions, "重置", ResetDraft);
            applyButton = CreateButton(actions, "应用", () => Apply());
            CreateButton(actions, "保存蓝图", Save, primary: true);
            panel.gameObject.SetActive(false);
        }
    }
}
