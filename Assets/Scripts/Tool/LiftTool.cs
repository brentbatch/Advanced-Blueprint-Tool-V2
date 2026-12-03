using System.Collections.Generic;
using Assets.Scripts.Unity;
using Assets.Scripts.Unity.UI;
using UnityEngine;

namespace Assets.Scripts.Tool
{
    public class LiftTool : AbstractTool
    {
        private readonly BlueprintMenu library;

        public LiftTool() : base(title: "蓝图", description: "打开蓝图库或清空当前视图")
        {
            library = GameController.Instance.blueprintMenu;
            sprite = Resources.Load<Sprite>("Textures/lift");
            functions = new List<ToolFunction>
            {
                new ToolFunction
                {
                    title = "蓝图库",
                    description = "按 E、左键或点击功能格打开蓝图库",
                    OnInteract = ToggleLoadBlueprintMenu,
                    OnLeftClick = ToggleLoadBlueprintMenu,
                    ActivateOnClick = true,
                    sprite = Resources.Load<Sprite>("Textures/blueprint_download")
                },
                new ToolFunction
                {
                    title = "清空视图",
                    description = "按 E 移除视口中的蓝图",
                    OnInteract = pressed => { if (pressed) library.ClearCreation(); },
                    sprite = Resources.Load<Sprite>("Textures/clear")
                },
                new ToolFunction
                {
                    title = "蓝图检查",
                    description = "检查当前蓝图的连线、关节和零件",
                    OnInteract = pressed => { if (pressed) library.CheckLoadedBlueprint(); },
                    ActivateOnClick = true,
                    sprite = Resources.Load<Sprite>("Textures/part_inspector")
                }
            };
        }

        public override void SelectToolFunction(int index)
        {
            library.CloseLibrary();
            base.SelectToolFunction(index);
        }

        public override bool OnFocus() => !library.CloseLibrary() && base.OnFocus();
        public override bool OnEsc(bool pressed) => !library.CloseLibrary() && base.OnEsc(pressed);

        public void ToggleLoadBlueprintMenu(bool pressed)
        {
            if (pressed)
                library.ToggleLibrary();
        }
    }
}
