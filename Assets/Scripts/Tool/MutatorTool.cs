using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Extensions;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Operations;
using Assets.Scripts.Localization;
using Assets.Scripts.Unity;
using Assets.Scripts.Unity.UI;
using Assets.Scripts.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

namespace Assets.Scripts.Tool
{
    public class MutatorTool : AbstractTool
    {
        /*
         * protected static PlayerController PlayerController { get; private set; }
         * protected static TMP_Text TitleText { get; private set; }
         * protected static TMP_Text DescriptionText { get; private set; }
         * 
         * protected readonly string title;
         * protected readonly string description;
         * public Sprite sprite;
         * 
         * public List<ToolFunction> functions;
         * public ToolFunction selectedToolFunction;
         * public int SelectedToolIndex { get; private set; }
         * 
         * protected bool leftClickButtonState;
         * protected bool rightClickButtonState;
         * protected bool interactButtonState;
         * protected bool nextRotationButtonState;
         * protected bool previousRotationButtonState;
         * protected bool rButtonState;
         * protected bool fButtonState;
         * protected bool tabButtonState;
         * protected bool escButtonState; 
         */
        private SelectionGizmo selectionGizmo;
        private MoveGizmo moveGizmo;
        private RotateGizmo rotateGizmo;
        private TransformPose[] motionBefore;
        private string motionLabel;
        private BlueprintScript motionBlueprint;

        private readonly struct TransformPose
        {
            public readonly Transform Target;
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;

            public TransformPose(Transform target)
            {
                Target = target;
                Position = target.position;
                Rotation = target.rotation;
            }
        }

        public MutatorTool() : base(title: "编辑", description: "移动、旋转、上色与查看零件")
        {
            MessageController messageController = GameController.Instance.messageController;
            sprite = Resources.Load<Sprite>("Textures/mutate");
            functions = new List<ToolFunction>()
            {
                // todo: select shapes function, 'e' adds extra filters such as color, type etc, ctr+a selects all
                //new ToolFunction { title = "select shapes", description = "", sprite = Resources.Load<Sprite>( "Textures/mutate" ),
                //    OnEquip = ShowSelection, OnInteract = ToggleSelectionMenu, OnLeftClick = Selection, OnUnEquip = StopSelection, OnRightClick = b => CancelSelection()},
                new ToolFunction { title = "移动", description = "左键选择零件，用移动轴调整位置", sprite = Resources.Load<Sprite>( "Textures/move" ),
                    OnEquip = EquipMoveFunction, OnUnEquip = UnEquipMoveFunction, OnLeftClick = SelectionMoveLMB, OnRightClick = SelectionMoveRMB, OnMove2 = MoveSelectionByArrows },
                new ToolFunction { title = "旋转", description = "左键选择零件，用旋转环调整朝向", sprite = Resources.Load<Sprite>( "Textures/mutate" ),
                    OnEquip = EquipRotateFunction, OnUnEquip = UnEquipRotateFunction, OnLeftClick = SelectionRotateLMB, OnRightClick = SelectionRotateRMB, OnNextRotation = ToggleGridMode},
                /*new ToolFunction { title = "scale blocks", description = "", sprite = Resources.Load<Sprite>( "Textures/mutate" ) ,OnEquip = () => {
                    messageController.WarningMessage("Feature not yet implemented."); 
                }},//*/
                new ToolFunction { title = "上色", description = "选中零件后按 E 打开颜色选择", sprite = Resources.Load<Sprite>( "Textures/colorWheel" ),
                    OnEquip = EquipColorFunction, OnUnEquip = UnEquipColorFunction, OnLeftClick = SelectionColorLMB, OnRightClick = SelectionColorRMB, OnInteract = OpenColorOnInteract, OnFocus = CloseColorGui, OnEsc = _ => CloseColorGui()},
                new ToolFunction { title = "零件参数", description = "准星对准零件后左键，右侧编辑", sprite = Resources.Load<Sprite>("Textures/part_inspector"),
                    OnEquip = () => selectionGizmo.SetActive(true), OnLeftClick = InspectPart,
                    OnRightClick = ClearPartSelection },
                new ToolFunction { title = "查看连线", description = "F 编辑连线 · E 显示或隐藏连线", sprite = Resources.Load<Sprite>("Textures/connections"),
                    OnEquip = ShowBlueprintConnections, OnUnEquip = LeaveConnectionTool, OnInteract = ToggleConnections,
                    OnLeftClick = WireLeftClick, OnRightClick = WireRightClick, OnF = EditWires, OnR = ReverseWire },
                new ToolFunction { title = "焊接关系", description = "左键查看零件所属整体或关节两端", sprite = Resources.Load<Sprite>("Textures/weld_relationship"),
                    OnEquip = EquipWeldFunction, OnUnEquip = () => GameController.Instance.SetWeldToolActive(false),
                    OnLeftClick = InspectPart, OnRightClick = ClearPartSelection },
            };
        }


