using System;
using System.Collections.Generic;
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
        public MenuItem(Func<string> label, Action run, Action<int> side = null) { Label = label; Run = run ?? (() => side(1)); Side = side; }
    }

    /// <summary>Единый интерфейс: экранный на Desktop и пространственный в шлеме.</summary>
    public sealed class ScreenView : MonoBehaviour
    {
        public static readonly Color Accent = new Color(0.25f, 0.8f, 0.95f), Ink = new Color(0.93f, 0.94f, 0.98f), Muted = new Color(0.62f, 0.66f, 0.76f);
        private const float RowHeight = 42, Width = 720, Height = 660;

        private Text heading, body, score, judgement, more, count, stats;
        private const int Bars = 12;
        private Image panel, underline, progressBack, progress, card;
        private RawImage picture;
        private Text cardText;
        private readonly List<Image> bars = new List<Image>();
        private RectTransform content;
        private readonly List<Image> rows = new List<Image>();
        private readonly List<Text> labels = new List<Text>();
        private List<MenuItem> items = new List<MenuItem>();
        private int selected, first, visible;
        private float judgementUntil, rowsTop;
        private Vector2 lastPointer;
        private Font font;
        private readonly FrameStats frames = new FrameStats();
        private float statsUntil;
        private bool world;

        public bool MenuVisible => panel.gameObject.activeSelf;
        public IReadOnlyList<MenuItem> Items => items;
        public int Selected => selected;
        public string Title => heading.text;
        public string Body => body.text;

        public void Build(bool worldSpace, Camera view)
        {
            world = worldSpace;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Canvas canvas = gameObject.AddComponent<Canvas>();
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            var root = (RectTransform)transform;
            if (worldSpace)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = view;
                root.sizeDelta = new Vector2(1280, 720);
                root.position = new Vector3(0, 1.75f, 3f);
                root.localScale = Vector3.one * 0.0022f;
                scaler.dynamicPixelsPerUnit = 2;
            }
            else SetupOverlay(canvas, scaler);
            panel = Box(transform, new Color(0.03f, 0.036f, 0.066f, 0.93f));
            content = panel.rectTransform;
            // На экране меню слева, чтобы справа была видна сцена; в шлеме — по центру.
            Place(content, new Vector2(worldSpace ? 0.5f : 0, 0.5f), new Vector2(worldSpace ? 0 : 36, 0), new Vector2(Width, Height));
            content.pivot = new Vector2(worldSpace ? 0.5f : 0, 0.5f);
            Image edge = Box(content, Accent);
            Place(edge.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(4, Height));
            heading = Label(content, 38, TextAnchor.UpperLeft, new Vector2(0, 280), new Vector2(Width - 72, 52), Ink);
            heading.fontStyle = FontStyle.Bold;
            underline = Box(content, Accent);
            Place(underline.rectTransform, new Vector2(0, 0.5f), new Vector2(36, 252), new Vector2(84, 4));
            body = Label(content, 21, TextAnchor.UpperLeft, Vector2.zero, new Vector2(Width - 72, 400), Muted);
            body.rectTransform.pivot = new Vector2(0.5f, 1);
            more = Label(content, 17, TextAnchor.LowerRight, new Vector2(0, -308), new Vector2(Width - 72, 24), Muted);

            score = Label(transform, 28, TextAnchor.UpperRight, new Vector2(-36, -36), new Vector2(520, 200), Ink, new Vector2(1, 1));
            judgement = Label(transform, 40, TextAnchor.MiddleCenter, new Vector2(0, 150), new Vector2(700, 60), Accent);
            judgement.fontStyle = FontStyle.Bold;
            count = Label(transform, 96, TextAnchor.MiddleCenter, new Vector2(0, 40), new Vector2(400, 130), Ink);
            count.fontStyle = FontStyle.Bold;
            stats = Label(transform, 16, TextAnchor.UpperLeft, new Vector2(12, -12), new Vector2(520, 60), Accent, new Vector2(0, 1));
            progressBack = Box(transform, new Color(1, 1, 1, 0.12f));
            Place(progressBack.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(420, 5));
            progress = Box(progressBack.transform, Accent);
            Place(progress.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(0, 5));
            // Справа от меню: обложка композиции или распределение ошибок.
            card = Box(transform, new Color(0.03f, 0.036f, 0.066f, 0.9f));
            Place(card.rectTransform, new Vector2(1, 0), new Vector2(worldSpace ? -8 : -36, 30), new Vector2(256, 286));
            var image = new GameObject("Picture");
            image.transform.SetParent(card.transform, false);
            picture = image.AddComponent<RawImage>();
            picture.raycastTarget = false;
            Place(picture.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(232, 232));
            for (int i = 0; i < Bars; i++)
            {
                bars.Add(Box(card.transform, i < Bars / 2 ? new Color(0.4f, 0.6f, 1) : new Color(1, 0.7f, 0.35f)));
                Place(bars[i].rectTransform, Vector2.zero, new Vector2(14 + i * 19, 78), new Vector2(16, 4));
            }
            cardText = Label(card.transform, 15, TextAnchor.LowerCenter, new Vector2(0, 10), new Vector2(236, 60), Muted, new Vector2(0.5f, 0));
            card.gameObject.SetActive(false);
            foreach (Text overlay in new[] { score, judgement, count })
            {
                Shadow shadow = overlay.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, 0.85f);
                shadow.effectDistance = new Vector2(2, -2);
            }
            score.text = judgement.text = count.text = stats.text = more.text = "";
            stats.gameObject.SetActive(false);
            ShowProgress(-1);
        }

        /// <summary>Холст отдельного рабочего экрана: редактор, мастерская, лаборатория.</summary>
        public static Font SetupPage(GameObject target, bool covered = true)
        {
            SetupOverlay(target.AddComponent<Canvas>(), target.AddComponent<CanvasScaler>());
            if (covered) Place(Box(target.transform, new Color(0.03f, 0.036f, 0.06f, 0.985f)).rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2600, 720));
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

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
                if (i < values.Length) bars[i].rectTransform.sizeDelta = new Vector2(16, 4 + 184f * values[i] / top);
            }
            cardText.text = caption;
        }

        public static void SetupOverlay(Canvas canvas, CanvasScaler scaler)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1;
        }

        /// <param name="select">Строка, выбранная при открытии; -1 оставляет прежний выбор, если экран тот же.</param>
        public void ShowMenu(string title, string text, List<MenuItem> menu, int select = -1)
        {
            panel.gameObject.SetActive(true);
            card.gameObject.SetActive(false);
            bool same = heading.text == title && items.Count == menu.Count;
            heading.text = title;
            body.text = text;
            items = menu;
            if (select >= 0) selected = select; else if (!same) selected = 0;
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, items.Count - 1));
            if (!same) first = 0;
            float height = text.Length == 0 ? 0 : body.preferredHeight + 16;
            body.rectTransform.anchoredPosition = new Vector2(0, 234);
            rowsTop = 232 - height;
            visible = Mathf.Max(1, Mathf.FloorToInt((rowsTop + 296) / RowHeight));
            while (rows.Count < Mathf.Min(items.Count, visible)) AddRow();
            Redraw();
        }

        private void AddRow()
        {
            Image row = Box(content, Color.clear);
            rows.Add(row);
            labels.Add(Label(row.transform, 23, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(Width - 88, RowHeight - 4), Ink));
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
            if (step != 0)
            {
                selected = (selected + step + items.Count) % items.Count;
                Redraw();
            }
            if (side != 0 && items[selected].Side != null) items[selected].Side(side);
            else if (confirm) items[selected].Run();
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
                if (!rows[i].gameObject.activeSelf || !RectTransformUtility.RectangleContainsScreenPoint(rows[i].rectTransform, pointer, null)) continue;
                if (selected != first + i) { selected = first + i; Redraw(); }
                if (click) items[selected].Run();
                break;
            }
            return true;
        }

        private void Redraw()
        {
            if (selected < first) first = selected;
            if (selected >= first + visible) first = selected - visible + 1;
            for (int i = 0; i < rows.Count; i++)
            {
                int index = first + i;
                bool shown = i < visible && index < items.Count;
                rows[i].gameObject.SetActive(shown);
                if (!shown) continue;
                bool current = index == selected;
                Place(rows[i].rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, rowsTop - RowHeight * (i + 0.5f)), new Vector2(Width - 56, RowHeight - 4));
                rows[i].color = current ? new Color(Accent.r, Accent.g, Accent.b, 0.2f) : new Color(1, 1, 1, 0.035f);
                labels[i].text = items[index].Side != null && current ? "‹ " + items[index].Label() + " ›" : items[index].Label();
                labels[i].color = current ? Color.white : Ink;
            }
            more.text = items.Count > visible ? (selected + 1) + " / " + items.Count : "";
        }

        public void ShowScore(string text) { if (score.text != text) score.text = text; }

        /// <summary>Доля пройденной композиции; отрицательное значение скрывает полосу.</summary>
        public void ShowProgress(float value)
        {
            if (progressBack.gameObject.activeSelf != value >= 0) progressBack.gameObject.SetActive(value >= 0);
            if (value >= 0) progress.rectTransform.sizeDelta = new Vector2(420 * Mathf.Clamp01(value), 5);
        }

        public void ShowCount(string text) { if (count.text != text) count.text = text; }

        public void ShowJudgement(string text, Color color)
        {
            judgement.text = text;
            judgement.color = color;
            judgementUntil = Time.unscaledTime + 0.45f;
        }

        public void ToggleStats() => stats.gameObject.SetActive(!stats.gameObject.activeSelf);

        private void Update()
        {
            if (judgement.text.Length > 0 && Time.unscaledTime > judgementUntil) judgement.text = "";
            if (!stats.gameObject.activeSelf) return;
            frames.Add(Time.unscaledDeltaTime);
            if (Time.unscaledTime < statsUntil) return;
            statsUntil = Time.unscaledTime + 1;
            stats.text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F0} FPS   p95 {1:F1} ms   p99 {2:F1} ms", frames.AverageFps, frames.PercentileMs(0.95), frames.PercentileMs(0.99));
            frames.Clear();
        }

        public static Image Box(Transform parent, Color color)
        {
            var child = new GameObject("Box");
            child.transform.SetParent(parent, false);
            Image image = child.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text Label(Transform parent, int size, TextAnchor align, Vector2 position, Vector2 area, Color color, Vector2? anchor = null) =>
            Label(font, parent, size, align, position, area, color, anchor);

        public static Text Label(Font font, Transform parent, int size, TextAnchor align, Vector2 position, Vector2 area, Color color, Vector2? anchor = null)
        {
            var child = new GameObject("Text");
            child.transform.SetParent(parent, false);
            Text text = child.AddComponent<Text>();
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
