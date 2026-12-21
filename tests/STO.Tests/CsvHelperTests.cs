using System.Text;
using STO.Core.Services;

namespace STO.Tests;

public class CsvHelperTests
{
    [Fact]
    public void Parse_EmptyStream_ReturnsNoHeadersOrRows()
    {
        using var stream = new MemoryStream();

        var (headers, rows) = CsvHelper.Parse(stream);

        Assert.Empty(headers);
        Assert.Empty(rows);
    }

    [Fact]
    public void Parse_SkipsBlankLines_AndTrimsHeaders()
    {
        using var stream = StreamOf(" Name , Career \r\n\r\nAlice,Science\n   \nBob,Tactical\n");

        var (headers, rows) = CsvHelper.Parse(stream);

        Assert.Equal(["Name", "Career"], headers);
        Assert.Equal(2, rows.Count);
        Assert.Equal(["Alice", "Science"], rows[0]);
    }

    [Fact]
    public void ParseLine_QuotedCommaEscapedQuoteAndPlainField()
    {
        var fields = CsvHelper.ParseLine("plain,\"a,b\",\"say \"\"hi\"\"\"");

        Assert.Equal(["plain", "a,b", "say \"hi\""], fields);
    }

    [Fact]
    public void Write_QuotesSpecialCharacters_AndRoundTripsCommasAndQuotes()
    {
        using var stream = CsvHelper.Write(
            ["Name", "Notes"],
            [["Ada", "hello, \"world\""], ["Bob", "line\nbreak"]]);
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var written = reader.ReadToEnd();

        Assert.Contains("\"hello, \"\"world\"\"\"", written);
        Assert.Contains("\"line\nbreak\"", written);

        stream.Position = 0;
        var (headers, rows) = CsvHelper.Parse(stream);
        Assert.Equal(["Name", "Notes"], headers);
        Assert.Equal("hello, \"world\"", rows[0][1]);
    }

    [Fact]
    public void Write_PlainFields_AreNotQuoted()
    {
        using var stream = CsvHelper.Write(["A"], [["simple"]]);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var text = reader.ReadToEnd();

        Assert.Contains("simple", text);
        Assert.DoesNotContain("\"simple\"", text);
    }

    private static MemoryStream StreamOf(string text) =>
        new(Encoding.UTF8.GetBytes(text));
}
