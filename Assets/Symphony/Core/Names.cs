using System.Collections.Generic;
using System.Linq;

namespace SymphonyVR.Core
{
    /// <summary>Названия и авторы композиций игры на двух языках. Рекорды, турне и сеть опираются на id, поэтому от языка не зависят.</summary>
    public static class Names
    {
        private static readonly Dictionary<string, (string Title, string Artist)> english = new Dictionary<string, (string, string)>
        {
            ["first-step"] = ("First Step", ""), ["neon-avenue"] = ("Neon Avenue", ""), ["north-wind"] = ("North Wind", ""), ["granite-reef"] = ("Granite Reef", ""),
            ["midnight-swing"] = ("Midnight Swing", ""), ["hall-at-dawn"] = ("Dawn over the Hall", ""), ["salty-breeze"] = ("Salty Breeze", ""),
            ["subway-line"] = ("The Last Carriage", ""), ["rain-window"] = ("Rain on the Window", ""), ["no-brakes"] = ("No Brakes", ""),
            ["ode-to-joy"] = ("Ode to Joy", "Ludwig van Beethoven"), ["turkish-march"] = ("Turkish March", "Wolfgang Amadeus Mozart"),
            ["mountain-king"] = ("In the Hall of the Mountain King", "Edvard Grieg"), ["swan-lake"] = ("Swan Lake", "Pyotr Tchaikovsky"),
            ["fur-elise"] = ("Für Elise", "Ludwig van Beethoven"), ["canon"] = ("Canon in D", "Johann Pachelbel"), ["can-can"] = ("Can-Can", "Jacques Offenbach"),
            ["spring"] = ("Spring", "Antonio Vivaldi"), ["korobeiniki"] = ("Korobeiniki", "Russian folk song"), ["kalinka"] = ("Kalinka", "Ivan Larionov")
        };
        private static readonly Dictionary<string, (string Title, string Artist)> russian = DemoSong.CreateAll().ToDictionary(s => s.Map.TrackId, s => (s.Map.Title, s.Map.Artist));

        private static readonly string[] first = { "Дальний", "Стеклянный", "Тихий", "Полярный", "Медный", "Быстрый", "Лунный", "Янтарный", "Последний", "Воздушный", "Северный", "Синий" };
        private static readonly string[] second = { "экспресс", "маяк", "квартал", "сигнал", "прилив", "мост", "горизонт", "двор", "рассвет", "берег", "вокзал", "ветер" };
        private static readonly string[] firstEnglish = { "Distant", "Glass", "Quiet", "Polar", "Copper", "Swift", "Moonlit", "Amber", "Last", "Airy", "Northern", "Blue" };
        private static readonly string[] secondEnglish = { "Express", "Lighthouse", "Quarter", "Signal", "Tide", "Bridge", "Horizon", "Courtyard", "Dawn", "Shore", "Station", "Wind" };

        /// <summary>Язык названий, которые придумывает «Композитор».</summary>
        public static bool English { get; set; }

        /// <summary>Ставит карте название на нужном языке. Чужие карты не меняются.</summary>
        public static void Apply(Beatmap map, string songId, bool toEnglish)
        {
            if (!russian.TryGetValue(songId, out (string Title, string Artist) name)) return;
            if (toEnglish && english.TryGetValue(songId, out (string Title, string Artist) other)) name = (other.Title, other.Artist.Length > 0 ? other.Artist : name.Artist);
            (map.Title, map.Artist) = name;
        }

        internal static string Compose(SeededRandom random)
        {
            int a = (int)(random.Next() * first.Length), b = (int)(random.Next() * second.Length);
            return English ? firstEnglish[a] + " " + secondEnglish[b] : first[a] + " " + second[b];
        }
    }
}
