using Assets.Scripts.Tool;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Localization;
using System;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Unity.UI;
using Assets.Scripts.Operations;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static Assets.Scripts.Localization.EditorLanguage;
#if UNITY_EDITOR
using System.Linq;
using UnityEditor.ShortcutManagement;
#endif

namespace Assets.Scripts.Unity
{
    public class GameController : MonoBehaviour
    {
        public static GameController Instance;
#if UNITY_EDITOR
        private string previousShortcutProfile;
#endif
        internal ConnectionView Connections { get; private set; }
        internal BlueprintEditor EditorTools { get; private set; }
        private PartInspector partInspector;
        private WeldPanel weldPanel;

        [Header("References")]
        public PlayerController playerController;
        public HotbarController hotbarController;
        public ToolController toolController;
        public MessageController messageController;

        // unity player input system : https://github.com/Unity-Technologies/InputSystem/blob/develop/Packages/com.unity.inputsystem/InputSystem/Plugins/PlayerInput/PlayerInput.cs
        public PlayerInput playerInput;
        public BlueprintMenu blueprintMenu;
        public EscapeMenu escapeMenu;

        [Header("Instances")]
        public InputActions inputActions;

        [Header("Prefabs")]
        public GameObject Cube;

        public GameObject Blueprint;
        public GameObject Body;
        public GameObject Block;
        public GameObject Part;
        public GameObject Joint;
        public GameObject SubMesh;

        [Header("Materials")]
        public UnityEngine.Material partMaterial;
        public UnityEngine.Material glassPartMaterial;

        public UnityEngine.Material blockMaterial;
        public UnityEngine.Material glassBlockMaterial;

        [Header("Settings/properties")]
        public bool potatoMode = false;
        public static bool IsCursorVisible { get; private set; }


        [Header("Paths")]
        public string upgradeResourcesPath = "$Game_data/upgrade_resources.json";

        public void Awake()
        {
            if (Instance == null) // stupid singleton to make class variables available anywhere
                Instance = this;
            else
                throw new Exception("more than one GameController");

            inputActions = new InputActions();
            IsCursorVisible = true;
#if UNITY_EDITOR
            if (!Application.isBatchMode && ShortcutManager.instance.GetAvailableProfileIds().Contains("playmode"))
            {
                previousShortcutProfile = ShortcutManager.instance.activeProfileId;
                ShortcutManager.instance.activeProfileId = "playmode";
            }
#endif
        }
        private void OnApplicationQuit()
        {
#if UNITY_EDITOR
            if (previousShortcutProfile != null)
                ShortcutManager.instance.activeProfileId = previousShortcutProfile;
#endif

        }

        private void Start()
        {
            OperationInvoker.ClearOperations();
            Connections = gameObject.AddComponent<ConnectionView>();
            EditorTools = new BlueprintEditor(this);
            partInspector = gameObject.AddComponent<PartInspector>();
            weldPanel = new WeldPanel(transform, EditorTools);
            var settings = gameObject.AddComponent<SettingsMenu>();
            settings.Initialize(this, escapeMenu.MenuRoot, escapeMenu.BackToPause);
            escapeMenu.AttachSettings(settings);
        }

        internal void ReplayHistory(bool redo)
        {
            if (!blueprintMenu.HasLoadedBlueprint)
                return;

            if (toolController.selectedTool is MutatorTool mutator)
                mutator.FinishHeldTransform();

            string operation = redo ? OperationInvoker.RedoLabel : OperationInvoker.UndoLabel;
            if (operation == null)
            {
                messageController.WarningMessage(redo ? "没有可重做的操作" : "没有可撤销的操作");
                return;
            }

            EditorTools.HidePartChoices();
            int topology = BlueprintMenu.blueprintObject.TopologyVersion;
            if (redo)
                OperationInvoker.RedoOperation();
            else
                OperationInvoker.UndoOperation();
            UiText status = redo ? Format($"已重做 {(UiText)operation}") : Format($"已撤销 {(UiText)operation}");
            if (BlueprintMenu.blueprintObject.TopologyVersion != topology)
            {
                RefreshWeld(status);
                return;
            }
            Connections.InvalidateGraph();
            Connections.Editor.RefreshAfterHistory(status);
            partInspector.RefreshAfterHistory(status);
            messageController.WarningMessage(status);
        }

