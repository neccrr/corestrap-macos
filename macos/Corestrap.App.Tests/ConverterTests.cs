using System.Globalization;

using CorestrapMac;

using Xunit;

namespace Corestrap.App.Tests;

public class ConverterTests
{
    [Fact]
    public void StripsMarkdownLinksAndFillsPlaceholder()
    {
        var converter = new PlainTextConverter();
        object? result = converter.Convert("See [the wiki]({0}) for {1}.", typeof(string), "https://example.com", CultureInfo.InvariantCulture);
        Assert.Equal("See the wiki for {1}.", result);
    }
}