        public override void OnStart()
        {
            selectionGizmo = SelectionGizmo.Instance;
            moveGizmo = MoveGizmo.Instance;
            rotateGizmo = RotateGizmo.Instance;
        }

        public override void OnUnEquip()
        {
            base.OnUnEquip();
            moveGizmo.SetActive(false);
            selectionGizmo.SetActive(false);
            rotateGizmo.SetActive(false);
        }

        public override void OnUpdate()
        {
            if (motionBefore != null && (GameController.IsCursorVisible || Mouse.current?.leftButton.isPressed == false))
                FinishHeldTransform();
            base.OnUpdate();
        }

        internal void FinishHeldTransform()
        {
            if (moveGizmo.IsMoving || rotateGizmo.IsRotating)
            {
                moveGizmo.CancelMove();
                rotateGizmo.CancelRotate();
                if (SelectedToolIndex == 1 && selectionGizmo.HasSelection())
                {
                    moveGizmo.SetActive(true, MoveCenterRotationPoint);
                    rotateGizmo.SetActive(true, RotateObject);
                }
            }
            CommitTransformEdit();
        }

        private void BeginTransformEdit(string label)
        {
            if (motionBefore != null || BlueprintMenu.blueprintObject == null || !selectionGizmo.HasSelection())
                return;
            motionBefore = selectionGizmo.selectionFilter.GetSelectedGameObjects().Where(item => item != null).Distinct()
                .Select(item => new TransformPose(item.transform)).ToArray();
            motionLabel = label;
            motionBlueprint = BlueprintMenu.blueprintObject;
        }

        private void CommitTransformEdit()
        {
            TransformPose[] before = motionBefore;
            BlueprintScript owner = motionBlueprint;
            motionBefore = null;
            motionBlueprint = null;
            if (before == null || owner == null || owner != BlueprintMenu.blueprintObject || before.Any(pose => pose.Target == null))
                return;

            TransformPose[] after = before.Select(pose => new TransformPose(pose.Target)).ToArray();
            bool changed = false;
            for (int index = 0; index < before.Length; index++)
                changed |= before[index].Position != after[index].Position || before[index].Rotation != after[index].Rotation;
            if (changed)
                OperationInvoker.RecordAppliedOperation(new GenericOperation(
                    () => RestoreTransforms(after), () => RestoreTransforms(before)), motionLabel);
        }

        private void RestoreTransforms(TransformPose[] poses)
        {
            foreach (TransformPose pose in poses)
                pose.Target.SetPositionAndRotation(pose.Position, pose.Rotation);

            if (!selectionGizmo.HasSelection())
                return;
            var affected = new HashSet<Transform>(poses.Select(pose => pose.Target));
            if (!selectionGizmo.selectionFilter.GetSelectedGameObjects().Any(item => item != null && affected.Contains(item.transform)))
                return;

            Physics.SyncTransforms();
            selectionGizmo.selectionFilter = selectionGizmo.selectionFilter.RefreshBounds();
            if (GameController.Instance.toolController.selectedTool != this)
                return;
            if (SelectedToolIndex == 0)
                ShowMoveGizmo(selectionGizmo.selectionFilter);
            else if (SelectedToolIndex == 1)
                RotateSelected(selectionGizmo.selectionFilter);
        }

        private void ShowBlueprintConnections()
        {
            selectionGizmo.SetActive(true);
            ConnectionView view = GameController.Instance.Connections;
            view.Editor.SetEquipped(true);
            view.SetMode(ConnectionMode.Blueprint);
        }

        private void LeaveConnectionTool()
        {
            ConnectionView view = GameController.Instance.Connections;
            view.Editor.SetEquipped(false);
            view.SetMode(ConnectionMode.Hidden);
        }

