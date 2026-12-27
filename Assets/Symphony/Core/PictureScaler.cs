namespace SymphonyVR.Core
{
    /// <summary>
    /// Подбирает размер картинки для слабой графики. Если заметная доля кадров длится дольше 19 мс,
    /// сцена рисуется мельче и растягивается, а интерфейс остаётся чётким. Когда уменьшение не помогает,
    /// значит, дело не в видеокарте: прежний размер возвращается и больше не меняется до <see cref="Reset"/>.
    /// Если запас есть, сцена в меню рисуется крупнее экрана: края становятся ровнее. Неудачная проба не повторяется.
    /// </summary>
    public sealed class PictureScaler
    {
        public const double Smallest = 0.7, Largest = 1.5, SlowFrame = 0.019;
        private const double Window = 1.5, Pause = 0.1, Share = 0.08, Step = 0.1, Help = 0.7, Sharper = 0.25, Free = 0.01, Again = 20;
        private double time, before, best = 1;
        private int frames, slow;
        private double waited;
        private bool settled, trying, tried;

        public double Scale { get; private set; } = 1;

        /// <summary>Начинает наблюдение заново. Найденный запас или его отсутствие помнится.</summary>
        public void Reset() { if (trying) { trying = false; tried = true; } Scale = best; time = before = 0; frames = slow = 0; waited = 0; settled = false; }

        /// <summary>Возвращает true, если размер изменился.</summary>
        /// <param name="roomy">Можно пробовать крупнее: идёт меню, а не игра.</param>
        public bool Add(double frame, bool roomy = false)
        {
            if (frame <= 0 || frame > Pause) return false; // загрузка или свёрнутое окно
            if (settled)
            {
                // Компьютер мог быть занят другой программой: через некоторое время наблюдение начинается снова.
                waited += frame;
                if (waited < Again) return false;
                settled = false;
                time = before = waited = 0;
                frames = slow = 0;
            }
            time += frame;
            frames++;
            if (frame > SlowFrame) slow++;
            if (time < Window) return false;
            double share = (double)slow / frames, last = before;
            time = before = 0;
            frames = slow = 0;
            if (trying)
            {
                trying = false;
                if (share > Share / 2) { tried = true; return Set(best); }
                best = Scale;
                return false;
            }
            if (last > 0 && share > last * Help) { settled = true; best = System.Math.Min(1, best); return Set(System.Math.Min(1, Scale + Step)); }
            if (roomy && !tried && share <= Free && Scale >= best && Scale < Largest) { trying = true; return Set(Scale + Sharper); }
            if (share <= Share || Scale < Smallest + 1e-6) return false;
            before = share;
            if (Scale > 1) { best = System.Math.Max(1, Scale - Step); tried = true; }
            return Set(Scale - Step);
        }

        private bool Set(double scale) { Scale = System.Math.Max(Smallest, System.Math.Min(Largest, System.Math.Round(scale, 2))); return true; }
    }
}
