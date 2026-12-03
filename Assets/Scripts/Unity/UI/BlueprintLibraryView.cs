using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Assets.Scripts.Context;
using Assets.Scripts.Localization;
using Assets.Scripts.Extensions;
using Assets.Scripts.Loaders;
using Assets.Scripts.Model.Data;
using Assets.Scripts.Resolver;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Object = UnityEngine.Object;
using Joint = Assets.Scripts.Model.Data.Joint;
using static Assets.Scripts.Unity.UI.BlueprintUi;
using static Assets.Scripts.Localization.EditorLanguage;

namespace Assets.Scripts.Unity.UI
{
    internal sealed class BlueprintLibraryView : IDisposable
    {
        private const int Columns = 3;
        private const float RowHeight = 92f;
        private const string WorkshopDescriptionPlaceholder = "#{STEAM_WORKSHOP_NO_DESCRIPTION}";
        private const int ThumbnailCacheSize = 64;

        private sealed class Entry
        {
            public BlueprintContext Context;
            public long Size;
            public DateTime Modified;
            public bool Workshop;
            public string Name => string.IsNullOrWhiteSpace(Context.Description?.Name) ? "未命名蓝图" : Context.Description.Name;
            public string DisplayName => Context.DescriptionWasGenerated || string.IsNullOrWhiteSpace(Context.Description?.Name)
                ? Translate("未命名蓝图") : Context.Description.Name;
            public string Source => Workshop ? "创意工坊" : "本地";
        }

        private sealed class Card
        {
            public Button Button;
            public RawImage Thumbnail;
            public TMP_Text Title;
            public Image Interior;
            public Entry Entry;
        }

        private readonly BlueprintMenu menu;
        private readonly PartIconAtlas partIcons = new PartIconAtlas();
        private readonly List<Card> cards = new List<Card>();
        private readonly Dictionary<string, Texture2D> thumbnails = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<string> thumbnailOrder = new Queue<string>();
        private List<Entry> entries = new List<Entry>();
        private List<Entry> visible = new List<Entry>();
        private Entry selected;
        private bool scanned;
        private bool refreshing;
        private bool disposed;
        private float lastRefresh;
        private int partsGeneration;

        private RectTransform root;
        private ScrollRect list;
        private TMP_InputField search;
        private TMP_Dropdown source;
        private TMP_Text count;
        private TMP_Text listStatus;
        private TMP_Text name;
        private TMP_Text fileDetails;
        private RawImage thumbnail;
        private TMP_Text missingThumbnail;
        private TMP_Text emptyDetails;
        private GameObject selectedPanel;
        private GameObject infoPage;
        private GameObject partsPage;
        private Button overviewTab;
        private Button partsTab;
        private Button applyInfo;
        private Button save;
        private Button steam;
        private TMP_InputField titleField;
        private TMP_InputField description;
        private TMP_Text partStats;
        private RectTransform partRows;

        public bool IsOpen => root.gameObject.activeSelf;

        public BlueprintLibraryView(BlueprintMenu menu, Transform canvas)
        {
            this.menu = menu;
            Build(canvas);
            root.gameObject.SetActive(false);
        }

        public void Open()
        {
            root.gameObject.SetActive(true);
            if (!scanned)
                Refresh();
            else
            {
                UpdateHeader();
                Canvas.ForceUpdateCanvases();
                DrawCards();
                if (Time.unscaledTime - lastRefresh > 5f && !applyInfo.interactable)
                    Refresh();
            }
        }

        public void Close() => root.gameObject.SetActive(false);

        public void Remove(BlueprintContext context)
        {
            entries.RemoveAll(entry => SamePath(entry.Context, context));
            if (selected != null && SamePath(selected.Context, context))
                Select(null);
            Filter();
        }

        public void Dispose()
        {
            disposed = true;
            ClearThumbnails();
            partIcons.Dispose();
        }

