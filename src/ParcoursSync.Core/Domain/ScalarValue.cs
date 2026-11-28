using System.Data.SqlTypes;
using System.Globalization;
using System.Text;

namespace ParcoursSync.Core.Domain;

/// <summary>Conversion déterministe des types scalaires lus dans la source.</summary>
public static class ScalarValue
{
    /// <summary>Convertit une valeur scalaire en une représentation stable entre cultures et plateformes.</summary>
    /// <param name="value">Valeur scalaire non nulle lue dans la source.</param>
    /// <returns>Représentation à utiliser pour la clé ou le calcul d’une empreinte.</returns>
    /// <exception cref="ArgumentNullException">La valeur est nulle.</exception>
    /// <exception cref="ArgumentException">Le type n’est pas pris en charge ou le nombre flottant n’est pas fini.</exception>
    public static string CanonicalText(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value switch
        {
            string text => text.Normalize(NormalizationForm.FormC),
            char character => character.ToString().Normalize(NormalizationForm.FormC),
            bool boolean => boolean ? "true" : "false",
            byte[] bytes => Convert.ToBase64String(bytes),
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
            DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
            TimeSpan duration => duration.ToString("c", CultureInfo.InvariantCulture),
            Guid guid => guid.ToString("D"),
            decimal number => number.ToString("G29", CultureInfo.InvariantCulture),
            SqlDecimal number => number.ToString(),
            double number when double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            float number when float.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
            byte or sbyte or short or ushort or int or uint or long or ulong =>
                Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => throw new ArgumentException("Type de colonne non pris en charge.", nameof(value)),
        };
    }
}
