using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>Один элемент интерфейса, который рисует сетку редактора прямоугольниками за один вызов отрисовки.</summary>
    public sealed class Timeline : MaskableGraphic
    {
        private Action<VertexHelper> draw;

        public static Timeline Create(Transform parent, Action<VertexHelper> draw)
        {
            var child = new GameObject("Timeline");
            child.transform.SetParent(parent, false);
            child.AddComponent<CanvasRenderer>();
            Timeline timeline = child.AddComponent<Timeline>();
            timeline.raycastTarget = false;
            timeline.draw = draw;
            ScreenView.Place(timeline.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1280, 720));
            return timeline;
        }

        protected override void OnPopulateMesh(VertexHelper vh) { vh.Clear(); draw?.Invoke(vh); }

        public static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 color)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), color, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0), color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }

    /// <summary>Кнопки редакторов: по пять в ряд, наведение подсвечивает, щелчок выполняет.</summary>
    public sealed class ButtonRow
    {
        private readonly List<(Image Back, Text Text, Func<string> Label, Action Run)> buttons = new List<(Image, Text, Func<string>, Action)>();

        public ButtonRow(Font font, Transform parent, float top, IReadOnlyList<(Func<string> Label, Action Run)> actions)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                Image box = ScreenView.Panel(parent, new Color(1, 1, 1, 0.07f));
                ScreenView.Place(box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-490 + (i % 5) * 245, top - (i / 5) * 46), new Vector2(236, 38));
                Text text = ScreenView.Label(font, box.transform, 17, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(230, 34), ScreenView.Ink);
                buttons.Add((box, text, actions[i].Label, actions[i].Run));
            }
        }

        public void Refresh() { foreach (var b in buttons) b.Text.text = b.Label(); }

        /// <summary>Возвращает true, если щелчок пришёлся на кнопку.</summary>
        public bool Tick(Vector2 pointer, bool click)
        {
            foreach (var b in buttons)
            {
                bool over = b.Back.rectTransform.rect.Contains(pointer - b.Back.rectTransform.anchoredPosition);
                b.Back.color = new Color(1, 1, 1, over ? 0.18f : 0.07f);
                if (over && click) { b.Run(); return true; }
            }
            return false;
        }
    }
}
