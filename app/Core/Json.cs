using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Relucent
{
    public sealed class Json
    {
        const int MaxDepth = 64;

        readonly string text;
        int position;

        Json(string text)
        {
            this.text = text;
        }

        public static object Parse(string text)
        {
            var parser = new Json(text ?? "");
            object value = parser.ReadValue(0);
            parser.SkipWhiteSpace();
            if (parser.position != parser.text.Length) throw parser.SyntaxError();
            return value;
        }

        public static object Get(object data, params string[] path)
        {
            foreach (string key in path)
            {
                var map = data as Dictionary<string, object>;
                if (map == null || !map.TryGetValue(key, out data)) return null;
            }
            return data;
        }

        public static string GetString(object data, params string[] path)
        {
            return Convert.ToString(Get(data, path), CultureInfo.InvariantCulture) ?? "";
        }

        public static long GetLong(object data, params string[] path)
        {
            object value = Get(data, path);
            if (value is long) return (long)value;
            if (value is double) return (long)(double)value;
            long parsed;
            return long.TryParse(value as string, out parsed) ? parsed : 0;
        }

        public static bool GetBool(object data, params string[] path)
        {
            object value = Get(data, path);
            return value is bool && (bool)value;
        }

        public static List<object> GetList(object data, params string[] path)
        {
            return Get(data, path) as List<object> ?? new List<object>();
        }

        public static string Serialize(object value)
        {
            var output = new StringBuilder();
            Write(output, value);
            return output.ToString();
        }

        static void Write(StringBuilder output, object value)
        {
            if (value == null) output.Append("null");
            else if (value is bool) output.Append((bool)value ? "true" : "false");
            else if (value is string) WriteString(output, (string)value);
            else if (value is DateTime) WriteString(output, ((DateTime)value).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            else if (value is IDictionary) WriteObject(output, (IDictionary)value);
            else if (value is IEnumerable) WriteArray(output, (IEnumerable)value);
            else output.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        static void WriteObject(StringBuilder output, IDictionary map)
        {
            output.Append('{');
            bool first = true;
            foreach (DictionaryEntry pair in map)
            {
                if (!first) output.Append(',');
                first = false;
                WriteString(output, (string)pair.Key);
                output.Append(':');
                Write(output, pair.Value);
            }
            output.Append('}');
        }

        static void WriteArray(StringBuilder output, IEnumerable items)
        {
            output.Append('[');
            bool first = true;
            foreach (object item in items)
            {
                if (!first) output.Append(',');
                first = false;
                Write(output, item);
            }
            output.Append(']');
        }

        static void WriteString(StringBuilder output, string value)
        {
            output.Append('"');
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') output.Append('\\').Append(c);
                else if (c < ' ') output.Append("\\u").Append(((int)c).ToString("x4"));
                else output.Append(c);
            }
            output.Append('"');
        }

        object ReadValue(int depth)
        {
            SkipWhiteSpace();
            if (depth > MaxDepth || position >= text.Length) throw SyntaxError();
            switch (text[position])
            {
                case '{': return ReadObject(depth);
                case '[': return ReadArray(depth);
                case '"': return ReadString();
                case 't': return ReadLiteral("true", true);
                case 'f': return ReadLiteral("false", false);
                case 'n': return ReadLiteral("null", null);
                default: return ReadNumber();
            }
        }

        Dictionary<string, object> ReadObject(int depth)
        {
            var map = new Dictionary<string, object>();
            position++;
            if (TryRead('}')) return map;
            do
            {
                SkipWhiteSpace();
                string key = ReadString();
                Expect(':');
                map[key] = ReadValue(depth + 1);
            }
            while (TryRead(','));
            Expect('}');
            return map;
        }

        List<object> ReadArray(int depth)
        {
            var list = new List<object>();
            position++;
            if (TryRead(']')) return list;
            do
            {
                list.Add(ReadValue(depth + 1));
            }
            while (TryRead(','));
            Expect(']');
            return list;
        }

        string ReadString()
        {
            if (position >= text.Length || text[position] != '"') throw SyntaxError();
            var value = new StringBuilder();
            for (position++; position < text.Length; position++)
            {
                char c = text[position];
                if (c == '"')
                {
                    position++;
                    return value.ToString();
                }
                if (c != '\\')
                {
                    value.Append(c);
                    continue;
                }
                position++;
                if (position < text.Length) value.Append(ReadEscape());
            }
            throw SyntaxError();
        }

        char ReadEscape()
        {
            switch (text[position])
            {
                case 'n': return '\n';
                case 'r': return '\r';
                case 't': return '\t';
                case 'b': return '\b';
                case 'f': return '\f';
                case 'u':
                    int code;
                    if (position + 4 >= text.Length) throw SyntaxError();
                    if (!int.TryParse(text.Substring(position + 1, 4), NumberStyles.HexNumber, null, out code)) throw SyntaxError();
                    position += 4;
                    return (char)code;
                default: return text[position];
            }
        }

        object ReadNumber()
        {
            int start = position;
            while (position < text.Length && "+-.eE0123456789".IndexOf(text[position]) >= 0) position++;
            string number = text.Substring(start, position - start);
            long integer;
            if (long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out integer)) return integer;
            double real;
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out real)) return real;
            throw SyntaxError();
        }

        object ReadLiteral(string literal, object value)
        {
            if (string.CompareOrdinal(text, position, literal, 0, literal.Length) != 0) throw SyntaxError();
            position += literal.Length;
            return value;
        }

        bool TryRead(char expected)
        {
            SkipWhiteSpace();
            if (position >= text.Length || text[position] != expected) return false;
            position++;
            return true;
        }

        void Expect(char expected)
        {
            if (!TryRead(expected)) throw SyntaxError();
        }

        void SkipWhiteSpace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }

        FormatException SyntaxError()
        {
            return new FormatException("Not valid JSON at position " + position);
        }
    }
}
