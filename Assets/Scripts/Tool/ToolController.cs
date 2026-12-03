using Assets.Scripts.Unity;
using Assets.Scripts.Unity.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Tool
{
    public class ToolController : MonoBehaviour
    {
        [SerializeField] public AbstractTool selectedTool;


        private List<AbstractTool> toolList;
        private GameController game;
        private bool Blocked => game.messageController.HasDialog || game.EditorTools?.HasDialog == true;
        public List<AbstractTool> ToolList { get => toolList ?? (toolList = new List<AbstractTool>()
            {
                new LiftTool(),
                new MutatorTool(),
            });
        }


        private void Awake()
        {
            
        }

        private void OnEnable()
        {

        }

        private void Start()
        {
            game = GameController.Instance;
            InputActions inputActions = game.inputActions;
            inputActions.Game.LeftClick.performed += ctx => Click(ctx.ReadValueAsButton(), primary: true);
            inputActions.Game.RightClick.performed += ctx => Click(ctx.ReadValueAsButton(), primary: false);
            inputActions.Game.Interact.performed += ctx => Dispatch(tool => tool.OnInteract(ctx.ReadValueAsButton()));
            inputActions.Game.NextRotation.performed += ctx => Dispatch(tool => tool.OnNextRotation(ctx.ReadValueAsButton()));
            inputActions.Game.PreviousRotation.performed += ctx => Dispatch(tool => tool.OnPreviousRotation(ctx.ReadValueAsButton()));
            inputActions.Game.R.performed += ctx => Dispatch(tool => tool.OnR(ctx.ReadValueAsButton()));
            inputActions.Game.F.performed += ctx => Dispatch(tool => tool.OnF(ctx.ReadValueAsButton()));
            inputActions.Game.Tab.performed += ctx => Dispatch(tool => tool.OnTab(ctx.ReadValueAsButton()));
            inputActions.Game.Help.performed += ctx => Dispatch(tool => tool.OnToolInfo(ctx.ReadValueAsButton()));
            inputActions.Game.Move2.performed += ctx => Dispatch(tool => tool.OnMove2(ctx.ReadValue<Vector3>()));
        }

        private void Click(bool pressed, bool primary)
        {
            BlueprintEditor editor = game.EditorTools;
            if (Blocked || (GameController.IsCursorVisible && editor?.HasPartChoices == true))
                return;
            if (pressed)
                editor?.HidePartChoices();
            if (editor?.IsPickingWeld == true)
            {
                if (primary && !pressed && !GameController.IsCursorVisible)
                    editor.PickWeldTarget();
                else if (!primary && pressed)
                    editor.CancelWeld();
                return;
            }
            if (primary)
                selectedTool?.OnLeftClick(pressed);
            else
                selectedTool?.OnRightClick(pressed);
        }

        private void Dispatch(Action<AbstractTool> action)
        {
            if (!Blocked && game.EditorTools?.IsPickingWeld != true && selectedTool != null)
                action(selectedTool);
        }
    }
}
