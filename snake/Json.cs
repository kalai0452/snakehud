// Small JSON reader: objects -> Dictionary<string,object>, arrays -> List<object>, numbers -> double.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SnakeHud
{
    static class Json
    {
        public static object Parse(string text)
        {
            int i = 0;
            if (text.Length > 0 && text[0] == '\uFEFF') i = 1;
            object v = Value(text, ref i);
            Space(text, ref i);
            if (i != text.Length) throw new FormatException("JSON: text after the end at " + i);
            return v;
        }

        public static string Write(object v)
        {
            StringBuilder b = new StringBuilder();
            Put(b, v, "");
            return b.Append("\r\n").ToString();
        }

        static void Put(StringBuilder b, object v, string indent)
        {
            Dictionary<string, object> d = v as Dictionary<string, object>;
            List<object> l = v as List<object>;
            if (d != null)
            {
                b.Append('{');
                string sep = "";
                foreach (KeyValuePair<string, object> p in d)
                {
                    b.Append(sep).Append("\r\n").Append(indent).Append("    ");
                    Put(b, p.Key, "");
                    b.Append(": ");
                    Put(b, p.Value, indent + "    ");
                    sep = ",";
                }
                b.Append("\r\n").Append(indent).Append('}');
            }
            else if (l != null)
            {
                b.Append('[');
                for (int i = 0; i < l.Count; i++) { if (i > 0) b.Append(", "); Put(b, l[i], indent); }
                b.Append(']');
            }
            else if (v == null) b.Append("null");
            else if (v is bool) b.Append((bool)v ? "true" : "false");
            else if (v is double) b.Append(((double)v).ToString("R", CultureInfo.InvariantCulture));
            else
            {
                b.Append('"');
                foreach (char c in (string)v)
                    if (c == '"' || c == '\\') b.Append('\\').Append(c);
                    else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4"));
                    else b.Append(c);
                b.Append('"');
            }
        }

        static void Space(string t, ref int i) { while (i < t.Length && char.IsWhiteSpace(t[i])) i++; }

        static char Peek(string t, ref int i)
        {
            Space(t, ref i);
            if (i >= t.Length) throw new FormatException("JSON: cut short");
            return t[i];
        }

        static object Value(string t, ref int i)
        {
            char c = Peek(t, ref i);
            if (c == '{')
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                i++;
                if (Peek(t, ref i) == '}') { i++; return d; }
                while (true)
                {
                    Space(t, ref i);
                    string key = Str(t, ref i);
                    if (Peek(t, ref i) != ':') throw new FormatException("JSON: ':' missing at " + i);
                    i++;
                    d[key] = Value(t, ref i);
                    char n = Peek(t, ref i); i++;
                    if (n == '}') return d;
                    if (n != ',') throw new FormatException("JSON: ',' missing at " + i);
                }
            }
            if (c == '[')
            {
                List<object> l = new List<object>();
                i++;
                if (Peek(t, ref i) == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(t, ref i));
                    char n = Peek(t, ref i); i++;
                    if (n == ']') return l;
                    if (n != ',') throw new FormatException("JSON: ',' missing at " + i);
                }
            }
            if (c == '"') return Str(t, ref i);
            if (string.CompareOrdinal(t, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(t, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(t, i, "null", 0, 4) == 0) { i += 4; return null; }
            int from = i;
            while (i < t.Length && "+-.eE0123456789".IndexOf(t[i]) >= 0) i++;
            return double.Parse(t.Substring(from, i - from), CultureInfo.InvariantCulture);
        }

        static string Str(string t, ref int i)
        {
            if (i >= t.Length || t[i] != '"') throw new FormatException("JSON: string expected at " + i);
            i++;
            StringBuilder b = new StringBuilder();
            while (i < t.Length)
            {
                char c = t[i++];
                if (c == '"') return b.ToString();
                if (c != '\\') { b.Append(c); continue; }
                char e = t[i++];
                if (e == 'n') b.Append('\n');
                else if (e == 't') b.Append('\t');
                else if (e == 'r') b.Append('\r');
                else if (e == 'b') b.Append('\b');
                else if (e == 'f') b.Append('\f');
                else if (e == 'u') { b.Append((char)int.Parse(t.Substring(i, 4), NumberStyles.HexNumber)); i += 4; }
                else b.Append(e);
            }
            throw new FormatException("JSON: string not closed");
        }
    }
}
