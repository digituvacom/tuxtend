using System.Reflection;
using System.Text.RegularExpressions;

namespace Tuxtend.Tests;

public class LocalizationTests
{
    [Theory]
    [InlineData("tr", "tr")]
    [InlineData("tr_TR.UTF-8", "tr")]
    [InlineData("zh", "zh")]
    [InlineData("zh_CN.UTF-8", "zh")]
    [InlineData("zh-Hans-CN", "zh")]
    [InlineData("en_US.UTF-8", "en")]
    [InlineData("fr_FR.UTF-8", null)]
    [InlineData("C", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeLanguageTag_RecognizesSupportedLocales(string? input, string? expected)
    {
        Assert.Equal(expected, Localization.NormalizeLanguageTag(input));
    }

    [Fact]
    public void EveryTextProperty_IsTranslatedAndHasMatchingFormatPlaceholders()
    {
        var properties = typeof(Localization)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(string))
            .ToArray();
        Assert.NotEmpty(properties);

        try
        {
            L.SetLanguage(AppLanguage.English);
            var english = properties.ToDictionary(p => p.Name, p => (string)p.GetValue(L.Current)!);

            foreach (var language in new[] { AppLanguage.Turkish, AppLanguage.SimplifiedChinese })
            {
                L.SetLanguage(language);
                foreach (var property in properties)
                {
                    var value = (string)property.GetValue(L.Current)!;
                    Assert.False(string.IsNullOrWhiteSpace(value), $"{language}.{property.Name} is empty");
                    Assert.Equal(Placeholders(english[property.Name]), Placeholders(value));
                }
            }
        }
        finally
        {
            L.SetLanguage(AppLanguage.English);
        }
    }

    [Fact]
    public void StaticFacade_ExposesEveryLocalizedProperty()
    {
        var properties = typeof(Localization)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(string));

        foreach (var property in properties)
        {
            var facade = typeof(L).GetProperty(property.Name, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(facade);
            Assert.Equal(typeof(string), facade!.PropertyType);
        }
    }

    [Fact]
    public void SetLanguage_RaisesPropertyChangedOnlyWhenEffectiveLanguageChanges()
    {
        var changes = 0;
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            changes++;
            Assert.True(string.IsNullOrEmpty(e.PropertyName));
        }

        try
        {
            L.SetLanguage(AppLanguage.English);
            L.Current.PropertyChanged += OnChanged;
            L.SetLanguage(AppLanguage.English);
            Assert.Equal(0, changes);

            L.SetLanguage(AppLanguage.SimplifiedChinese);
            Assert.Equal(1, changes);
            Assert.True(L.IsChinese);
            Assert.False(L.Tr);
        }
        finally
        {
            L.Current.PropertyChanged -= OnChanged;
            L.SetLanguage(AppLanguage.English);
        }
    }

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)(?:[^}]*)\}")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .Order()
            .ToArray();
}
