using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Lector de JSON estricto para lo que llega de fuera (el scene.json de un .matte) y escritor de números y
/// textos para escribirlo. JsonUtility no sirve para leerlo: se salta los campos que no conoce y no entiende
/// objetos con claves libres (los ajustes de una animación).
///
/// Devuelve un árbol: <see cref="Dictionary{TKey,TValue}"/> (string → objeto), <see cref="List{T}"/>,
/// double, string, bool o null. Lanza <see cref="Error"/> ante cualquier cosa rara: JSON mal formado, claves
/// repetidas, números que no son finitos, más profundidad que <see cref="MaxDepth"/> o texto después del final.
/// </summary>
public static class StrictJson
{
    public const int MaxDepth = 8;

    public sealed class Error : Exception
    {
        public Error(string message) : base(message) { }
    }

    public static object Parse(string text)
    {
        if (text == null) throw new Error("vacío");
        int i = 0;
        var value = Value(text, ref i, 1);
        Space(text, ref i);
        if (i != text.Length) throw new Error($"algo después del final, en {i}");
        return value;
    }

    // ---------- leer ----------

    static object Value(string s, ref int i, int depth)
    {
        Space(s, ref i);
        if (i >= s.Length) throw new Error("se acaba antes de tiempo");
        char c = s[i];
        switch (c)
        {
            case '{': return Object(s, ref i, depth);
            case '[': return Array(s, ref i, depth);
            case '"': return String(s, ref i);
            case 't': Word(s, ref i, "true"); return true;
            case 'f': Word(s, ref i, "false"); return false;
            case 'n': Word(s, ref i, "null"); return null;
            default:
                if (c == '-' || (c >= '0' && c <= '9')) return Number(s, ref i);
                throw new Error($"'{c}' inesperado en {i}");
        }
    }

    static Dictionary<string, object> Object(string s, ref int i, int depth)
    {
        if (depth > MaxDepth) throw new Error("demasiado anidado");
        var result = new Dictionary<string, object>();
        i++; // {
        Space(s, ref i);
        if (i < s.Length && s[i] == '}')
        {
            i++;
            return result;
        }
        while (true)
        {
            Space(s, ref i);
            if (i >= s.Length || s[i] != '"') throw new Error($"se esperaba una clave en {i}");
            string key = String(s, ref i);
            Space(s, ref i);
            if (i >= s.Length || s[i] != ':') throw new Error($"se esperaba ':' en {i}");
            i++;
            if (result.ContainsKey(key)) throw new Error($"clave repetida '{key}'");
            result[key] = Value(s, ref i, depth + 1);
            Space(s, ref i);
            if (i >= s.Length) throw new Error("objeto sin cerrar");
            if (s[i] == ',')
            {
                i++;
                continue;
            }
            if (s[i] == '}')
            {
                i++;
                return result;
            }
            throw new Error($"se esperaba ',' o '}}' en {i}");
        }
    }

    static List<object> Array(string s, ref int i, int depth)
    {
        if (depth > MaxDepth) throw new Error("demasiado anidado");
        var result = new List<object>();
        i++; // [
        Space(s, ref i);
        if (i < s.Length && s[i] == ']')
        {
            i++;
            return result;
        }
        while (true)
        {
            result.Add(Value(s, ref i, depth + 1));
            Space(s, ref i);
            if (i >= s.Length) throw new Error("lista sin cerrar");
            if (s[i] == ',')
            {
                i++;
                continue;
            }
            if (s[i] == ']')
            {
                i++;
                return result;
            }
            throw new Error($"se esperaba ',' o ']' en {i}");
        }
    }

    static string String(string s, ref int i)
    {
        i++; // "
        var text = new StringBuilder();
        while (true)
        {
            if (i >= s.Length) throw new Error("texto sin cerrar");
            char c = s[i++];
            if (c == '"') return text.ToString();
            if (c < 0x20) throw new Error("carácter de control en un texto");
            if (c != '\\')
            {
                text.Append(c);
                continue;
            }
            if (i >= s.Length) throw new Error("texto sin cerrar");
            char e = s[i++];
            switch (e)
            {
                case '"': text.Append('"'); break;
                case '\\': text.Append('\\'); break;
                case '/': text.Append('/'); break;
                case 'b': text.Append('\b'); break;
                case 'f': text.Append('\f'); break;
                case 'n': text.Append('\n'); break;
                case 'r': text.Append('\r'); break;
                case 't': text.Append('\t'); break;
                case 'u':
                    if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                        throw new Error("\\u mal escrito");
                    text.Append((char)code);
                    i += 4;
                    break;
                default: throw new Error($"escape '\\{e}' desconocido");
            }
        }
    }

    static double Number(string s, ref int i)
    {
        int start = i;
        if (s[i] == '-') i++;
        if (i >= s.Length || s[i] < '0' || s[i] > '9') throw new Error($"número mal escrito en {start}");
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] is '.' or 'e' or 'E' or '+' or '-')) i++;
        if (!double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            throw new Error($"número mal escrito en {start}");
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new Error($"número no finito en {start}");
        return value;
    }

    static void Word(string s, ref int i, string word)
    {
        if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw new Error($"se esperaba '{word}' en {i}");
        i += word.Length;
    }

    static void Space(string s, ref int i)
    {
        while (i < s.Length && s[i] is ' ' or '\t' or '\n' or '\r') i++;
    }

    // ---------- escribir ----------

    /// <summary>Un número ya redondeado, corto y sin "-0" (6.8 sale "6.8", 40 sale "40").</summary>
    public static void WriteNumber(StringBuilder json, double value)
    {
        value += 0.0; // -0 → 0
        json.Append(value.ToString("R", CultureInfo.InvariantCulture));
    }

    public static void WriteString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                default:
                    if (c < 0x20) json.Append("\\u").Append(((int)c).ToString("x4"));
                    else json.Append(c);
                    break;
            }
        }
        json.Append('"');
    }
}
