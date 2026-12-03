using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.CustomGizmos;
using Assets.Scripts.Localization;
using Assets.Scripts.Model.BlueprintObject;
using Assets.Scripts.Model.Game;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using PartData = Assets.Scripts.Model.Data.PartData;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal enum ConnectionMode { Hidden, Selection, Blueprint }

    internal sealed class ConnectionView : MonoBehaviour
    {
        private enum PartKind { Bearing, Logic, Controller, Sensor, Trigger, Timer, Power, Seat, Light, Other }

        private static readonly (string Label, Color32 Color)[] Palette =
        {
            ("轴承", new Color32(255, 202, 73, 255)),
            ("逻辑门", new Color32(61, 154, 255, 255)),
            ("控制器", new Color32(187, 119, 255, 255)),
            ("传感器", new Color32(47, 222, 218, 255)),
            ("触发器", new Color32(146, 225, 92, 255)),
            ("延时器", new Color32(249, 132, 200, 255)),
            ("动力件", new Color32(255, 148, 78, 255)),
            ("座椅", new Color32(255, 100, 97, 255)),
            ("灯光", new Color32(246, 234, 170, 255)),
            ("其他", new Color32(183, 199, 213, 255))
        };

        private sealed class Anchor
        {
            public readonly ChildScript Part;
            public readonly PartKind Kind;
            private readonly Vector3 localCenter;
            public Color32 Color => Palette[(int)Kind].Color;
            public Vector3 Position;
            public Quaternion Rotation;
            public bool Exists;
            public bool EditPort;
            public bool DrawMarker;
            public BearingDirection BearingDirection;

            public Anchor(ChildScript part)
            {
                Part = part;
                Kind = Classify(part);
                localCenter = FindModelCenter(part);
            }

            public bool Refresh()
            {
                bool wasPresent = Exists;
                Exists = Part != null && Part.gameObject.activeInHierarchy;
                if (!Exists)
                    return wasPresent;

                Transform current = Part.transform;
                Vector3 position = current.TransformPoint(localCenter);
                Quaternion rotation = current.rotation;
                bool changed = !wasPresent || Position != position || Rotation != rotation;
                Position = position;
                Rotation = rotation;
                return changed;
            }

            private static Vector3 FindModelCenter(ChildScript part)
            {
                // Some imported models have a different origin from their picking collider.
                Bounds? model = null;
                foreach (MeshRenderer renderer in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!renderer.enabled || renderer.GetComponent<MeshFilter>()?.sharedMesh == null)
                        continue;
                    if (model is Bounds bounds)
                    {
                        bounds.Encapsulate(renderer.bounds);
                        model = bounds;
                    }
                    else
                    {
                        model = renderer.bounds;
                    }
                }
                return model.HasValue ? part.transform.InverseTransformPoint(model.Value.center) :
                    part.GetComponent<BoxCollider>()?.center ?? Vector3.zero;
            }
        }

        private sealed class Link
        {
            public bool Signal;
            public BearingDirection Direction;
        }

        private readonly Dictionary<ChildScript, Anchor> anchors = new Dictionary<ChildScript, Anchor>();
        private readonly Dictionary<(Anchor From, Anchor To), Link> shown = new Dictionary<(Anchor, Anchor), Link>();
        private ConnectionMeshes geometry;
        private Camera playerCamera;
        private Camera gizmoCamera;
        private SelectionGizmo selection;
        private ChildScript selectedPart;
        private BlueprintScript loaded;
        private List<BlueprintConnection> graph;
        private bool graphDirty = true;
        private bool filterDirty = true;
        private bool visible;
        private RectTransform root;
        private RectTransform legend;
        private TMP_Text legendTitle;
        private TMP_Text legendKeys;
        private float nextUpdate;

        public ConnectionMode Mode { get; private set; }
        public ConnectionEditor Editor { get; private set; }
        public event Action<ConnectionMode> ModeChanged;

        private void Awake()
        {
            geometry = new ConnectionMeshes();
            playerCamera = GameController.Instance.playerController.GetComponent<Camera>();
            int gizmoLayer = 1 << LayerMask.NameToLayer("Gizmo");
            gizmoCamera = playerCamera.GetUniversalAdditionalCameraData().cameraStack?.FirstOrDefault(
                overlay => overlay != null && (overlay.cullingMask & gizmoLayer) != 0);
            BuildLegend();
            selection = SelectionGizmo.Instance;
            if (selection != null)
                selection.SelectionChanged += UpdateSelection;
        }

        private void OnDisable() => SetVisible(false);

        private void OnDestroy()
        {
            if (selection != null)
                selection.SelectionChanged -= UpdateSelection;
            geometry?.Dispose();
        }

        public void SetMode(ConnectionMode mode)
        {
            if (Mode == mode)
                return;

            Mode = mode;
            filterDirty = true;
            if (Mode == ConnectionMode.Hidden)
            {
                Editor.Stop();
                SetVisible(false);
            }
            ModeChanged?.Invoke(Mode);
        }

        public void InvalidateGraph() => graphDirty = true;

        public void InvalidateFilter() => filterDirty = true;

        public ChildScript PickPart()
        {
            if (playerCamera == null)
                return null;
            Vector2 reticle = playerCamera.pixelRect.center;
            Transform cameraTransform = playerCamera.transform;
            Anchor hit = null;
            float nearest = float.PositiveInfinity;
            float depth = float.PositiveInfinity;
            foreach (Anchor anchor in anchors.Values)
            {
                if (!anchor.Exists || (!anchor.DrawMarker && anchor.Part != Editor.Source))
                    continue;
                Vector3 screen = playerCamera.WorldToScreenPoint(anchor.Position);
                if (screen.z < playerCamera.nearClipPlane || screen.z > playerCamera.farClipPlane)
                    continue;
                float radius = anchor.Kind == PartKind.Bearing ? 0.51f : 0.21f;
                float edge = playerCamera.WorldToScreenPoint(anchor.Position + cameraTransform.right * radius).x;
                float limit = Mathf.Max(9, Mathf.Abs(edge - screen.x));
                float distance = ((Vector2)screen - reticle).sqrMagnitude;
                if (distance > limit * limit || distance > nearest || (distance == nearest && screen.z >= depth))
                    continue;
                hit = anchor;
                nearest = distance;
                depth = screen.z;
            }
            if (hit != null)
                return hit.Part;

            int layerMask = ~(1 << LayerMask.NameToLayer("Gizmo"));
            Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            return Physics.Raycast(ray, out RaycastHit contact, 500, layerMask)
                ? contact.collider.GetComponentInParent<ChildScript>()
                : null;
        }

        private void UpdateSelection(GameObject target)
        {
            selectedPart = target == null ? null : target.GetComponentInParent<ChildScript>();
            if (Mode == ConnectionMode.Selection)
                filterDirty = true;
        }

        private void LateUpdate()
        {
            BlueprintScript blueprint = BlueprintMenu.blueprintObject;
            if (loaded != blueprint || (blueprint == null && graph != null))
            {
                loaded = blueprint;
                graph = null;
                anchors.Clear();
                shown.Clear();
                graphDirty = filterDirty = true;
                Editor.ResetSelection();
            }

            if (Mode == ConnectionMode.Hidden || blueprint == null)
            {
                SetVisible(false);
                return;
            }

            if (gizmoCamera != null && playerCamera != null && gizmoCamera.fieldOfView != playerCamera.fieldOfView)
                gizmoCamera.fieldOfView = playerCamera.fieldOfView;

            if (graphDirty)
            {
                graph = BlueprintConnections.Read(blueprint);
                graphDirty = false;
                filterDirty = true;
            }

            bool refresh = filterDirty;
            if (refresh)
            {
                RefreshFilter();
                filterDirty = false;
            }

            if (!refresh && visible && Mode == ConnectionMode.Blueprint && Time.unscaledTime < nextUpdate)
                return;
            nextUpdate = Time.unscaledTime + 1f / 45f;

            bool dirty = refresh;
            foreach (Anchor anchor in anchors.Values)
                dirty |= anchor.Refresh();
            if (dirty)
                RebuildGeometry();
            SetVisible(true);
        }

        private void SetVisible(bool show)
        {
            if (visible == show)
                return;
            visible = show;
            if (root != null)
                root.gameObject.SetActive(show);
            geometry?.SetVisible(show);
        }

        private void RefreshFilter()
        {
            anchors.Clear();
            shown.Clear();
            BlueprintEditor tools = GameController.Instance.EditorTools;
            ChildScript focus = Editor.Source != null ? Editor.Source : selectedPart;
            if (tools.Allows(Editor.Source))
                GetAnchor(Editor.Source);
            if (Editor.IsEditing)
                foreach (ChildScript part in BlueprintConnections.Parts(loaded))
                    if (tools.Allows(part) && BlueprintConnectionEditor.HasPort(part))
                        GetAnchor(part).EditPort = true;
            foreach (BlueprintConnection edge in graph)
            {
                if (!tools.Allows(edge.Source) || !tools.Allows(edge.Target) ||
                    (Mode == ConnectionMode.Selection && edge.Source != focus && edge.Target != focus))
                    continue;

                var pair = (GetAnchor(edge.Source), GetAnchor(edge.Target));
                if (!shown.TryGetValue(pair, out Link link))
                {
                    link = new Link();
                    shown.Add(pair, link);
                }
                link.Signal |= edge.Kind == BlueprintConnectionKind.Signal;
                link.Direction |= edge.Direction;
            }

            UiText scope = Mode == ConnectionMode.Selection ? "所选零件" : "整张蓝图";
            SetText(legendTitle, Mode == ConnectionMode.Selection && focus == null
                ? (UiText)"连线 · 请先选中一个零件"
                : Format($"{scope}的连线   {shown.Count} 条"));
            var kinds = new HashSet<PartKind>(anchors.Values.Select(anchor => anchor.Kind));
            var keys = Palette.Where((_, index) => kinds.Contains((PartKind)index)).ToArray();
            const int keysPerRow = 3;
            int rows = (keys.Length + keysPerRow - 1) / keysPerRow;
            SetText(legendKeys, Live(() => string.Join("\n", Enumerable.Range(0, rows)
                .Select(index => string.Join("    ", keys.Skip(index * keysPerRow).Take(keysPerRow)
                    .Select(item => $"<color=#{ColorUtility.ToHtmlStringRGB(item.Color)}>● {Translate(item.Label)}</color>"))))));
            Place(legend, Vector2.up, Vector2.up, 15, -(55 + 18 * rows), 357, -15);
            Place(legendKeys.rectTransform, Vector2.zero, Vector2.right, 14, 8, -12, 8 + 18 * rows);
            Editor.SetLegendBottom(-(55 + 18 * rows));
        }

        private Anchor GetAnchor(ChildScript part)
        {
            if (!anchors.TryGetValue(part, out Anchor anchor))
            {
                anchor = new Anchor(part);
                anchors.Add(part, anchor);
            }
            return anchor;
        }

        private void RebuildGeometry()
        {
            geometry.Begin();
            foreach (Anchor anchor in anchors.Values)
            {
                anchor.DrawMarker = anchor.EditPort;
                anchor.BearingDirection = BearingDirection.None;
            }

            foreach (var edge in shown)
            {
                (Anchor from, Anchor to) = edge.Key;
                if (!from.Exists || !to.Exists)
                    continue;

                from.DrawMarker = true;
                to.DrawMarker = true;
                to.BearingDirection |= edge.Value.Direction;
                bool reciprocal = from != to && shown.ContainsKey((to, from));
                geometry.AddWire(from.Position, to.Position, from.Rotation, to.Color, edge.Value.Signal, reciprocal);
            }

            foreach (Anchor anchor in anchors.Values)
            {
                bool source = anchor.Part == Editor.Source;
                if (!anchor.Exists || (!anchor.DrawMarker && !source))
                    continue;
                if (anchor.Kind == PartKind.Bearing)
                    geometry.AddBearing(anchor.Position, anchor.Rotation, anchor.Color, anchor.BearingDirection);
                else
                    geometry.AddDot(anchor.Position, source ? (Color32)Color.Lerp(anchor.Color, Color.white, 0.28f) : anchor.Color,
                        source ? 0.19f : 0.125f);
            }
            geometry.Finish();
        }

        private static PartKind Classify(ChildScript child)
        {
            PartData part = (child.shape as Part)?.partData;
            if (part == null)
                return PartKind.Other;

            bool Has(string tag) => part.AdditionalData?.ContainsKey(tag) == true;
            if (BlueprintConnections.IsBearing(child))
                return PartKind.Bearing;
            if (part.Logic != null)
                return PartKind.Logic;
            if (part.Controller != null || Has("survivalSequence"))
                return PartKind.Controller;
            if (part.Sensor != null || Has("survivalSensor"))
                return PartKind.Sensor;
            if (part.Lever != null || part.Button != null)
                return PartKind.Trigger;
            if (part.Timer != null)
                return PartKind.Timer;
            if (part.GasEngine != null || part.ElectricEngine != null ||
                part.Scripted?.Classname is "GasEngine" or "ElectricEngine" ||
                part.Piston != null || Has("survivalPiston") || part.Thruster != null || Has("survivalThruster"))
                return PartKind.Power;
            if (part.Steering != null || part.Seat != null || part.Scripted?.Classname is "DriverSeat" or "Seat")
                return PartKind.Seat;
            return Has("spotlight") ? PartKind.Light : PartKind.Other;
        }

        private void BuildLegend()
        {
            root = Rect(transform, "Connection View Canvas");
            root.gameObject.layer = LayerMask.NameToLayer("UI");
            CreateOverlay(root, 4, interactive: true);

            legend = Rect(root, "Connection Legend");
            var background = legend.gameObject.AddComponent<Image>();
            background.raycastTarget = false;
            PaintSurface(background, Panel);
            legendTitle = Text(legend, "", 15, Ink);
            Place(legendTitle.rectTransform, Vector2.up, Vector2.one, 14, -34, -12, -8);
            legendKeys = Text(legend, "", 13, Muted);
            legendKeys.richText = true;
            legendKeys.alignment = TextAlignmentOptions.TopLeft;
            Editor = new ConnectionEditor(this, root);
            root.gameObject.SetActive(false);
        }
    }
}