        private async void Refresh()
        {
            if (refreshing)
                return;
            refreshing = true;
            lastRefresh = Time.unscaledTime;
            SetText(listStatus, "正在读取蓝图…");
            listStatus.gameObject.SetActive(!scanned || visible.Count == 0);
            string userPath = PathResolver.ScrapMechanicAppdataUserPath;
            string localPath = string.IsNullOrEmpty(userPath) ? null : Path.Combine(userPath, "Blueprints");
            string workshopPath = PathResolver.WorkShopPath;
            try
            {
                List<Entry> result = await Task.Run(() => Scan(localPath, workshopPath));
                if (disposed)
                    return;

                BlueprintContext previous = selected?.Context;
                bool keepDraft = selected != null && applyInfo.interactable;
                string draftName = titleField.text;
                string draftDescription = description.text;
                entries = result;
                scanned = true;
                ClearThumbnails();
                Select(entries.FirstOrDefault(entry => SamePath(entry.Context, previous)));
                Filter();
                if (selected == null && visible.Count > 0)
                    Select(visible[0]);
                if (keepDraft && SamePath(previous, selected?.Context))
                {
                    ShowParts(false);
                    titleField.text = draftName;
                    description.text = draftDescription;
                }
            }
            catch (Exception error)
            {
                if (!disposed)
                {
                    SetText(listStatus, "读取失败，请点击刷新重试");
                    Debug.LogException(error);
                }
            }
            finally
            {
                refreshing = false;
            }
        }

        private static List<Entry> Scan(string localPath, string workshopPath)
        {
            var result = new List<Entry>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in new[] { (Path: localPath, Workshop: false), (Path: workshopPath, Workshop: true) })
            {
                if (!Directory.Exists(source.Path))
                    continue;

                foreach (string folder in Directory.EnumerateDirectories(source.Path))
                {
                    var file = new FileInfo(Path.Combine(folder, "blueprint.json"));
                    if (!file.Exists || !paths.Add(folder))
                        continue;

                    try
                    {
                        BlueprintContext context = BlueprintContext.FromFolderPath(folder);
                        context.LoadDescription();
                        result.Add(new Entry { Context = context, Size = file.Length, Modified = file.LastWriteTime, Workshop = source.Workshop });
                    }
                    catch (IOException)
                    {
                        // A blueprint may be removed by the game while the library is being scanned.
                    }
                }
            }
            return result.OrderByDescending(entry => entry.Modified).ThenBy(entry => entry.Name).ToList();
        }

        private static bool SamePath(BlueprintContext left, BlueprintContext right) =>
            left != null && right != null &&
            string.Equals(left.BlueprintFolderPath, right.BlueprintFolderPath, StringComparison.OrdinalIgnoreCase);

