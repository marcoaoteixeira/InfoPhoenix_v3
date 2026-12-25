namespace Nameless.InfoPhoenix.Web.Indexing;

public class SearchFieldTests {
    private static readonly Dictionary<string, SearchField> Fields = new() {
        ["Expression"] = SearchField.Expression,
        ["Part"] = SearchField.Part,
        ["Excluded"] = SearchField.Excluded
    };

    [Theory]
    [InlineData("Part", "contrato", "alug", "contrato %alug%")]
    [InlineData("Part", "contrato  %alu% -garagem", "alug imob ", "contrato  %alug% -garagem %imob%")]
    [InlineData("Part", "contrato  %alug% -garagem", "", "contrato  -garagem")]
    [InlineData("Part", "contrato %alug%", "", "contrato")]
    [InlineData("Part", "contrato ", "a", "contrato %a%")]
    [InlineData("Part", "a", "%x% -y \"z", "a %x% %y% %z%")]
    [InlineData("Part", "contrat% %ilha", "x", "contrat% %ilha %x%")]
    [InlineData("Part", "a %x% b %y% c", "y", "a %y% b c")]
    [InlineData("Expression", "a", "casa de ", "a \"casa de\"")]
    [InlineData("Expression", "a", "\"casa de praia\" \"rua tal\"", "a \"casa de praia\" \"rua tal\"")]
    [InlineData("Expression", "a \"casa de", "rua tal", "\"rua tal\" a \"casa de")]
    [InlineData("Expression", "a \"b c\" d", " ", "a d")]
    // The words around a removed expression do not become one.
    [InlineData("Expression", "casa\"x\"praia", "", "casa praia")]
    [InlineData("Excluded", "a", "garagem -\"casa de praia\" x%", "a -garagem -\"casa de praia\" -x%")]
    [InlineData("Excluded", "-a b", "", "b")]
    // A term that is removed or replaced does not join the words around it, nor take the space before a "-".
    [InlineData("Expression", "casa\"de praia\" x", "", "casa x")]
    [InlineData("Expression", "casa\"de praia\" -x", "", "casa -x")]
    [InlineData("Excluded", "-\"casa\"praia", "\"casa", "-casa praia")]
    [InlineData("Excluded", "-\"casa\"praia", "casa", "-casa praia")]
    // A "-" alone is not a term.
    [InlineData("Expression", "contrato", "-", "contrato")]
    [InlineData("Expression", "contrato", "\"-\" --", "contrato")]
    [InlineData("Excluded", "a", "-", "a")]
    [InlineData("Excluded", "a", "x - --", "a -x")]
    // With an open quote in the box, the quotes of a term after it would close it.
    [InlineData("Excluded", "\"casa de -x", "\"rua tal\"", "-\"rua tal\" \"casa de")]
    [InlineData("Excluded", "\"casa de -x -y", "x \"rua tal\"", "-x -\"rua tal\" \"casa de")]
    public void Write_PutsTheTermsOfTheFieldAndKeepsTheRest(string name, string search, string value, string expected) {
        var field = Fields[name];
        var others = Fields.Values.Where(other => other != field).ToArray();

        var written = field.Write(search, value);

        Assert.Equal(expected, written);
        Assert.Equal(others.Select(other => other.Read(search)), others.Select(other => other.Read(written)));
    }
}