        private void EditWires(bool pressed)
        {
            if (pressed)
                GameController.Instance.Connections.Editor.Toggle();
        }

        private void WireLeftClick(bool pressed)
        {
            ConnectionEditor editor = GameController.Instance.Connections.Editor;
            if (editor.IsEditing)
                editor.LeftClick(pressed);
            else
                InspectPart(pressed);
        }

        private void WireRightClick(bool pressed)
        {
            if (!pressed)
                return;
            ConnectionEditor editor = GameController.Instance.Connections.Editor;
            if (editor.IsEditing)
                editor.Disconnect();
            else
                ClearPartSelection(true);
        }

        private void ReverseWire(bool pressed)
        {
            ConnectionEditor editor = GameController.Instance.Connections.Editor;
            if (pressed && editor.IsEditing)
                editor.Reverse();
        }

        private void ToggleConnections(bool pressed)
        {
            if (!pressed)
                return;

            ConnectionView connections = GameController.Instance.Connections;
            connections.SetMode(connections.Mode == ConnectionMode.Hidden ? ConnectionMode.Blueprint : ConnectionMode.Hidden);
        }

        private void ClearPartSelection(bool pressed)
        {
            if (pressed)
                selectionGizmo.CancelSelection();
        }

        private void InspectPart(bool pressed)
        {
            if (!pressed)
                GameController.Instance.EditorTools.Inspect();
        }
        
        private void EquipWeldFunction()
        {
            selectionGizmo.SetActive(true);
            GameController.Instance.SetWeldToolActive(true);
        }


        // // don't do anything on clicking the function in the hotbar:
        // public override void OnHotBarFunctionClick() {}

        private void ShowMoveGizmo(SelectionFilter selectionFilter)
        {
            moveGizmo.SetActive(true, MoveObjects);
            moveGizmo.SetPosition(selectionFilter.GetCenter());
        }

        private void MoveObjects(Vector3Int offset)
        {
            if (offset == Vector3Int.zero || !selectionGizmo.HasSelection())
                return;
            List<GameObject> gameObjects = selectionGizmo.selectionFilter.GetSelectedGameObjects();
            selectionGizmo.selectionFilter = SelectionFilter.FromGameObjects(
                gameObjects,
                selectionGizmo.selectionFilter.min + offset,
                selectionGizmo.selectionFilter.max + offset);
            foreach (GameObject gameObject in gameObjects)
            {
                gameObject.transform.position += offset;
            }
        }
        
        private void OpenFilterMenu(bool keyDown)
        {
            if (selectionGizmo.HasSelection())
            {

                GameController.Instance.messageController.WarningMessage("Feature not yet implemented.");
            }
        }

        // ---------------------

        private void EquipMoveFunction()
        {
            selectionGizmo.SetActive(true, ShowMoveGizmo);
            bool hasSelection = selectionGizmo.HasSelection();
            moveGizmo.SetActive(hasSelection, MoveObjects);
            if (hasSelection)
            {
                moveGizmo.SetPosition(selectionGizmo.selectionFilter.GetCenter());
            }
        }

        private void UnEquipMoveFunction()
        {
            CommitTransformEdit();
            moveGizmo.SetActive(false);
        }

        private void SelectionMoveLMB(bool keyDown)
        {
            if (selectionGizmo.IsSelecting || selectionGizmo.IsScaling || !moveGizmo.Move(keyDown))
                selectionGizmo.Selection(keyDown, PlayerController.isSprinting);
            if (keyDown && moveGizmo.IsMoving)
                BeginTransformEdit("移动零件");
            if (!keyDown)
                CommitTransformEdit();
        }
        private void SelectionMoveRMB(bool keyDown)
        {
            CommitTransformEdit();
            moveGizmo.CancelMove();
            if (!selectionGizmo.Selection(false))
            {
                selectionGizmo.CancelSelection();
                moveGizmo.SetActive(false);
            }
        }

        private void MoveSelectionByArrows(Vector3 vector3)
        {
            Vector3 angles = PlayerController.gameObject.transform.eulerAngles;
            var rotation90 = Mathf.RoundToInt(angles.y / 90f) * 90;
            vector3 = vector3.Rotate(0, rotation90, 0);
            
            Vector3Int offset = Vector3Int.RoundToInt(vector3);

            if (offset == Vector3Int.zero || !selectionGizmo.HasSelection())
                return;
            bool ownStep = motionBefore == null;
            BeginTransformEdit("移动零件");
            MoveObjects(offset);
            moveGizmo.SetPosition(selectionGizmo.selectionFilter.GetCenter());
            if (ownStep)
                CommitTransformEdit();
        }

