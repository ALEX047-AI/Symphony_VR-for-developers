using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SymphonyVR.Core
{
    public sealed class JsonFormatException : Exception
    {
        public JsonFormatException(string message) : base(message) { }
    }

    /// <summary>
    /// Минимальный JSON без рефлексии: одинаково работает в .NET, Mono и IL2CPP
    /// и не требует внешних пакетов. Значение — null, bool, double, string, List или Dictionary.
    /// </summary>
    public static class Json
    {
        private const int MaxDepth = 64;

        public static object Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            int pos = 0;
            if (text.Length > 0 && text[0] == '\uFEFF') pos = 1;
            object value = ReadValue(text, ref pos, 0);
            SkipSpace(text, ref pos);
            if (pos != text.Length) throw Error(pos, "лишние данные после документа");
            return value;
        }

        public static string Write(object value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        private static JsonFormatException Error(int pos, string message) =>
            new JsonFormatException("JSON, позиция " + pos + ": " + message);

        private static void SkipSpace(string s, ref int p)
        {
            while (p < s.Length && (s[p] == ' ' || s[p] == '\n' || s[p] == '\r' || s[p] == '\t')) p++;
        }

        private static object ReadValue(string s, ref int p, int depth)
        {
            if (depth > MaxDepth) throw Error(p, "слишком большая вложенность");
            SkipSpace(s, ref p);
            if (p >= s.Length) throw Error(p, "неожиданный конец");
            switch (s[p])
            {
                case '{': return ReadObject(s, ref p, depth);
                case '[': return ReadArray(s, ref p, depth);
                case '"': return ReadString(s, ref p);
                case 't': Expect(s, ref p, "true"); return true;
                case 'f': Expect(s, ref p, "false"); return false;
                case 'n': Expect(s, ref p, "null"); return null;
                default: return ReadNumber(s, ref p);
            }
        }

        private static void Expect(string s, ref int p, string word)
        {
            if (string.CompareOrdinal(s, p, word, 0, word.Length) != 0) throw Error(p, "ожидалось " + word);
            p += word.Length;
        }

        private static Dictionary<string, object> ReadObject(string s, ref int p, int depth)
        {
            var result = new Dictionary<string, object>();
            p++;
            SkipSpace(s, ref p);
            if (p < s.Length && s[p] == '}') { p++; return result; }
            while (true)
            {
                SkipSpace(s, ref p);
                if (p >= s.Length || s[p] != '"') throw Error(p, "ожидалось имя поля");
                string key = ReadString(s, ref p);
                SkipSpace(s, ref p);
                if (p >= s.Length || s[p] != ':') throw Error(p, "ожидалось ':'");
                p++;
                if (result.ContainsKey(key)) throw Error(p, "повтор поля " + key);
                result[key] = ReadValue(s, ref p, depth + 1);
                SkipSpace(s, ref p);
                if (p < s.Length && s[p] == ',') { p++; continue; }
                if (p < s.Length && s[p] == '}') { p++; return result; }
                throw Error(p, "ожидалось ',' или '}'");
            }
        }

        private static List<object> ReadArray(string s, ref int p, int depth)
        {
            var result = new List<object>();
            p++;
            SkipSpace(s, ref p);
            if (p < s.Length && s[p] == ']') { p++; return result; }
            while (true)
            {
                result.Add(ReadValue(s, ref p, depth + 1));
                SkipSpace(s, ref p);
                if (p < s.Length && s[p] == ',') { p++; continue; }
                if (p < s.Length && s[p] == ']') { p++; return result; }
                throw Error(p, "ожидалось ',' или ']'");
            }
        }

        private static string ReadString(string s, ref int p)
        {
            var sb = new StringBuilder();
            p++;
            while (p < s.Length)
            {
                char c = s[p++];
                if (c == '"') return sb.ToString();
                if (c < ' ') throw Error(p, "управляющий символ в строке");
                if (c != '\\') { sb.Append(c); continue; }
                if (p >= s.Length) break;
                c = s[p++];
                switch (c)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case '"': case '\\': case '/': sb.Append(c); break;
                    case 'u':
                        if (p + 4 > s.Length || !ushort.TryParse(s.Substring(p, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture, out ushort code)) throw Error(p, "неверный \\u");
                        sb.Append((char)code);
                        p += 4;
                        break;
                    default: throw Error(p, "неверная escape-последовательность");
                }
            }
            throw Error(p, "строка не закрыта");
        }

        private static object ReadNumber(string s, ref int p)
        {
            int start = p;
            while (p < s.Length && "+-0123456789.eE".IndexOf(s[p]) >= 0) p++;
            if (start == p || !double.TryParse(s.Substring(start, p - start), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value))
                throw Error(start, "неверное значение");
            return value;
        }

        private static void WriteValue(StringBuilder sb, object value, int indent)
        {
            switch (value)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s: WriteString(sb, s); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d)) throw new ArgumentException("Число должно быть конечным.");
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case Dictionary<string, object> map:
                    WriteList(sb, '{', '}', map, indent, (pair) =>
                    {
                        WriteString(sb, pair.Key);
                        sb.Append(": ");
                        WriteValue(sb, pair.Value, indent + 1);
                    });
                    break;
                case List<object> list:
                    WriteList(sb, '[', ']', list, indent, item => WriteValue(sb, item, indent + 1));
                    break;
                default: throw new ArgumentException("Неподдерживаемый тип JSON: " + value.GetType().Name);
            }
        }

        private static void WriteList<T>(StringBuilder sb, char open, char close, IEnumerable<T> items, int indent, Action<T> write)
        {
            sb.Append(open);
            bool any = false;
            foreach (T item in items)
            {
                sb.Append(any ? ",\n" : "\n").Append(' ', (indent + 1) * 2);
                write(item);
                any = true;
            }
            if (any) sb.Append('\n').Append(' ', indent * 2);
            sb.Append(close);
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c == '\r') sb.Append("\\r");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
        }

        // Чтение полей с понятной диагностикой.
        public static string Str(Dictionary<string, object> o, string key, string fallback = "")
        {
            if (!o.TryGetValue(key, out object v) || v == null) return fallback;
            return v as string ?? throw new JsonFormatException("Поле " + key + " должно быть строкой.");
        }

        public static double Num(Dictionary<string, object> o, string key, double fallback)
        {
            if (!o.TryGetValue(key, out object v) || v == null) return fallback;
            return v is double d ? d : throw new JsonFormatException("Поле " + key + " должно быть числом.");
        }

        public static int Int(Dictionary<string, object> o, string key, int fallback)
        {
            double d = Num(o, key, fallback);
            if (d != Math.Floor(d) || Math.Abs(d) > int.MaxValue)
                throw new JsonFormatException("Поле " + key + " должно быть целым числом.");
            return (int)d;
        }

        public static bool Bool(Dictionary<string, object> o, string key, bool fallback)
        {
            if (!o.TryGetValue(key, out object v) || v == null) return fallback;
            return v is bool b ? b : throw new JsonFormatException("Поле " + key + " должно быть логическим.");
        }

        public static List<object> Arr(Dictionary<string, object> o, string key)
        {
            if (!o.TryGetValue(key, out object v) || v == null) return new List<object>();
            return v as List<object> ?? throw new JsonFormatException("Поле " + key + " должно быть массивом.");
        }

        public static Dictionary<string, object> Obj(object value, string what) =>
            value as Dictionary<string, object> ?? throw new JsonFormatException(what + ": ожидался объект.");
    }
}
