namespace SymphonyVR.Core
{
    /// <summary>
    /// Подбирает размер картинки для слабой графики. Если заметная доля кадров длится дольше 19 мс,
    /// сцена рисуется мельче и растягивается, а интерфейс остаётся чётким. Размер только уменьшается,
    /// поэтому картинка не дёргается туда и обратно. Новый отсчёт начинает <see cref="Reset"/>.
    /// </summary>
    public sealed class PictureScaler
    {
        public const double Smallest = 0.6, SlowFrame = 0.019;
        private const double Window = 1.5, Pause = 0.1, Share = 0.05, Step = 0.1;
        private double time;
        private int frames, slow;

        public double Scale { get; private set; } = 1;

        public void Reset() { Scale = 1; time = 0; frames = slow = 0; }

        /// <summary>Возвращает true, если размер изменился.</summary>
        public bool Add(double frame)
        {
            if (frame <= 0 || frame > Pause) return false; // загрузка или свёрнутое окно
            time += frame;
            frames++;
            if (frame > SlowFrame) slow++;
            if (time < Window) return false;
            bool shrink = slow > frames * Share && Scale > Smallest + 1e-6;
            time = 0;
            frames = slow = 0;
            if (shrink) Scale = System.Math.Max(Smallest, Scale - Step);
            return shrink;
        }
    }
}
