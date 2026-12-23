using System.Globalization;

namespace EasyNdf.Data.Tests;

/// <summary>Numbers typed the way the app shows them are read as shown, in each language.</summary>
public class TypedNumberTests
{
    [Theory]
    [InlineData("en", "16,000", 16000.0)]
    [InlineData("en", "1,234,567.5", 1234567.5)]
    [InlineData("en", "-1,250", -1250.0)]
    [InlineData("en", "−20", -20.0)]
    [InlineData("en", "2.5", 2.5)]
    [InlineData("en", "2,5", null)]
    [InlineData("en", "16,00", null)]
    [InlineData("en", "0,125", null)]
    [InlineData("de", "3.600", 3600.0)]
    [InlineData("de", "3.600,5", 3600.5)]
    [InlineData("de", "2,5", 2.5)]
    [InlineData("de", "2.5", 2.5)]
    [InlineData("de", "0.125", 0.125)]
    [InlineData("fr", "16 000", 16000.0)]
    [InlineData("fr", "16 000,5", 16000.5)]
    [InlineData("fr", "0,5", 0.5)]
    [InlineData("ru", "3 500", 3500.0)]
    [InlineData("zh", "3,500", 3500.0)]
    [InlineData("en", "abc", null)]
    [InlineData("en", "", null)]
    [InlineData("en", "1e999", null)]
    public void A_number_is_read_as_the_app_shows_it(string language, string typed, double? expected) =>
        Assert.Equal(expected, TypedNumber.Read(typed, CultureInfo.GetCultureInfo(language)));

    [Fact]
    public void Every_number_the_app_shows_can_be_typed_back()
    {
        foreach (string language in new[] { "en", "de", "fr", "ja", "ru", "zh" })
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(language);
            foreach (double number in new[] { 0, 5, 999, 1000, 16000, 2147483647, 1234.5, 0.75, -1500 })
                Assert.Equal(number, TypedNumber.Read(number.ToString("#,0.###", culture), culture));
        }
    }
}
