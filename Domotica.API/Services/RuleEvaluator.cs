using System.Text.Json;

namespace Domotica.API.Services;

/// <summary>
/// Funciones puras que usa el motor de reglas para comparar valores, rangos horarios y
/// expresiones cron. No tienen estado, así que se pueden probar de forma aislada.
/// </summary>
public static class RuleEvaluator
{
    /// <summary>
    /// Compara el valor recibido de un dispositivo con el valor esperado de la regla.
    /// Entiende booleanos (incluida la semántica de Zigbee2MQTT: open/closed, on/off, detected/clear),
    /// cadenas y números, con los operadores ==, !=, &gt;, &gt;=, &lt; y &lt;=.
    /// </summary>
    public static bool ValueMatches(object value, string op, string expected)
    {
        if (string.IsNullOrEmpty(expected) || expected.Equals("any", StringComparison.OrdinalIgnoreCase))
            return true;

        if (value is bool b)
        {
            // Comparación directa con "true"/"false"
            if (expected.Equals("true",  StringComparison.OrdinalIgnoreCase)) return op == "!=" ? !b : b;
            if (expected.Equals("false", StringComparison.OrdinalIgnoreCase)) return op == "!=" ?  b : !b;

            // Semántica Z2M: contact=true → "closed", contact=false → "open"
            // state=true → "ON", occupancy=true → "detected"
            bool expVal = expected.Equals("closed",   StringComparison.OrdinalIgnoreCase)
                       || expected.Equals("detected", StringComparison.OrdinalIgnoreCase)
                       || expected.Equals("on",       StringComparison.OrdinalIgnoreCase);
            bool expFalseVal = expected.Equals("open",  StringComparison.OrdinalIgnoreCase)
                            || expected.Equals("clear", StringComparison.OrdinalIgnoreCase)
                            || expected.Equals("off",   StringComparison.OrdinalIgnoreCase);

            if (!expVal && !expFalseVal) return false; // valor desconocido
            bool expectedBool = expVal; // expFalseVal → false
            return op == "!=" ? b != expectedBool : b == expectedBool;
        }

        if (value is string s)
        {
            return op == "!="
                ? !s.Equals(expected, StringComparison.OrdinalIgnoreCase)
                :  s.Equals(expected, StringComparison.OrdinalIgnoreCase);
        }

        // Intentar convertir desde JsonElement (al deserializar desde MQTT)
        double dVal;
        if (value is System.Text.Json.JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.True)  return ValueMatches(true,  op, expected);
            if (je.ValueKind == JsonValueKind.False) return ValueMatches(false, op, expected);
            if (je.ValueKind == JsonValueKind.String) return ValueMatches(je.GetString()!, op, expected);
            if (je.ValueKind == JsonValueKind.Number && je.TryGetDouble(out dVal))
                return CompareNumeric(dVal, op, expected);
            return false;
        }

        if (value is double d) return CompareNumeric(d, op, expected);
        if (value is int    i) return CompareNumeric(i, op, expected);
        if (value is long   l) return CompareNumeric(l, op, expected);
        if (value is float  f) return CompareNumeric(f, op, expected);

        // Fallback: comparar como string
        return ValueMatches(value.ToString() ?? "", op, expected);
    }

    /// <summary>
    /// Convierte un valor guardado como texto (DevicePropertyValues) al tipo que usaría un evento:
    /// booleano, número o cadena. Devuelve null si no hay valor.
    /// </summary>
    public static object? ParseStoredValue(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        if (bool.TryParse(stored, out var b)) return b;
        if (double.TryParse(stored, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
        return stored;
    }

    public static bool CompareNumeric(double d, string op, string expected)
    {
        if (!double.TryParse(expected,
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var expD))
            return false;

        return op switch
        {
            "==" => Math.Abs(d - expD) < 0.001,
            "!=" => Math.Abs(d - expD) >= 0.001,
            ">"  => d > expD,
            ">=" => d >= expD,
            "<"  => d < expD,
            "<=" => d <= expD,
            _    => false
        };
    }

    public static bool IsInTimeRange(string? from, string? to)
        => IsInTimeRange(from, to, TimeOnly.FromDateTime(DateTime.Now));

    /// <summary>Comprueba si <paramref name="now"/> está dentro del rango [from, to].</summary>
    public static bool IsInTimeRange(string? from, string? to, TimeOnly now)
    {
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return true;
        if (!TimeOnly.TryParse(from, out var t0) || !TimeOnly.TryParse(to, out var t1)) return true;
        // Soporta rangos que cruzan medianoche (ej: 22:00 – 06:00)
        return t0 <= t1 ? (now >= t0 && now <= t1) : (now >= t0 || now <= t1);
    }

    public static bool CronMatches(string cron, DateTime dt)
    {
        var parts = cron.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5) return false;

        return CronFieldMatches(parts[0], dt.Minute)   // minuto
            && CronFieldMatches(parts[1], dt.Hour)     // hora
            && CronFieldMatches(parts[2], dt.Day)      // día del mes
            && CronFieldMatches(parts[3], dt.Month)    // mes
            && CronFieldMatches(parts[4], (int)dt.DayOfWeek); // día de semana (0=Dom)
    }

    public static bool CronFieldMatches(string field, int value)
    {
        if (field == "*") return true;

        // Lista separada por comas
        foreach (var part in field.Split(','))
        {
            // Rango: ej "1-5"
            if (part.Contains('-'))
            {
                var range = part.Split('-');
                if (range.Length == 2
                    && int.TryParse(range[0], out var lo)
                    && int.TryParse(range[1], out var hi)
                    && value >= lo && value <= hi)
                    return true;
            }
            // Step: ej "*/5"
            else if (part.StartsWith("*/"))
            {
                if (int.TryParse(part[2..], out var step) && step > 0 && value % step == 0)
                    return true;
            }
            // Valor exacto
            else if (int.TryParse(part, out var exact) && exact == value)
            {
                return true;
            }
        }
        return false;
    }
}