        private void Filter()
        {
            string query = search.text.Trim();
            int scope = source.value;
            visible = entries.Where(entry => (scope == 0 || entry.Workshop == (scope == 2)) &&
                (entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 entry.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            int rows = Mathf.CeilToInt((float)visible.Count / Columns);
            list.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rows * RowHeight + 6f);
            list.content.anchoredPosition = Vector2.zero;
            SetText(count, Format($"{visible.Count} 张蓝图"));
            SetText(listStatus, scanned ? "没有匹配的蓝图" : "正在读取蓝图…");
            listStatus.gameObject.SetActive(visible.Count == 0);
            Canvas.ForceUpdateCanvases();
            DrawCards();
        }

        private void DrawCards()
        {
            if (!IsOpen)
                return;
            int first = Mathf.Clamp(Mathf.FloorToInt(list.content.anchoredPosition.y / RowHeight) * Columns, 0, visible.Count);
            int required = (Mathf.CeilToInt(list.viewport.rect.height / RowHeight) + 2) * Columns;
            while (cards.Count < required)
                cards.Add(CreateCard());

            for (int slot = 0; slot < cards.Count; slot++)
            {
                Card card = cards[slot];
                int index = first + slot;
                bool present = slot < required && index < visible.Count;
                card.Button.gameObject.SetActive(present);
                if (!present)
                    continue;

                Entry entry = visible[index];
                float y = -3f - (index / Columns) * RowHeight;
                int col = index % Columns;
                Place((RectTransform)card.Button.transform, new Vector2((float)col / Columns, 1),
                    new Vector2((float)(col + 1) / Columns, 1), 3, y - RowHeight + 5, -3, y);
                card.Entry = entry;
                SetText(card.Title, Live(() => entry.DisplayName));
                card.Button.image.color = entry == selected ? Accent : LibraryBorder;
                card.Interior.color = entry == selected ? new Color32(64, 83, 84, 255) : LibraryTile;
                card.Title.color = entry == selected ? Accent : Ink;
                card.Thumbnail.texture = GetThumbnail(entry);
                card.Thumbnail.enabled = card.Thumbnail.texture != null;
                SetAspect(card.Thumbnail);
            }
        }

        private Card CreateCard()
        {
            var card = new Card();
            card.Button = CreateButton(list.content, "", () => Select(card.Entry));
            card.Button.name = "Blueprint Tile";
            PaintSlot(card.Button.image, LibraryBorder);
            RectTransform inset = Rect(card.Button.transform, "Tile Surface");
            Fill(inset, 1.6f);
            inset.SetAsFirstSibling();
            card.Interior = inset.gameObject.AddComponent<Image>();
            PaintSlot(card.Interior, LibraryTile);
            card.Interior.raycastTarget = false;
            card.Title = card.Button.GetComponentInChildren<TMP_Text>();
            card.Title.fontSize = 13;
            Place(card.Title.rectTransform, Vector2.zero, Vector2.right, 5, 4, -5, 24);
            RectTransform frame = Rect(card.Button.transform, "Thumbnail Space");
            Place(frame, Vector2.zero, Vector2.one, 7, 24, -7, -5);
            RectTransform art = Rect(frame, "Thumbnail");
            card.Thumbnail = art.gameObject.AddComponent<RawImage>();
            card.Thumbnail.raycastTarget = false;
            art.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            return card;
        }

        private void Select(Entry entry)
        {
            selected = entry;
            menu.SelectBlueprint(entry?.Context);
            partsGeneration++;
            selectedPanel.SetActive(entry != null);
            emptyDetails.gameObject.SetActive(entry == null);
            if (entry != null)
            {
                UpdateHeader();
                titleField.SetTextWithoutNotify(entry.Name);
                string notes = entry.Context.Description?.Description;
                description.SetTextWithoutNotify(notes == WorkshopDescriptionPlaceholder ? "" : notes ?? "");
                applyInfo.interactable = false;
                ShowParts(true);
            }
            DrawCards();
        }

        private void UpdateHeader()
        {
            if (selected == null)
                return;
            Entry entry = selected;
            SetText(name, Live(() => entry.DisplayName));
            UiText active = menu.IsLoaded(entry.Context) ? "  ·  当前视图" : "";
            SetText(fileDetails, Format($"{(UiText)entry.Source}  ·  {entry.Size.ToPrettySize(1)}{active}\n{entry.Modified:yyyy-MM-dd HH:mm}"));
            thumbnail.texture = GetThumbnail(selected);
            thumbnail.enabled = thumbnail.texture != null;
            SetAspect(thumbnail);
            missingThumbnail.gameObject.SetActive(!thumbnail.enabled);
            save.interactable = menu.HasLoadedBlueprint;
            steam.interactable = (selected.Context.Description?.FileId ?? 0) != 0;
        }

        private static void SetAspect(RawImage image)
        {
            if (image.texture != null)
                image.GetComponent<AspectRatioFitter>().aspectRatio = (float)image.texture.width / image.texture.height;
        }

        private void SaveInfo()
        {
            if (selected == null || string.IsNullOrWhiteSpace(titleField.text))
                return;
            string text = description.text;
            if (text.Length == 0 && selected.Context.Description?.Description == WorkshopDescriptionPlaceholder)
                text = WorkshopDescriptionPlaceholder;
            if (menu.SaveInfo(titleField.text.Trim(), text))
            {
                applyInfo.interactable = false;
                UpdateHeader();
                Filter();
            }
        }

        private async void ShowParts(bool show)
        {
            infoPage.SetActive(!show);
            partsPage.SetActive(show);
            SelectTab(overviewTab, !show);
            SelectTab(partsTab, show);
            int generation = ++partsGeneration;
            if (!show || selected == null)
                return;

            foreach (Transform row in partRows)
            {
                row.gameObject.SetActive(false);
                Object.Destroy(row.gameObject);
            }
            SetText(partStats, "正在统计零件…");
            BlueprintContext context = selected.Context;
            try
            {
                BlueprintData data = await Task.Run(context.ReadBlueprintData);
                if (disposed || generation != partsGeneration)
                    return;

                var parts = data.Bodies.SelectMany(body => body.Childs).ToList();
                var joints = data.Joints ?? new List<Joint>();
                SetText(partStats, Format($"零件 {parts.Count}  ·  关节 {joints.Count}  ·  实体 {data.Bodies.Count}"));
                var amounts = parts.Select(part => (part.ShapeId, Count: part.Bounds == null ? 1L :
                        (long)part.Bounds.X * part.Bounds.Y * part.Bounds.Z))
                    .Concat(joints.Select(joint => (joint.ShapeId, Count: 1L)));
                foreach (var group in amounts.GroupBy(part => part.ShapeId).OrderByDescending(group => group.Sum(part => part.Count)))
                {
                    AddPartTile(group.Key, group.Sum(part => part.Count));
                }
            }
            catch (Exception error)
            {
                if (!disposed && generation == partsGeneration)
                {
                    SetText(partStats, "无法读取这张蓝图的零件");
                    Debug.LogWarning(error.Message);
                }
            }
        }

        private void AddPartTile(string id, long amount)
        {
            RectTransform tile = Rect(partRows, "Part Count");
            PaintSlot(tile.gameObject.AddComponent<Image>(), LibraryTile);
            RectTransform art = Rect(tile, "Part Icon");
            Place(art, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), -27, -58, 27, -4);
            var image = art.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = partIcons.SetIcon(image, id);
            UiText partName = id != null && PartLoader.loadedShapes.TryGetValue(id, out var shape)
                ? Live(() => shape.translation?.Title ?? id) : Live(() => id ?? Translate("未知零件"));
            TMP_Text label = Text(tile, partName, 12, Ink);
            label.alignment = TextAlignmentOptions.Center;
            Place(label.rectTransform, Vector2.zero, Vector2.right, 4, 4, -4, 36);
            if (!image.enabled)
                Place(label.rectTransform, Vector2.zero, Vector2.one, 5, 4, -5, -20);
            TMP_Text number = Label(tile, amount.ToString(), 14, Accent);
            number.alignment = TextAlignmentOptions.MidlineRight;
            Place(number.rectTransform, Vector2.up, Vector2.one, 5, -25, -6, -4);
        }