        private void ToggleMoveMenu(bool keyDown)
        {
            selectionGizmo.SetActive(true, ShowMoveGizmo);
        }

        // ----------------------------


        private void RotateSelected(SelectionFilter selectionFilter)
        {
            Vector3 position = Vector3Int.FloorToInt(selectionGizmo.selectionFilter.GetCenter()) + Vector3.one / 2f;
            moveGizmo.SetPosition(position);
            rotateGizmo.SetPosition(position);
            moveGizmo.SetActive(true, MoveCenterRotationPoint);
            rotateGizmo.SetActive(true, RotateObject);
        }

        private void MoveCenterRotationPoint(Vector3Int offset) // position should also work on 0.5 0.5 0.5 offset
        {
            rotateGizmo.transform.position += offset;
        }


        private Vector3Int lastRotation = Vector3Int.zero;

        private void RotateObject(Vector3Int rotation)
        {
            var pivot = moveGizmo.transform.position;
            var rotation90 = Vector3Int.RoundToInt((Vector3)rotation / 90f) * 90;

            var rotationDelta = rotation90 - lastRotation;

            if (rotationDelta != Vector3Int.zero)
            {
                SelectionFilter selectionFilter = selectionGizmo.selectionFilter;
                List<GameObject> gameObjects = selectionFilter.GetSelectedGameObjects();
                selectionGizmo.selectionFilter = SelectionFilter.FromGameObjects( gameObjects,
                    Vector3Int.RoundToInt(((Vector3)selectionFilter.min).Rotate(rotationDelta, pivot)),
                    Vector3Int.RoundToInt(((Vector3)selectionFilter.max).Rotate(rotationDelta, pivot)));

                foreach (GameObject gameObject in gameObjects)
                {
                    gameObject.transform.RotateAround(pivot, ((Vector3)rotationDelta).normalized, rotationDelta.magnitude);
                }
            }
            lastRotation = rotation90;
        }



        private void EquipRotateFunction()
        {
            selectionGizmo.SetActive(true, RotateSelected);
            bool hasSelection = selectionGizmo.HasSelection();
            moveGizmo.SetActive(hasSelection, MoveCenterRotationPoint);
            rotateGizmo.SetActive(hasSelection, RotateObject);
            if (hasSelection)
            {
                Vector3 position = Vector3Int.FloorToInt(selectionGizmo.selectionFilter.GetCenter()) + Vector3.one/2f;
                moveGizmo.SetPosition(position);
                rotateGizmo.SetPosition(position);
            }
        }

        private void UnEquipRotateFunction()
        {
            CommitTransformEdit();
            moveGizmo.SetActive(false);
            rotateGizmo.SetActive(false);
        }

        private void SelectionRotateLMB(bool keyDown)
        {
            if (selectionGizmo.IsSelecting || selectionGizmo.IsScaling) // end selection
            {
                selectionGizmo.Selection(keyDown);
                return;
            }
            if (rotateGizmo.IsRotating) // ending rotation
            {
                rotateGizmo.Rotate(keyDown);
                moveGizmo.SetActive(true, MoveCenterRotationPoint);
                if (!keyDown)
                    CommitTransformEdit();
                return;
            }
            if (moveGizmo.IsMoving) // ending movement
            {
                moveGizmo.Move(keyDown);
                rotateGizmo.SetActive(true, RotateObject);
                return;
            }
            if (rotateGizmo.Rotate(keyDown)) // begin either rotation or move (if possible)
            {
                lastRotation = Vector3Int.zero;
                moveGizmo.SetActive(false);
                if (keyDown)
                    BeginTransformEdit("旋转零件");
                return;
            }
            else if (moveGizmo.Move(keyDown))
            {
                rotateGizmo.SetActive(false);
                return;
            }

            selectionGizmo.Selection(keyDown, PlayerController.isSprinting); // change selection
        }

        private void SelectionRotateRMB(bool keyDown)
        {
            CommitTransformEdit();
            moveGizmo.CancelMove();
            rotateGizmo.CancelRotate();
            if (!selectionGizmo.Selection(false))
            {
                selectionGizmo.CancelSelection();
                moveGizmo.SetActive(false);
                rotateGizmo.SetActive(false);
            }
        }

