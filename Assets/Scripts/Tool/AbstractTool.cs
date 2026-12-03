using Assets.Scripts.Unity;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.Scripts.Tool
{
    public abstract class AbstractTool
    {
        protected static readonly PlayerController PlayerController = GameController.Instance.playerController;

        protected readonly string title;
        protected readonly string description;
        public string DisplayName => title;
        internal string DisplayDescription => description;
        public Sprite sprite;

        public List<ToolFunction> functions;
        public int SelectedToolIndex { get; private set; } = -1;
        public ToolFunction selectedToolFunction => SelectedToolIndex >= 0 ? functions[SelectedToolIndex] : null;

        protected Vector3 previousArrowsState;
        protected bool leftClickButtonState;
        protected bool rightClickButtonState;
        protected bool interactButtonState;
        protected bool nextRotationButtonState;
        protected bool previousRotationButtonState;
        protected bool rButtonState;
        protected bool fButtonState;
        protected bool tabButtonState;
        protected bool escButtonState;

        public AbstractTool(string title = "unnamed tool", string description = "")
        {
            this.title = title;
            this.description = description;
        }

        public virtual void SelectToolFunction(int index)
        {
            selectedToolFunction?.OnUnEquip?.Invoke();
            SelectedToolIndex = index >= 0 && index < functions.Count ? index : -1;
            selectedToolFunction?.OnEquip?.Invoke();
        }

        /// <summary>
        /// called after playercontroller.OnStart()
        /// </summary>
        public virtual void OnStart()
        {

        }

        public virtual void OnEquip()
        {
        }

        /// <summary>
        /// Releases the tool's active function when leaving the group.
        /// </summary>
        public virtual void OnUnEquip() => SelectToolFunction(-1);
        /// <summary>
        /// default implementation: toolfunction.onUpdate
        /// </summary>
        public virtual void OnUpdate()
        {
            selectedToolFunction?.OnUpdate?.Invoke();
        }
        /// <summary>
        /// default implementation: toolfunction.onFixedUpdate
        /// </summary>
        public virtual void OnFixedUpdate()
        {
            selectedToolFunction?.OnFixedUpdate?.Invoke();
        }

        /// <summary>
        /// on left click when tool equipped.
        /// basic implementation: save state in leftClickState & perform selectedToolFunction.onLeftClick
        /// </summary>
        /// <param name="isKeyDown"></param>
        public virtual void OnLeftClick(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            leftClickButtonState = isKeyDown;
            selectedToolFunction?.OnLeftClick?.Invoke(isKeyDown);
        }
        /// <summary>
        /// on left click when tool equipped.
        /// basic implementation: save state in rightClickState & perform selectedToolFunction.onRightClick
        /// </summary>
        /// <param name="isKeyDown"></param>
        public virtual void OnRightClick(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            rightClickButtonState = isKeyDown;
            selectedToolFunction?.OnRightClick?.Invoke(isKeyDown);
        }

        public virtual void OnInteract(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            interactButtonState = isKeyDown;
            selectedToolFunction?.OnInteract?.Invoke(isKeyDown);
        }

        public virtual void OnNextRotation(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            nextRotationButtonState = isKeyDown;
            selectedToolFunction?.OnNextRotation?.Invoke(isKeyDown);
        }

        public virtual void OnPreviousRotation(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            previousRotationButtonState = isKeyDown;
            selectedToolFunction?.OnPreviousRotation?.Invoke(isKeyDown);
        }


        public virtual void OnMove2(Vector3 vector3)
        {
            previousArrowsState = vector3;
            selectedToolFunction?.OnMove2?.Invoke(vector3);
        }
        public virtual void OnR(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            rButtonState = isKeyDown;
            selectedToolFunction?.OnR?.Invoke(isKeyDown);
        }
        public virtual void OnF(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            fButtonState = isKeyDown;
            selectedToolFunction?.OnF?.Invoke(isKeyDown);
        }
        public virtual void OnTab(bool isKeyDown)
        {
            //if (HotbarController.IsToolBarSelected)
            //    return;
            tabButtonState = isKeyDown;
            selectedToolFunction?.OnTab?.Invoke(isKeyDown);
        }
        /// <summary>
        /// This method is meant to close menu's on 'esc'
        /// </summary>
        /// <param name="isKeyDown"></param>
        /// <returns>return true to open escape menu</returns>
        public virtual bool OnEsc(bool isKeyDown)
        {
            escButtonState = isKeyDown;
            return selectedToolFunction?.OnEsc == null || selectedToolFunction.OnEsc.Invoke(isKeyDown);
        }
        /// <summary>
        /// Similar to 'esc', called when clicking next to ui, on the background
        /// this is also meant for closing menu's
        /// </summary>
        /// <param name="isKeyDown"></param>
        /// <returns>return true to capture cursor</returns>
        public virtual bool OnFocus()
        {
            return selectedToolFunction?.OnFocus == null || selectedToolFunction.OnFocus.Invoke();
        }

        /// <summary>
        /// on clicking an ACTIVE function in the hotbar
        /// default implementation: onInteract(true) oninteract(false)
        /// </summary>
        public virtual void OnHotBarFunctionClick()
        {
            selectedToolFunction?.OnInteract?.Invoke(true);
            selectedToolFunction?.OnInteract?.Invoke(false);
        }

        /// <summary>
        /// on clicking 'H' (help)
        /// basic implementation : 
        /// show title/description of tool/function in the title/description panel of the hotbar.
        /// in case the toolfunction contains onFunctionInfo, this will be called
        /// </summary>
        public virtual void OnToolInfo(bool isKeyDown)
        {
            if (selectedToolFunction?.OnFunctionInfo != null)
            {
                selectedToolFunction?.OnFunctionInfo.Invoke(isKeyDown);
                return;
            }
            GameController.Instance.hotbarController.SetHelpVisible(this, isKeyDown);
        }
    }
}
