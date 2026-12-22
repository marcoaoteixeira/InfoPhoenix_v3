namespace Nameless.InfoPhoenix.Web.Indexing;

public class DocumentIndexTests {
    [Theory]
    [InlineData("não")]
    [InlineData("nao")]
    public void Analyzer_WhenTheTextIsAStopWord_ThenGivesNoTerms(string text) {
        // arrange
        using var analyzer = PortugueseText.CreateAnalyzer();
        using var stream = analyzer.GetTokenStream("text", text);

        // act
        stream.Reset();
        var hasTerm = stream.IncrementToken();
        stream.End();

        // assert
        Assert.False(hasTerm);
    }
}
