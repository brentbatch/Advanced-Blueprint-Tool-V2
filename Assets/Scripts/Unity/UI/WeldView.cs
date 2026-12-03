using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Game;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class WeldView
    {
        private static readonly Color32 FirstBody = new Color32(66, 216, 232, 255);
        private static readonly Color32 SecondBody = new Color32(255, 185, 65, 255);
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly List<(MeshRenderer Renderer, MaterialPropertyBlock Original)> highlights =
            new List<(MeshRenderer, MaterialPropertyBlock)>();
        private MaterialPropertyBlock tint;

        public void Show(ChildScript selected, RectTransform form, BlueprintEditor editor)
        {
            Clear();
            BlueprintScript blueprint = selected.GetComponentInParent<BlueprintScript>();
            if (blueprint == null)
            {
                AddLine(form, "找不到所属蓝图", Muted);
                return;
            }

            if (selected is JointScript joint)
            {
                ShowJoint(form, blueprint, joint, editor);
                return;
            }

            BodyScript body = BodyScript.Of(selected);
            if (body == null)
            {
                AddLine(form, "找不到所属焊接整体", Muted);
                return;
            }

            AddLine(form, "所属焊接整体", Accent);
            AddBody(form, blueprint, body, FirstBody, () => editor.Isolate(body, selected));
            Highlight(body, FirstBody);
            Button weld = CreateButton(form, "焊接到另一零件", () => editor.BeginWeld(selected), primary: true);
            weld.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;

            var neighbors = new Dictionary<BodyScript, List<JointScript>>();
            foreach (JointScript connection in blueprint.Joints)
            {
                BodyScript a = BodyScript.Of(connection.childA);
                BodyScript b = BodyScript.Of(connection.childB);
                BodyScript neighbor = a == body ? b : b == body ? a : null;
                if (neighbor == null || neighbor == body)
                    continue;

                if (!neighbors.TryGetValue(neighbor, out var connections))
                    neighbors.Add(neighbor, connections = new List<JointScript>());
                connections.Add(connection);
            }

            AddLine(form, "通过关节相连的整体", Accent);
            if (neighbors.Count == 0)
                AddLine(form, "没有直接相连的整体", Muted);

            int index = 0;
            foreach (var pair in neighbors.OrderBy(pair => blueprint.Bodies.IndexOf(pair.Key)))
            {
                // Vary the hue for creations with many groups attached to the selected body.
                Color color = index == 0 ? SecondBody :
                    Color.HSVToRGB(Mathf.Repeat(0.29f + (index - 1) * 0.618f, 1f), 0.57f, 0.96f);
                var counts = pair.Value.GroupBy(JointName).Select(group => (group.Key, Count: group.Count())).ToArray();
                UiText joints = Live(() => string.Join(IsEnglish ? ", " : "、",
                    counts.Select(group => $"{Translate(group.Key)} × {group.Count}")));
                BodyScript neighbor = pair.Key;
                AddBody(form, blueprint, neighbor, color, () => editor.Isolate(neighbor, null), detail: joints);
                Highlight(pair.Key, color);
                index++;
            }
        }

        public void Clear()
        {
            foreach (var highlight in highlights)
                if (highlight.Renderer != null)
                    highlight.Renderer.SetPropertyBlock(highlight.Original);
            highlights.Clear();
        }

        private void ShowJoint(RectTransform form, BlueprintScript blueprint, JointScript joint, BlueprintEditor editor)
        {
            BodyScript a = BodyScript.Of(joint.childA);
            BodyScript b = BodyScript.Of(joint.childB);
            bool sameBody = a != null && a == b;
            Color bColor = sameBody ? FirstBody : SecondBody;

            AddLine(form, Format($"{(UiText)JointName(joint)}两端"), Accent);
            AddBody(form, blueprint, a, FirstBody, () => editor.Isolate(a, joint.childA), "A 端",
                Live(() => joint.childA?.DisplayName));
            AddBody(form, blueprint, b, bColor, () => editor.Isolate(b, joint.childB), "B 端",
                Live(() => joint.childB?.DisplayName));

            if (a != null && b != null)
                AddLine(form, sameBody ? "两端属于同一个焊接整体" : "两端分别属于两个焊接整体", Muted);

            Highlight(a, FirstBody);
            if (!sameBody)
                Highlight(b, bColor);
        }

        private static string JointName(JointScript joint)
        {
            var part = (joint.shape as Part)?.partData;
            if (part?.Spring != null || part?.SurvivalSpring != null)
                return "悬挂";
            if (part?.Piston != null || part?.AdditionalData?.ContainsKey("survivalPiston") == true)
                return "活塞";
            return BlueprintConnections.IsBearing(joint) ? "轴承" : "关节";
        }

        private static void AddLine(RectTransform form, UiText label, Color color)
        {
            TMP_Text line = Label(form, label, 14, color);
            line.margin = new Vector4(8f, 0f, 6f, 0f);
            line.gameObject.AddComponent<LayoutElement>().preferredHeight = 27f;
        }

        private static void AddBody(RectTransform form, BlueprintScript blueprint, BodyScript body, Color color,
            System.Action isolate, UiText? end = null, UiText? detail = null)
        {
            RectTransform card = Rect(form, "Welded Body");
            card.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            PaintSurface(card.gameObject.AddComponent<Image>(), Surface);

            RectTransform swatch = Rect(card, "Weld Color");
            Place(swatch, Vector2.zero, Vector2.up, 10, 11, 15, -11);
            PaintSurface(swatch.gameObject.AddComponent<Image>(), body == null ? Border : color);

            int number = blueprint.Bodies.IndexOf(body) + 1;
            UiText group = body == null ? (UiText)"缺少连接零件" : Format($"整体 {number}");
            var title = Label(card, end.HasValue ? Format($"{end.Value} · {group}") : group, 15, Ink);
            Place(title.rectTransform, Vector2.zero, Vector2.right, 24, 24, body == null ? -8 : -99, 48);

            if (body != null)
            {
                UiText count = Format($"{body.Childs.Count} 个零件");
                var caption = Label(card, detail.HasValue ? Format($"{count} · {detail.Value}") : count, 13, Muted);
                Place(caption.rectTransform, Vector2.zero, Vector2.right, 24, 5, -99, 25);
                Button view = CreateButton(card, "单独查看", isolate);
                Place((RectTransform)view.transform, Vector2.right, Vector2.one, -94, 9, -7, -9);
            }
        }

        private void Highlight(BodyScript body, Color color)
        {
            if (body == null)
                return;

            tint ??= new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in body.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material material = renderer.sharedMaterial;
                if (material == null || !TryGetColorProperty(material, out int property))
                    continue;

                renderer.GetPropertyBlock(tint);
                MaterialPropertyBlock original = null;
                if (!tint.isEmpty)
                {
                    original = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(original);
                }

                color.a = tint.HasColor(property) ? tint.GetColor(property).a : material.GetColor(property).a;
                tint.SetColor(property, color);
                renderer.SetPropertyBlock(tint);
                highlights.Add((renderer, original));
            }
        }

        private static bool TryGetColorProperty(Material material, out int property)
        {
            Shader shader = material.shader;
            int count = shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                if (shader.GetPropertyType(i) == ShaderPropertyType.Color &&
                    (shader.GetPropertyFlags(i) & ShaderPropertyFlags.MainColor) != 0)
                {
                    property = shader.GetPropertyNameId(i);
                    return true;
                }
            }

            property = material.HasColor(ColorId) ? ColorId : BaseColorId;
            return material.HasColor(property);
        }
    }
}