        internal void RefreshWeld(UiText status)
        {
            EditorTools.HidePartChoices();
            EditorTools.ClearIsolation();
            Connections.Editor.ResetSelection();
            Connections.InvalidateGraph();
            SelectionGizmo selection = SelectionGizmo.Instance;
            GameObject selected = selection.selectionFilter.SingleSelectedObject;
            if (selected != null && !selected.activeInHierarchy)
                selection.CancelSelection();
            else
                weldPanel.Refresh();
            partInspector.RefreshAfterHistory(status);
            messageController.WarningMessage(status);
        }

        internal void SetWeldToolActive(bool active)
        {
            if (active)
                partInspector.SetWeldToolActive(true);
            weldPanel.SetEquipped(active);
            if (!active)
                partInspector.SetWeldToolActive(false);
        }

        private void OnEnable()
        {
            playerInput.currentActionMap = inputActions.Game;
            
            inputActions.Game.Camera.performed += ctx => { if (ctx.ReadValueAsButton()) OnCursorToggle(); };
            inputActions.Game.Escape.performed += HandleEscape;
            inputActions.UI.Escape.performed += HandleEscape;

            Button focusBtn = GameObject.Find("PullFocusButton").GetComponent<Button>();
            focusBtn.onClick.AddListener(() =>
            {
                if (toolController.selectedTool?.OnFocus() == true)
                {
                    EditorTools?.HidePartChoices();
                    SetCursorState(false);
                }
            });
        }

        private double lastEscapeTime = double.NegativeInfinity;

        private void HandleEscape(InputAction.CallbackContext context)
        {
            if (!context.ReadValueAsButton() || context.time == lastEscapeTime)
                return;

            lastEscapeTime = context.time;
            bool released = IsCursorVisible;
            if (messageController.TryDismiss() || EditorTools?.TryDismiss() == true)
            {
                if (released && !blueprintMenu.IsOpen && !escapeMenu.IsOpen)
                    SetCursorState(false);
                return;
            }
            if (escapeMenu.IsOpen)
            {
                escapeMenu.Toggle();
                return;
            }
            var dropdown = EventSystem.current?.currentSelectedGameObject?.GetComponentInParent<TMP_Dropdown>();
            if (dropdown != null && dropdown.IsExpanded)
                dropdown.Hide();

            EditorTools?.HidePartChoices();
            if (released)
            {
                if (!blueprintMenu.CloseLibrary() && EditorTools?.IsPickingWeld != true)
                    toolController.selectedTool?.OnEsc(true);
                SetCursorState(false);
                return;
            }
            if (toolController.selectedTool?.OnEsc(true) != false)
                escapeMenu.Toggle();
        }

        private void OnDisable()
        {
            EditorTools?.Reset(restoreCursor: false);
            inputActions.Disable();
            inputActions.Dispose();
        }

        private void OnDestroy()
        {
            weldPanel?.Dispose();
            EditorTools?.Dispose();
        }

        public void SetPotatoMode(Toggle toggle)
        {
            potatoMode = toggle.isOn;
        }

        public static void OnCursorToggle()
        {
            if (Instance.messageController.HasDialog || Instance.EditorTools?.HasDialog == true)
                return;
            SetCursorState(!IsCursorVisible);
        }

        public static void SetCursorState(bool cursorVisible)
        {
            var newmap = cursorVisible ? Instance.inputActions.UI.Get() : Instance.inputActions.Game.Get();
            if (Instance.playerInput.currentActionMap != newmap) Instance.playerInput.currentActionMap = newmap;

            IsCursorVisible = cursorVisible;
            Cursor.lockState = IsCursorVisible ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = IsCursorVisible;
            Instance.EditorTools?.UpdatePartChoiceHint();
            Instance.hotbarController?.UpdateCursorHint(cursorVisible);
            //Time.timeScale = cursorVisible ? 0 : 1;
            EventSystem.current.SetSelectedGameObject(null);
        }


        private static bool wasCursorVisible = true;
        /// <summary>
        /// calling this with 'true' will make cursor visible, 'false' will reset cursor state to what it was before called with 'true'
        /// </summary>
        /// <param name="UiOpens"></param>
        public static void CursorFocusUI(bool UiOpens)
        {
            if (UiOpens)
            {
                wasCursorVisible = IsCursorVisible;
                SetCursorState(true);
            }
            else
            {
                SetCursorState(wasCursorVisible);
            }
        }
    }

}
