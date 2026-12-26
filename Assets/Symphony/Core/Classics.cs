using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>
    /// Известная музыка: темы классиков и народные песни, права на которые истекли. Аранжировки и партии
    /// ударных сделаны для игры. Мелодия записана текстом «нота/длина в долях», «-» — пауза, «|» — такт.
    /// </summary>
    public sealed partial class DemoSong
    {
        public static List<(double Length, int? Note)> ParseMelody(string text)
        {
            var result = new List<(double, int?)>();
            double length = 1;
            foreach (string token in text.Split(new[] { ' ', '|', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = token.Split('/');
                if (parts.Length > 1) length = double.Parse(parts[1], CultureInfo.InvariantCulture);
                result.Add((length, parts[0] == "-" ? (int?)null : ParseNote(parts[0])));
            }
            return result;
        }

        private static int ParseNote(string name)
        {
            int at = "C.D.EF.G.A.B".IndexOf(name[0]), i = 1;
            if (at < 0) throw new FormatException("Неизвестная нота " + name + ".");
            for (; name[i] == '#' || name[i] == 'b'; i++) at += name[i] == '#' ? 1 : -1;
            return at + 12 * (int.Parse(name.Substring(i), CultureInfo.InvariantCulture) + 1);
        }

        /// <summary>«Am F | C G»: такты разделены чертой, внутри такта аккорды делят его поровну.</summary>
        public static List<Chord> ParseChords(string text, int beatsPerBar)
        {
            var chords = new List<Chord>();
            string[] bars = text.Split('|');
            for (int bar = 0; bar < bars.Length; bar++)
            {
                string[] names = bars[bar].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                double length = (double)beatsPerBar / names.Length;
                for (int i = 0; i < names.Length; i++)
                {
                    bool minor = names[i].EndsWith("m");
                    int root = ParseNote((minor ? names[i].Substring(0, names[i].Length - 1) : names[i]) + "2");
                    chords.Add(new Chord(bar * beatsPerBar + i * length, length, root > 46 ? root - 12 : root, minor));
                }
            }
            return chords;
        }

        /// <param name="pickup">Затакт в долях: с него начинается мелодия.</param>
        /// <param name="grooves">Рисунок такта, сбивка на каждый четвёртый такт и при желании рисунок чётных проведений.</param>
        /// <param name="leads">Голоса мелодии по проведениям темы.</param>
        private static DemoSong Classic(string id, string title, string composer, string difficulty, double bpm, int beats, string genre, BackingStyle style, double pickup,
            string chordText, string melodyText, string[][] grooves, Timbre[] leads, double[] change = null)
        {
            List<Chord> theme = ParseChords(chordText, beats);
            List<(double Length, int? Note)> tune = ParseMelody(melodyText);
            int themeBars = chordText.Split('|').Length, bars = themeBars * leads.Length + 1;
            double length = themeBars * beats;
            if (Math.Abs(tune.Sum(n => n.Length) - length) > 1e-6) throw new FormatException(id + ": мелодия длится " + tune.Sum(n => n.Length) + " долей вместо " + length + ".");
            var chords = new List<Chord> { new Chord(0, beats, theme[0].Root, theme[0].Minor) };
            var melody = new List<MelodyNote>();
            for (int r = 0; r < leads.Length; r++)
            {
                double start = beats + r * length, beat = start - pickup;
                chords.AddRange(theme.Select(c => new Chord(start + c.Beat, c.Length, c.Root, c.Minor)));
                foreach ((double l, int? note) in tune)
                {
                    // Затакт следующего проведения в самом конце не нужен: там заключительный аккорд.
                    if (note != null && !(r == leads.Length - 1 && beat >= start + length - pickup - 1e-6)) melody.Add(new MelodyNote(beat, l * 0.96, note.Value, leads[r]));
                    beat += l;
                }
            }
            chords.Add(new Chord(bars * beats, beats, theme[0].Root, theme[0].Minor));
            var patterns = new string[bars][];
            for (int bar = 0; bar < bars; bar++)
            {
                int place = Math.Max(0, bar - 1), repeat = place / themeBars, inside = place % themeBars;
                bool fill = inside % 4 == 3;
                patterns[bar] = (string[])(fill ? grooves[1] : repeat % 2 == 1 && grooves.Length > 2 ? grooves[2] : grooves[0]).Clone();
                if (inside == 0) patterns[bar][4] = "X".PadRight(patterns[bar].Max(p => p.Length), '.');
            }
            return Build(id, title, composer, difficulty, bpm, beats, change, chords, 1, bars, patterns, genre, style, melody);
        }

        private static string[] P(params string[] rows) => rows.Concat(Enumerable.Repeat("", 7 - rows.Length)).ToArray();

        private static DemoSong[] Classics() => new[]
        {
            Classic("ode-to-joy", "Ода к радости", "Людвиг ван Бетховен", "easy", 116, 4, "classic", BackingStyle.Orchestra, 0,
                "D | A | D | D A | D | A | D | A D | A D | A D | A Bm | E A | D | A | D | A D",
                "F#4/1 F#4 G4 A4 | A4 G4 F#4 E4 | D4 D4 E4 F#4 | F#4/1.5 E4/.5 E4/2 | F#4/1 F#4 G4 A4 | A4 G4 F#4 E4 | D4 D4 E4 F#4 | E4/1.5 D4/.5 D4/2 |" +
                "E4/1 E4 F#4 D4 | E4 F#4/.5 G4 F#4/1 D4 | E4 F#4/.5 G4 F#4/1 E4 | D4 E4 A3/2 | F#4/1 F#4 G4 A4 | A4 G4 F#4 E4 | D4 D4 E4 F#4 | E4/1.5 D4/.5 D4/2",
                new[] { P("X.......x.......", "....x.......x...", "x...x...x...x..."), P("X.......x.......", "....x...........", "x...x...x.......", "............x...", "", "..............x."), P("X.......x.......", "....X.......X...", "", "", "", "", "x...x...x...x...") },
                new[] { Timbre.Flute, Timbre.Brass }),
            Classic("turkish-march", "Турецкий марш", "Вольфганг Амадей Моцарт", "normal", 116, 2, "classic", BackingStyle.Piano, 1,
                "Am | Am | Am | Am | Em | Em | B | Em | Am | Am | Am | Am | Em | Em | B | Em | C | G | C | G | Am | E | Am | E | Am | Am | Am | F | Am E | Am Dm | Am E | Am",
                "B4/.25 A4 G#4 A4 | C5/1 D5/.25 C5 B4 C5 | E5/1 F5/.25 E5 D#5 E5 | B5 A5 G#5 A5 B5 A5 G#5 A5 | C6/1 A5/.5 C6 | B5 A5 G5 A5 | B5 A5 G5 A5 | B5 A5 G5 F#5 | E5/1 " +
                "B4/.25 A4 G#4 A4 | C5/1 D5/.25 C5 B4 C5 | E5/1 F5/.25 E5 D#5 E5 | B5 A5 G#5 A5 B5 A5 G#5 A5 | C6/1 A5/.5 C6 | B5 A5 G5 A5 | B5 A5 G5 A5 | B5 A5 G5 F#5 | E5/1" +
                " E5/.5 F5 | G5 G5 A5/.25 G5 F5 E5 | D5/1 E5/.5 F5 | G5 G5 A5/.25 G5 F5 E5 | D5/1 C5/.5 D5 | E5 E5 F5/.25 E5 D5 C5 | B4/1 C5/.5 D5 | E5 E5 F5/.25 E5 D5 C5 | B4/1" +
                " B4/.25 A4 G#4 A4 | C5/1 D5/.25 C5 B4 C5 | E5/1 F5/.25 E5 D#5 E5 | B5 A5 G#5 A5 B5 A5 G#5 A5 | C6/1 A5/.5 B5 | C6 B5 A5 G#5 | A5 E5 F5 D5 | C5/1 B4/.75 A4/.125 B4 | A4/1",
                new[] { P("X...x...", "..x...x.", "x.x.x.x."), P("X...x...", "..x.....", "x.x.....", "....x.x."), P("X...x...", "..X...x.", "", "", "", "", "x.x.x.x.") },
                new[] { Timbre.Piano, Timbre.Piano }),
            Classic("mountain-king", "В пещере горного короля", "Эдвард Григ", "hard", 112, 4, "classic", BackingStyle.Rock, 0,
                "Bm | Bm | Bm | D | Bm | Bm | Bm | D | F# | F# | F# | F# | Bm | Bm | Bm | D",
                "B3/.5 C#4 D4 E4 F#4 D4 F#4/1 | F4/.5 C#4 F4/1 E4/.5 C4 E4/1 | B3/.5 C#4 D4 E4 F#4 D4 F#4 B4 | A4 F#4 D4 F#4 A4/2 |" +
                "B3/.5 C#4 D4 E4 F#4 D4 F#4/1 | F4/.5 C#4 F4/1 E4/.5 C4 E4/1 | B3/.5 C#4 D4 E4 F#4 D4 F#4 B4 | A4 F#4 D4 F#4 A4/2 |" +
                "F#4/.5 G#4 A#4 B4 C#5 A#4 C#5/1 | D5/.5 A#4 D5/1 C#5/.5 A#4 C#5/1 | F#4/.5 G#4 A#4 B4 C#5 A#4 C#5/1 | D5/.5 A#4 D5/1 C#5/2 |" +
                "B4/.5 C#5 D5 E5 F#5 D5 F#5/1 | F5/.5 C#5 F5/1 E5/.5 C5 E5/1 | B4/.5 C#5 D5 E5 F#5 D5 F#5 B5 | A5 F#5 D5 F#5 A5/2",
                new[] { P("X...x...X...x...", "....x.......x...", "x...x...x...x..."), P("X...x...X.......", "....x...........", "x...x...x.......", "..........x.x...", "", "..............X."), P("X.x.x.x.X.x.x.x.", "....X.......X...", "", "", "", "", "x...x...x...x...") },
                new[] { Timbre.Steel, Timbre.Lead }, new double[] { 9, 124, 17, 140, 25, 160 }),
            Classic("swan-lake", "Лебединое озеро", "Пётр Чайковский", "easy", 88, 4, "classic", BackingStyle.Orchestra, 0,
                "Am | Am C | Am F | Am E | Am | Am C | Am F | Am",
                "E5/2 A4/.5 B4 C5 D5 | E5/1.5 C5/.5 E5/1.5 C5/.5 | E5/1.5 A4/.5 C5 A4 F4 C5 | A4/2.5 D5/.5 C5 B4 | E5/2 A4/.5 B4 C5 D5 | E5/1.5 C5/.5 E5/1.5 C5/.5 | E5/1.5 A4/.5 C5 A4 F4 C5 | A4/4",
                new[] { P("X.......x.......", "", "", "....x.......x...", "", "............x..."), P("X.......x.......", "....x...........", "", "........x...x...", "", "..........x...x."), P("X.......x.......", "....x.......x...", "", "", "", "", "x...x...x...x...") },
                new[] { Timbre.Flute, Timbre.Strings, Timbre.Brass }),
            Classic("fur-elise", "К Элизе", "Людвиг ван Бетховен", "easy", 138, 3, "classic", BackingStyle.Piano, 1,
                "Am | Am | E | Am | Am | Am | E | Am | C | G | Am | E | Am | Am | E | Am | Am | Am | E | Am",
                "E5/.5 D#5 | E5 D#5 E5 B4 D5 C5 | A4/1 -/.5 C4 E4 A4 | B4/1 -/.5 E4 G#4 B4 | C5/1 -/.5 E4 E5 D#5 | E5 D#5 E5 B4 D5 C5 | A4/1 -/.5 C4 E4 A4 | B4/1 -/.5 E4 C5 B4 | A4/1 -/.5 B4 C5 D5 |" +
                "E5/1.5 G4/.5 F5 E5 | D5/1.5 F4/.5 E5 D5 | C5/1.5 E4/.5 D5 C5 | B4/1 -/.5 E4 E5 D#5 |" +
                "E5 D#5 E5 B4 D5 C5 | A4/1 -/.5 C4 E4 A4 | B4/1 -/.5 E4 G#4 B4 | C5/1 -/.5 E4 E5 D#5 | E5 D#5 E5 B4 D5 C5 | A4/1 -/.5 C4 E4 A4 | B4/1 -/.5 E4 C5 B4 | A4/2",
                new[] { P("X.....", "", "..x.x."), P("X.....", "..x...", "", "....x."), P("X.....", "..x.x.", "", "", "", "", "x.x.x.") },
                new[] { Timbre.Piano, Timbre.Bell }),
            Classic("canon", "Канон ре мажор", "Иоганн Пахельбель", "normal", 104, 4, "classic", BackingStyle.Rock, 0,
                "D A | Bm F#m | G D | G A | D A | Bm F#m | G D | G A | D A | Bm F#m | G D | G A",
                "F#5/2 E5 | D5 C#5 | B4 A4 | B4 C#5 | D5/1 F#5 A5 G5 | F#5 D5 F#5 E5 | D5 B4 D5 A5 | G5 B5 A5 G5 |" +
                "A5/.5 F#5/.25 G5 A5/.5 F#5/.25 G5 A5 A4 B4 C#5 D5 E5 F#5 G5 | F#5/.5 D5/.25 E5 F#5/.5 F#4/.25 G4 A4 B4 A4 G4 A4 F#4 G4 A4 | G4/.5 B4/.25 A4 G4/.5 F#4/.25 E4 F#4 E4 D4 E4 F#4 G4 A4 B4 | G4/.5 B4/.25 A4 B4/.5 C#5/.25 D5 A4 B4 C#5 D5 E5 F#5 G5 A5",
                new[] { P("X.....x.X.......", "....X.......X...", "x.x.x.x.x.x.x.x."), P("X.....x.X.......", "....X...........", "x.x.x.x.........", "........x.x.....", "", "............X.x."), P("X.....x.X.x.....", "....X.......X...", "", "", "", "", "x.x.x.x.x.x.x.x.") },
                new[] { Timbre.Strings, Timbre.Lead }),
            Classic("can-can", "Канкан", "Жак Оффенбах", "hard", 152, 2, "classic", BackingStyle.Folk, 0,
                "C | G | C | C | G | G | C | G | C | G | C | C | G | G | C G | C",
                "C5/2 | D5/.5 F5 E5 D5 | G5/1 G5 | G5/.5 A5 E5 F5 | D5/1 D5 | D5/.5 F5 E5 D5 | C5 C6 B5 A5 | G5 F5 E5 D5 | C5/2 | D5/.5 F5 E5 D5 | G5/1 G5 | G5/.5 A5 E5 F5 | D5/1 D5 | D5/.5 F5 E5 D5 | C5 G5 D5 E5 | C5/2",
                new[] { P("X...x...", "..x...x.", "x.x.x.x."), P("X...x...", "..x.x.xx", "x.x....."), P("X...x...", "..X...X.", "", "", "", "", "x.x.x.x.") },
                new[] { Timbre.Accordion, Timbre.Flute, Timbre.Brass, Timbre.Accordion }),
            Classic("spring", "Весна", "Антонио Вивальди", "normal", 112, 4, "classic", BackingStyle.Orchestra, 0.5,
                "E | E | A B | E | E | A B | E | A E | A B | E | A E | A B",
                "E5/.5 | G#5 G#5 G#5 F#5/.25 E5 B5/1.5 B5/.25 A5 | G#5/.5 G#5 G#5 F#5/.25 E5 B5/1.5 B5/.25 A5 | G#5/.5 A5/.25 B5 A5/.5 G#5 F#5 D#5 B4 E5 |" +
                "G#5 G#5 G#5 F#5/.25 E5 B5/1.5 B5/.25 A5 | G#5/.5 G#5 G#5 F#5/.25 E5 B5/1.5 B5/.25 A5 | G#5/.5 A5/.25 B5 A5/.5 G#5 F#5/1.5 E5/.5 |" +
                "B5 A5/.25 G#5 A5/.5 B5 C#6 B5/1 E5/.5 | B5 A5/.25 G#5 A5/.5 B5 C#6 B5/1 E5/.5 | C#6 B5 A5 G#5 F#5/1.5 E5/.5 |" +
                "B5 A5/.25 G#5 A5/.5 B5 C#6 B5/1 E5/.5 | B5 A5/.25 G#5 A5/.5 B5 C#6 B5/1 E5/.5 | C#6 B5 A5 G#5 F#5/1.5",
                new[] { P("X.......x.......", "....x.......x.x.", "x.x.x.x.x.x.x.x."), P("X.......x.......", "....x...........", "x.x.x.x.........", "........x.x.....", "", "............x.x."), P("X.....x.x.......", "....X.......X...", "", "", "", "", "x.x.x.x.x.x.x.x.") },
                new[] { Timbre.Strings, Timbre.Flute }),
            Classic("korobeiniki", "Коробейники", "Русская народная песня", "normal", 136, 4, "folk", BackingStyle.Folk, 0,
                "E | Am | E | Am | Dm | C | E | Am",
                "E5/1 B4/.5 C5 D5/1 C5/.5 B4 | A4/1 A4/.5 C5 E5/1 D5/.5 C5 | B4/1.5 C5/.5 D5/1 E5 | C5 A4 A4/2 | -/.5 D5/1 F5/.5 A5/1 G5/.5 F5 | E5/1.5 C5/.5 E5/1 D5/.5 C5 | B4/1 B4/.5 C5 D5/1 E5 | C5 A4 A4/2",
                new[] { P("X...x...X...x...", "..x...x...x...x.", "x...x...x...x..."), P("X...x...X.......", "..x...x.........", "x...x...x.......", "..........x.x...", "", "..............x."), P("X...x...X...x...", "..X...X...X...X.", "", "", "", "", "x.x.x.x.x.x.x.x.") },
                new[] { Timbre.Steel, Timbre.Accordion, Timbre.Flute, Timbre.Accordion }, new double[] { 17, 148, 25, 160 }),
            Classic("kalinka", "Калинка", "Иван Ларионов", "normal", 104, 2, "folk", BackingStyle.Folk, 1,
                "A | A | A | Dm | A | A | A | Dm | F C | F | F C | F | Bb | G | C | C | F C | F | F C | F | Bb | G | C Gm | A | A | A | A | Dm | A | A | A | Dm",
                "A4/1 | G4 E4/.5 F4 | G4/1 E4/.5 F4 | G4/1 F4/.5 E4 | D4/1 A4/.5 A4 | G4/.75 F4/.25 E4/.5 F4 | G4/1 E4/.5 F4 | G4/1 F4/.5 E4 | D4/2 |" +
                "A4/.5 C5 Bb4 A4/.25 G4 | F4/1 C4 | A4/.5 C5 Bb4 A4/.25 G4 | F4/1 C4 | D4 D4/.5 E4 | G4 F4 E4 D4 | C4/1 C4 | C4 C5 |" +
                "A4/.5 C5 G4 A4 | F4/1 C4 | A4/.5 C5 G4 A4 | F4/1 C4 | D4 D4/.5 E4 | G4 F4 E4 D4 | C5/1 Bb4 | A4 A4 |" +
                "G4 E4/.5 F4 | G4/1 E4/.5 F4 | G4/1 F4/.5 E4 | D4/1 A4/.5 A4 | G4/.75 F4/.25 E4/.5 F4 | G4/1 E4/.5 F4 | G4/1 F4/.5 E4 | D4/1",
                new[] { P("X...x...", "..x...x.", "x...x..."), P("X...x...", "..x.....", "x.......", "....x...", "", "......x."), P("X...x...", "..X...X.", "", "", "", "", "x.x.x.x.") },
                new[] { Timbre.Accordion, Timbre.Steel }, new double[] { 9, 112, 25, 124, 33, 132, 57, 148 })
        };
    }
}
