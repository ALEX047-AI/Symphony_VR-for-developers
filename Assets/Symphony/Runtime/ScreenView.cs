using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    public sealed class MenuItem
    {
        public Func<string> Label;
        public Action Run;
        public MenuItem(Func<string> label, Action run) { Label = label; Run = run; }
    }

    /// <summary>Единый интерфейс: экранный на Desktop и пространственный в шлеме.</summary>
    public sealed class ScreenView : MonoBehaviour
    {
        private static readonly Color Accent = new Color(0.25f, 0.75f, 1f), Ink = new Color(0.93f, 0.94f, 0.98f);
        private Text heading, body, score, judgement;
        private Image panel;
        private RectTransform content;
        private readonly List<Text> rows = new List<Text>();
        private List<MenuItem> items = new List<MenuItem>();
        private int selected;
        private float judgementUntil;
        private Font font;

        public void Build(bool worldSpace, Camera view)
        {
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
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 720);
                scaler.matchWidthOrHeight = 1;
            }
            var panelObject = new GameObject("Panel");
            panelObject.transform.SetParent(transform, false);
            panel = panelObject.AddComponent<Image>();
            panel.color = new Color(0.035f, 0.04f, 0.075f, 0.88f);
            content = panel.rectTransform;
            Place(content, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 640));
            heading = Label(content, 44, TextAnchor.UpperCenter, new Vector2(0, 275), new Vector2(800, 60), Accent);
            body = Label(content, 23, TextAnchor.UpperLeft, new Vector2(0, 90), new Vector2(780, 290), Ink);
            score = Label(transform, 30, TextAnchor.UpperRight, new Vector2(400, 230), new Vector2(420, 200), Ink);
            judgement = Label(transform, 40, TextAnchor.MiddleCenter, new Vector2(0, 130), new Vector2(700, 60), Accent);
            score.text = judgement.text = "";
        }

        public void ShowMenu(string title, string text, List<MenuItem> menu)
        {
            panel.gameObject.SetActive(true);
            heading.text = title;
            body.text = text;
            bool sameScreen = menu.Count == items.Count;
            items = menu;
            if (!sameScreen || selected >= items.Count) selected = 0;
            // Меню начинается под текстом: число строк известно, перекрытия не возникает.
            int lines = text.Length == 0 ? 0 : text.Split('\n').Length;
            float top = 215 - lines * 28 - (lines > 0 ? 20 : 0);
            body.rectTransform.anchoredPosition = new Vector2(0, 215 - 145);
            float step = Mathf.Min(44, (top + 300) / Mathf.Max(1, items.Count));
            while (rows.Count < items.Count) rows.Add(Label(content, 26, TextAnchor.MiddleLeft, Vector2.zero, new Vector2(780, 40), Ink));
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].gameObject.SetActive(i < items.Count);
                rows[i].rectTransform.anchoredPosition = new Vector2(0, top - step * (i + 0.5f));
                rows[i].fontSize = step < 36 ? 21 : 26;
            }
            Redraw();
        }

        public void HideMenu()
        {
            panel.gameObject.SetActive(false);
            items = new List<MenuItem>();
            selected = 0;
        }

        public void Navigate(int step, bool confirm)
        {
            if (items.Count == 0) return;
            if (step != 0)
            {
                selected = (selected + step + items.Count) % items.Count;
                Redraw();
            }
            if (confirm) items[selected].Run();
        }

        private void Redraw()
        {
            for (int i = 0; i < items.Count; i++)
            {
                rows[i].text = (i == selected ? "▶  " : "     ") + items[i].Label();
                rows[i].color = i == selected ? Accent : Ink;
            }
        }

        public void ShowScore(string text) { if (score.text != text) score.text = text; }

        public void ShowJudgement(string text, Color color)
        {
            judgement.text = text;
            judgement.color = color;
            judgementUntil = Time.unscaledTime + 0.45f;
        }

        private void Update()
        {
            if (judgement.text.Length > 0 && Time.unscaledTime > judgementUntil) judgement.text = "";
        }

        private Text Label(Transform parent, int size, TextAnchor anchor, Vector2 position, Vector2 area, Color color)
        {
            var child = new GameObject("Text");
            child.transform.SetParent(parent, false);
            Text text = child.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Place(text.rectTransform, new Vector2(0.5f, 0.5f), position, area);
            return text;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
