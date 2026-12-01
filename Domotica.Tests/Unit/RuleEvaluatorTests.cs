using System.Text.Json;
using Domotica.API.Services;

namespace Domotica.Tests.Unit;

/// <summary>Pruebas de las funciones puras del motor de reglas.</summary>
public class RuleEvaluatorTests
{
    // ── Booleanos y semántica de Zigbee2MQTT ────────────────────────────

    [Theory]
    [InlineData(true, "==", "true", true)]
    [InlineData(false, "==", "true", false)]
    [InlineData(true, "!=", "true", false)]
    [InlineData(false, "==", "false", true)]
    [InlineData(false, "!=", "false", false)]
    public void ValueMatches_booleanos_contra_true_false(bool valor, string op, string esperado, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.ValueMatches(valor, op, esperado));

    [Theory]
    // contact=true significa puerta cerrada; contact=false, abierta
    [InlineData(false, "open", true)]
    [InlineData(true, "closed", true)]
    [InlineData(true, "open", false)]
    // occupancy=true significa movimiento detectado
    [InlineData(true, "detected", true)]
    [InlineData(false, "clear", true)]
    // state=true significa encendido
    [InlineData(true, "ON", true)]
    [InlineData(false, "off", true)]
    public void ValueMatches_entiende_los_valores_de_zigbee2mqtt(bool valor, string esperado, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.ValueMatches(valor, "==", esperado));

    [Fact]
    public void ValueMatches_booleano_contra_texto_desconocido_no_coincide()
        => Assert.False(RuleEvaluator.ValueMatches(true, "==", "quizas"));

    [Theory]
    [InlineData("")]
    [InlineData("any")]
    [InlineData("ANY")]
    public void ValueMatches_valor_esperado_vacio_o_any_siempre_coincide(string esperado)
        => Assert.True(RuleEvaluator.ValueMatches(42.0, ">", esperado));

    // ── Números ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(25.0, ">", "24", true)]
    [InlineData(24.0, ">", "24", false)]
    [InlineData(24.0, ">=", "24", true)]
    [InlineData(18.5, "<", "19", true)]
    [InlineData(19.0, "<=", "19", true)]
    [InlineData(21.0004, "==", "21", true)]   // tolerancia de 0,001
    [InlineData(21.1, "!=", "21", true)]
    public void ValueMatches_compara_numeros(double valor, string op, string esperado, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.ValueMatches(valor, op, esperado));

    [Fact]
    public void ValueMatches_acepta_enteros_largos_y_float()
    {
        Assert.True(RuleEvaluator.ValueMatches(30, ">", "20"));
        Assert.True(RuleEvaluator.ValueMatches(30L, ">", "20"));
        Assert.True(RuleEvaluator.ValueMatches(30f, ">", "20"));
    }

    [Fact]
    public void ValueMatches_usa_punto_decimal_independiente_de_la_cultura()
        => Assert.True(RuleEvaluator.ValueMatches(21.6, ">", "21.5"));

    [Fact]
    public void ValueMatches_esperado_no_numerico_no_coincide_con_numero()
        => Assert.False(RuleEvaluator.ValueMatches(21.0, ">", "abc"));

    [Fact]
    public void CompareNumeric_operador_desconocido_devuelve_false()
        => Assert.False(RuleEvaluator.CompareNumeric(5, "~", "5"));

    // ── Cadenas ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("single", "==", "SINGLE", true)]
    [InlineData("double", "==", "single", false)]
    [InlineData("double", "!=", "single", true)]
    public void ValueMatches_compara_cadenas_sin_distinguir_mayusculas(string valor, string op, string esperado, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.ValueMatches(valor, op, esperado));

    // ── Valores que llegan como JsonElement ─────────────────────────────

    [Theory]
    [InlineData("true", "closed", true)]
    [InlineData("false", "open", true)]
    [InlineData("23.5", "23", false)]
    [InlineData("\"single\"", "single", true)]
    public void ValueMatches_convierte_JsonElement(string json, string esperado, bool resultado)
    {
        var elemento = JsonDocument.Parse(json).RootElement;
        Assert.Equal(resultado, RuleEvaluator.ValueMatches(elemento, "==", esperado));
    }

    [Fact]
    public void ValueMatches_JsonElement_numerico_admite_operadores()
    {
        var elemento = JsonDocument.Parse("23.5").RootElement;
        Assert.True(RuleEvaluator.ValueMatches(elemento, ">", "23"));
    }

    // ── Rangos horarios ─────────────────────────────────────────────────

    [Theory]
    [InlineData("08:00", "20:00", "12:00", true)]
    [InlineData("08:00", "20:00", "07:59", false)]
    [InlineData("08:00", "20:00", "20:00", true)]
    // rango que cruza la medianoche
    [InlineData("22:00", "06:00", "23:30", true)]
    [InlineData("22:00", "06:00", "03:00", true)]
    [InlineData("22:00", "06:00", "12:00", false)]
    public void IsInTimeRange(string desde, string hasta, string ahora, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.IsInTimeRange(desde, hasta, TimeOnly.Parse(ahora)));

    [Theory]
    [InlineData(null, "10:00")]
    [InlineData("10:00", "")]
    [InlineData("xx", "10:00")]
    public void IsInTimeRange_sin_rango_valido_no_restringe(string? desde, string? hasta)
        => Assert.True(RuleEvaluator.IsInTimeRange(desde, hasta, new TimeOnly(3, 0)));

    // ── Expresiones cron ────────────────────────────────────────────────

    // Lunes 2 de diciembre de 2024, 07:30
    private static readonly DateTime Lunes0730 = new(2024, 12, 2, 7, 30, 0);

    [Theory]
    [InlineData("30 7 * * *", true)]
    [InlineData("31 7 * * *", false)]
    [InlineData("*/15 * * * *", true)]
    [InlineData("*/7 * * * *", false)]
    [InlineData("30 7 * * 1-5", true)]    // de lunes a viernes
    [InlineData("30 7 * * 0,6", false)]   // fin de semana
    [InlineData("0,30 6-8 2 12 *", true)]
    [InlineData("30 7 * 11 *", false)]
    public void CronMatches(string cron, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.CronMatches(cron, Lunes0730));

    [Theory]
    [InlineData("")]
    [InlineData("30 7 *")]
    public void CronMatches_expresion_incompleta_no_coincide(string cron)
        => Assert.False(RuleEvaluator.CronMatches(cron, Lunes0730));

    [Theory]
    [InlineData("*/0", 0, false)]   // paso 0 no válido
    [InlineData("a-b", 3, false)]
    [InlineData("x", 3, false)]
    public void CronFieldMatches_campos_invalidos(string campo, int valor, bool resultado)
        => Assert.Equal(resultado, RuleEvaluator.CronFieldMatches(campo, valor));
}
