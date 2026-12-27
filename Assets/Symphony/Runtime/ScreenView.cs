using System;
using System.Collections.Generic;
using System.Globalization;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>Строка меню. Side меняет значение стрелками влево и вправо; без Run Enter делает шаг вправо.</summary>
    public sealed class MenuItem
    {
        public Func<string> Label;
        public Action Run;
        public Action<int> Side;
        public string Icon = "", Note = "", Hint = "";   // значок, подпись справа, пояснение выбранной строки
        public Action Focus;                             // примерка: вызывается, когда строка стала выбранной
        public Texture Image;                            // обложка вместо значка
        public MenuItem(Func<string> label, Action run, Action<int> side = null) { Label = label; Run = run ?? (() => side(1)); Side = side; }
    }

    /// <summary>Единый интерфейс: экранный на Desktop и пространственный в шлеме.</summary>
    public sealed class ScreenView : MonoBehaviour
    {
        public static readonly Color Accent = new Color(0.2f, 0.74f, 1f), Accent2 = new Color(0.6f, 0.36f, 1f), Ink = new Color(0.95f, 0.96f, 1f), Muted = new Color(0.64f, 0.69f, 0.82f), Back = new Color(0.016f, 0.02f, 0.046f);
        // Строки почти непрозрачные: сцена за ними не должна мешать читать.
        private static readonly Color RowBack = new Color(0.075f, 0.085f, 0.13f, 0.88f), RowCurrent = new Color(0.03f, 0.2f, 0.32f, 0.94f), HeroBack = new Color(0.1f, 0.075f, 0.24f, 0.92f);
        private const float Width = 640, Height = 660, Bottom = -290;
        private const int Bars = 12;

        private sealed class Row
        {
            public RectTransform Root;
            public Image Back, Track, Fill;
            public Text Label, Value;
            public RawImage Picture;
            public CanvasGroup Group;
        }

        private sealed class Tile { public Image Back; public Text Value, Name; }

        private Text heading, body, notice, score, combo, accuracy, judgement, more, count, stats, cardText, footer, brand;
        private Image panel, progressBack, progress, card, marker, scrollTrack, scrollThumb, multiplierBack, curtain, noticeBack;
        private Text multiplier;
        private RawImage picture, shade, mark;
        private readonly List<Image> bars = new List<Image>();
        private readonly List<Row> rows = new List<Row>();
        private readonly List<Tile> tiles = new List<Tile>();
        private RectTransform content, hud;
        private List<MenuItem> items = new List<MenuItem>();
        private MenuItem focused;
        private int selected, first, visible;
        private float judgementUntil, rowsTop, rowHeight = 46, openedAt, shownScore, countAt;
        private int targetScore;
        private Vector2 lastPointer;
        private readonly FrameStats frames = new FrameStats();
        private float statsUntil;
        private bool world, hero;

        public bool MenuVisible => panel.gameObject.activeSelf;
        public IReadOnlyList<MenuItem> Items => items;
        public int Selected => selected;
        /// <summary>Главный экран с плитками, а не список.</summary>
        public bool Tiles => hero;
        public string Title => heading.text;
        public string Body => body.text;
        /// <summary>Выбор сменился или строка нажата: по этим событиям звучат щелчки интерфейса.</summary>
        public event Action Moved, Pressed;
        public string Footer { get; set; } = "";

        // ---------- Общие ресурсы интерфейса ----------

        private static Font font;
        private static Sprite rounded;
        private static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        /// <summary>На Windows берётся системный шрифт с кириллицей, на других платформах — встроенный.</summary>
        public static Font UiFont
        {
            get
            {
                if (font != null) return font;
                if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
                    font = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI", "Arial" }, 32);
                return font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
        }

        private static Texture2D Texture(byte[] pixels, int size, bool mips = false)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mips) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixelData(pixels, 0);
            texture.Apply(mips, true);
            return texture;
        }

        public static Sprite Rounded => rounded != null ? rounded : rounded = Sprite.Create(Texture(Icons.Rounded(48, 14), 48), new Rect(0, 0, 48, 48), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));

        private static Texture2D Icon(string name)
        {
            if (!icons.TryGetValue(name, out Texture2D texture) || texture == null) icons[name] = texture = Texture(Icons.Draw(name, 128), 128, true);
            return texture;
        }

        /// <summary>Затемнение под меню: плотное слева и прозрачное к сцене.</summary>
        private static Texture2D Shade()
        {
            var texture = new Texture2D(128, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 128; x++) texture.SetPixel(x, 0, new Color(Back.r, Back.g, Back.b, 0.95f * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(0.52f, 1, x / 127f))));
            texture.Apply(false, true);
            return texture;
        }

        // ---------- Построение ----------

        public void Build(bool worldSpace, Camera view)
        {
            world = worldSpace;
            Canvas canvas = gameObject.AddComponent<Canvas>();
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            if (worldSpace)
            {
                SetupWorld(canvas, scaler, view);
            }
            else SetupOverlay(canvas, scaler);

            panel = Box(transform, Color.clear);
            content = panel.rectTransform;
            // На экране меню слева, чтобы справа была видна сцена; в шлеме — по центру.
            Place(content, new Vector2(worldSpace ? 0.5f : 0, 0.5f), new Vector2(worldSpace ? 0 : 52, 0), new Vector2(Width, Height));
            if (worldSpace)
            {
                Image board = Panel(content, new Color(Back.r, Back.g, Back.b, 0.95f));
                Place(board.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Width + 72, Height + 40));
            }
            else
            {
                shade = Raw(content, Shade());
                Place(shade.rectTransform, new Vector2(0, 0.5f), new Vector2(-60, 0), new Vector2(980, 900));
            }
            mark = Raw(content, Texture(CoverArt.Mark(256), 256, true));
            brand = Label(content, 15, TextAnchor.MiddleLeft, new Vector2(34, 312), new Vector2(400, 24), Muted, new Vector2(0, 0.5f));
            brand.text = "SYMPHONY VR";
            heading = Label(content, 42, TextAnchor.MiddleLeft, new Vector2(0, 268), new Vector2(Width, 60), Ink, new Vector2(0, 0.5f));
            heading.fontStyle = FontStyle.Bold;
            body = Label(content, 19, TextAnchor.UpperLeft, Vector2.zero, new Vector2(Width, 400), Muted);
            body.rectTransform.pivot = new Vector2(0.5f, 1);
            body.lineSpacing = 1.12f;
            marker = Panel(content, new Color(Accent.r, Accent.g, Accent.b, 0.95f));
            scrollTrack = Panel(content, new Color(1, 1, 1, 0.07f));
            scrollThumb = Panel(content, new Color(1, 1, 1, 0.35f));
            footer = Label(content, 15, TextAnchor.MiddleLeft, new Vector2(0, -322), new Vector2(Width - 90, 24), new Color(Muted.r, Muted.g, Muted.b, 0.75f), new Vector2(0, 0.5f));
            more = Label(content, 15, TextAnchor.MiddleRight, new Vector2(0, -322), new Vector2(120, 24), Muted, new Vector2(1, 0.5f));

            BuildHud();
            BuildCard(worldSpace);
            curtain = Box(transform, new Color(Back.r, Back.g, Back.b, 1));
            Place(curtain.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3000, 900));
            curtain.gameObject.SetActive(!worldSpace);
            stats.gameObject.SetActive(false);
            ShowProgress(-1);
        }

        private void BuildHud()
        {
            hud = Child(transform, "Hud");
            Place(hud, new Vector2(1, 1), new Vector2(-40, -32), new Vector2(420, 220));
            score = Label(hud, 52, TextAnchor.UpperRight, new Vector2(0, 0), new Vector2(420, 60), Ink, new Vector2(1, 1));
            score.fontStyle = FontStyle.Bold;
            accuracy = Label(hud, 20, TextAnchor.UpperRight, new Vector2(0, -62), new Vector2(420, 26), new Color(0.86f, 0.89f, 0.98f), new Vector2(1, 1));
            combo = Label(transform, 60, TextAnchor.MiddleCenter, new Vector2(0, 236), new Vector2(500, 70), Ink);
            combo.fontStyle = FontStyle.Bold;
            multiplierBack = Panel(hud, new Color(Accent2.r, Accent2.g, Accent2.b, 0.85f));
            Place(multiplierBack.rectTransform, new Vector2(1, 1), new Vector2(0, -96), new Vector2(58, 32));
            multiplier = Label(multiplierBack.transform, 21, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(58, 32), Color.white);
            multiplier.fontStyle = FontStyle.Bold;
            noticeBack = Panel(transform, new Color(Back.r, Back.g, Back.b, 0.72f));
            noticeBack.gameObject.SetActive(false);
            notice = Label(transform, 20, TextAnchor.UpperRight, new Vector2(-40, -36), new Vector2(520, 200), Ink, new Vector2(1, 1));
            notice.lineSpacing = 1.2f;
            judgement = Label(transform, 34, TextAnchor.MiddleCenter, new Vector2(0, 182), new Vector2(700, 60), Accent);
            judgement.fontStyle = FontStyle.Bold;
            count = Label(transform, 110, TextAnchor.MiddleCenter, new Vector2(0, 60), new Vector2(1100, 150), Ink);
            count.fontStyle = FontStyle.Bold;
            stats = Label(transform, 16, TextAnchor.UpperLeft, new Vector2(16, -14), new Vector2(520, 60), Accent, new Vector2(0, 1));
            progressBack = Panel(transform, new Color(1, 1, 1, 0.14f));
            Place(progressBack.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(420, 8));
            progress = Panel(progressBack.transform, Accent);
            Place(progress.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(8, 8));
            foreach (Text overlay in new[] { score, accuracy, combo, notice, judgement, count })
            {
                Shadow shadow = overlay.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, 0.7f);
                shadow.effectDistance = new Vector2(1.5f, -1.5f);
                overlay.text = "";
            }
            stats.text = "";
            hud.gameObject.SetActive(false);
        }

        // Справа от меню: обложка композиции или распределение ошибок.
        private void BuildCard(bool worldSpace)
        {
            card = Panel(transform, new Color(Back.r, Back.g, Back.b, 0.86f));
            Place(card.rectTransform, new Vector2(1, 0), new Vector2(worldSpace ? -8 : -44, 44), new Vector2(284, 336));
            picture = Raw(card.transform, null);
            Place(picture.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(256, 256));
            for (int i = 0; i < Bars; i++)
            {
                bars.Add(Panel(card.transform, i < Bars / 2 ? Accent : new Color(1, 0.66f, 0.32f)));
                Place(bars[i].rectTransform, Vector2.zero, new Vector2(17 + i * 21, 88), new Vector2(16, 6));
            }
            cardText = Label(card.transform, 16, TextAnchor.MiddleCenter, new Vector2(0, 12), new Vector2(260, 48), Muted, new Vector2(0.5f, 0));
            card.gameObject.SetActive(false);
        }

        /// <summary>Холст отдельного рабочего экрана: редактор, мастерская, лаборатория.</summary>
        public static Font SetupPage(GameObject target, bool covered = true)
        {
            SetupOverlay(target.AddComponent<Canvas>(), target.AddComponent<CanvasScaler>());
            if (covered) Place(Box(target.transform, new Color(Back.r, Back.g, Back.b, 0.985f)).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2600, 720));
            return UiFont;
        }

        /// <summary>Экран в шлеме: плоскость перед игроком.</summary>
        public static void SetupWorld(Canvas canvas, CanvasScaler scaler, Camera view, float height = 1.65f)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = view;
            var root = (RectTransform)canvas.transform;
            root.sizeDelta = new Vector2(1280, 720);
            root.position = new Vector3(0, height, 2.5f);
            root.localScale = Vector3.one * 0.0023f;
            scaler.dynamicPixelsPerUnit = 3; // буквы рисуются с запасом: в шлеме их видно вблизи
        }

        public static void SetupOverlay(Canvas canvas, CanvasScaler scaler)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1;
        }

        // ---------- Подписи клавиш ----------

        private readonly List<Image> keys = new List<Image>();

        /// <summary>Буквы на барабанах: новичок сразу видит, какую клавишу нажимать.</summary>
        public void ShowKeys(bool shown, Camera view, List<StrikePad> pads, Func<string, string> name)
        {
            while (keys.Count < pads.Count)
            {
                Image back = Panel(transform, Color.clear);
                back.transform.SetAsFirstSibling();
                Place(back.rectTransform, Vector2.zero, Vector2.zero, new Vector2(38, 38));
                back.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                Label(back.transform, 23, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(120, 38), Color.white).fontStyle = FontStyle.Bold;
                keys.Add(back);
            }
            for (int i = 0; i < keys.Count; i++)
            {
                // У литавр зон меньше, чем у барабанов: лишние подписи прячутся.
                bool used = shown && i < pads.Count;
                keys[i].gameObject.SetActive(used);
                if (!used) continue;
                StrikePad pad = pads[i];
                Vector3 center = pad.Center.ToUnity(), near = view.transform.position - center;
                near.y = 0;
                keys[i].rectTransform.position = (Vector2)view.WorldToScreenPoint(center + near.normalized * (float)(pad.Radius * 0.62 + pad.HalfLength));
                Color tint = StageView.Colors[pad.Instrument];
                keys[i].color = new Color(tint.r * 0.35f, tint.g * 0.35f, tint.b * 0.35f, 0.82f);
                Text label = keys[i].GetComponentInChildren<Text>();
                string text = name(pad.Instrument);
                if (label.text == text) continue;
                label.text = text;
                keys[i].rectTransform.sizeDelta = new Vector2(Mathf.Max(38, label.preferredWidth + 18), 38);
            }
        }

        /// <summary>Середина строки меню на экране; для проверки мышью.</summary>
        public Vector2 RowPoint(int index) => rows[index - first].Root.TransformPoint(rows[index - first].Root.rect.center);

        // ---------- Меню ----------

        /// <summary>Картинка справа от меню; исчезает вместе с этим экраном меню.</summary>
        public void ShowPicture(Texture image, string caption)
        {
            card.gameObject.SetActive(true);
            picture.gameObject.SetActive(true);
            foreach (Image bar in bars) bar.gameObject.SetActive(false);
            picture.texture = image;
            cardText.text = caption;
        }

        /// <summary>Распределение ошибок: слева удары раньше ноты, справа позже.</summary>
        public void ShowHistogram(int[] values, string caption)
        {
            card.gameObject.SetActive(true);
            picture.gameObject.SetActive(false);
            int top = Mathf.Max(1, Mathf.Max(values));
            for (int i = 0; i < bars.Count; i++)
            {
                bars[i].gameObject.SetActive(i < values.Length);
                if (i < values.Length) bars[i].rectTransform.sizeDelta = new Vector2(16, 6 + 220f * values[i] / top);
            }
            cardText.text = caption;
        }

        /// <param name="select">Строка, выбранная при открытии; -1 оставляет прежний выбор, если экран тот же.</param>
        /// <param name="figures">Плитки с числами под заголовком: значение и подпись.</param>
        /// <param name="main">Главный экран: крупный знак проекта и пояснение к выбранной строке.</param>
        public void ShowMenu(string title, string text, List<MenuItem> menu, int select = -1, IReadOnlyList<(string Value, string Name)> figures = null, bool main = false)
        {
            panel.gameObject.SetActive(true);
            card.gameObject.SetActive(false);
            hud.gameObject.SetActive(false);
            combo.text = "";
            bool same = heading.text == title && items.Count == menu.Count;
            if (!same && select < 0 && heading.text == title && selected < items.Count)
            {
                // Тот же экран, но строк стало больше или меньше: выбор остаётся на своей строке.
                string Name(MenuItem item) => item.Label().Split(':')[0];
                string current = Name(items[selected]);
                int found = menu.FindIndex(i => Name(i) == current);
                if (found >= 0) { same = true; selected = found; }
            }
            hero = main;
            heading.text = title;
            heading.fontSize = main ? 66 : 42;
            // Длинное название композиции уменьшается, а не вылезает на сцену.
            if (heading.preferredWidth > Width) heading.fontSize = Mathf.Max(24, (int)(heading.fontSize * Width / heading.preferredWidth));
            Place(heading.rectTransform, new Vector2(0, 0.5f), new Vector2(main ? 96 : 0, main ? 262 : 268), new Vector2(Width, 80));
            Place(mark.rectTransform, new Vector2(0, 0.5f), new Vector2(main ? -4 : 0, main ? 262 : 312), Vector2.one * (main ? 84 : 24));
            brand.gameObject.SetActive(!main);
            footer.text = Footer;
            items = menu;
            if (select >= 0) selected = select; else if (!same) selected = 0;
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, items.Count - 1));
            if (!same) { first = 0; openedAt = Time.unscaledTime; }

            float y = main ? 212 : 232;
            y = ShowTiles(figures, y);
            body.fontSize = world && items.Count == 0 ? 32 : 19; // подсказки проверки читают на ходу
            body.text = main ? (items.Count > 0 ? items[selected].Hint : "") : text;
            body.rectTransform.anchoredPosition = new Vector2(0, y);
            if (main) y -= 40; else if (text.Length > 0) y -= body.preferredHeight + 18;
            rowsTop = y;
            rowHeight = items.Exists(i => i.Image != null) ? 58 : 46;
            // На главном экране все разделы видны сразу: широкая плитка со следующим шагом и ряды по три.
            if (main) rowHeight = Mathf.Min(72, (rowsTop - HeroHeight - Bottom) / Mathf.Max(1, TileGrid.RowsFor(items.Count)));
            visible = main ? items.Count : Mathf.Max(1, Mathf.FloorToInt((rowsTop - Bottom + 1) / rowHeight));
            while (rows.Count < Mathf.Min(items.Count, visible)) rows.Add(CreateRow());
            Redraw();
            if (!same) PlaceMarker(1);
        }

        private float ShowTiles(IReadOnlyList<(string Value, string Name)> figures, float y)
        {
            int amount = figures?.Count ?? 0;
            const int PerLine = 4;
            const float Gap = 10, High = 74;
            while (tiles.Count < amount)
            {
                Image back = Panel(content, RowBack);
                Text value = Label(back.transform, 27, TextAnchor.MiddleLeft, new Vector2(14, 9), new Vector2(200, 34), Ink, new Vector2(0, 0.5f));
                value.fontStyle = FontStyle.Bold;
                tiles.Add(new Tile { Back = back, Value = value, Name = Label(back.transform, 14, TextAnchor.MiddleLeft, new Vector2(14, -19), new Vector2(200, 20), Muted, new Vector2(0, 0.5f)) });
            }
            for (int i = 0; i < tiles.Count; i++)
            {
                tiles[i].Back.gameObject.SetActive(i < amount);
                if (i >= amount) continue;
                float width = (Width - Gap * (PerLine - 1)) / PerLine;
                Place(tiles[i].Back.rectTransform, new Vector2(0, 0.5f), new Vector2(i % PerLine * (width + Gap), y - High / 2 - i / PerLine * (High + Gap)), new Vector2(width, High));
                tiles[i].Value.text = figures[i].Value;
                tiles[i].Name.text = figures[i].Name;
                tiles[i].Value.fontSize = figures[i].Value.Length > 8 ? 20 : 27;
            }
            return amount == 0 ? y : y - ((amount - 1) / PerLine + 1) * (High + Gap) - 8;
        }

        private Row CreateRow()
        {
            var row = new Row { Back = Panel(content, RowBack) };
            row.Root = row.Back.rectTransform;
            row.Group = row.Back.gameObject.AddComponent<CanvasGroup>();
            row.Picture = Raw(row.Root, null);
            row.Label = Label(row.Root, 21, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(Width, 40), Ink, new Vector2(0, 0.5f));
            row.Value = Label(row.Root, 18, TextAnchor.MiddleRight, new Vector2(-18, 0), new Vector2(330, 40), Muted, new Vector2(1, 0.5f));
            row.Track = Panel(row.Root, new Color(1, 1, 1, 0.16f));
            row.Fill = Panel(row.Track.transform, Ink);
            return row;
        }

        public void HideMenu()
        {
            panel.gameObject.SetActive(false);
            card.gameObject.SetActive(false);
            items = new List<MenuItem>();
            selected = first = 0;
            heading.text = "";
        }

        public void Navigate(int step, int side, bool confirm)
        {
            if (items.Count == 0) return;
            if (hero ? step != 0 || side != 0 : step != 0)
            {
                selected = hero ? TileGrid.Move(items.Count, selected, step, side) : (selected + step + items.Count) % items.Count;
                side = 0;
                Moved?.Invoke();
                Redraw();
            }
            if (side != 0 && items[selected].Side != null) { Moved?.Invoke(); items[selected].Side(side); }
            else if (confirm) { Pressed?.Invoke(); items[selected].Run(); }
        }

        /// <summary>Мышь: наведение выбирает строку, щелчок выполняет, колесо прокручивает. Возвращает true, если указатель над меню.</summary>
        public bool PointerTick(Vector2 pointer, bool click, float wheel)
        {
            if (world || !MenuVisible || !RectTransformUtility.RectangleContainsScreenPoint(content, pointer, null)) return false;
            if (wheel != 0 && items.Count > visible)
            {
                first = Mathf.Clamp(first - (int)Mathf.Sign(wheel), 0, items.Count - visible);
                selected = Mathf.Clamp(selected, first, first + visible - 1);
                Redraw();
            }
            bool moved = (pointer - lastPointer).sqrMagnitude > 1;
            lastPointer = pointer;
            if (!moved && !click) return true;
            for (int i = 0; i < rows.Count; i++)
            {
                if (!rows[i].Root.gameObject.activeSelf || !RectTransformUtility.RectangleContainsScreenPoint(rows[i].Root, pointer, null)) continue;
                if (selected != first + i) { selected = first + i; Moved?.Invoke(); Redraw(); }
                if (click)
                {
                    Pressed?.Invoke();
                    // Щелчок по левой половине значения уменьшает его, по правой — увеличивает.
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(rows[i].Root, pointer, null, out Vector2 local);
                    if (items[selected].Side != null && local.x > 60 && local.x < 190) items[selected].Side(-1); else items[selected].Run();
                }
                break;
            }
            return true;
        }

        private void Redraw()
        {
            if (selected < first) first = selected;
            if (selected >= first + visible) first = selected - visible + 1;
            bool pictures = items.Exists(i => i.Icon.Length > 0 || i.Image != null);
            for (int i = 0; i < rows.Count; i++)
            {
                int index = first + i;
                bool shown = i < visible && index < items.Count;
                Row row = rows[i];
                row.Root.gameObject.SetActive(shown);
                if (!shown) continue;
                MenuItem item = items[index];
                bool current = index == selected;
                row.Back.color = current ? RowCurrent : RowBack;
                row.Label.fontSize = hero && index > 0 ? 18 : 21;
                row.Label.horizontalOverflow = hero ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                if (hero) { DrawTile(row, item, index, current); continue; }
                Place(row.Root, new Vector2(0, 0.5f), new Vector2(0, rowsTop - rowHeight * (i + 0.5f)), new Vector2(Width - (items.Count > visible ? 18 : 0), rowHeight - 6));

                bool image = item.Image != null, icon = !image && Icons.Has(item.Icon);
                row.Picture.gameObject.SetActive(image || icon);
                if (image || icon)
                {
                    row.Picture.texture = image ? item.Image : Icon(item.Icon);
                    row.Picture.color = image ? Color.white : current ? Color.white : Accent;
                    Place(row.Picture.rectTransform, new Vector2(0, 0.5f), new Vector2(image ? 6 : 18, 0), Vector2.one * (image ? rowHeight - 18 : 22));
                }
                float left = pictures ? (rowHeight > 50 ? 60 : 56) : 20;
                string label = item.Label(), value = item.Note;
                int colon = item.Side == null ? -1 : label.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0) { value = label.Substring(colon + 2); label = label.Substring(0, colon); }
                row.Label.text = label;
                row.Label.color = current ? Color.white : Ink;
                Place(row.Label.rectTransform, new Vector2(0, 0.5f), new Vector2(left, 0), new Vector2(Width - left - (value.Length > 0 ? 190 : 20), rowHeight));
                row.Value.text = item.Side != null ? "‹  " + value + "  ›" : value;
                row.Value.color = item.Side != null ? (current ? Color.white : Accent) : current ? Ink : Muted;

                // Проценты показываются ещё и полосой: громкость видно без чтения числа.
                bool slider = item.Side != null && value.EndsWith("%") && float.TryParse(value.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.CurrentCulture, out float percent) && percent >= 0;
                row.Track.gameObject.SetActive(slider);
                if (!slider) continue;
                float.TryParse(value.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.CurrentCulture, out percent);
                Place(row.Track.rectTransform, new Vector2(1, 0.5f), new Vector2(-128, 0), new Vector2(150, 8));
                Place(row.Fill.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(Mathf.Max(8, 150 * Mathf.Clamp01(percent / 100)), 8));
                row.Fill.color = current ? Color.white : Accent;
            }
            if (hero && items.Count > 0) body.text = items[selected].Hint;
            MenuItem now = items.Count > 0 ? items[selected] : null;
            if (focused != now) { focused = now; now?.Focus?.Invoke(); }
            bool scroll = items.Count > visible;
            scrollTrack.gameObject.SetActive(scroll);
            scrollThumb.gameObject.SetActive(scroll);
            if (scroll)
            {
                float all = visible * rowHeight - 6, size = all * visible / items.Count;
                Place(scrollTrack.rectTransform, new Vector2(1, 0.5f), new Vector2(0, rowsTop - 3 - all / 2), new Vector2(6, all));
                Place(scrollThumb.rectTransform, new Vector2(1, 0.5f), new Vector2(0, rowsTop - 3 - size / 2 - (all - size) * first / (items.Count - visible)), new Vector2(6, size));
            }
            more.text = scroll ? (selected + 1) + " / " + items.Count : "";
        }

        private const float HeroHeight = 88, TileGap = 8, TileWidth = (Width - TileGap * (TileGrid.Columns - 1)) / TileGrid.Columns;

        /// <summary>Середина левого края плитки главного экрана.</summary>
        private Vector2 TilePlace(int index) => index == 0 ? new Vector2(0, rowsTop - (HeroHeight - TileGap) / 2)
            : new Vector2((index - 1) % TileGrid.Columns * (TileWidth + TileGap), rowsTop - HeroHeight - rowHeight * ((index - 1) / TileGrid.Columns + 0.5f));

        private void DrawTile(Row row, MenuItem item, int index, bool current)
        {
            bool wide = index == 0;
            float width = wide ? Width : TileWidth, size = wide ? 40 : 26, left = wide ? 78 : 52;
            Place(row.Root, new Vector2(0, 0.5f), TilePlace(index), new Vector2(width, wide ? HeroHeight - TileGap : rowHeight - TileGap));
            if (wide && !current) row.Back.color = HeroBack;
            row.Picture.gameObject.SetActive(Icons.Has(item.Icon));
            if (Icons.Has(item.Icon))
            {
                row.Picture.texture = Icon(item.Icon);
                row.Picture.color = current ? Color.white : Accent;
                Place(row.Picture.rectTransform, new Vector2(0, 0.5f), new Vector2(wide ? 22 : 15, 0), Vector2.one * size);
            }
            row.Label.text = item.Label();
            row.Label.color = current ? Color.white : Ink;
            Place(row.Label.rectTransform, new Vector2(0, 0.5f), new Vector2(left, 0), new Vector2(width - left - (wide ? 20 : 6), rowHeight));
            row.Value.text = "";
            row.Track.gameObject.SetActive(false);
        }

        private void PlaceMarker(float speed)
        {
            marker.gameObject.SetActive(items.Count > 0);
            if (items.Count == 0) return;
            Vector2 goal = hero ? TilePlace(selected) + new Vector2(4, 0) : new Vector2(-14, rowsTop - rowHeight * (selected - first + 0.5f));
            if (hero) marker.transform.SetAsLastSibling();
            RectTransform r = marker.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 0.5f);
            r.sizeDelta = new Vector2(5, (hero && selected == 0 ? HeroHeight : rowHeight) - (hero ? 30 : 18));
            r.anchoredPosition = Vector2.Lerp(r.anchoredPosition, goal, speed);
        }

        // ---------- Игра ----------

        /// <summary>Подсказка справа вверху: клавиши свободной игры и состояние режимов.</summary>
        public void ShowScore(string text)
        {
            if (notice.text != text)
            {
                notice.text = text;
                // Подложка: белые буквы поверх музыкантов и софитов плохо читаются.
                noticeBack.gameObject.SetActive(text.Length > 0);
                if (text.Length > 0) Place(noticeBack.rectTransform, new Vector2(1, 1), new Vector2(-24, -24), new Vector2(Mathf.Min(520, notice.preferredWidth) + 32, notice.preferredHeight + 24));
            }
            if (text.Length == 0) { hud.gameObject.SetActive(false); combo.text = ""; }
        }

        public void ShowHud(int points, int streak, int times, string accuracyText, string extra)
        {
            if (!hud.gameObject.activeSelf) { hud.gameObject.SetActive(true); shownScore = points; notice.text = ""; noticeBack.gameObject.SetActive(false); }
            targetScore = points;
            string line = extra.Length > 0 ? accuracyText + "\n" + extra : accuracyText;
            if (accuracy.text != line) accuracy.text = line;
            multiplierBack.gameObject.SetActive(times > 1);
            multiplierBack.rectTransform.anchoredPosition = new Vector2(0, extra.Length > 0 ? -122 - 24 * extra.Split('\n').Length : -96);
            string scale = "×" + times;
            if (multiplier.text != scale) multiplier.text = scale;
            string run = streak >= 5 ? streak.ToString() : "";
            if (combo.text != run) { combo.text = run; combo.transform.localScale = Vector3.one * (streak % 25 == 0 && run.Length > 0 ? 1.5f : 1.12f); }
            combo.color = times >= 4 ? new Color(1, 0.8f, 0.4f) : times > 1 ? Color.Lerp(Ink, Accent, 0.5f) : Ink;
        }

        /// <summary>Доля пройденной композиции; отрицательное значение скрывает полосу.</summary>
        public void ShowProgress(float value)
        {
            if (progressBack.gameObject.activeSelf != value >= 0) progressBack.gameObject.SetActive(value >= 0);
            if (value >= 0) progress.rectTransform.sizeDelta = new Vector2(Mathf.Max(8, 420 * Mathf.Clamp01(value)), 8);
        }

        public void ShowCount(string text)
        {
            if (count.text == text) return;
            count.text = text;
            countAt = Time.unscaledTime;
        }

        public void ShowJudgement(string text, Color color)
        {
            judgement.text = text;
            judgement.color = Color.Lerp(color, Color.white, 0.25f);
            judgement.transform.localScale = Vector3.one * 1.25f;
            judgementUntil = Time.unscaledTime + 0.5f;
        }

        /// <summary>Короткое затемнение при смене площадки и при запуске.</summary>
        public void Curtain(float amount = 1) { if (!world) { curtain.gameObject.SetActive(true); curtain.color = new Color(Back.r, Back.g, Back.b, amount); } }

        public void ToggleStats() => stats.gameObject.SetActive(!stats.gameObject.activeSelf);

        private void Update()
        {
            float step = Mathf.Min(Time.unscaledDeltaTime, 0.05f), now = Time.unscaledTime;
            if (panel.gameObject.activeSelf)
            {
                PlaceMarker(1 - Mathf.Exp(-22 * step));
                // Строки появляются по очереди, но нажимать их можно сразу.
                for (int i = 0; i < rows.Count; i++)
                    rows[i].Group.alpha = Mathf.SmoothStep(0, 1, (now - openedAt - i * 0.018f) / 0.16f);
            }
            if (curtain.gameObject.activeSelf)
            {
                Color c = curtain.color;
                c.a = Mathf.MoveTowards(c.a, 0, step * 1.8f);
                curtain.color = c;
                if (c.a <= 0) curtain.gameObject.SetActive(false);
            }
            if (hud.gameObject.activeSelf)
            {
                shownScore = Mathf.Abs(targetScore - shownScore) < 1 ? targetScore : Mathf.Lerp(shownScore, targetScore, 1 - Mathf.Exp(-14 * step));
                string points = Mathf.RoundToInt(shownScore).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
                if (score.text != points) score.text = points;
                combo.transform.localScale = Vector3.Lerp(combo.transform.localScale, Vector3.one, 1 - Mathf.Exp(-14 * step));
            }
            if (count.text.Length > 0) count.transform.localScale = Vector3.one * (1 + 0.35f * Mathf.Exp(-9 * (now - countAt)));
            if (judgement.text.Length > 0)
            {
                judgement.transform.localScale = Vector3.Lerp(judgement.transform.localScale, Vector3.one, 1 - Mathf.Exp(-18 * step));
                Color c = judgement.color;
                c.a = Mathf.Clamp01((judgementUntil - now) * 6);
                judgement.color = c;
                if (now > judgementUntil) judgement.text = "";
            }
            if (!stats.gameObject.activeSelf) return;
            frames.Add(Time.unscaledDeltaTime);
            if (now < statsUntil) return;
            statsUntil = now + 1;
            stats.text = string.Format(CultureInfo.InvariantCulture, "{0:F0} FPS   p95 {1:F1} ms   p99 {2:F1} ms", frames.AverageFps, frames.PercentileMs(0.95), frames.PercentileMs(0.99));
            frames.Clear();
        }

        // ---------- Кирпичики ----------

        private static RectTransform Child(Transform parent, string label)
        {
            var child = new GameObject(label, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return (RectTransform)child.transform;
        }

        public static Image Box(Transform parent, Color color)
        {
            Image image = Child(parent, "Box").gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Скруглённая плашка любого размера.</summary>
        public static Image Panel(Transform parent, Color color)
        {
            Image image = Box(parent, color);
            image.sprite = Rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1.5f;
            return image;
        }

        private static RawImage Raw(Transform parent, Texture texture)
        {
            RawImage image = Child(parent, "Picture").gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        private static Text Label(Transform parent, int size, TextAnchor align, Vector2 position, Vector2 area, Color color, Vector2? anchor = null) =>
            Label(UiFont, parent, size, align, position, area, color, anchor);

        public static Text Label(Font font, Transform parent, int size, TextAnchor align, Vector2 position, Vector2 area, Color color, Vector2? anchor = null)
        {
            Text text = Child(parent, "Text").gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Place(text.rectTransform, anchor ?? new Vector2(0.5f, 0.5f), position, area);
            return text;
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
