using System.Collections.Generic;
using SymphonyVR.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SymphonyVR.Runtime
{
    /// <summary>Табло «Запись» в комнате звукозаписи.</summary>
    public sealed partial class StageView
    {
        private Material lampMaterial;
        private Text lampText;

        private void BuildRecordLamp(List<ModelPart> lamp)
        {
            lampText = null;
            if (lamp.Count == 0) return;
            if (lampMaterial == null) lampMaterial = new Material(look.Surface(Finish.Glow)) { name = "Record lamp" };
            CreateRenderer("Record lamp", Conversions.Combine(lamp, Vector3.zero, "Record lamp"), lampMaterial, venueRoot.transform);
            GameObject sign = Child("Record sign", venueRoot.transform);
            sign.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            sign.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;
            var area = (RectTransform)sign.transform;
            area.sizeDelta = new Vector2(400, 80);
            area.position = StageModel.RecordSign.ToUnity();
            area.localScale = Vector3.one * 0.0022f;
            lampText = ScreenView.Label(ScreenView.UiFont, sign.transform, 52, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(400, 80), Color.white);
            lampText.fontStyle = FontStyle.Bold;
            ShowRecording(false, "");
        }

        /// <summary>Зажигает табло: красное во время записи, тусклое в остальное время.</summary>
        public void ShowRecording(bool on, string label)
        {
            if (lampText == null) return;
            Color red = new Color(1, 0.16f, 0.1f);
            lampMaterial.SetColor("_EmissionColor", red * (on ? 2.6f + 0.5f * Mathf.Sin(Time.unscaledTime * 4) : 0.12f));
            lampText.text = label;
            lampText.color = on ? new Color(1, 0.55f, 0.48f) : new Color(0.42f, 0.24f, 0.22f);
        }
    }
}