        private void ToggleGridMode(bool keyDown) // 'Q'
        {
            if (!keyDown) return;
            bool hasSelection = selectionGizmo.HasSelection();
            if (hasSelection)
            {
                bool isCenter = Mathf.RoundToInt(moveGizmo.transform.position.x * 2f).mod(2) == 1;
                Vector3 position = Vector3Int.FloorToInt(selectionGizmo.selectionFilter.GetCenter()) + (isCenter ? Vector3.zero : Vector3.one / 2);
                moveGizmo.SetPosition(position);
                rotateGizmo.SetPosition(position);
            }
        }



        private void EquipColorFunction()
        {
            selectionGizmo.SetActive(true, filter =>
            {
                if (!selectionGizmo.IsScaling && !selectionGizmo.IsSelecting &&
                    !GameController.Instance.EditorTools.HasPartChoices)
                    OpenColorMenu();
            });
            if (selectionGizmo.HasSelection())
                OpenColorMenu();
        }

        private Color fillColor = Color.black;

        private void OpenColorOnInteract(bool pressed)
        {
            if (pressed)
                OpenColorMenu();
        }

        private void OpenColorMenu()
        {
            SelectionFilter selectionFilter = selectionGizmo.selectionFilter;
            if (BlueprintMenu.blueprintObject == null || !selectionGizmo.HasSelection())
                return;
            GameController.Instance.EditorTools.HidePartChoices();
            if (!ColorPicker.done)
            {
                ColorPicker.Done();
                return;
            }
            ChildScript[] parts = selectionFilter.GetSelectedGameObjects().Where(item => item != null)
                .Select(item => item.GetComponent<ChildScript>()).Where(part => part != null).Distinct().ToArray();
            if (parts.Length == 0)
                return;
            Color[] before = parts.Select(part => part.GetColor()).ToArray();
            bool previewSingle = !selectionFilter.IsMultiSelection;
            Color initial = previewSingle ? before[0] : fillColor;

            void ApplyPaint(Color? color)
            {
                for (int index = 0; index < parts.Length; index++)
                    if (parts[index] != null)
                        parts[index].SetColor(color ?? before[index]);
            }

            GameController.CursorFocusUI(true);
            bool opened = ColorPicker.Create(initial, "上色",
                preview =>
                {
                    if (previewSingle && parts[0] != null)
                        parts[0].SetColor(preview);
                },
                selectedColor =>
                {
                    fillColor = selectedColor;
                    if (before.Any(previous => !((Color32)previous).Equals((Color32)selectedColor)))
                        OperationInvoker.DoOperation(new GenericOperation(
                            () => ApplyPaint(selectedColor), () => ApplyPaint(null)), "上色");
                    else
                        ApplyPaint(null);
                    GameController.CursorFocusUI(false);
                },
                onCanceled: () =>
                {
                    ApplyPaint(null);
                    GameController.CursorFocusUI(false);
                });
            if (!opened)
                GameController.CursorFocusUI(false);
            else
                LocalizeColorPicker();
        }

        private static void LocalizeColorPicker()
        {
            ColorPicker picker = UnityEngine.Object.FindFirstObjectByType<ColorPicker>();
            if (picker == null)
                return;
            EditorLanguage.SetText(picker.transform.GetChild(0).GetChild(0).GetComponent<TMP_Text>(), "上色");
            foreach (TMP_Text label in picker.GetComponentsInChildren<TMP_Text>(true))
            {
                string caption = label.text?.Trim() switch
                {
                    "Apply" => "应用",
                    "Cancel" => "取消",
                    "OK" => "确定",
                    "Done" => "完成",
                    _ => null
                };
                if (caption != null)
                    EditorLanguage.SetText(label, caption);
            }
        }

        private void UnEquipColorFunction()
        {
            moveGizmo.SetActive(false);
            ColorPicker.Cancel();
            // hide ui
        }

        private void SelectionColorLMB(bool keyDown)
        {
            selectionGizmo.Selection(keyDown, PlayerController.isSprinting);
        }

        private void SelectionColorRMB(bool keyDown)
        {
            if (!selectionGizmo.Selection(false))
            {
                selectionGizmo.CancelSelection();
            }
        }

        private bool CloseColorGui() // on focus
        {
            ColorPicker.Cancel();
            return true;
        }

    }
}
