using System.Collections.Generic;

namespace SymphonyVR.Core
{
    /// <summary>Строки интерфейса из плоского JSON. Отсутствующий ключ виден на экране, а не скрывается.</summary>
    public sealed class Localizer
    {
        private readonly Dictionary<string, object> strings;
        public Localizer(string json) { strings = Json.Obj(Json.Parse(json), "Локализация"); }
        public IEnumerable<string> Keys => strings.Keys;
        public bool Has(string key) => strings.ContainsKey(key);
        public string this[string key] => strings.TryGetValue(key, out object v) && v is string s ? s : "[" + key + "]";
        public string Format(string key, params object[] args) => string.Format(System.Globalization.CultureInfo.InvariantCulture, this[key], args);
    }
}
