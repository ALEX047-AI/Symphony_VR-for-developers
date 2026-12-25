namespace SymphonyVR.Core
{
    /// <summary>
    /// Подбирает размер картинки для слабой графики. Если заметная доля кадров длится дольше 19 мс,
    /// сцена рисуется мельче и растягивается, а интерфейс остаётся чётким. Когда уменьшение не помогает,
    /// значит, дело не в видеокарте: прежний размер возвращается и больше не меняется до <see cref="Reset"/>.
    /// </summary>
    public sealed class PictureScaler
    {
        public const double Smallest = 0.7, SlowFrame = 0.019;
        private const double Window = 1.5, Pause = 0.1, Share = 0.08, Step = 0.1, Help = 0.7;
        private double time, before;
        private int frames, slow;
        private bool settled;

        public double Scale { get; private set; } = 1;

        public void Reset() { Scale = 1; time = before = 0; frames = slow = 0; settled = false; }

        /// <summary>Возвращает true, если размер изменился.</summary>
        public bool Add(double frame)
        {
            if (settled || frame <= 0 || frame > Pause) return false; // загрузка или свёрнутое окно
            time += frame;
            frames++;
            if (frame > SlowFrame) slow++;
            if (time < Window) return false;
            double share = (double)slow / frames, last = before;
            time = before = 0;
            frames = slow = 0;
            if (last > 0 && share > last * Help) { settled = true; return Set(Scale + Step); }
            if (share <= Share || Scale < Smallest + 1e-6) return false;
            before = share;
            return Set(Scale - Step);
        }

        private bool Set(double scale) { Scale = System.Math.Max(Smallest, System.Math.Min(1, scale)); return true; }
    }
}