        private Texture2D GetThumbnail(Entry entry)
        {
            string folder = entry.Context.BlueprintFolderPath;
            if (thumbnails.TryGetValue(folder, out Texture2D cached))
                return cached;
            string path = Path.Combine(folder, "icon.png");
            Texture2D texture = null;
            if (File.Exists(path))
            {
                try
                {
                    var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        if (image.LoadImage(File.ReadAllBytes(path), true))
                            texture = image;
                    }
                    finally
                    {
                        if (texture == null)
                            Object.Destroy(image);
                    }
                }
                catch (IOException)
                {
                    // The game can replace the thumbnail while the browser is open.
                }
            }

            if (thumbnailOrder.Count >= ThumbnailCacheSize)
            {
                string old = thumbnailOrder.Dequeue();
                if (old == selected?.Context.BlueprintFolderPath)
                {
                    thumbnailOrder.Enqueue(old);
                    old = thumbnailOrder.Dequeue();
                }
                if (thumbnails[old] != null)
                    Object.Destroy(thumbnails[old]);
                thumbnails.Remove(old);
            }
            thumbnails.Add(folder, texture);
            thumbnailOrder.Enqueue(folder);
            return texture;
        }

        private void ClearThumbnails()
        {
            foreach (Texture2D texture in thumbnails.Values)
            {
                if (texture != null)
                    Object.Destroy(texture);
            }
            thumbnails.Clear();
            thumbnailOrder.Clear();
        }

        private void Build(Transform canvas)
        {
            root = Rect(canvas, "Blueprint Library");
            Fill(root);
            Backdrop(root, () => menu.CloseLibrary());
            RectTransform frame = Frame(root, "Library Frame", 1172, 708);
            ((RectTransform)frame.parent).anchoredPosition = new Vector2(0, 5);
            HeaderStripe(frame);
            TMP_Text heading = Label(frame, "蓝图库", 34, Ink);
            heading.alignment = TextAlignmentOptions.Center;
            Place(heading.rectTransform, Vector2.up, Vector2.one, 180, -77, -180, -22);
            ActionButton(frame, "检查蓝图", menu.CheckSelectedBlueprint, Vector2.one, -252, -68, -148, -30);
            ActionButton(frame, "刷新", Refresh, Vector2.one, -141, -68, -65, -30);
            ActionButton(frame, "×", () => menu.CloseLibrary(), Vector2.one, -57, -68, -20, -30);

            RectTransform left = Rect(frame, "Library List");
            Place(left, Vector2.zero, Vector2.up, 20, 24, 313, -90);
            PaintSlot(left.gameObject.AddComponent<Image>(), LibraryPanel);
            TMP_Text directory = Label(left, "图纸", 19, Ink);
            Place(directory.rectTransform, Vector2.up, Vector2.one, 14, -47, -13, -12);
            count = Label(left, "", 13, Muted);
            count.alignment = TextAlignmentOptions.MidlineRight;
            Place(count.rectTransform, Vector2.up, Vector2.one, 76, -46, -14, -12);
            search = CreateInput(left, "");
            SetText(search.placeholder.GetComponent<TMP_Text>(), "搜索蓝图…");
            Place((RectTransform)search.transform, Vector2.up, Vector2.one, 10, -85, -114, -48);
            source = CreateDropdown(left, new List<string> { "全部", "本地", "创意工坊" }, 0);
            Place((RectTransform)source.transform, Vector2.one, Vector2.one, -106, -85, -10, -48);
            list = BuildScroll(left, "Blueprint Entries", 4, 12, -7, -97);
            listStatus = Label(left, "正在读取蓝图…", 16, Muted);
            listStatus.alignment = TextAlignmentOptions.Center;
            Place(listStatus.rectTransform, Vector2.up, Vector2.one, 9, -152, -9, -99);
            list.onValueChanged.AddListener(_ => DrawCards());
            search.onValueChanged.AddListener(_ => Filter());
            source.onValueChanged.AddListener(_ => Filter());

            RectTransform details = Rect(frame, "Blueprint Details");
            Place(details, Vector2.zero, Vector2.one, 328, 24, -20, -90);
            emptyDetails = Label(details, "选择一张蓝图查看预览", 22, Muted);
            emptyDetails.alignment = TextAlignmentOptions.Center;
            Place(emptyDetails.rectTransform, Vector2.zero, Vector2.one, 0, 0, -326, 0);
            RectTransform selection = Rect(details, "Selected Blueprint");
            Fill(selection);
            selectedPanel = selection.gameObject;
            BuildDetails(selection);
            selectedPanel.SetActive(false);
        }

        private void BuildDetails(RectTransform parent)
        {
            RectTransform center = Rect(parent, "Blueprint Preview");
            Place(center, Vector2.zero, Vector2.one, 0, 0, -321, 0);
            PaintSlot(center.gameObject.AddComponent<Image>(), LibraryBorder);
            AddBlueprintGrid(center);
            RectTransform picture = Rect(center, "Thumbnail Space");
            Place(picture, Vector2.zero, Vector2.one, 26, 166, -26, -26);
            RectTransform art = Rect(picture, "Preview");
            thumbnail = art.gameObject.AddComponent<RawImage>();
            thumbnail.raycastTarget = false;
            art.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            missingThumbnail = Label(picture, "无缩略图", 17, Muted);
            missingThumbnail.alignment = TextAlignmentOptions.Center;
            Fill(missingThumbnail.rectTransform);

            RectTransform plate = Rect(center, "Preview Caption");
            Place(plate, Vector2.zero, Vector2.right, 21, 65, -21, 156);
            PaintSurface(plate.gameObject.AddComponent<Image>(), new Color32(18, 49, 64, 214));
            name = Label(plate, "", 26, Ink);
            name.alignment = TextAlignmentOptions.Center;
            Place(name.rectTransform, Vector2.up, Vector2.one, 9, -53, -9, -5);
            fileDetails = Text(plate, "", 13, Muted);
            fileDetails.alignment = TextAlignmentOptions.Center;
            Place(fileDetails.rectTransform, Vector2.zero, Vector2.right, 8, 7, -8, 41);

            Button remove = ActionButton(center, "删除", menu.DeleteSelectedBlueprint, Vector2.zero, 20, 15, 91, 54);
            remove.GetComponentInChildren<TMP_Text>().color = Danger;
            save = ActionButton(center, "保存蓝图", menu.SaveBlueprint, Vector2.zero, 100, 15, 214, 54);
            Button load = CreateButton(center, "载入蓝图", menu.LoadSelectedBlueprint, primary: true);
            Place((RectTransform)load.transform, Vector2.zero, Vector2.right, 225, 15, -20, 54);

            RectTransform right = Rect(parent, "Parts And Description");
            Place(right, Vector2.right, Vector2.one, -307, 0, 0, 0);
            partsTab = ActionButton(right, "部件", () => ShowParts(true), Vector2.up, 0, -38, 120, 0);
            overviewTab = ActionButton(right, "说明", () => ShowParts(false), Vector2.up, 125, -38, 245, 0);
            RectTransform details = Rect(right, "Details Panel");
            Place(details, Vector2.zero, Vector2.one, 0, 0, 0, -38);
            PaintSlot(details.gameObject.AddComponent<Image>(), LibraryPanel);
            RectTransform info = Rect(details, "Info Page");
            Place(info, Vector2.zero, Vector2.one, 10, 56, -10, -12);
            infoPage = info.gameObject;

            TMP_Text titleLabel = Label(info, "名称", 15, Muted);
            Place(titleLabel.rectTransform, Vector2.up, Vector2.one, 4, -31, -4, -3);
            titleField = CreateInput(info, "");
            Place((RectTransform)titleField.transform, Vector2.up, Vector2.one, 3, -68, -3, -31);

            TMP_Text descriptionLabel = Label(info, "描述", 15, Muted);
            Place(descriptionLabel.rectTransform, Vector2.up, Vector2.one, 4, -104, -4, -76);
            description = CreateInput(info, "", multiline: true);
            SetText(description.placeholder.GetComponent<TMP_Text>(), "未提供描述");
            Place((RectTransform)description.transform, Vector2.zero, Vector2.one, 3, 44, -3, -106);
            description.verticalScrollbar = VerticalScrollbar(description.transform);
            description.textViewport.offsetMax = new Vector2(-17, -7);
            applyInfo = ActionButton(info, "保存资料", SaveInfo, Vector2.right, -110, 3, -3, 37);
            applyInfo.interactable = false;
            titleField.onValueChanged.AddListener(_ => applyInfo.interactable = titleField.text.Trim().Length > 0);
            description.onValueChanged.AddListener(_ => applyInfo.interactable = titleField.text.Trim().Length > 0);

            RectTransform parts = Rect(details, "Parts Page");
            Place(parts, Vector2.zero, Vector2.one, 8, 56, -8, -11);
            partsPage = parts.gameObject;
            partStats = Label(parts, "", 13, Muted);
            Place(partStats.rectTransform, Vector2.up, Vector2.one, 8, -41, -8, -5);
            ScrollRect partList = BuildScroll(parts, "Part Summary", 2, 4, -3, -43);
            partRows = partList.content;
            var layout = partRows.gameObject.AddComponent<GridLayoutGroup>();
            layout.spacing = new Vector2(5, 5);
            layout.cellSize = new Vector2(84, 90);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 3;
            layout.padding = new RectOffset(4, 4, 4, 4);
            partRows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ActionButton(details, "文件夹", menu.OpenBlueprintFilePath, Vector2.zero, 12, 10, 122, 45);
            steam = ActionButton(details, "工坊页面", menu.OpenBlueprintSteam, Vector2.right, -156, 10, -12, 45);
        }

        private static ScrollRect BuildScroll(RectTransform parent, string name, float left, float bottom, float right, float top)
        {
            RectTransform area = Rect(parent, name);
            Place(area, Vector2.zero, Vector2.one, left, bottom, right, top);
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;
            RectTransform viewport = Rect(area, "Viewport");
            Place(viewport, Vector2.zero, Vector2.one, 0, 0, -11, 0);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            scroll.viewport = viewport;
            scroll.verticalScrollbar = VerticalScrollbar(area);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scroll.content = Rect(viewport, "Entries");
            scroll.content.anchorMin = Vector2.up;
            scroll.content.anchorMax = Vector2.one;
            scroll.content.pivot = Vector2.up;
            scroll.content.offsetMin = Vector2.zero;
            scroll.content.offsetMax = Vector2.zero;
            return scroll;
        }

        private static Button ActionButton(Transform parent, string label, Action callback,
            Vector2 anchor, float left, float bottom, float right, float top, bool primary = false)
        {
            Button button = CreateButton(parent, label, callback, primary);
            Place((RectTransform)button.transform, anchor, anchor, left, bottom, right, top);
            return button;
        }
    }
}
