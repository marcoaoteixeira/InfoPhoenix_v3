namespace Nameless.InfoPhoenix.Web.Indexing;

public sealed class SnippetTests {
    // 100 words of 3 letters and a space each: word N starts at 4 * N.
    private static string Words(int count, char separator = ' ') => string.Concat(Enumerable.Repeat($"abc{separator}", count));

    private static SnippetPart Plain(string text) => new(text, IsMatch: false);

    private static SnippetPart Match(string text) => new(text, IsMatch: true);

    [Fact]
    public void Create_WhenTheMatchIsAtTheStart_ThenNothingIsMissingBefore() {
        // arrange
        var text = "xyz " + Words(100);

        // act
        var parts = Snippet.Create(text, [(0, 3)]);

        // assert
        Assert.Equal([Match("xyz"), Plain(" " + Words(59).TrimEnd()), Plain(" …")], parts);
    }

    [Fact]
    public void Create_WhenTheMatchIsAtTheEnd_ThenNothingIsMissingAfter() {
        // arrange
        var text = Words(100) + "xyz";

        // act
        var parts = Snippet.Create(text, [(400, 403)]);

        // assert
        Assert.Equal([Plain("… "), Plain(Words(14)), Match("xyz")], parts);
    }

    [Theory]
    [InlineData(' ')]
    [InlineData('\n')]
    [InlineData('\r')]
    [InlineData('\t')]
    [InlineData('\u00a0')]
    public void Create_WhenTheMatchIsInTheMiddle_ThenCutsBetweenWordsOnBothSides(char separator) {
        // arrange
        var text = Words(100, separator) + "xyz" + separator + Words(100, separator);

        // act
        var parts = Snippet.Create(text, [(400, 403)]);

        // assert
        var shown = separator == '\r' ? '\n' : separator;
        Assert.Equal([
            Plain("… "),
            Plain(Words(14, shown)),
            Match("xyz"),
            Plain(shown + Words(45, shown)[..^1]),
            Plain(" …")
        ], parts);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\r\a")]
    [InlineData("\v")]
    [InlineData("\f")]
    public void Split_WhenTheTextHasAnotherLineBreak_ThenItIsANewLine(string lineBreak) {
        // arrange
        var text = $"um{lineBreak}{lineBreak}contrato{lineBreak}fim";
        var start = text.IndexOf("contrato", StringComparison.Ordinal);

        // act
        var parts = Snippet.Split(text, [(start, start + 8)], 0, text.Length);

        // assert
        Assert.Equal([Plain("um\n\n"), Match("contrato"), Plain("\nfim")], parts);
    }

    [Fact]
    public void Create_WhenTwoMatchesFit_ThenBothAreMarked() {
        // act
        var parts = Snippet.Create("um contrato de aluguel aqui", [(3, 11), (15, 22)]);

        // assert
        Assert.Equal([Plain("um "), Match("contrato"), Plain(" de "), Match("aluguel"), Plain(" aqui")], parts);
    }

    [Theory]
    [InlineData(58, 239, 238)] // straddles the end of the window
    [InlineData(98, 399, 239)] // beyond it
    public void Create_WhenAMatchDoesNotFit_ThenItIsLeftOut(int wordsBetween, int second, int end) {
        // arrange
        var text = "xyz " + Words(wordsBetween) + "ab xyz " + Words(100);

        // act
        var parts = Snippet.Create(text, [(0, 3), (second, second + 3)]);

        // assert
        Assert.Equal([Match("xyz"), Plain(text[3..end]), Plain(" …")], parts);
    }

    [Fact]
    public void Create_WhenThereIsNoMatch_ThenGivesTheBeginning() {
        // act
        var parts = Snippet.Create(Words(100), []);

        // assert
        Assert.Equal([Plain(Words(60).TrimEnd()), Plain(" …")], parts);
    }

    [Fact]
    public void Create_WhenTheTextIsEmpty_ThenThereAreNoParts() {
        // act
        var parts = Snippet.Create("", []);

        // assert
        Assert.Empty(parts);
    }

    [Fact]
    public void Create_WhenThereAreNoSpacesAndNoMatch_ThenCutsAtTheLength() {
        // act
        var parts = Snippet.Create(new string('a', 1000), []);

        // assert
        Assert.Equal([Plain(new string('a', 240)), Plain(" …")], parts);
    }

    [Fact]
    public void Create_WhenThereAreNoSpaces_ThenTheMatchIsIncluded() {
        // arrange
        var text = new string('a', 500) + "xyz" + new string('b', 500);

        // act
        var parts = Snippet.Create(text, [(500, 503)]);

        // assert
        Assert.Equal([Plain("… "), Match("xyz"), Plain(new string('b', 237)), Plain(" …")], parts);
    }

    [Fact]
    public void Create_WhenTheOnlySpaceIsBeforeTheFirstMatch_ThenTheMatchIsIncluded() {
        // arrange
        var text = "um xyz" + new string('a', 300);

        // act
        var parts = Snippet.Create(text, [(3, 6)]);

        // assert
        Assert.Equal([Plain("um "), Match("xyz"), Plain(" …")], parts);
    }
}
